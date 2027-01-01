using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net;
using System.Text;
using System.Text.Json;
using FirebaseAdmin;
using FirebaseAdmin.Auth;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.Firestore;
using Grpc.Core;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Exception raised when Cloud Shared mode is selected or active but the PC has not signed in yet
/// (or its refresh token was revoked).
/// </summary>
public sealed class CloudAuthRequiredException : InvalidOperationException
{
    public CloudAuthRequiredException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Manages Firestore database access, offline config caching, realtime config listening, and FCM notifications.
/// Supports three modes transparently:
/// 1) Direct Firebase Admin SDK (<c>self_hosted</c>),
/// 2) Direct Firebase Auth REST + Firestore v1 REST + Cloudflare FCM relay (<c>cloud_shared</c>, zero <c>firebase-admin.json</c>),
/// 3) Named Pipe proxy mode (for <c>asInvoker</c> <c>KidGuard.Tray</c>).
/// </summary>
public sealed class FirebaseBridge : IAsyncDisposable
{
    private const int FcmMulticastBatchLimit = 500;
    private const int PipeConnectTimeoutMs = 3000;
    private const int PipeReadTimeoutMs = 60000;
    private const int PipeMaxRetryAttempts = 3;
    private static readonly TimeSpan ProxyPollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DefaultCloudPollInterval = TimeSpan.FromSeconds(30);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private static readonly object FirebaseAppInitLock = new();
    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly LocalConfig _localConfig;
    private readonly string _configCachePath;
    private readonly bool _useServicePipeProxy;
    private readonly string? _localConfigPath;
    private readonly CloudSessionStore _sessionStore;
    private readonly FirebaseRestAuthClient _restAuthClient;
    private readonly bool _ownsRestAuthClient;
    private readonly FirestoreRestClient _firestoreRestClient;
    private readonly bool _ownsFirestoreRestClient;
    private readonly TimeSpan _cloudPollInterval;
    private readonly object _cacheLock = new();
    private readonly object _cloudCallbacksLock = new();
    private readonly object _cloudCommandsLock = new();

    private FirestoreDb? _db;
    private FirestoreChangeListener? _configListener;
    private FirestoreChangeListener? _commandsListener;
    private FirestoreChangeListener? _deviceListener;
    private readonly ConcurrentDictionary<string, byte> _processedCommandIds = new(StringComparer.Ordinal);
    private int _remoteDeleteNotified;

    private bool _isCloudRestMode;
    private bool _proxyIsCloudSharedMode;
    private CloudSession? _activeCloudSession;
    private CloudAuthState? _proxyAuthState;
    private string _selfHostedProjectId = string.Empty;
    private CancellationTokenSource? _cloudPollCts;
    private Task? _cloudPollTask;
    private string? _lastCloudGlobalConfigJson;
    private string? _lastCloudDeviceStatusJson;
    private Action<GlobalConfig>? _cloudGlobalConfigCallback;
    private Action<DeviceStatus>? _cloudDeviceStatusCallback;
    private Func<DeviceCommand, Task>? _cloudCommandCallback;
    private List<DeviceCommand> _latestPendingCommands = [];

    private CancellationTokenSource? _proxyConfigPollCts;
    private Task? _proxyConfigPollTask;
    private CancellationTokenSource? _proxyDevicePollCts;
    private Task? _proxyDevicePollTask;
    private CancellationTokenSource? _proxyCommandsPollCts;
    private Task? _proxyCommandsPollTask;
    private CancellationTokenSource? _proxyNotificationPollCts;
    private Task? _proxyNotificationPollTask;
    private string? _lastProxyGlobalConfigJson;
    private string? _lastProxyDeviceStatusJson;

    /// <summary>
    /// Initializes a new <see cref="FirebaseBridge"/> and loads any existing local cache (or defaults) for offline use.
    /// </summary>
    public FirebaseBridge(
        LocalConfig localConfig,
        string? configCachePath = null,
        bool useServicePipeProxy = false,
        string? cloudSessionPath = null,
        string? localConfigPath = null,
        FirebaseRestAuthClient? restAuthClient = null,
        FirestoreRestClient? firestoreRestClient = null,
        TimeSpan? cloudPollInterval = null)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        _configCachePath = string.IsNullOrWhiteSpace(configCachePath)
            ? KidGuardConstants.ConfigCachePath
            : configCachePath;
        _useServicePipeProxy = useServicePipeProxy;
        _localConfigPath = string.IsNullOrWhiteSpace(localConfigPath) ? null : localConfigPath;
        _sessionStore = new CloudSessionStore(cloudSessionPath);
        _cloudPollInterval = cloudPollInterval.HasValue && cloudPollInterval.Value > TimeSpan.Zero
            ? cloudPollInterval.Value
            : DefaultCloudPollInterval;

        if (restAuthClient is null)
        {
            _restAuthClient = new FirebaseRestAuthClient();
            _ownsRestAuthClient = true;
        }
        else
        {
            _restAuthClient = restAuthClient;
            _ownsRestAuthClient = false;
        }

        if (firestoreRestClient is null)
        {
            _firestoreRestClient = new FirestoreRestClient();
            _ownsFirestoreRestClient = true;
        }
        else
        {
            _firestoreRestClient = firestoreRestClient;
            _ownsFirestoreRestClient = false;
        }

        _restAuthClient.TokenRefreshed += OnRestTokenRefreshed;

        CurrentConfig = LoadConfigCache() ?? GlobalConfig.CreateDefault();
        CurrentConfig.EnsureNonNullCollections();
    }

    public GlobalConfig CurrentConfig { get; private set; }

    public DeviceStatus? LatestDeviceStatus { get; private set; }

    public IReadOnlyList<DeviceCommand> LatestPendingCommands
    {
        get
        {
            lock (_cloudCommandsLock)
            {
                return _latestPendingCommands.ToList();
            }
        }
    }

    public bool IsDeviceDeletedRemotely => Volatile.Read(ref _remoteDeleteNotified) == 1;

    public bool IsInitialized { get; private set; }

    public bool UseServicePipeProxy => _useServicePipeProxy;

    /// <summary>
    /// True when operating in <c>cloud_shared</c> REST mode (or proxying to a <c>cloud_shared</c> service).
    /// Enables smart telemetry throttling (<see cref="RecommendedHeartbeatInterval"/>).
    /// </summary>
    public bool IsCloudSharedMode => _useServicePipeProxy
        ? (_proxyIsCloudSharedMode || IsLocalConfigCloudShared())
        : (_isCloudRestMode || IsLocalConfigCloudShared());

    public bool IsRestModeActive => _isCloudRestMode;

    /// <summary>
    /// Recommended device activity heartbeat interval: 30s in both <c>cloud_shared</c> and <c>self_hosted</c> modes
    /// to preserve Firebase Spark free-tier write quotas while keeping immediate event-driven sync on app/state changes.
    /// </summary>
    public TimeSpan RecommendedHeartbeatInterval => TimeSpan.FromSeconds(30);

    public DateTime? LastConfigSyncUtc { get; private set; }

    public FirestorePathProvider PathProvider => FirestorePathProvider.FromLocalConfig(_localConfig);

    public event Action<GlobalConfig>? GlobalConfigChanged;

    public event System.Action? DeviceDeletedRemotely;

    public event Action<IReadOnlyList<DeviceCommand>>? PendingCommandsReceived;

    public event Action<string, string>? ServiceNotificationReceived;

    public event Action<TrayNotificationDto>? DetailedServiceNotificationReceived;

    public bool IsStudyExamAiBlockActive { get; private set; }

    public StudyProtectionSnapshotDto? LatestStudyProtection { get; private set; }

    public event Action<bool>? StudyExamAiBlockStateChanged;

    public event Action<StudyProtectionSnapshotDto>? StudyProtectionSnapshotUpdated;

    public event System.Action? Initialized;

    /// <summary>
    /// Initializes direct Firestore access (Admin SDK for <c>self_hosted</c>, or DPAPI REST for <c>cloud_shared</c>)
    /// or verifies connectivity to <see cref="KidGuardConstants.FirebaseProxyPipeName"/> without reading credentials.
    /// </summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            FirebasePipeResponse ping = await SendPipeRequestAsync(
                new FirebasePipeRequest { Op = FirebasePipeOp.Ping },
                cancellationToken).ConfigureAwait(false);

            _proxyIsCloudSharedMode = ping.IsCloudSharedMode;
            if (!ping.Success || !ping.IsInitialized)
            {
                throw new InvalidOperationException(
                    ping.ErrorMessage ?? "Dịch vụ KidGuard chưa kết nối được Firebase.");
            }

            IsInitialized = true;
            await EnsureAndSyncGlobalConfigAsync(cancellationToken).ConfigureAwait(false);
            StartProxyNotificationPolling();
            Initialized?.Invoke();
            return;
        }

        if (IsInitialized && (_db is not null || _isCloudRestMode))
        {
            if (_isCloudRestMode)
            {
                EnsureCloudPollLoopRunning();
            }

            return;
        }

        if (KidGuardConstants.IsInternalOnlyBuild && IsCloudSharedMode)
        {
            _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeSelfHosted;
            SaveLocalConfigSafe();
        }

        bool explicitCloudShared = IsLocalConfigCloudShared();
        bool hasAdminKeyFile = !string.IsNullOrWhiteSpace(_localConfig.FirebaseCredentialPath)
            && File.Exists(_localConfig.FirebaseCredentialPath);
        CloudSession? existingSession = _sessionStore.Load();
        bool hasValidSession = existingSession is { IsValid: true };

        if (!explicitCloudShared && hasAdminKeyFile)
        {
            string projectId = ReadProjectIdFromCredentialFile(_localConfig.FirebaseCredentialPath);

#pragma warning disable CS0618 // Explicit requirement: load credential directly via GoogleCredential.FromFile
            GoogleCredential credential = GoogleCredential.FromFile(_localConfig.FirebaseCredentialPath);
#pragma warning restore CS0618

            _db = new FirestoreDbBuilder
            {
                ProjectId = projectId,
                Credential = credential
            }.Build();

            lock (FirebaseAppInitLock)
            {
                if (FirebaseApp.DefaultInstance is null)
                {
                    FirebaseApp.Create(new AppOptions
                    {
                        Credential = credential,
                        ProjectId = projectId
                    });
                }
            }

            _selfHostedProjectId = projectId;
            _isCloudRestMode = false;
            IsInitialized = true;
            await EnsureAndSyncGlobalConfigAsync(cancellationToken).ConfigureAwait(false);
            Initialized?.Invoke();
            return;
        }

        if (explicitCloudShared || hasValidSession || CloudDefaults.IsConfigured)
        {
            if (!IsLocalConfigCloudShared())
            {
                _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeCloudShared;
                SaveLocalConfigSafe();
            }

            if (!hasValidSession)
            {
                throw new CloudAuthRequiredException(
                    "Chế độ Cloud dùng chung đang chờ đăng nhập tài khoản phụ huynh trên KidGuard Tray.");
            }

            await InitializeCloudRestFromSessionAsync(existingSession!, cancellationToken).ConfigureAwait(false);
            return;
        }

        throw new FileNotFoundException(
            $"Không tìm thấy tệp chứng thực Firebase Admin tại '{_localConfig.FirebaseCredentialPath}'.",
            _localConfig.FirebaseCredentialPath);
    }

    /// <summary>
    /// Returns the current connection and Cloud Shared authentication state without blocking on network I/O.
    /// In proxy mode (<c>KidGuard.Tray</c>), queries <c>KidGuard.Service</c> via Named Pipe.
    /// </summary>
    public CloudAuthState GetAuthState()
    {
        if (_useServicePipeProxy)
        {
            try
            {
                return GetAuthStateAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch
            {
                return _proxyAuthState ?? BuildLocalAuthState();
            }
        }

        return BuildLocalAuthState();
    }

    /// <summary>
    /// Asynchronously queries the current connection and Cloud Shared authentication state.
    /// </summary>
    public async Task<CloudAuthState> GetAuthStateAsync(CancellationToken cancellationToken = default)
    {
        if (!_useServicePipeProxy)
        {
            return BuildLocalAuthState();
        }

        FirebasePipeResponse response = await SendPipeRequestAsync(
            new FirebasePipeRequest { Op = FirebasePipeOp.GetAuthState },
            cancellationToken).ConfigureAwait(false);

        _proxyIsCloudSharedMode = response.IsCloudSharedMode || (response.AuthState?.IsCloudSharedMode ?? false);
        if (response.AuthState is not null)
        {
            _proxyAuthState = response.AuthState;
            SyncProxyLocalConfigFromAuthState(response.AuthState);
            return response.AuthState;
        }

        return BuildLocalAuthState();
    }

    /// <summary>
    /// Signs in a parent account using <see cref="CloudDefaults"/> (or sends the request over Named Pipe in Tray proxy mode),
    /// persists the DPAPI session in <c>KidGuard.Service</c>, initializes REST mode, and starts the 3s sync loop.
    /// </summary>
    public Task<CloudAuthState> CloudSignInAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            return SendPipeAuthRequestAsync(FirebasePipeOp.CloudSignIn, email, password, cancellationToken);
        }

        (string projectId, string apiKey, string pushRelayUrl) = ResolveCloudEndpoints(null, null, null);
        return CloudSignInWithConfigAsync(email, password, projectId, apiKey, pushRelayUrl, cancellationToken);
    }

    /// <summary>
    /// Signs in a parent account against an explicit Firebase Web project configuration (used by tests or overrides).
    /// </summary>
    public async Task<CloudAuthState> CloudSignInWithConfigAsync(
        string email,
        string password,
        string projectId,
        string apiKey,
        string? pushRelayUrl = null,
        CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            return await SendPipeAuthRequestAsync(
                FirebasePipeOp.CloudSignIn,
                email,
                password,
                cancellationToken,
                projectId,
                apiKey,
                pushRelayUrl).ConfigureAwait(false);
        }

        (string resolvedProjectId, string resolvedApiKey, string resolvedRelayUrl) =
            ResolveCloudEndpoints(projectId, apiKey, pushRelayUrl);

        FirebaseAuthResult authResult = await _restAuthClient
            .SignInWithEmailPasswordAsync(resolvedApiKey, email, password, cancellationToken)
            .ConfigureAwait(false);

        return await CompleteCloudAuthAsync(
            authResult,
            resolvedProjectId,
            resolvedApiKey,
            resolvedRelayUrl,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Creates a new parent account using <see cref="CloudDefaults"/> (or over Named Pipe in Tray proxy mode),
    /// persists the DPAPI session, seeds <c>families/{uid}/config/global</c>, and starts the 3s sync loop.
    /// </summary>
    public Task<CloudAuthState> CloudSignUpAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            return SendPipeAuthRequestAsync(FirebasePipeOp.CloudSignUp, email, password, cancellationToken);
        }

        (string projectId, string apiKey, string pushRelayUrl) = ResolveCloudEndpoints(null, null, null);
        return CloudSignUpWithConfigAsync(email, password, projectId, apiKey, pushRelayUrl, cancellationToken);
    }

    /// <summary>
    /// Creates a new parent account against an explicit Firebase Web project configuration (used by tests or overrides).
    /// </summary>
    public async Task<CloudAuthState> CloudSignUpWithConfigAsync(
        string email,
        string password,
        string projectId,
        string apiKey,
        string? pushRelayUrl = null,
        CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            return await SendPipeAuthRequestAsync(
                FirebasePipeOp.CloudSignUp,
                email,
                password,
                cancellationToken,
                projectId,
                apiKey,
                pushRelayUrl).ConfigureAwait(false);
        }

        (string resolvedProjectId, string resolvedApiKey, string resolvedRelayUrl) =
            ResolveCloudEndpoints(projectId, apiKey, pushRelayUrl);

        FirebaseAuthResult authResult = await _restAuthClient
            .SignUpWithEmailPasswordAsync(resolvedApiKey, email, password, cancellationToken)
            .ConfigureAwait(false);

        return await CompleteCloudAuthAsync(
            authResult,
            resolvedProjectId,
            resolvedApiKey,
            resolvedRelayUrl,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends a Firebase password reset email for Cloud Shared parent accounts (proxied via Service pipe in Tray mode).
    /// </summary>
    public async Task SendPasswordResetEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new InvalidOperationException("Vui lòng nhập địa chỉ email tài khoản phụ huynh.");
        }

        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.CloudSendPasswordReset,
                    Email = email.Trim()
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        (_, string resolvedApiKey, _) = ResolveCloudEndpoints(null, null, null);
        await _restAuthClient
            .SendPasswordResetEmailAsync(resolvedApiKey, email.Trim(), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Clears the persisted DPAPI Cloud session, stops cloud sync loops, and resets local family/device link state.
    /// </summary>
    public async Task<CloudAuthState> CloudSignOutAsync(CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest { Op = FirebasePipeOp.CloudSignOut },
                cancellationToken).ConfigureAwait(false);

            await StopListeningGlobalConfigAsync().ConfigureAwait(false);
            await StopListeningDeviceDocumentAsync().ConfigureAwait(false);
            await StopListeningPendingCommandsAsync().ConfigureAwait(false);

            _localConfig.CloudFamilyUid = null;
            _localConfig.LinkedParentEmail = string.Empty;
            _localConfig.IsDeviceLinked = false;
            _localConfig.DeviceId = string.Empty;
            _lastProxyGlobalConfigJson = null;
            _lastProxyDeviceStatusJson = null;
            LatestDeviceStatus = null;
            IsInitialized = false;

            if (response.AuthState is not null)
            {
                _proxyAuthState = response.AuthState;
                _proxyIsCloudSharedMode = response.AuthState.IsCloudSharedMode;
                return response.AuthState;
            }

            return BuildLocalAuthState();
        }

        await StopCloudPollLoopAsync().ConfigureAwait(false);
        await StopListeningGlobalConfigAsync().ConfigureAwait(false);
        await StopListeningDeviceDocumentAsync().ConfigureAwait(false);
        await StopListeningPendingCommandsAsync().ConfigureAwait(false);

        _sessionStore.Clear();
        _restAuthClient.ClearCachedToken();
        _activeCloudSession = null;
        _isCloudRestMode = false;
        IsInitialized = false;
        LatestDeviceStatus = null;
        _lastCloudGlobalConfigJson = null;
        _lastCloudDeviceStatusJson = null;
        _processedCommandIds.Clear();
        Interlocked.Exchange(ref _remoteDeleteNotified, 0);

        lock (_cloudCommandsLock)
        {
            _latestPendingCommands = [];
        }

        _localConfig.CloudFamilyUid = null;
        _localConfig.LinkedParentEmail = string.Empty;
        _localConfig.IsDeviceLinked = false;
        _localConfig.DeviceId = string.Empty;
        _localConfig.DeviceName = Environment.MachineName;
        SaveLocalConfigSafe();

        return BuildLocalAuthState();
    }

    /// <summary>
    /// Ensures "config/global" exists in Firestore (seeding defaults on first run) and caches it locally.
    /// </summary>
    public async Task<GlobalConfig> EnsureAndSyncGlobalConfigAsync(CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest { Op = FirebasePipeOp.EnsureAndSyncGlobalConfig },
                cancellationToken).ConfigureAwait(false);

            GlobalConfig synced = response.GlobalConfig ?? GlobalConfig.CreateDefault();
            synced.EnsureNonNullCollections();
            ApplyAndCacheConfig(synced);
            return synced;
        }

        if (_isCloudRestMode)
        {
            GlobalConfig restConfig = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.CreateOrBackfillGlobalConfigAsync(projectId, idToken, pathProvider, ct),
                cancellationToken).ConfigureAwait(false);
            restConfig.EnsureNonNullCollections();

            if (string.IsNullOrWhiteSpace(restConfig.ParentTotpSecret))
            {
                string generatedSecret = TotpGenerator.GenerateBase32Secret();
                restConfig.ParentTotpSecret = generatedSecret;
                await ExecuteWithRestTokenAsync(
                    (projectId, idToken, pathProvider, ct) =>
                        _firestoreRestClient.PatchGlobalConfigFieldsAsync(
                            projectId,
                            idToken,
                            pathProvider,
                            new Dictionary<string, object?> { ["parentTotpSecret"] = generatedSecret },
                            ct),
                    cancellationToken).ConfigureAwait(false);
            }

            ApplyAndCacheConfig(restConfig);
            _lastCloudGlobalConfigJson = JsonSerializer.Serialize(restConfig, CacheJsonOptions);
            return restConfig;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = GetGlobalConfigDocRef(db);
        DocumentSnapshot snapshot = await docRef.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);

        GlobalConfig config;
        if (!snapshot.Exists)
        {
            config = GlobalConfig.CreateDefault();
            config.ParentTotpSecret = TotpGenerator.GenerateBase32Secret();
            await docRef.SetAsync(config, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        else
        {
            config = DeserializeAndBackfillConfig(snapshot, out Dictionary<string, object>? missingFields);
            if (string.IsNullOrWhiteSpace(config.ParentTotpSecret))
            {
                config.ParentTotpSecret = TotpGenerator.GenerateBase32Secret();
                missingFields ??= new Dictionary<string, object>();
                missingFields["parentTotpSecret"] = config.ParentTotpSecret;
            }

            if (missingFields is { Count: > 0 })
            {
                await docRef.SetAsync(missingFields, SetOptions.MergeAll, cancellationToken).ConfigureAwait(false);
            }
        }

        ApplyAndCacheConfig(config);
        return config;
    }

    /// <summary>
    /// Starts a realtime Firestore listener (or 2s proxy poll loop) on "config/global" that updates <see cref="CurrentConfig"/>.
    /// </summary>
    public void StartListeningGlobalConfig(Action<GlobalConfig>? onConfigChanged = null)
    {
        if (_useServicePipeProxy)
        {
            StopProxyLoop(ref _proxyConfigPollCts, ref _proxyConfigPollTask);
            var cts = new CancellationTokenSource();
            _proxyConfigPollCts = cts;
            _proxyConfigPollTask = RunProxyGlobalConfigPollLoopAsync(onConfigChanged, cts.Token);
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudGlobalConfigCallback = onConfigChanged;
            }
            EnsureCloudPollLoopRunning();
            return;
        }

        FirestoreDb db = RequireFirestoreDb();

        FirestoreChangeListener? previous = Interlocked.Exchange(ref _configListener, null);
        if (previous is not null)
        {
            _ = previous.StopAsync();
        }

        DocumentReference docRef = GetGlobalConfigDocRef(db);
        _configListener = docRef.Listen(snapshot =>
        {
            if (!snapshot.Exists)
            {
                return;
            }

            GlobalConfig config = DeserializeAndBackfillConfig(snapshot, out _);

            ApplyAndCacheConfig(config);
            onConfigChanged?.Invoke(config);
            GlobalConfigChanged?.Invoke(config);
        });
    }

    /// <summary>
    /// Stops the active realtime Firestore listener (or proxy poll loop) on "config/global".
    /// </summary>
    public async Task StopListeningGlobalConfigAsync()
    {
        if (_useServicePipeProxy)
        {
            await StopProxyLoopAsync(ref _proxyConfigPollCts, ref _proxyConfigPollTask).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudGlobalConfigCallback = null;
            }
            return;
        }

        FirestoreChangeListener? listener = Interlocked.Exchange(ref _configListener, null);
        if (listener is not null)
        {
            await listener.StopAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Fetches all registered device records from the Firestore "devices" collection.
    /// </summary>
    public async Task<List<DeviceStatus>> GetAllDevicesAsync(CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest { Op = FirebasePipeOp.GetAllDevices },
                cancellationToken).ConfigureAwait(false);

            return (response.Devices ?? [])
                .Select(d => d.ToModel())
                .OrderBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        if (_isCloudRestMode)
        {
            List<DeviceStatus> restDevices = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetAllDevicesAsync(projectId, idToken, pathProvider, ct),
                cancellationToken).ConfigureAwait(false);
            foreach (DeviceStatus status in restDevices)
            {
                NormalizeRestDeviceStatus(status);
            }
            return restDevices;
        }

        FirestoreDb db = RequireFirestoreDb();
        QuerySnapshot snapshot = await PathProvider
            .GetDevicesCollection(db)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);

        var devices = new List<DeviceStatus>(snapshot.Count);
        foreach (DocumentSnapshot doc in snapshot.Documents)
        {
            if (!doc.Exists)
            {
                continue;
            }

            DeviceStatus status = NormalizeDeviceStatus(doc);
            if (string.IsNullOrWhiteSpace(status.DeviceName))
            {
                status.DeviceName = status.DeviceId;
            }

            devices.Add(status);
        }

        return devices
            .OrderBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Checks whether a Firebase Auth user exists for the specified parent email.
    /// </summary>
    public async Task<(bool Exists, string? ErrorMessage)> VerifyParentEmailExistsAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return (false, "Vui lòng nhập email phụ huynh.");
        }

        if (_useServicePipeProxy)
        {
            try
            {
                FirebasePipeResponse response = await SendPipeRequestAsync(
                    new FirebasePipeRequest
                    {
                        Op = FirebasePipeOp.VerifyParentEmailExists,
                        Email = email.Trim()
                    },
                    cancellationToken).ConfigureAwait(false);

                return response.Success
                    ? (response.BoolResult, response.ErrorMessage)
                    : (false, response.ErrorMessage ?? "Không thể kiểm tra email qua dịch vụ KidGuard.");
            }
            catch (Exception ex)
            {
                return (false, $"Không thể kiểm tra email trên Firebase Auth: {ex.Message}");
            }
        }

        if (_isCloudRestMode)
        {
            string activeEmail = _activeCloudSession?.Email?.Trim() ?? _localConfig.LinkedParentEmail?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(activeEmail))
            {
                return (false, "Vui lòng đăng nhập tài khoản phụ huynh Cloud trước.");
            }

            if (string.Equals(email.Trim(), activeEmail, StringComparison.OrdinalIgnoreCase))
            {
                return (true, null);
            }

            return (false, $"Email phải trùng khớp với tài khoản Cloud đang đăng nhập ({activeEmail}).");
        }

        FirebaseAuth? auth = FirebaseAuth.DefaultInstance;
        if (auth is null)
        {
            return (false, "FirebaseAuth chưa được khởi tạo.");
        }

        try
        {
            await auth.GetUserByEmailAsync(email.Trim(), cancellationToken).ConfigureAwait(false);
            return (true, null);
        }
        catch (FirebaseAuthException ex) when (ex.AuthErrorCode == AuthErrorCode.UserNotFound)
        {
            return (false, "Không tìm thấy tài khoản Firebase Auth với email này.");
        }
        catch (Exception ex)
        {
            return (false, $"Không thể kiểm tra email trên Firebase Auth: {ex.Message}");
        }
    }

    /// <summary>
    /// Registers a new device or re-links an existing Firestore device document during onboarding.
    /// </summary>
    public async Task RegisterDeviceAsync(bool replaceExisting, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            throw new InvalidOperationException("DeviceId không được để trống khi đăng ký thiết bị.");
        }

        if (_useServicePipeProxy)
        {
            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.RegisterDevice,
                    DeviceId = _localConfig.DeviceId,
                    DeviceName = _localConfig.DeviceName,
                    ReplaceExisting = replaceExisting
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            string targetDeviceId = _localConfig.DeviceId;
            DeviceStatus? existing = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetDeviceAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);

            Timestamp nowTs = Timestamp.GetCurrentTimestamp();
            if (existing is not null)
            {
                string safeName = string.IsNullOrWhiteSpace(_localConfig.DeviceName)
                    ? Environment.MachineName
                    : _localConfig.DeviceName.Trim();
                if (safeName.Length > 100)
                {
                    safeName = safeName[..100];
                }

                var updates = new Dictionary<string, object?>
                {
                    ["deviceId"] = targetDeviceId,
                    ["deviceName"] = safeName,
                    ["isOnline"] = true,
                    ["lastHeartbeat"] = nowTs,
                    ["isAlertShowing"] = false,
                    ["pcVersion"] = KidGuardConstants.AppVersion,
                    ["deviceTimezone"] = TimeZoneInfo.Local.Id,
                    ["dailyStatsSchemaVersion"] = DurableDailyStatRecord.CurrentSchemaVersion
                };

                await ExecuteWithRestTokenAsync(
                    (projectId, idToken, pathProvider, ct) =>
                        _firestoreRestClient.UpsertDeviceAsync(
                            projectId,
                            idToken,
                            pathProvider,
                            targetDeviceId,
                            updates,
                            requireExisting: false,
                            updateMaskFieldPaths: updates.Keys.ToArray(),
                            cancellationToken: ct),
                    cancellationToken).ConfigureAwait(false);
            }
            else
            {
                var initialStatus = new DeviceStatus
                {
                    DeviceId = targetDeviceId,
                    DeviceName = _localConfig.DeviceName,
                    IsOnline = true,
                    LastHeartbeat = nowTs,
                    CurrentApp = string.Empty,
                    CurrentWindowTitle = string.Empty,
                    ActiveSeconds = 0,
                    BreakSeconds = 0,
                    BonusSeconds = 0,
                    IsAlertShowing = false,
                    ExtraTimeRequestedAt = null
                };

                await ExecuteWithRestTokenAsync(
                    (projectId, idToken, pathProvider, ct) =>
                        _firestoreRestClient.UpsertDeviceAsync(
                            projectId,
                            idToken,
                            pathProvider,
                            initialStatus,
                            telemetryOnly: false,
                            requireExisting: false,
                            cancellationToken: ct),
                    cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);
        DocumentSnapshot snapshot = await docRef.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        Timestamp now = Timestamp.GetCurrentTimestamp();

        Interlocked.Exchange(ref _remoteDeleteNotified, 0);

        if (snapshot.Exists)
        {
                var updates = new Dictionary<string, object>
                {
                    ["deviceId"] = _localConfig.DeviceId,
                    ["deviceName"] = _localConfig.DeviceName,
                    ["isOnline"] = true,
                    ["lastHeartbeat"] = now,
                    ["isAlertShowing"] = false,
                    ["pcVersion"] = KidGuardConstants.AppVersion,
                    ["deviceTimezone"] = TimeZoneInfo.Local.Id,
                    ["dailyStatsSchemaVersion"] = DurableDailyStatRecord.CurrentSchemaVersion
                };

            await docRef.SetAsync(updates, SetOptions.MergeAll, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            var initialStatus = new DeviceStatus
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                IsOnline = true,
                LastHeartbeat = now,
                CurrentApp = string.Empty,
                CurrentWindowTitle = string.Empty,
                ActiveSeconds = 0,
                BreakSeconds = 0,
                BonusSeconds = 0,
                IsAlertShowing = false,
                ExtraTimeRequestedAt = null
            };

            await docRef.SetAsync(initialStatus, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Updates online status on "devices/{deviceId}". If the device was deleted remotely, raises <see cref="DeviceDeletedRemotely"/> instead of recreating it.
    /// </summary>
    public async Task<bool> UpdateDeviceOnlineStatusAsync(bool isOnline, CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return false;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.UpdateDeviceOnlineStatus,
                    DeviceId = _localConfig.DeviceId,
                    DeviceName = _localConfig.DeviceName,
                    IsOnline = isOnline
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
                return false;
            }

            if (response.BoolResult)
            {
                Interlocked.Exchange(ref _remoteDeleteNotified, 0);
                if (!string.IsNullOrWhiteSpace(response.DeviceStatus?.DeviceName)
                    && !string.Equals(response.DeviceStatus.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
                {
                    _localConfig.DeviceName = response.DeviceStatus.DeviceName;
                    LocalConfigManager.Save(_localConfig);
                }
            }

            return response.BoolResult;
        }

        if (_isCloudRestMode)
        {
            string targetDeviceId = _localConfig.DeviceId;
            DeviceStatus? restSnapshot = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetDeviceAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);

            if (restSnapshot is null)
            {
                NotifyRemoteDeviceDeleted();
                return false;
            }

            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            if (!string.IsNullOrWhiteSpace(restSnapshot.DeviceName)
                && !string.Equals(restSnapshot.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
            {
                _localConfig.DeviceName = restSnapshot.DeviceName;
                SaveLocalConfigSafe();
            }

            var restUpdates = new Dictionary<string, object?>
            {
                ["deviceId"] = targetDeviceId,
                ["isOnline"] = isOnline,
                ["lastHeartbeat"] = Timestamp.GetCurrentTimestamp()
            };

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        targetDeviceId,
                        restUpdates,
                        requireExisting: true,
                        updateMaskFieldPaths: restUpdates.Keys.ToArray(),
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
                return false;
            }

            return true;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);
        DocumentSnapshot snapshot = await docRef.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);

        if (!snapshot.Exists)
        {
            NotifyRemoteDeviceDeleted();
            return false;
        }

        Interlocked.Exchange(ref _remoteDeleteNotified, 0);

        if (snapshot.TryGetValue("deviceName", out string? remoteName)
            && !string.IsNullOrWhiteSpace(remoteName)
            && !string.Equals(remoteName, _localConfig.DeviceName, StringComparison.Ordinal))
        {
            _localConfig.DeviceName = remoteName;
            LocalConfigManager.Save(_localConfig);
        }

        var updates = new Dictionary<string, object>
        {
            ["deviceId"] = _localConfig.DeviceId,
            ["isOnline"] = isOnline,
            ["lastHeartbeat"] = Timestamp.GetCurrentTimestamp()
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
            return false;
        }
    }

    /// <summary>
    /// Updates device heartbeat and activity telemetry fields on "devices/{deviceId}" without overwriting deviceName or recreating a deleted document.
    /// </summary>
    public async Task UpdateDeviceActivityAsync(
        string currentApp,
        string currentWindowTitle,
        int activeSeconds,
        int breakSeconds,
        int bonusSeconds,
        bool isAlertShowing,
        bool isOnline = true,
        string? dailyDate = null,
        int? dailyTotalActiveSeconds = null,
        Dictionary<string, int>? dailyAppUsage = null,
        Dictionary<string, int>? weeklyUsage = null,
        Dictionary<string, DailyHistoryEntry>? weeklyHistory = null,
        CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.UpdateDeviceActivity,
                    DeviceId = _localConfig.DeviceId,
                    DeviceName = _localConfig.DeviceName,
                    CurrentApp = currentApp ?? string.Empty,
                    CurrentWindowTitle = currentWindowTitle ?? string.Empty,
                    ActiveSeconds = activeSeconds,
                    BreakSeconds = breakSeconds,
                    BonusSeconds = bonusSeconds,
                    IsAlertShowing = isAlertShowing,
                    IsOnline = isOnline,
                    DailyDate = dailyDate,
                    DailyTotalActiveSeconds = dailyTotalActiveSeconds,
                    DailyAppUsage = dailyAppUsage,
                    WeeklyUsage = weeklyUsage,
                    WeeklyHistory = weeklyHistory
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            string targetDeviceId = _localConfig.DeviceId;
            string safeApp = currentApp ?? string.Empty;
            if (safeApp.Length > 300)
            {
                safeApp = safeApp[..300];
            }

            string safeTitle = currentWindowTitle ?? string.Empty;
            if (safeTitle.Length > 1000)
            {
                safeTitle = safeTitle[..1000];
            }

            var restActivityUpdates = new Dictionary<string, object?>
            {
                ["deviceId"] = targetDeviceId,
                ["isOnline"] = isOnline,
                ["lastHeartbeat"] = Timestamp.GetCurrentTimestamp(),
                ["currentApp"] = safeApp,
                ["currentWindowTitle"] = safeTitle,
                ["activeSeconds"] = Math.Max(0, activeSeconds),
                ["breakSeconds"] = Math.Max(0, breakSeconds),
                ["bonusSeconds"] = Math.Max(0, bonusSeconds),
                ["isAlertShowing"] = isAlertShowing,
                ["pcVersion"] = KidGuardConstants.AppVersion,
                ["deviceTimezone"] = TimeZoneInfo.Local.Id,
                ["dailyStatsSchemaVersion"] = DurableDailyStatRecord.CurrentSchemaVersion
            };

            if (!string.IsNullOrWhiteSpace(dailyDate))
            {
                restActivityUpdates["dailyDate"] = dailyDate;
            }

            if (dailyTotalActiveSeconds.HasValue)
            {
                restActivityUpdates["dailyTotalActiveSeconds"] = dailyTotalActiveSeconds.Value;
            }

            if (dailyAppUsage is not null)
            {
                restActivityUpdates["dailyAppUsage"] = dailyAppUsage;
            }

            Dictionary<string, int>? safeWeeklyUsage = MergeWeeklyUsageNonDestructively(weeklyUsage, LatestDeviceStatus?.WeeklyUsage);
            if (safeWeeklyUsage is { Count: > 0 })
            {
                restActivityUpdates["weeklyUsage"] = safeWeeklyUsage;
            }

            Dictionary<string, DailyHistoryEntry>? safeWeeklyHistory = MergeWeeklyHistoryNonDestructively(weeklyHistory, LatestDeviceStatus?.WeeklyHistory);
            if (safeWeeklyHistory is { Count: > 0 })
            {
                restActivityUpdates["weeklyHistory"] = safeWeeklyHistory;
            }

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        targetDeviceId,
                        restActivityUpdates,
                        requireExisting: true,
                        updateMaskFieldPaths: restActivityUpdates.Keys.ToArray(),
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["deviceId"] = _localConfig.DeviceId,
            ["isOnline"] = isOnline,
            ["lastHeartbeat"] = Timestamp.GetCurrentTimestamp(),
            ["currentApp"] = currentApp ?? string.Empty,
            ["currentWindowTitle"] = currentWindowTitle ?? string.Empty,
            ["activeSeconds"] = activeSeconds,
            ["breakSeconds"] = breakSeconds,
            ["bonusSeconds"] = bonusSeconds,
            ["isAlertShowing"] = isAlertShowing,
            ["pcVersion"] = KidGuardConstants.AppVersion,
            ["deviceTimezone"] = TimeZoneInfo.Local.Id,
            ["dailyStatsSchemaVersion"] = DurableDailyStatRecord.CurrentSchemaVersion
        };

        if (!string.IsNullOrWhiteSpace(dailyDate))
        {
            updates["dailyDate"] = dailyDate;
        }

        if (dailyTotalActiveSeconds.HasValue)
        {
            updates["dailyTotalActiveSeconds"] = dailyTotalActiveSeconds.Value;
        }

        if (dailyAppUsage is not null)
        {
            updates["dailyAppUsage"] = dailyAppUsage;
        }

        Dictionary<string, int>? mergedWeeklyUsage = MergeWeeklyUsageNonDestructively(weeklyUsage, LatestDeviceStatus?.WeeklyUsage);
        if (mergedWeeklyUsage is { Count: > 0 })
        {
            updates["weeklyUsage"] = mergedWeeklyUsage;
        }

        Dictionary<string, DailyHistoryEntry>? mergedWeeklyHistory = MergeWeeklyHistoryNonDestructively(weeklyHistory, LatestDeviceStatus?.WeeklyHistory);
        if (mergedWeeklyHistory is { Count: > 0 })
        {
            updates["weeklyHistory"] = mergedWeeklyHistory;
        }

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Non-destructively merges local rolling weekly usage with the last known Cloud snapshot so
    /// an unhydrated or empty local cache NEVER wipes prior historical days on Firestore.
    /// </summary>
    public static Dictionary<string, int>? MergeWeeklyUsageNonDestructively(
        Dictionary<string, int>? localUsage,
        Dictionary<string, int>? existingCloudUsage)
    {
        bool localHasAnyData = localUsage is not null && localUsage.Values.Any(v => v > 0);
        if (!localHasAnyData && existingCloudUsage is { Count: > 0 } && existingCloudUsage.Values.Any(v => v > 0))
        {
            // Never push an all-zero/empty map over a populated Cloud map!
            return null;
        }

        if (localUsage is null && existingCloudUsage is null)
        {
            return null;
        }

        var merged = new Dictionary<string, int>(StringComparer.Ordinal);
        if (existingCloudUsage is not null)
        {
            foreach ((string dateKey, int secs) in existingCloudUsage)
            {
                if (DurableDailyHistoryStore.IsValidDateKey(dateKey) && secs >= 0)
                {
                    merged[dateKey] = secs;
                }
            }
        }

        if (localUsage is not null)
        {
            foreach ((string dateKey, int secs) in localUsage)
            {
                if (!DurableDailyHistoryStore.IsValidDateKey(dateKey) || secs < 0)
                {
                    continue;
                }

                if (merged.TryGetValue(dateKey, out int cloudSecs))
                {
                    merged[dateKey] = Math.Max(cloudSecs, secs);
                }
                else
                {
                    merged[dateKey] = secs;
                }
            }
        }

        // Keep the most recent 14 days in the legacy rolling map on the device doc (full history lives in dailyStats/{date}).
        return merged
            .OrderByDescending(kv => kv.Key, StringComparer.Ordinal)
            .Take(14)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// Non-destructively merges local rolling weeklyHistory with the last known Cloud snapshot so
    /// an unhydrated or empty local cache NEVER wipes yesterday or prior days on Firestore.
    /// </summary>
    public static Dictionary<string, DailyHistoryEntry>? MergeWeeklyHistoryNonDestructively(
        Dictionary<string, DailyHistoryEntry>? localHistory,
        Dictionary<string, DailyHistoryEntry>? existingCloudHistory)
    {
        bool localHasAnyData = localHistory is not null
            && localHistory.Values.Any(e => e is not null && (e.ActiveSeconds > 0 || e.BlockedCount > 0 || (e.AppUsage?.Count ?? 0) > 0));
        bool cloudHasAnyData = existingCloudHistory is not null
            && existingCloudHistory.Values.Any(e => e is not null && (e.ActiveSeconds > 0 || e.BlockedCount > 0 || (e.AppUsage?.Count ?? 0) > 0));

        if (!localHasAnyData && cloudHasAnyData)
        {
            return null;
        }

        if (localHistory is null && existingCloudHistory is null)
        {
            return null;
        }

        var merged = new Dictionary<string, DailyHistoryEntry>(StringComparer.Ordinal);
        if (existingCloudHistory is not null)
        {
            foreach ((string dateKey, DailyHistoryEntry entry) in existingCloudHistory)
            {
                if (!DurableDailyHistoryStore.IsValidDateKey(dateKey) || entry is null)
                {
                    continue;
                }

                merged[dateKey] = new DailyHistoryEntry
                {
                    ActiveSeconds = Math.Max(0, entry.ActiveSeconds),
                    BlockedCount = Math.Max(0, entry.BlockedCount),
                    AppUsage = new Dictionary<string, int>(entry.AppUsage ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase)
                };
            }
        }

        if (localHistory is not null)
        {
            foreach ((string dateKey, DailyHistoryEntry entry) in localHistory)
            {
                if (!DurableDailyHistoryStore.IsValidDateKey(dateKey) || entry is null)
                {
                    continue;
                }

                if (merged.TryGetValue(dateKey, out DailyHistoryEntry? existing))
                {
                    var mergedApps = new Dictionary<string, int>(existing.AppUsage ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
                    if (entry.AppUsage is not null)
                    {
                        foreach ((string app, int secs) in entry.AppUsage)
                        {
                            if (!string.IsNullOrWhiteSpace(app) && secs > 0)
                            {
                                mergedApps.TryGetValue(app, out int cur);
                                mergedApps[app] = Math.Max(cur, secs);
                            }
                        }
                    }

                    merged[dateKey] = new DailyHistoryEntry
                    {
                        ActiveSeconds = Math.Max(existing.ActiveSeconds, Math.Max(0, entry.ActiveSeconds)),
                        BlockedCount = Math.Max(existing.BlockedCount, Math.Max(0, entry.BlockedCount)),
                        AppUsage = mergedApps
                    };
                }
                else
                {
                    merged[dateKey] = new DailyHistoryEntry
                    {
                        ActiveSeconds = Math.Max(0, entry.ActiveSeconds),
                        BlockedCount = Math.Max(0, entry.BlockedCount),
                        AppUsage = new Dictionary<string, int>(entry.AppUsage ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase)
                    };
                }
            }
        }

        return merged
            .OrderByDescending(kv => kv.Key, StringComparer.Ordinal)
            .Take(14)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// Upserts a durable per-day stat record to <c>devices/{deviceId}/dailyStats/{date}</c>.
    /// </summary>
    public async Task<bool> UpsertDailyStatAsync(
        DurableDailyStatRecord record,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return false;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.UpsertDailyStat,
                    DeviceId = _localConfig.DeviceId,
                    DailyStatRecord = record
                },
                cancellationToken).ConfigureAwait(false);
            return response.Success && response.BoolResult;
        }

        if (_isCloudRestMode)
        {
            return await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDailyStatAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        record,
                        ct),
                cancellationToken).ConfigureAwait(false);
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDailyStatDoc(db, _localConfig.DeviceId, record.Date);
        Dictionary<string, object?> rawFields = FirestoreRestClient.ToDailyStatFields(record);
        var adminFields = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach ((string k, object? v) in rawFields)
        {
            if (v is not null)
            {
                adminFields[k] = v;
            }
        }

        await docRef.SetAsync(adminFields, SetOptions.MergeAll, cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Reads durable per-day stat records from <c>devices/{deviceId}/dailyStats</c>.
    /// </summary>
    public async Task<List<DurableDailyStatRecord>> GetDailyStatsRangeAsync(
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return [];
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.GetDailyStatsRange,
                    DeviceId = _localConfig.DeviceId,
                    FromDate = fromDate,
                    ToDate = toDate
                },
                cancellationToken).ConfigureAwait(false);
            return response.DailyStatRecords ?? [];
        }

        if (_isCloudRestMode)
        {
            return await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetDailyStatsRangeAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fromDate,
                        toDate,
                        ct),
                cancellationToken).ConfigureAwait(false);
        }

        FirestoreDb db = RequireFirestoreDb();
        CollectionReference col = PathProvider.GetDeviceDailyStatsCollection(db, _localConfig.DeviceId);
        QuerySnapshot snap = await col.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<DurableDailyStatRecord>();
        foreach (DocumentSnapshot doc in snap.Documents)
        {
            if (!doc.Exists)
            {
                continue;
            }

            Dictionary<string, object?> raw = doc.ToDictionary().ToDictionary(kv => kv.Key, kv => (object?)kv.Value, StringComparer.Ordinal);
            DurableDailyStatRecord rec = FirestoreRestClient.MapToDurableDailyStat(_localConfig.DeviceId, PathProvider.CloudFamilyUid, doc.Id, raw);
            if (!DurableDailyHistoryStore.IsValidDateKey(rec.Date))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(fromDate) && string.CompareOrdinal(rec.Date, fromDate) < 0)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(toDate) && string.CompareOrdinal(rec.Date, toDate) > 0)
            {
                continue;
            }

            results.Add(rec);
        }

        results.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
        return results;
    }

    /// <summary>
    /// Reports the actual <c>configRevision</c> applied by this PC to Firestore so Mobile/Web show
    /// real confirmation ("2/3 máy đã áp dụng • 1 máy chờ đồng bộ").
    /// </summary>
    public async Task AcknowledgeAppliedConfigAsync(
        long configRevision,
        string? error = null,
        CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.AcknowledgeAppliedConfig,
                    DeviceId = _localConfig.DeviceId,
                    ConfigRevision = configRevision,
                    ConfigError = error
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        Timestamp nowTs = Timestamp.GetCurrentTimestamp();
        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>
            {
                ["pcVersion"] = KidGuardConstants.AppVersion,
                ["appliedConfigRevision"] = configRevision,
                ["appliedConfigAt"] = nowTs,
                ["appliedConfigError"] = string.IsNullOrWhiteSpace(error) ? string.Empty : error.Trim()
            };

            await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: fields.Keys.ToArray(),
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);
        var updates = new Dictionary<string, object>
        {
            ["pcVersion"] = KidGuardConstants.AppVersion,
            ["appliedConfigRevision"] = configRevision,
            ["appliedConfigAt"] = nowTs,
            ["appliedConfigError"] = string.IsNullOrWhiteSpace(error) ? string.Empty : error.Trim()
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Marks a command as <c>EXPIRED</c> (with reason) so expired instant commands never run on later boot.
    /// </summary>
    public async Task MarkCommandExpiredAsync(
        string commandId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId)
            || string.IsNullOrWhiteSpace(commandId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.MarkCommandExpired,
                    DeviceId = _localConfig.DeviceId,
                    CommandId = commandId,
                    CommandResult = reason
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpdateCommandStatusAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        commandId,
                        KidGuardConstants.CommandStatusExpired,
                        reason ?? "expired",
                        ct),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference cmdRef = PathProvider.GetDeviceCommandDoc(db, _localConfig.DeviceId, commandId);
        var updates = new Dictionary<string, object>
        {
            ["status"] = KidGuardConstants.CommandStatusExpired,
            ["executedAt"] = Timestamp.GetCurrentTimestamp(),
            ["result"] = string.IsNullOrWhiteSpace(reason) ? "expired" : reason.Trim()
        };
        await cmdRef.SetAsync(updates, SetOptions.MergeAll, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Updates "parentModeUntil" (and optionally "lastActionSummary") on "devices/{deviceId}".
    /// </summary>
    public async Task SetParentModeAsync(
        Timestamp? parentModeUntil,
        string? lastActionSummary = null,
        CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.SetParentMode,
                    DeviceId = _localConfig.DeviceId,
                    ParentModeUntilUtc = parentModeUntil?.ToDateTime(),
                    LastActionSummary = lastActionSummary
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>();
            var deleteFields = new List<string>();
            if (parentModeUntil.HasValue)
            {
                fields["parentModeUntil"] = parentModeUntil.Value;
            }
            else
            {
                deleteFields.Add("parentModeUntil");
            }

            if (!string.IsNullOrWhiteSpace(lastActionSummary))
            {
                fields["lastActionSummary"] = lastActionSummary.Trim();
            }

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: null,
                        deleteFieldPaths: deleteFields,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["parentModeUntil"] = parentModeUntil.HasValue ? (object)parentModeUntil.Value : FieldValue.Delete
        };

        if (!string.IsNullOrWhiteSpace(lastActionSummary))
        {
            updates["lastActionSummary"] = lastActionSummary.Trim();
        }

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Updates "lastActionSummary" on "devices/{deviceId}" without recreating a deleted document.
    /// </summary>
    public async Task UpdateLastActionSummaryAsync(string summary, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(summary)
            || !_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.UpdateLastActionSummary,
                    DeviceId = _localConfig.DeviceId,
                    LastActionSummary = summary.Trim()
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>
            {
                ["lastActionSummary"] = summary.Trim()
            };

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: ["lastActionSummary"],
                        deleteFieldPaths: null,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["lastActionSummary"] = summary.Trim()
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Updates "isLockedByParent" on "devices/{deviceId}" without recreating a deleted document.
    /// </summary>
    public async Task SetDeviceLockedByParentAsync(bool isLocked, CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.SetDeviceLockedByParent,
                    DeviceId = _localConfig.DeviceId,
                    IsLockedByParent = isLocked
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>
            {
                ["isLockedByParent"] = isLocked
            };

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: ["isLockedByParent"],
                        deleteFieldPaths: null,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["isLockedByParent"] = isLocked
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Sets or clears "extraTimeRequestedAt" on "devices/{deviceId}" without recreating a deleted document.
    /// </summary>
    public async Task SetExtraTimeRequestedAtAsync(Timestamp? requestedAt, CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.SetExtraTimeRequestedAt,
                    DeviceId = _localConfig.DeviceId,
                    ExtraTimeRequestedAtUtc = requestedAt?.ToDateTime()
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>();
            var deleteFields = new List<string>();
            if (requestedAt.HasValue)
            {
                fields["extraTimeRequestedAt"] = requestedAt.Value;
            }
            else
            {
                deleteFields.Add("extraTimeRequestedAt");
            }

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: null,
                        deleteFieldPaths: deleteFields,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        object value = requestedAt.HasValue ? requestedAt.Value : FieldValue.Delete;
        var updates = new Dictionary<string, object>
        {
            ["extraTimeRequestedAt"] = value
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Updates "latestWeeklyDigest" on "devices/{deviceId}" without recreating a deleted document.
    /// </summary>
    public async Task UpdateWeeklyDigestAsync(WeeklyDigest digest, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(digest);

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        digest.GeneratedAt ??= Timestamp.GetCurrentTimestamp();

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.UpdateWeeklyDigest,
                    DeviceId = _localConfig.DeviceId,
                    WeeklyDigest = WeeklyDigestDto.FromModel(digest)
                },
                cancellationToken).ConfigureAwait(false);

            if (response.DeviceDeleted)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>
            {
                ["latestWeeklyDigest"] = digest
            };

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: ["latestWeeklyDigest"],
                        deleteFieldPaths: null,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["latestWeeklyDigest"] = digest
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Starts a realtime listener (or 2s proxy poll loop) on "devices/{deviceId}" to sync remote device status, renames, and deletion immediately.
    /// </summary>
    public void StartListeningDeviceDocument(Action<DeviceStatus>? onRemoteDeviceStatusChanged = null)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            StopProxyLoop(ref _proxyDevicePollCts, ref _proxyDevicePollTask);
            var cts = new CancellationTokenSource();
            _proxyDevicePollCts = cts;
            _proxyDevicePollTask = RunProxyDeviceStatusPollLoopAsync(onRemoteDeviceStatusChanged, cts.Token);
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudDeviceStatusCallback = onRemoteDeviceStatusChanged;
            }
            EnsureCloudPollLoopRunning();
            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        FirestoreChangeListener? previous = Interlocked.Exchange(ref _deviceListener, null);
        if (previous is not null)
        {
            _ = previous.StopAsync();
        }

        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);
        _deviceListener = docRef.Listen(snapshot =>
        {
            if (!snapshot.Exists)
            {
                LatestDeviceStatus = null;
                NotifyRemoteDeviceDeleted();
                return;
            }

            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            DeviceStatus status = NormalizeDeviceStatus(snapshot);
            LatestDeviceStatus = status;
            if (!string.IsNullOrWhiteSpace(status.DeviceName)
                && !string.Equals(status.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
            {
                _localConfig.DeviceName = status.DeviceName;
                LocalConfigManager.Save(_localConfig);
            }

            onRemoteDeviceStatusChanged?.Invoke(status);
        });
    }

    /// <summary>
    /// Reads the latest "config/global" and "devices/{deviceId}" snapshots immediately and returns the refreshed device status.
    /// </summary>
    public async Task<DeviceStatus?> RefreshDeviceAndGlobalConfigAsync(CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.RefreshDeviceAndGlobalConfig,
                    DeviceId = _localConfig.DeviceId
                },
                cancellationToken).ConfigureAwait(false);

            if (response.GlobalConfig is not null)
            {
                response.GlobalConfig.EnsureNonNullCollections();
                ApplyAndCacheConfig(response.GlobalConfig);
                GlobalConfigChanged?.Invoke(response.GlobalConfig);
            }

            if (response.DeviceDeleted)
            {
                LatestDeviceStatus = null;
                NotifyRemoteDeviceDeleted();
                return null;
            }

            if (response.DeviceStatus is null)
            {
                return null;
            }

            DeviceStatus refreshed = response.DeviceStatus.ToModel();
            LatestDeviceStatus = refreshed;
            if (!string.IsNullOrWhiteSpace(refreshed.DeviceName)
                && !string.Equals(refreshed.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
            {
                _localConfig.DeviceName = refreshed.DeviceName;
                LocalConfigManager.Save(_localConfig);
            }

            return refreshed;
        }

        if (_isCloudRestMode)
        {
            GlobalConfig? restGlobal = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetGlobalConfigAsync(projectId, idToken, pathProvider, ct),
                cancellationToken).ConfigureAwait(false);

            if (restGlobal is not null)
            {
                restGlobal.EnsureNonNullCollections();
                ApplyAndCacheConfig(restGlobal);
                _lastCloudGlobalConfigJson = JsonSerializer.Serialize(restGlobal, CacheJsonOptions);
                GlobalConfigChanged?.Invoke(restGlobal);
            }

            if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
            {
                return null;
            }

            string targetDeviceId = _localConfig.DeviceId;
            DeviceStatus? restDevice = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetDeviceAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);

            if (restDevice is null)
            {
                LatestDeviceStatus = null;
                NotifyRemoteDeviceDeleted();
                return null;
            }

            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            NormalizeRestDeviceStatus(restDevice);
            LatestDeviceStatus = restDevice;
            if (!string.IsNullOrWhiteSpace(restDevice.DeviceName)
                && !string.Equals(restDevice.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
            {
                _localConfig.DeviceName = restDevice.DeviceName;
                SaveLocalConfigSafe();
            }

            return restDevice;
        }

        FirestoreDb db = RequireFirestoreDb();

        DocumentSnapshot globalSnap = await GetGlobalConfigDocRef(db).GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (globalSnap.Exists)
        {
            GlobalConfig updated = DeserializeAndBackfillConfig(globalSnap, out _);
            ApplyAndCacheConfig(updated);
            GlobalConfigChanged?.Invoke(updated);
        }

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return null;
        }

        DocumentSnapshot deviceSnap = await PathProvider
            .GetDeviceDoc(db, _localConfig.DeviceId)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!deviceSnap.Exists)
        {
            LatestDeviceStatus = null;
            NotifyRemoteDeviceDeleted();
            return null;
        }

        Interlocked.Exchange(ref _remoteDeleteNotified, 0);
        DeviceStatus status = NormalizeDeviceStatus(deviceSnap);
        LatestDeviceStatus = status;
        if (!string.IsNullOrWhiteSpace(status.DeviceName)
            && !string.Equals(status.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
        {
            _localConfig.DeviceName = status.DeviceName;
            LocalConfigManager.Save(_localConfig);
        }

        return status;
    }

    /// <summary>
    /// Reads the current Firestore snapshot of "devices/{deviceId}" directly (for Service/proxy use).
    /// </summary>
    public async Task<(DeviceStatus? Status, bool Exists)> GetDeviceStatusSnapshotAsync(CancellationToken cancellationToken = default)
    {
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return (null, false);
        }

        if (_isCloudRestMode)
        {
            string targetDeviceId = _localConfig.DeviceId;
            DeviceStatus? restDevice = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetDeviceAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);

            if (restDevice is null)
            {
                LatestDeviceStatus = null;
                NotifyRemoteDeviceDeleted();
                return (null, false);
            }

            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            NormalizeRestDeviceStatus(restDevice);
            LatestDeviceStatus = restDevice;
            return (restDevice, true);
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentSnapshot snapshot = await PathProvider
            .GetDeviceDoc(db, _localConfig.DeviceId)
            .GetSnapshotAsync(cancellationToken)
            .ConfigureAwait(false);

        if (!snapshot.Exists)
        {
            LatestDeviceStatus = null;
            NotifyRemoteDeviceDeleted();
            return (null, false);
        }

        Interlocked.Exchange(ref _remoteDeleteNotified, 0);
        DeviceStatus status = NormalizeDeviceStatus(snapshot);
        LatestDeviceStatus = status;
        return (status, true);
    }

    /// <summary>
    /// Starts a realtime listener on "devices/{deviceId}" and notifies when the remote device name changes.
    /// </summary>
    public void StartListeningDeviceDocument(Action<string> onRemoteDeviceNameChanged)
    {
        ArgumentNullException.ThrowIfNull(onRemoteDeviceNameChanged);
        string previousName = _localConfig.DeviceName;
        StartListeningDeviceDocument(status =>
        {
            if (!string.IsNullOrWhiteSpace(status.DeviceName)
                && !string.Equals(status.DeviceName, previousName, StringComparison.Ordinal))
            {
                previousName = status.DeviceName;
                onRemoteDeviceNameChanged(status.DeviceName);
            }
        });
    }

    /// <summary>
    /// Stops the active realtime Firestore listener (or proxy poll loop) on "devices/{deviceId}".
    /// </summary>
    public async Task StopListeningDeviceDocumentAsync()
    {
        if (_useServicePipeProxy)
        {
            await StopProxyLoopAsync(ref _proxyDevicePollCts, ref _proxyDevicePollTask).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudDeviceStatusCallback = null;
            }
            return;
        }

        FirestoreChangeListener? listener = Interlocked.Exchange(ref _deviceListener, null);
        if (listener is not null)
        {
            await listener.StopAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Starts a realtime listener (or 2s proxy poll loop) on "devices/{deviceId}/commands" where status == "PENDING".
    /// </summary>
    public void StartListeningPendingCommands(Func<DeviceCommand, Task> onCommandReceived)
    {
        ArgumentNullException.ThrowIfNull(onCommandReceived);
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            StopProxyLoop(ref _proxyCommandsPollCts, ref _proxyCommandsPollTask);
            var cts = new CancellationTokenSource();
            _proxyCommandsPollCts = cts;
            _proxyCommandsPollTask = RunProxyPendingCommandsPollLoopAsync(onCommandReceived, cts.Token);
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudCommandCallback = onCommandReceived;
            }
            EnsureCloudPollLoopRunning();
            return;
        }

        FirestoreDb db = RequireFirestoreDb();

        FirestoreChangeListener? previous = Interlocked.Exchange(ref _commandsListener, null);
        if (previous is not null)
        {
            _ = previous.StopAsync();
        }

        Query query = PathProvider
            .GetDeviceCommandsCollection(db, _localConfig.DeviceId)
            .WhereEqualTo("status", KidGuardConstants.CommandStatusPending);

        _commandsListener = query.Listen(async snapshot =>
        {
            await ProcessPendingCommandSnapshotsAsync(snapshot.Documents, onCommandReceived).ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Attaches a raw Firestore listener for pending commands (used by Service proxy cache without auto-marking DONE).
    /// </summary>
    public FirestoreChangeListener? AttachRawPendingCommandsListener(
        string deviceId,
        Action<IReadOnlyList<DeviceCommand>> onCommandsUpdated)
    {
        ArgumentNullException.ThrowIfNull(onCommandsUpdated);
        if (string.IsNullOrWhiteSpace(deviceId) || _db is null)
        {
            return null;
        }

        Query query = PathProvider
            .GetDeviceCommandsCollection(_db, deviceId)
            .WhereEqualTo("status", KidGuardConstants.CommandStatusPending);

        return query.Listen(snapshot =>
        {
            var commands = new List<DeviceCommand>(snapshot.Count);
            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                if (!doc.Exists)
                {
                    continue;
                }

                DeviceCommand cmd = doc.ConvertTo<DeviceCommand>() ?? new DeviceCommand();
                cmd.Id = doc.Id;
                commands.Add(cmd);
            }

            onCommandsUpdated(commands);
        });
    }

    /// <summary>
    /// Queries Firestore once for pending commands for the specified device (used by Service proxy fallback).
    /// </summary>
    public async Task<List<DeviceCommand>> GetPendingCommandsSnapshotAsync(
        string? deviceId = null,
        CancellationToken cancellationToken = default)
    {
        string targetDeviceId = string.IsNullOrWhiteSpace(deviceId) ? _localConfig.DeviceId : deviceId;
        if (string.IsNullOrWhiteSpace(targetDeviceId))
        {
            return [];
        }

        if (_isCloudRestMode)
        {
            return await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetPendingCommandsAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);
        }

        if (_db is null)
        {
            return [];
        }

        Query query = PathProvider
            .GetDeviceCommandsCollection(_db, targetDeviceId)
            .WhereEqualTo("status", KidGuardConstants.CommandStatusPending);

        QuerySnapshot snapshot = await query.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        var commands = new List<DeviceCommand>(snapshot.Count);
        foreach (DocumentSnapshot doc in snapshot.Documents)
        {
            if (!doc.Exists)
            {
                continue;
            }

            DeviceCommand cmd = doc.ConvertTo<DeviceCommand>() ?? new DeviceCommand();
            cmd.Id = doc.Id;
            commands.Add(cmd);
        }

        return commands;
    }

    /// <summary>
    /// Polls "devices/{deviceId}/commands" once for pending commands (used alongside realtime listener for urgent commands like CANCEL_SHUTDOWN).
    /// </summary>
    public async Task PollPendingCommandsOnceAsync(
        Func<DeviceCommand, Task> onCommandReceived,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(onCommandReceived);
        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            if (!IsInitialized)
            {
                return;
            }

            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.PollPendingCommandsOnce,
                    DeviceId = _localConfig.DeviceId
                },
                cancellationToken).ConfigureAwait(false);

            List<DeviceCommand> commands = (response.Commands ?? []).Select(c => c.ToModel()).ToList();
            await ProcessPendingCommandModelsAsync(commands, onCommandReceived).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            string targetDeviceId = _localConfig.DeviceId;
            List<DeviceCommand> restCommands = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.GetPendingCommandsAsync(projectId, idToken, pathProvider, targetDeviceId, ct),
                cancellationToken).ConfigureAwait(false);
            await ProcessPendingCommandModelsAsync(restCommands, onCommandReceived).ConfigureAwait(false);
            return;
        }

        if (_db is null)
        {
            return;
        }

        Query query = PathProvider
            .GetDeviceCommandsCollection(_db, _localConfig.DeviceId)
            .WhereEqualTo("status", KidGuardConstants.CommandStatusPending);

        QuerySnapshot snapshot = await query.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        await ProcessPendingCommandSnapshotsAsync(snapshot.Documents, onCommandReceived).ConfigureAwait(false);
    }

    /// <summary>
    /// Marks a remote command document as DONE so it will not be processed again.
    /// </summary>
    public async Task MarkCommandDoneAsync(string commandId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(commandId) || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.MarkCommandDone,
                    DeviceId = _localConfig.DeviceId,
                    CommandId = commandId
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            string targetDeviceId = _localConfig.DeviceId;
            await ExecuteWithRestTokenAsync<bool>(
                async (projectId, idToken, pathProvider, ct) =>
                {
                    await _firestoreRestClient
                        .MarkCommandDoneAsync(projectId, idToken, pathProvider, targetDeviceId, commandId, ct)
                        .ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceCommandDoc(db, _localConfig.DeviceId, commandId);

        var updates = new Dictionary<string, object>
        {
            ["status"] = KidGuardConstants.CommandStatusDone
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            // Ignore if the parent deleted the command/device document concurrently
        }
    }

    /// <summary>
    /// Stops the active realtime Firestore listener (or proxy poll loop) on pending device commands.
    /// </summary>
    public async Task StopListeningPendingCommandsAsync()
    {
        if (_useServicePipeProxy)
        {
            await StopProxyLoopAsync(ref _proxyCommandsPollCts, ref _proxyCommandsPollTask).ConfigureAwait(false);
            _processedCommandIds.Clear();
            return;
        }

        if (_isCloudRestMode)
        {
            lock (_cloudCallbacksLock)
            {
                _cloudCommandCallback = null;
            }
            _processedCommandIds.Clear();
            return;
        }

        FirestoreChangeListener? listener = Interlocked.Exchange(ref _commandsListener, null);
        if (listener is not null)
        {
            await listener.StopAsync().ConfigureAwait(false);
        }

        _processedCommandIds.Clear();
    }

    private async Task ProcessPendingCommandSnapshotsAsync(
        IEnumerable<DocumentSnapshot> documents,
        Func<DeviceCommand, Task> onCommandReceived)
    {
        var commands = new List<DeviceCommand>();
        foreach (DocumentSnapshot doc in documents)
        {
            if (!doc.Exists)
            {
                continue;
            }

            DeviceCommand command = doc.ConvertTo<DeviceCommand>() ?? new DeviceCommand();
            command.Id = doc.Id;
            commands.Add(command);
        }

        await ProcessPendingCommandModelsAsync(commands, onCommandReceived).ConfigureAwait(false);
    }

    private async Task ProcessPendingCommandModelsAsync(
        IEnumerable<DeviceCommand> commands,
        Func<DeviceCommand, Task> onCommandReceived)
    {
        foreach (DeviceCommand command in commands)
        {
            if (string.IsNullOrWhiteSpace(command.Id) || !_processedCommandIds.TryAdd(command.Id, 0))
            {
                continue;
            }

            try
            {
                // Mark SHUTDOWN DONE immediately before starting the countdown so rebooting never replays it
                if (string.Equals(command.Type, KidGuardConstants.CommandTypeShutdown, StringComparison.OrdinalIgnoreCase))
                {
                    await MarkCommandDoneAsync(command.Id).ConfigureAwait(false);
                    await onCommandReceived(command).ConfigureAwait(false);
                }
                else
                {
                    await onCommandReceived(command).ConfigureAwait(false);
                    await MarkCommandDoneAsync(command.Id).ConfigureAwait(false);
                }
            }
            catch
            {
                _processedCommandIds.TryRemove(command.Id, out _);
            }
        }
    }

    private void NotifyRemoteDeviceDeleted()
    {
        if (Interlocked.CompareExchange(ref _remoteDeleteNotified, 1, 0) == 0)
        {
            DeviceDeletedRemotely?.Invoke();
        }
    }

    /// <summary>
    /// Appends a blocked domain access record to the Firestore "blocked_logs" collection.
    /// </summary>
    public async Task AddBlockedLogAsync(BlockedLog log, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(log);

        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.AddBlockedLog,
                    BlockedLog = BlockedLogDto.FromModel(log)
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            await ExecuteWithRestTokenAsync<bool>(
                async (projectId, idToken, pathProvider, ct) =>
                {
                    await _firestoreRestClient
                        .AddBlockedLogAsync(projectId, idToken, pathProvider, log, ct)
                        .ConfigureAwait(false);
                    return true;
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        FirestoreDb db = RequireFirestoreDb();

        await PathProvider
            .GetBlockedLogsCollection(db)
            .AddAsync(log, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Sends an FCM multicast notification to all tokens listed in "config/global" and prunes any unregistered tokens.
    /// </summary>
    public async Task SendPushNotificationAsync(
        string title,
        string body,
        Dictionary<string, string>? data = null,
        CancellationToken cancellationToken = default)
    {
        if (_useServicePipeProxy)
        {
            await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.SendPushNotification,
                    PushTitle = title,
                    PushBody = body,
                    PushData = data
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (_isCloudRestMode)
        {
            await SendCloudPushViaRelayAsync(title, body, data, cancellationToken).ConfigureAwait(false);
            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        FirebaseMessaging messaging = FirebaseMessaging.DefaultInstance
            ?? throw new InvalidOperationException("FirebaseMessaging chưa được khởi tạo.");

        DocumentReference docRef = GetGlobalConfigDocRef(db);
        DocumentSnapshot snapshot = await docRef.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);

        List<string> rawTokens;
        if (snapshot.Exists)
        {
            GlobalConfig latestConfig = snapshot.ConvertTo<GlobalConfig>() ?? GlobalConfig.CreateDefault();
            latestConfig.EnsureNonNullCollections();
            ApplyAndCacheConfig(latestConfig);
            rawTokens = latestConfig.ParentFcmTokens;
        }
        else
        {
            rawTokens = CurrentConfig.ParentFcmTokens;
        }

        List<string> tokens = rawTokens
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (tokens.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<string, string> payloadData = data ?? new Dictionary<string, string>();
        var unregisteredTokens = new List<string>();

        foreach (string[] batch in tokens.Chunk(FcmMulticastBatchLimit))
        {
            var message = new MulticastMessage
            {
#pragma warning disable CS0618 // parentFcmTokens holds FCM registration tokens, not Firebase Installation IDs
                Tokens = batch,
#pragma warning restore CS0618
                Notification = new Notification
                {
                    Title = title,
                    Body = body
                },
                Data = payloadData
            };

            BatchResponse response = await messaging.SendEachForMulticastAsync(message, cancellationToken).ConfigureAwait(false);
            if (response.FailureCount == 0)
            {
                continue;
            }

            for (int i = 0; i < response.Responses.Count; i++)
            {
                SendResponse sendResponse = response.Responses[i];
                if (!sendResponse.IsSuccess
                    && sendResponse.Exception?.MessagingErrorCode == MessagingErrorCode.Unregistered)
                {
                    unregisteredTokens.Add(batch[i]);
                }
            }
        }

        if (unregisteredTokens.Count > 0)
        {
            object[] tokensToRemove = unregisteredTokens.Distinct(StringComparer.Ordinal).Cast<object>().ToArray();
            await docRef.UpdateAsync(
                "parentFcmTokens",
                FieldValue.ArrayRemove(tokensToRemove),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var removedSet = new HashSet<string>(unregisteredTokens, StringComparer.Ordinal);
            CurrentConfig.ParentFcmTokens.RemoveAll(removedSet.Contains);
            SaveConfigCache(CurrentConfig);
        }
    }

    /// <summary>
    /// Verifies a parent access code (6-digit offline TOTP one-time code, or static PIN when allowed).
    /// In Tray proxy mode, forwards verification to <c>KidGuard.Service</c> so <see cref="GlobalConfig.ParentTotpSecret"/>
    /// never crosses into the unprivileged Tray process.
    /// </summary>
    public async Task<(bool IsValid, string Method, string? ErrorMessage)> VerifyParentAccessCodeAsync(
        string code,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return (false, "NONE", "Vui lòng nhập mã xác thực phụ huynh.");
        }

        if (_useServicePipeProxy)
        {
            try
            {
                FirebasePipeResponse response = await SendPipeRequestAsync(
                    new FirebasePipeRequest
                    {
                        Op = FirebasePipeOp.VerifyParentAccessCode,
                        AccessCode = code.Trim()
                    },
                    cancellationToken).ConfigureAwait(false);

                return response.Success && response.BoolResult
                    ? (true, response.VerificationMethod ?? "TOTP", null)
                    : (false, response.VerificationMethod ?? "NONE", response.ErrorMessage ?? "Mã xác thực không đúng hoặc đã hết hạn.");
            }
            catch (Exception ex)
            {
                return (false, "NONE", $"Không thể xác thực qua dịch vụ KidGuard: {ex.Message}");
            }
        }

        string trimmed = code.Trim();
        GlobalConfig cfg = CurrentConfig;

        if (!string.IsNullOrWhiteSpace(cfg.ParentTotpSecret)
            && TotpGenerator.VerifyCode(cfg.ParentTotpSecret, trimmed, DateTime.UtcNow))
        {
            return (true, "TOTP", null);
        }

        if (!cfg.RequireOneTimeCodeOnPc && PinHasher.VerifyPin(trimmed, cfg.ParentPinHash))
        {
            return (true, "PIN", null);
        }

        return (false, "NONE", cfg.RequireOneTimeCodeOnPc
            ? "Mã truy cập 1 lần không đúng hoặc đã hết hạn."
            : "Mã PIN hoặc mã truy cập 1 lần không đúng.");
    }

    /// <summary>
    /// Submits a child approval request ("Xin phép phụ huynh") for a blocked executable or web domain,
    /// appending it to <c>devices/{deviceId}.pendingApprovalRequests</c> and notifying parents via push.
    /// </summary>
    public async Task<(bool Submitted, ApprovalRequest? Request, string? ErrorMessage)> SubmitApprovalRequestAsync(
        ApprovalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Type) || string.IsNullOrWhiteSpace(request.Target))
        {
            return (false, null, "Thiếu loại hoặc đối tượng yêu cầu xin phép.");
        }

        if (string.IsNullOrWhiteSpace(request.RequestId))
        {
            request.RequestId = Guid.NewGuid().ToString("N")[..12];
        }

        if (string.IsNullOrWhiteSpace(request.Status))
        {
            request.Status = ApprovalRequest.StatusPending;
        }

        request.CreatedAtUtc ??= Timestamp.GetCurrentTimestamp();

        if (_useServicePipeProxy)
        {
            try
            {
                FirebasePipeResponse response = await SendPipeRequestAsync(
                    new FirebasePipeRequest
                    {
                        Op = FirebasePipeOp.SubmitApprovalRequest,
                        DeviceId = _localConfig.DeviceId,
                        ApprovalRequest = ApprovalRequestDto.FromModel(request)
                    },
                    cancellationToken).ConfigureAwait(false);

                if (!response.Success)
                {
                    return (false, null, response.ErrorMessage ?? "Không thể gửi yêu cầu xin phép.");
                }

                ApprovalRequest saved = response.ApprovalRequest?.ToModel() ?? request;
                return (true, saved, null);
            }
            catch (Exception ex)
            {
                return (false, null, $"Không thể gửi yêu cầu xin phép: {ex.Message}");
            }
        }

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return (false, null, "Thiết bị chưa được liên kết với tài khoản phụ huynh.");
        }

        (DeviceStatus? status, bool exists) = await GetDeviceStatusSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (!exists || status is null)
        {
            return (false, null, "Không tìm thấy hồ sơ thiết bị trên máy chủ.");
        }

        List<ApprovalRequest> updated = (status.PendingApprovalRequests ?? []).ToList();
        updated.Add(request);

        // Keep at most 20 recent entries while preserving all PENDING items
        if (updated.Count > 20)
        {
            List<ApprovalRequest> pendingItems = updated
                .Where(r => string.Equals(r.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
                .ToList();
            List<ApprovalRequest> resolvedItems = updated
                .Where(r => !string.Equals(r.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
                .TakeLast(Math.Max(0, 20 - pendingItems.Count))
                .ToList();
            updated = [.. resolvedItems, .. pendingItems];
        }

        await UpdatePendingApprovalRequestsAsync(updated, cancellationToken).ConfigureAwait(false);

        try
        {
            string deviceLabel = string.IsNullOrWhiteSpace(_localConfig.DeviceName)
                ? _localConfig.DeviceId
                : _localConfig.DeviceName;
            string kindLabel = string.Equals(request.Type, ApprovalRequest.TypeFileExec, StringComparison.OrdinalIgnoreCase)
                ? "chạy tệp"
                : "mở trang web";
            await SendPushNotificationAsync(
                "Yêu cầu xin phép từ con",
                $"{deviceLabel} xin phép {kindLabel}: {request.Target}",
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeApprovalRequest,
                    ["deviceId"] = _localConfig.DeviceId,
                    ["requestId"] = request.RequestId,
                    ["approvalType"] = request.Type,
                    ["target"] = request.Target
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Push delivery is best-effort; request is already persisted in Firestore
        }

        return (true, request, null);
    }

    /// <summary>
    /// Queries <c>KidGuard.Service</c> via Named Pipe for the most recently DNS-blocked domain within <paramref name="maxAgeSeconds"/>.
    /// </summary>
    public async Task<(string? Domain, string? Category, DateTime? BlockedAtUtc)> GetRecentBlockedDomainAsync(
        int maxAgeSeconds = 120,
        CancellationToken cancellationToken = default)
    {
        if (!_useServicePipeProxy)
        {
            return (null, null, null);
        }

        try
        {
            FirebasePipeResponse response = await SendPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.GetRecentBlockedDomain,
                    MaxAgeSeconds = maxAgeSeconds
                },
                cancellationToken).ConfigureAwait(false);

            if (!response.Success || string.IsNullOrWhiteSpace(response.RecentBlockedDomain))
            {
                return (null, null, null);
            }

            return (response.RecentBlockedDomain, response.RecentBlockedCategory, response.RecentBlockedAtUtc);
        }
        catch
        {
            return (null, null, null);
        }
    }

    /// <summary>
    /// Replaces <c>devices/{deviceId}.pendingApprovalRequests</c> without clobbering other device fields.
    /// </summary>
    public async Task UpdatePendingApprovalRequestsAsync(
        List<ApprovalRequest> requests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requests);
        if (_useServicePipeProxy || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (_isCloudRestMode)
        {
            var fields = new Dictionary<string, object?>
            {
                ["pendingApprovalRequests"] = requests
            };

            bool updated = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.UpsertDeviceAsync(
                        projectId,
                        idToken,
                        pathProvider,
                        _localConfig.DeviceId,
                        fields,
                        requireExisting: true,
                        updateMaskFieldPaths: ["pendingApprovalRequests"],
                        deleteFieldPaths: null,
                        cancellationToken: ct),
                cancellationToken).ConfigureAwait(false);

            if (!updated)
            {
                NotifyRemoteDeviceDeleted();
            }

            return;
        }

        FirestoreDb db = RequireFirestoreDb();
        DocumentReference docRef = PathProvider.GetDeviceDoc(db, _localConfig.DeviceId);

        var updates = new Dictionary<string, object>
        {
            ["pendingApprovalRequests"] = requests
        };

        try
        {
            await docRef.UpdateAsync(updates, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            NotifyRemoteDeviceDeleted();
        }
    }

    /// <summary>
    /// Adds a domain permanently to <c>config/global.whitelistDomainKeywords</c> (and optionally
    /// <c>examAllowedDomains</c>) so approved sites remain accessible immediately.
    /// </summary>
    public async Task<bool> AddApprovedDomainAsync(
        string domain,
        bool addToExamAllowlist = false,
        CancellationToken cancellationToken = default)
    {
        string normalized = DnsPolicyEvaluator.NormalizeDomain(domain);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        if (_useServicePipeProxy)
        {
            FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.ApproveDomainAlways,
                    Domain = normalized,
                    AddToExamAllowlist = addToExamAllowlist
                },
                cancellationToken).ConfigureAwait(false);
            return response.Success && response.BoolResult;
        }

        CurrentConfig.EnsureNonNullCollections();
        var updatedWhitelist = new List<string>(CurrentConfig.WhitelistDomainKeywords);
        if (!updatedWhitelist.Any(d => string.Equals(DnsPolicyEvaluator.NormalizeDomain(d), normalized, StringComparison.Ordinal)))
        {
            updatedWhitelist.Add(normalized);
        }

        List<string>? updatedExam = null;
        if (addToExamAllowlist)
        {
            updatedExam = new List<string>(CurrentConfig.ExamAllowedDomains);
            if (!updatedExam.Any(d => string.Equals(DnsPolicyEvaluator.NormalizeDomain(d), normalized, StringComparison.Ordinal)))
            {
                updatedExam.Add(normalized);
            }
        }

        if (_isCloudRestMode)
        {
            var patchFields = new Dictionary<string, object?>
            {
                ["whitelistDomainKeywords"] = updatedWhitelist
            };
            if (updatedExam is not null)
            {
                patchFields["examAllowedDomains"] = updatedExam;
            }

            await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, ct) =>
                    _firestoreRestClient.PatchGlobalConfigFieldsAsync(projectId, idToken, pathProvider, patchFields, ct),
                cancellationToken).ConfigureAwait(false);
        }
        else
        {
            FirestoreDb db = RequireFirestoreDb();
            DocumentReference docRef = GetGlobalConfigDocRef(db);
            var updates = new Dictionary<string, object>
            {
                ["whitelistDomainKeywords"] = updatedWhitelist
            };
            if (updatedExam is not null)
            {
                updates["examAllowedDomains"] = updatedExam;
            }

            await docRef.SetAsync(updates, SetOptions.MergeAll, cancellationToken).ConfigureAwait(false);
        }

        CurrentConfig.WhitelistDomainKeywords = updatedWhitelist;
        if (updatedExam is not null)
        {
            CurrentConfig.ExamAllowedDomains = updatedExam;
        }

        ApplyAndCacheConfig(CurrentConfig);
        GlobalConfigChanged?.Invoke(CurrentConfig);
        return true;
    }

    /// <summary>
    /// Writes a local JSON copy of <see cref="GlobalConfig"/> atomically for offline fallback.
    /// Always strips <see cref="GlobalConfig.ParentTotpSecret"/> before persisting to disk.
    /// </summary>
    public void SaveConfigCache(GlobalConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_cacheLock)
        {
            try
            {
                string? directory = Path.GetDirectoryName(_configCachePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string tempPath = _configCachePath + $".{Environment.ProcessId}.tmp";
                string json = JsonSerializer.Serialize(config.CloneWithoutSecrets(), CacheJsonOptions);
                File.WriteAllText(tempPath, json, Utf8NoBom);

                try
                {
                    File.Move(tempPath, _configCachePath, overwrite: true);
                }
                catch (IOException)
                {
                    if (File.Exists(_configCachePath))
                    {
                        File.Replace(tempPath, _configCachePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    }
                    else
                    {
                        throw;
                    }
                }
            }
            catch (IOException)
            {
                // Best-effort cache write when Service & Tray share config_cache.json
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cache write in restricted user sessions
            }
        }
    }

    /// <summary>
    /// Loads the cached <see cref="GlobalConfig"/> from disk if available and valid.
    /// </summary>
    public GlobalConfig? LoadConfigCache()
    {
        lock (_cacheLock)
        {
            if (!File.Exists(_configCachePath))
            {
                return null;
            }

            try
            {
                using var stream = new FileStream(
                    _configCachePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                string json = reader.ReadToEnd();
                if (string.IsNullOrWhiteSpace(json))
                {
                    return null;
                }

                GlobalConfig? cached = JsonSerializer.Deserialize<GlobalConfig>(json, CacheJsonOptions);
                if (cached is not null)
                {
                    using JsonDocument doc = JsonDocument.Parse(json);
                    BackfillMissingCacheFields(doc.RootElement, cached);
                    cached.EnsureNonNullCollections();
                }

                return cached;
            }
            catch (JsonException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _restAuthClient.TokenRefreshed -= OnRestTokenRefreshed;
        await StopCloudPollLoopAsync().ConfigureAwait(false);
        await StopListeningGlobalConfigAsync().ConfigureAwait(false);
        await StopListeningDeviceDocumentAsync().ConfigureAwait(false);
        await StopListeningPendingCommandsAsync().ConfigureAwait(false);
        await StopProxyLoopAsync(ref _proxyNotificationPollCts, ref _proxyNotificationPollTask).ConfigureAwait(false);

        if (_ownsRestAuthClient)
        {
            _restAuthClient.Dispose();
        }

        if (_ownsFirestoreRestClient)
        {
            _firestoreRestClient.Dispose();
        }
    }

    private void StartProxyNotificationPolling()
    {
        if (_proxyNotificationPollTask is not null)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _proxyNotificationPollCts = cts;
        _proxyNotificationPollTask = RunProxyNotificationPollLoopAsync(cts.Token);
    }

    private async Task RunProxyGlobalConfigPollLoopAsync(Action<GlobalConfig>? onConfigChanged, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ProxyPollInterval);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    FirebasePipeResponse response = await SendPipeRequestAsync(
                        new FirebasePipeRequest { Op = FirebasePipeOp.GetGlobalConfig },
                        ct).ConfigureAwait(false);

                    if (response.Success && response.GlobalConfig is not null)
                    {
                        response.GlobalConfig.EnsureNonNullCollections();
                        string serialized = JsonSerializer.Serialize(response.GlobalConfig, FirebasePipeJson.Options);
                        if (!string.Equals(serialized, _lastProxyGlobalConfigJson, StringComparison.Ordinal))
                        {
                            _lastProxyGlobalConfigJson = serialized;
                            ApplyAndCacheConfig(response.GlobalConfig);
                            onConfigChanged?.Invoke(response.GlobalConfig);
                            GlobalConfigChanged?.Invoke(response.GlobalConfig);
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Transient pipe/service error; retry on next 2s tick
                }

                if (!await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunProxyDeviceStatusPollLoopAsync(Action<DeviceStatus>? onRemoteDeviceStatusChanged, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ProxyPollInterval);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    FirebasePipeResponse response = await SendPipeRequestAsync(
                        new FirebasePipeRequest
                        {
                            Op = FirebasePipeOp.GetDeviceStatus,
                            DeviceId = _localConfig.DeviceId
                        },
                        ct).ConfigureAwait(false);

                    if (response.DeviceDeleted)
                    {
                        LatestDeviceStatus = null;
                        NotifyRemoteDeviceDeleted();
                    }
                    else if (response.Success && response.DeviceStatus is not null)
                    {
                        Interlocked.Exchange(ref _remoteDeleteNotified, 0);
                        string serialized = JsonSerializer.Serialize(response.DeviceStatus, FirebasePipeJson.Options);
                        if (!string.Equals(serialized, _lastProxyDeviceStatusJson, StringComparison.Ordinal))
                        {
                            _lastProxyDeviceStatusJson = serialized;
                            DeviceStatus status = response.DeviceStatus.ToModel();
                            LatestDeviceStatus = status;

                            if (!string.IsNullOrWhiteSpace(status.DeviceName)
                                && !string.Equals(status.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
                            {
                                _localConfig.DeviceName = status.DeviceName;
                                LocalConfigManager.Save(_localConfig);
                            }

                            onRemoteDeviceStatusChanged?.Invoke(status);
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Transient pipe/service error; retry on next 2s tick
                }

                if (!await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunProxyPendingCommandsPollLoopAsync(Func<DeviceCommand, Task> onCommandReceived, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ProxyPollInterval);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    FirebasePipeResponse response = await SendPipeRequestAsync(
                        new FirebasePipeRequest
                        {
                            Op = FirebasePipeOp.GetPendingCommands,
                            DeviceId = _localConfig.DeviceId
                        },
                        ct).ConfigureAwait(false);

                    if (response.Success && response.Commands is { Count: > 0 })
                    {
                        List<DeviceCommand> commands = response.Commands.Select(c => c.ToModel()).ToList();
                        await ProcessPendingCommandModelsAsync(commands, onCommandReceived).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Transient pipe/service error; retry on next 2s tick
                }

                if (!await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunProxyNotificationPollLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ProxyPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    await SendPipeRequestAsync(
                        new FirebasePipeRequest { Op = FirebasePipeOp.PollTrayNotifications },
                        ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // Transient pipe/service error; retry on next 2s tick
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private static void StopProxyLoop(ref CancellationTokenSource? ctsField, ref Task? taskField)
    {
        CancellationTokenSource? oldCts = Interlocked.Exchange(ref ctsField, null);
        Interlocked.Exchange(ref taskField, null);
        if (oldCts is not null)
        {
            try
            {
                oldCts.Cancel();
            }
            catch
            {
                // Ignore cancellation error
            }
            finally
            {
                oldCts.Dispose();
            }
        }
    }

    private static Task StopProxyLoopAsync(ref CancellationTokenSource? ctsField, ref Task? taskField)
    {
        CancellationTokenSource? oldCts = Interlocked.Exchange(ref ctsField, null);
        Task? oldTask = Interlocked.Exchange(ref taskField, null);
        return AwaitStopProxyLoopAsync(oldCts, oldTask);
    }

    private static async Task AwaitStopProxyLoopAsync(CancellationTokenSource? oldCts, Task? oldTask)
    {
        if (oldCts is not null)
        {
            try
            {
                await oldCts.CancelAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore cancellation error
            }
            finally
            {
                oldCts.Dispose();
            }
        }

        if (oldTask is not null)
        {
            try
            {
                await oldTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort shutdown wait
            }
        }
    }

    private async Task<FirebasePipeResponse> SendRequiredPipeRequestAsync(
        FirebasePipeRequest request,
        CancellationToken cancellationToken)
    {
        FirebasePipeResponse response = await SendPipeRequestAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.Success && !response.DeviceDeleted)
        {
            throw new InvalidOperationException(
                response.ErrorMessage ?? $"Yêu cầu Firebase Pipe '{request.Op}' thất bại.");
        }

        return response;
    }

    private async Task<FirebasePipeResponse> SendPipeRequestAsync(
        FirebasePipeRequest request,
        CancellationToken cancellationToken)
    {
        Exception? lastException = null;
        string requestJson = JsonSerializer.Serialize(request, FirebasePipeJson.Options);

        for (int attempt = 1; attempt <= PipeMaxRetryAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await using var client = new NamedPipeClientStream(
                    ".",
                    KidGuardConstants.FirebaseProxyPipeName,
                    PipeDirection.InOut,
                    PipeOptions.Asynchronous);

                await client.ConnectAsync(PipeConnectTimeoutMs, cancellationToken).ConfigureAwait(false);

                using (var writer = new StreamWriter(client, Utf8NoBom, bufferSize: 4096, leaveOpen: true))
                {
                    await writer.WriteLineAsync(requestJson.AsMemory(), cancellationToken).ConfigureAwait(false);
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
                }

                using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
                using var readTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                readTimeoutCts.CancelAfter(PipeReadTimeoutMs);
                string? responseLine;
                try
                {
                    responseLine = await reader.ReadLineAsync(readTimeoutCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException("Phản hồi từ KidGuard Service qua Named Pipe quá thời gian chờ.");
                }
                if (string.IsNullOrWhiteSpace(responseLine))
                {
                    throw new IOException("Empty response received from KidGuard Firebase proxy pipe.");
                }

                FirebasePipeResponse? response = JsonSerializer.Deserialize<FirebasePipeResponse>(
                    responseLine,
                    FirebasePipeJson.Options);
                if (response is null)
                {
                    throw new InvalidDataException("Invalid JSON response received from KidGuard Firebase proxy pipe.");
                }

                if (response.StudyProtection is not null)
                {
                    LatestStudyProtection = response.StudyProtection;
                    StudyProtectionSnapshotUpdated?.Invoke(response.StudyProtection);
                }

                if (response.StudyExamAiBlockActive.HasValue)
                {
                    bool nextActive = response.StudyExamAiBlockActive.Value;
                    if (nextActive != IsStudyExamAiBlockActive)
                    {
                        IsStudyExamAiBlockActive = nextActive;
                        StudyExamAiBlockStateChanged?.Invoke(nextActive);
                    }
                }

                if (response.Notifications is { Count: > 0 })
                {
                    foreach (TrayNotificationDto note in response.Notifications)
                    {
                        if (!string.IsNullOrWhiteSpace(note.Title) || !string.IsNullOrWhiteSpace(note.Body))
                        {
                            DetailedServiceNotificationReceived?.Invoke(note);
                            ServiceNotificationReceived?.Invoke(note.Title, note.Body);
                        }
                    }
                }

                return response;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (attempt < PipeMaxRetryAttempts && ex is IOException or TimeoutException)
            {
                lastException = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }

        throw lastException ?? new IOException($"Không thể kết nối tới pipe '{KidGuardConstants.FirebaseProxyPipeName}'.");
    }

    private static DeviceStatus NormalizeDeviceStatus(DocumentSnapshot snapshot)
    {
        DeviceStatus status = snapshot.ConvertTo<DeviceStatus>() ?? new DeviceStatus();
        if (string.IsNullOrWhiteSpace(status.DeviceId))
        {
            status.DeviceId = snapshot.Id;
        }

        status.DailyDate ??= string.Empty;
        status.DailyAppUsage ??= new Dictionary<string, int>();
        status.WeeklyUsage ??= new Dictionary<string, int>();
        status.WeeklyHistory ??= new Dictionary<string, DailyHistoryEntry>();
        status.FocusSchedules ??= [];
        foreach (FocusScheduleItem schedule in status.FocusSchedules)
        {
            schedule.DaysOfWeek ??= [];
            schedule.Id ??= string.Empty;
            schedule.Name ??= string.Empty;
            schedule.StartTime ??= string.Empty;
            schedule.EndTime ??= string.Empty;
        }

        status.LastActionSummary ??= string.Empty;
        status.CurfewStart ??= string.Empty;
        status.CurfewEnd ??= string.Empty;
        if (string.IsNullOrWhiteSpace(status.CurfewAction))
        {
            status.CurfewAction = "LOCK_SCREEN";
        }

        status.PerAppLimits ??= new Dictionary<string, int>();
        status.PendingApprovalRequests ??= [];
        foreach (ApprovalRequest req in status.PendingApprovalRequests)
        {
            req.RequestId ??= string.Empty;
            req.Type ??= string.Empty;
            req.Target ??= string.Empty;
            if (string.IsNullOrWhiteSpace(req.Status))
            {
                req.Status = ApprovalRequest.StatusPending;
            }
        }

        return status;
    }

    private static GlobalConfig DeserializeAndBackfillConfig(
        DocumentSnapshot snapshot,
        out Dictionary<string, object>? missingFields)
    {
        GlobalConfig config = snapshot.ConvertTo<GlobalConfig>() ?? GlobalConfig.CreateDefault();
        config.EnsureNonNullCollections();

        missingFields = null;
        Dictionary<string, object> raw = snapshot.ToDictionary();

        if (!raw.TryGetValue("blockedDomainKeywords", out object? bdk) || bdk is null)
        {
            config.BlockedDomainKeywords = [.. GlobalConfig.DefaultBlockedDomainKeywords];
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockedDomainKeywords"] = config.BlockedDomainKeywords;
        }

        if (!raw.TryGetValue("blockedTitleKeywords", out object? btk) || btk is null)
        {
            config.BlockedTitleKeywords = [.. GlobalConfig.DefaultBlockedTitleKeywords];
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockedTitleKeywords"] = config.BlockedTitleKeywords;
        }

        if (!raw.TryGetValue("whitelistDomainKeywords", out object? wdk) || wdk is null)
        {
            config.WhitelistDomainKeywords = [.. GlobalConfig.DefaultWhitelistDomainKeywords];
            missingFields ??= new Dictionary<string, object>();
            missingFields["whitelistDomainKeywords"] = config.WhitelistDomainKeywords;
        }

        if (!raw.TryGetValue("whitelistTitleKeywords", out object? wtk) || wtk is null)
        {
            config.WhitelistTitleKeywords = [.. GlobalConfig.DefaultWhitelistTitleKeywords];
            missingFields ??= new Dictionary<string, object>();
            missingFields["whitelistTitleKeywords"] = config.WhitelistTitleKeywords;
        }

        if (!raw.TryGetValue("educationalYoutubeKeywords", out object? eyk) || eyk is null)
        {
            config.EducationalYoutubeKeywords = [.. GlobalConfig.DefaultEducationalYoutubeKeywords];
            missingFields ??= new Dictionary<string, object>();
            missingFields["educationalYoutubeKeywords"] = config.EducationalYoutubeKeywords;
        }

        if (!raw.TryGetValue("enforceSafeSearch", out object? ess) || ess is null)
        {
            config.EnforceSafeSearch = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["enforceSafeSearch"] = true;
        }

        if (!raw.TryGetValue("enforceYoutubeRestrictedMode", out object? eyrm) || eyrm is null)
        {
            config.EnforceYoutubeRestrictedMode = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["enforceYoutubeRestrictedMode"] = true;
        }

        if (!raw.TryGetValue("blockIncognito", out object? bi) || bi is null)
        {
            config.BlockIncognito = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockIncognito"] = true;
        }

        if (!raw.TryGetValue("blockVpn", out object? bv) || bv is null)
        {
            config.BlockVpn = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockVpn"] = true;
        }

        if (!raw.TryGetValue("blockVpnAndProxy", out object? bvp) || bvp is null)
        {
            bool effectiveVpn = raw.TryGetValue("blockVpn", out object? existingVpn) && existingVpn is bool existingVpnBool
                ? existingVpnBool
                : true;
            config.BlockVpnAndProxy = effectiveVpn;
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockVpnAndProxy"] = effectiveVpn;
        }

        if (!raw.TryGetValue("blockExtraBrowsers", out object? beb) || beb is null)
        {
            config.BlockExtraBrowsers = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockExtraBrowsers"] = true;
        }

        if (!raw.TryGetValue("blockUntrustedDownloadsExe", out object? bude) || bude is null)
        {
            config.BlockUntrustedDownloadsExe = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockUntrustedDownloadsExe"] = true;
        }

        if (!raw.TryGetValue("autoUpdatePc", out object? aup) || aup is null)
        {
            config.AutoUpdatePc = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["autoUpdatePc"] = true;
        }

        if (!raw.TryGetValue("eyeCareEnabled", out object? ece) || ece is null)
        {
            config.EyeCareEnabled = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["eyeCareEnabled"] = true;
        }

        if (!raw.TryGetValue("dailyQuotaEnabled", out object? dqe) || dqe is null)
        {
            config.DailyQuotaEnabled = true;
            missingFields ??= new Dictionary<string, object>();
            missingFields["dailyQuotaEnabled"] = true;
        }

        if (!raw.TryGetValue("weekdayDailyLimitMinutes", out object? wdlm) || wdlm is null)
        {
            config.WeekdayDailyLimitMinutes = 60;
            missingFields ??= new Dictionary<string, object>();
            missingFields["weekdayDailyLimitMinutes"] = 60;
        }

        if (!raw.TryGetValue("weekendDailyLimitMinutes", out object? wedlm) || wedlm is null)
        {
            config.WeekendDailyLimitMinutes = 120;
            missingFields ??= new Dictionary<string, object>();
            missingFields["weekendDailyLimitMinutes"] = 120;
        }

        if (!raw.TryGetValue("weekdayDailyQuotaMinutes", out object? wdqm) || wdqm is null)
        {
            int effectiveWeekday = config.WeekdayDailyLimitMinutes > 0 ? config.WeekdayDailyLimitMinutes : 60;
            config.WeekdayDailyQuotaMinutes = effectiveWeekday;
            missingFields ??= new Dictionary<string, object>();
            missingFields["weekdayDailyQuotaMinutes"] = effectiveWeekday;
        }

        if (!raw.TryGetValue("weekendDailyQuotaMinutes", out object? wedqm) || wedqm is null)
        {
            int effectiveWeekend = config.WeekendDailyLimitMinutes > 0 ? config.WeekendDailyLimitMinutes : 120;
            config.WeekendDailyQuotaMinutes = effectiveWeekend;
            missingFields ??= new Dictionary<string, object>();
            missingFields["weekendDailyQuotaMinutes"] = effectiveWeekend;
        }

        if (!raw.TryGetValue("requireOneTimeCodeOnPc", out object? rotc) || rotc is null)
        {
            config.RequireOneTimeCodeOnPc = false;
            missingFields ??= new Dictionary<string, object>();
            missingFields["requireOneTimeCodeOnPc"] = false;
        }

        if (!raw.TryGetValue("alwaysAllowedApps", out object? aaa) || aaa is null)
        {
            config.AlwaysAllowedApps = [.. GlobalConfig.DefaultAlwaysAllowedApps];
            missingFields ??= new Dictionary<string, object>();
            missingFields["alwaysAllowedApps"] = config.AlwaysAllowedApps;
        }

        if (!raw.TryGetValue("blockedServices", out object? bs) || bs is null)
        {
            config.BlockedServices = [];
            missingFields ??= new Dictionary<string, object>();
            missingFields["blockedServices"] = config.BlockedServices;
        }

        if (!raw.TryGetValue("examAllowedDomains", out object? ead) || ead is null)
        {
            config.ExamAllowedDomains = [.. GlobalConfig.DefaultExamAllowedDomains];
            missingFields ??= new Dictionary<string, object>();
            missingFields["examAllowedDomains"] = config.ExamAllowedDomains;
        }

        return config;
    }

    private static void BackfillMissingCacheFields(JsonElement root, GlobalConfig cached)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (!root.TryGetProperty("blockedDomainKeywords", out JsonElement bdk) || bdk.ValueKind == JsonValueKind.Null)
        {
            cached.BlockedDomainKeywords = [.. GlobalConfig.DefaultBlockedDomainKeywords];
        }

        if (!root.TryGetProperty("blockedTitleKeywords", out JsonElement btk) || btk.ValueKind == JsonValueKind.Null)
        {
            cached.BlockedTitleKeywords = [.. GlobalConfig.DefaultBlockedTitleKeywords];
        }

        if (!root.TryGetProperty("whitelistDomainKeywords", out JsonElement wdk) || wdk.ValueKind == JsonValueKind.Null)
        {
            cached.WhitelistDomainKeywords = [.. GlobalConfig.DefaultWhitelistDomainKeywords];
        }

        if (!root.TryGetProperty("whitelistTitleKeywords", out JsonElement wtk) || wtk.ValueKind == JsonValueKind.Null)
        {
            cached.WhitelistTitleKeywords = [.. GlobalConfig.DefaultWhitelistTitleKeywords];
        }

        if (!root.TryGetProperty("educationalYoutubeKeywords", out JsonElement eyk) || eyk.ValueKind == JsonValueKind.Null)
        {
            cached.EducationalYoutubeKeywords = [.. GlobalConfig.DefaultEducationalYoutubeKeywords];
        }

        if (!root.TryGetProperty("enforceSafeSearch", out JsonElement ess) || ess.ValueKind == JsonValueKind.Null)
        {
            cached.EnforceSafeSearch = true;
        }

        if (!root.TryGetProperty("enforceYoutubeRestrictedMode", out JsonElement eyrm) || eyrm.ValueKind == JsonValueKind.Null)
        {
            cached.EnforceYoutubeRestrictedMode = true;
        }

        if (!root.TryGetProperty("blockIncognito", out JsonElement bi) || bi.ValueKind == JsonValueKind.Null)
        {
            cached.BlockIncognito = true;
        }

        if (!root.TryGetProperty("blockVpn", out JsonElement bv) || bv.ValueKind == JsonValueKind.Null)
        {
            cached.BlockVpn = true;
        }

        if (!root.TryGetProperty("blockVpnAndProxy", out JsonElement bvp) || bvp.ValueKind == JsonValueKind.Null)
        {
            cached.BlockVpnAndProxy = cached.BlockVpn;
        }

        if (!root.TryGetProperty("blockExtraBrowsers", out JsonElement beb) || beb.ValueKind == JsonValueKind.Null)
        {
            cached.BlockExtraBrowsers = true;
        }

        if (!root.TryGetProperty("blockUntrustedDownloadsExe", out JsonElement bude) || bude.ValueKind == JsonValueKind.Null)
        {
            cached.BlockUntrustedDownloadsExe = true;
        }

        if (!root.TryGetProperty("autoUpdatePc", out JsonElement aup) || aup.ValueKind == JsonValueKind.Null)
        {
            cached.AutoUpdatePc = true;
        }

        if (!root.TryGetProperty("eyeCareEnabled", out JsonElement ece) || ece.ValueKind == JsonValueKind.Null)
        {
            cached.EyeCareEnabled = true;
        }

        if (!root.TryGetProperty("dailyQuotaEnabled", out JsonElement dqe) || dqe.ValueKind == JsonValueKind.Null)
        {
            cached.DailyQuotaEnabled = true;
        }

        if (!root.TryGetProperty("weekdayDailyLimitMinutes", out JsonElement wdlm) || wdlm.ValueKind == JsonValueKind.Null)
        {
            cached.WeekdayDailyLimitMinutes = 60;
        }

        if (!root.TryGetProperty("weekendDailyLimitMinutes", out JsonElement wedlm) || wedlm.ValueKind == JsonValueKind.Null)
        {
            cached.WeekendDailyLimitMinutes = 120;
        }

        if (!root.TryGetProperty("weekdayDailyQuotaMinutes", out JsonElement wdqm) || wdqm.ValueKind == JsonValueKind.Null)
        {
            cached.WeekdayDailyQuotaMinutes = cached.WeekdayDailyLimitMinutes > 0 ? cached.WeekdayDailyLimitMinutes : 60;
        }

        if (!root.TryGetProperty("weekendDailyQuotaMinutes", out JsonElement wedqm) || wedqm.ValueKind == JsonValueKind.Null)
        {
            cached.WeekendDailyQuotaMinutes = cached.WeekendDailyLimitMinutes > 0 ? cached.WeekendDailyLimitMinutes : 120;
        }

        if (!root.TryGetProperty("requireOneTimeCodeOnPc", out JsonElement rotc) || rotc.ValueKind == JsonValueKind.Null)
        {
            cached.RequireOneTimeCodeOnPc = false;
        }

        if (!root.TryGetProperty("alwaysAllowedApps", out JsonElement aaa) || aaa.ValueKind == JsonValueKind.Null)
        {
            cached.AlwaysAllowedApps = [.. GlobalConfig.DefaultAlwaysAllowedApps];
        }

        if (!root.TryGetProperty("blockedServices", out JsonElement bs) || bs.ValueKind == JsonValueKind.Null)
        {
            cached.BlockedServices = [];
        }

        if (!root.TryGetProperty("examAllowedDomains", out JsonElement ead) || ead.ValueKind == JsonValueKind.Null)
        {
            cached.ExamAllowedDomains = [.. GlobalConfig.DefaultExamAllowedDomains];
        }
    }

    private void ApplyAndCacheConfig(GlobalConfig config)
    {
        CurrentConfig = config;
        LastConfigSyncUtc = DateTime.UtcNow;
        SaveConfigCache(config);
    }

    private FirestoreDb RequireFirestoreDb()
    {
        return _db ?? throw new InvalidOperationException("FirebaseBridge chưa được khởi tạo. Hãy gọi InitializeAsync() trước.");
    }

    private DocumentReference GetGlobalConfigDocRef(FirestoreDb db)
    {
        return PathProvider.GetGlobalConfigDoc(db);
    }

    private static string ReadProjectIdFromCredentialFile(string credentialPath)
    {
        using FileStream stream = File.OpenRead(credentialPath);
        using JsonDocument doc = JsonDocument.Parse(stream);
        if (doc.RootElement.TryGetProperty("project_id", out JsonElement projectIdElement))
        {
            string? projectId = projectIdElement.GetString();
            if (!string.IsNullOrWhiteSpace(projectId))
            {
                return projectId;
            }
        }

        throw new InvalidOperationException(
            $"Tệp chứng thực Firebase '{credentialPath}' không chứa trường 'project_id' hợp lệ.");
    }

    private bool IsLocalConfigCloudShared() =>
        !KidGuardConstants.IsInternalOnlyBuild
        && string.Equals(_localConfig.ConnectionMode?.Trim(), KidGuardConstants.ConnectionModeCloudShared, StringComparison.OrdinalIgnoreCase);

    private CloudAuthState BuildLocalAuthState()
    {
        bool isCloudMode = IsCloudSharedMode;
        string projectId = _activeCloudSession?.ProjectId
            ?? (CloudDefaults.IsConfigured ? CloudDefaults.ProjectId : _selfHostedProjectId);
        string pushRelay = !string.IsNullOrWhiteSpace(_activeCloudSession?.PushRelayUrl)
            ? _activeCloudSession!.PushRelayUrl
            : CloudDefaults.PushRelayUrl;

        return new CloudAuthState
        {
            ConnectionMode = isCloudMode
                ? KidGuardConstants.ConnectionModeCloudShared
                : KidGuardConstants.ConnectionModeSelfHosted,
            IsCloudSharedMode = isCloudMode,
            IsAuthenticated = _isCloudRestMode && _activeCloudSession is { IsValid: true },
            IsInitialized = IsInitialized,
            CloudDefaultsConfigured = CloudDefaults.IsConfigured,
            Email = _activeCloudSession?.Email ?? _localConfig.LinkedParentEmail ?? string.Empty,
            CloudFamilyUid = _localConfig.CloudFamilyUid,
            ProjectId = projectId ?? string.Empty,
            HasPushRelay = CloudDefaults.IsValidHttpUrl(pushRelay)
        };
    }

    private async Task<CloudAuthState> SendPipeAuthRequestAsync(
        string op,
        string email,
        string password,
        CancellationToken cancellationToken,
        string? projectId = null,
        string? apiKey = null,
        string? pushRelayUrl = null)
    {
        FirebasePipeResponse response = await SendRequiredPipeRequestAsync(
            new FirebasePipeRequest
            {
                Op = op,
                Email = email?.Trim(),
                Password = password,
                ProjectId = projectId,
                ApiKey = apiKey,
                PushRelayUrl = pushRelayUrl
            },
            cancellationToken).ConfigureAwait(false);

        _proxyIsCloudSharedMode = response.IsCloudSharedMode || (response.AuthState?.IsCloudSharedMode ?? true);
        IsInitialized = response.IsInitialized;
        if (response.GlobalConfig is not null)
        {
            response.GlobalConfig.EnsureNonNullCollections();
            ApplyAndCacheConfig(response.GlobalConfig);
        }

        if (response.AuthState is not null)
        {
            _proxyAuthState = response.AuthState;
            SyncProxyLocalConfigFromAuthState(response.AuthState);
        }

        if (IsInitialized)
        {
            StartProxyNotificationPolling();
            Initialized?.Invoke();
        }

        return response.AuthState ?? BuildLocalAuthState();
    }

    private void SyncProxyLocalConfigFromAuthState(CloudAuthState state)
    {
        _localConfig.ConnectionMode = state.IsCloudSharedMode
            ? KidGuardConstants.ConnectionModeCloudShared
            : KidGuardConstants.ConnectionModeSelfHosted;

        if (!string.IsNullOrWhiteSpace(state.CloudFamilyUid))
        {
            _localConfig.CloudFamilyUid = state.CloudFamilyUid;
        }
        else if (state.IsCloudSharedMode && !state.IsAuthenticated)
        {
            _localConfig.CloudFamilyUid = null;
        }

        if (!string.IsNullOrWhiteSpace(state.Email))
        {
            _localConfig.LinkedParentEmail = state.Email;
        }
    }

    private (string ProjectId, string ApiKey, string PushRelayUrl) ResolveCloudEndpoints(
        string? overrideProjectId,
        string? overrideApiKey,
        string? overridePushRelayUrl)
    {
        string projectId = !string.IsNullOrWhiteSpace(overrideProjectId)
            ? overrideProjectId.Trim()
            : CloudDefaults.ProjectId.Trim();
        string apiKey = !string.IsNullOrWhiteSpace(overrideApiKey)
            ? overrideApiKey.Trim()
            : CloudDefaults.ApiKey.Trim();
        string pushRelayUrl = !string.IsNullOrWhiteSpace(overridePushRelayUrl)
            ? overridePushRelayUrl.Trim().TrimEnd('/')
            : CloudDefaults.PushRelayUrl.Trim().TrimEnd('/');

        if (!CloudDefaults.CanUsePcCloudAuth(projectId, apiKey))
        {
            CloudDefaults.Validate();
        }

        return (projectId, apiKey, pushRelayUrl);
    }

    private async Task InitializeCloudRestFromSessionAsync(
        CloudSession session,
        CancellationToken cancellationToken)
    {
        string effectiveProjectId = !string.IsNullOrWhiteSpace(session.ProjectId)
            ? session.ProjectId.Trim()
            : CloudDefaults.ProjectId.Trim();
        string effectiveApiKey = !string.IsNullOrWhiteSpace(session.ApiKey)
            ? session.ApiKey.Trim()
            : CloudDefaults.ApiKey.Trim();
        string effectiveRelayUrl = !string.IsNullOrWhiteSpace(CloudDefaults.PushRelayUrl)
            && string.Equals(effectiveProjectId, CloudDefaults.ProjectId.Trim(), StringComparison.Ordinal)
                ? CloudDefaults.PushRelayUrl.Trim().TrimEnd('/')
                : (session.PushRelayUrl ?? string.Empty).Trim().TrimEnd('/');

        if (!CloudDefaults.CanUsePcCloudAuth(effectiveProjectId, effectiveApiKey))
        {
            throw new CloudAuthRequiredException(
                "Phiên Cloud thiếu thông tin ProjectId hoặc ApiKey hợp lệ. Vui lòng đăng nhập lại.");
        }

        _activeCloudSession = new CloudSession
        {
            Email = session.Email,
            LocalId = session.LocalId,
            RefreshToken = session.RefreshToken,
            ProjectId = effectiveProjectId,
            ApiKey = effectiveApiKey,
            PushRelayUrl = effectiveRelayUrl,
            UpdatedAtUtc = session.UpdatedAtUtc
        };

        try
        {
            FirebaseAuthResult refreshed = await _restAuthClient
                .RefreshIdTokenAsync(effectiveApiKey, session.RefreshToken, cancellationToken)
                .ConfigureAwait(false);

            string resolvedUid = !string.IsNullOrWhiteSpace(refreshed.LocalId)
                ? refreshed.LocalId
                : session.LocalId;
            string resolvedRefreshToken = !string.IsNullOrWhiteSpace(refreshed.RefreshToken)
                ? refreshed.RefreshToken
                : session.RefreshToken;

            bool needsSave = !string.Equals(resolvedRefreshToken, session.RefreshToken, StringComparison.Ordinal)
                || !string.Equals(effectiveRelayUrl, session.PushRelayUrl, StringComparison.Ordinal);

            _activeCloudSession.LocalId = resolvedUid;
            _activeCloudSession.RefreshToken = resolvedRefreshToken;
            if (needsSave)
            {
                _activeCloudSession.UpdatedAtUtc = DateTime.UtcNow;
                _sessionStore.Save(_activeCloudSession);
            }
        }
        catch (FirebaseRestAuthException ex) when (ex.IsRevokedOrInvalidSession)
        {
            _sessionStore.Clear();
            _restAuthClient.ClearCachedToken();
            _activeCloudSession = null;
            _localConfig.CloudFamilyUid = null;
            SaveLocalConfigSafe();
            throw new CloudAuthRequiredException(ex.Message, ex);
        }

        bool configChanged = !string.Equals(_localConfig.ConnectionMode, KidGuardConstants.ConnectionModeCloudShared, StringComparison.Ordinal)
            || !string.Equals(_localConfig.CloudFamilyUid, _activeCloudSession.LocalId, StringComparison.Ordinal)
            || (string.IsNullOrWhiteSpace(_localConfig.LinkedParentEmail) && !string.IsNullOrWhiteSpace(_activeCloudSession.Email));

        _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeCloudShared;
        _localConfig.CloudFamilyUid = _activeCloudSession.LocalId;
        if (string.IsNullOrWhiteSpace(_localConfig.LinkedParentEmail) && !string.IsNullOrWhiteSpace(_activeCloudSession.Email))
        {
            _localConfig.LinkedParentEmail = _activeCloudSession.Email;
        }

        if (configChanged)
        {
            SaveLocalConfigSafe();
        }

        _db = null;
        _isCloudRestMode = true;
        IsInitialized = true;
        await EnsureAndSyncGlobalConfigAsync(cancellationToken).ConfigureAwait(false);
        EnsureCloudPollLoopRunning();
        Initialized?.Invoke();
    }

    private async Task<CloudAuthState> CompleteCloudAuthAsync(
        FirebaseAuthResult authResult,
        string projectId,
        string apiKey,
        string pushRelayUrl,
        CancellationToken cancellationToken)
    {
        await StopCloudPollLoopAsync().ConfigureAwait(false);
        await StopAdminSdkListenersAsync().ConfigureAwait(false);

        _db = null;
        _processedCommandIds.Clear();
        Interlocked.Exchange(ref _remoteDeleteNotified, 0);

        var session = new CloudSession
        {
            Email = authResult.Email,
            LocalId = authResult.LocalId,
            RefreshToken = authResult.RefreshToken,
            ProjectId = projectId,
            ApiKey = apiKey,
            PushRelayUrl = pushRelayUrl,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _sessionStore.Save(session);
        _activeCloudSession = session;

        _localConfig.ConnectionMode = KidGuardConstants.ConnectionModeCloudShared;
        _localConfig.CloudFamilyUid = authResult.LocalId;
        _localConfig.LinkedParentEmail = authResult.Email;
        SaveLocalConfigSafe();

        _isCloudRestMode = true;
        IsInitialized = true;
        await EnsureAndSyncGlobalConfigAsync(cancellationToken).ConfigureAwait(false);
        EnsureCloudPollLoopRunning();
        Initialized?.Invoke();
        return BuildLocalAuthState();
    }

    private async Task StopAdminSdkListenersAsync()
    {
        FirestoreChangeListener? cfg = Interlocked.Exchange(ref _configListener, null);
        if (cfg is not null)
        {
            await cfg.StopAsync().ConfigureAwait(false);
        }

        FirestoreChangeListener? dev = Interlocked.Exchange(ref _deviceListener, null);
        if (dev is not null)
        {
            await dev.StopAsync().ConfigureAwait(false);
        }

        FirestoreChangeListener? cmd = Interlocked.Exchange(ref _commandsListener, null);
        if (cmd is not null)
        {
            await cmd.StopAsync().ConfigureAwait(false);
        }
    }

    private void OnRestTokenRefreshed(FirebaseAuthResult result)
    {
        CloudSession? session = _activeCloudSession;
        if (session is null || string.IsNullOrWhiteSpace(result.RefreshToken))
        {
            return;
        }

        if (!string.Equals(session.RefreshToken, result.RefreshToken, StringComparison.Ordinal))
        {
            session.RefreshToken = result.RefreshToken;
            session.UpdatedAtUtc = DateTime.UtcNow;
            try
            {
                _sessionStore.Save(session);
            }
            catch
            {
                // Best-effort persistence of rotated refresh token
            }
        }
    }

    private async Task<string> GetRestIdTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        CloudSession session = _activeCloudSession
            ?? throw new CloudAuthRequiredException("Phiên Cloud chưa được khởi tạo.");
        return await _restAuthClient
            .GetValidIdTokenAsync(session.ApiKey, session.RefreshToken, forceRefresh, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<T> ExecuteWithRestTokenAsync<T>(
        Func<string, string, FirestorePathProvider, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        CloudSession session = _activeCloudSession
            ?? throw new CloudAuthRequiredException("Phiên Cloud chưa được khởi tạo.");
        FirestorePathProvider pathProvider = PathProvider;
        string idToken = await GetRestIdTokenAsync(forceRefresh: false, cancellationToken).ConfigureAwait(false);

        try
        {
            return await operation(session.ProjectId, idToken, pathProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (FirestoreRestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            string refreshedToken = await GetRestIdTokenAsync(forceRefresh: true, cancellationToken).ConfigureAwait(false);
            return await operation(session.ProjectId, refreshedToken, pathProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SendCloudPushViaRelayAsync(
        string title,
        string body,
        Dictionary<string, string>? data,
        CancellationToken cancellationToken)
    {
        string relayUrl = !string.IsNullOrWhiteSpace(_activeCloudSession?.PushRelayUrl)
            ? _activeCloudSession!.PushRelayUrl
            : CloudDefaults.PushRelayUrl;

        if (!CloudDefaults.IsValidHttpUrl(relayUrl))
        {
            return;
        }

        try
        {
            string idToken = await GetRestIdTokenAsync(forceRefresh: false, cancellationToken).ConfigureAwait(false);
            RelayPushResult result = await _firestoreRestClient
                .SendPushViaRelayAsync(relayUrl, idToken, title, body, data, cancellationToken)
                .ConfigureAwait(false);

            if (!result.Sent && result.StatusCode == HttpStatusCode.Unauthorized)
            {
                string refreshed = await GetRestIdTokenAsync(forceRefresh: true, cancellationToken).ConfigureAwait(false);
                await _firestoreRestClient
                    .SendPushViaRelayAsync(relayUrl, refreshed, title, body, data, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Relay push is strictly non-fatal in Cloud Shared mode
        }
    }

    private void EnsureCloudPollLoopRunning()
    {
        if (!_isCloudRestMode)
        {
            return;
        }

        lock (_cloudCallbacksLock)
        {
            if (_cloudPollTask is not null && !_cloudPollTask.IsCompleted)
            {
                return;
            }

            var cts = new CancellationTokenSource();
            _cloudPollCts = cts;
            _cloudPollTask = RunCloudPollLoopAsync(cts.Token);
        }
    }

    private Task StopCloudPollLoopAsync()
    {
        CancellationTokenSource? cts;
        Task? task;
        lock (_cloudCallbacksLock)
        {
            cts = _cloudPollCts;
            task = _cloudPollTask;
            _cloudPollCts = null;
            _cloudPollTask = null;
        }

        return AwaitStopProxyLoopAsync(cts, task);
    }

    private async Task RunCloudPollLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_cloudPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (!_isCloudRestMode || ct.IsCancellationRequested)
                {
                    break;
                }

                await PollCloudOnceAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal shutdown / sign-out
        }
    }

    private async Task PollCloudOnceAsync(CancellationToken ct)
    {
        try
        {
            GlobalConfig? latestConfig = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, token) =>
                    _firestoreRestClient.GetGlobalConfigAsync(projectId, idToken, pathProvider, token),
                ct).ConfigureAwait(false);

            if (latestConfig is not null)
            {
                latestConfig.EnsureNonNullCollections();
                string serialized = JsonSerializer.Serialize(latestConfig, CacheJsonOptions);
                if (!string.Equals(serialized, _lastCloudGlobalConfigJson, StringComparison.Ordinal))
                {
                    _lastCloudGlobalConfigJson = serialized;
                    ApplyAndCacheConfig(latestConfig);

                    Action<GlobalConfig>? cfgCallback;
                    lock (_cloudCallbacksLock)
                    {
                        cfgCallback = _cloudGlobalConfigCallback;
                    }

                    cfgCallback?.Invoke(latestConfig);
                    GlobalConfigChanged?.Invoke(latestConfig);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Transient REST poll failure; retry on next 3s tick
        }

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        string targetDeviceId = _localConfig.DeviceId;
        try
        {
            DeviceStatus? deviceStatus = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, token) =>
                    _firestoreRestClient.GetDeviceAsync(projectId, idToken, pathProvider, targetDeviceId, token),
                ct).ConfigureAwait(false);

            if (deviceStatus is null)
            {
                LatestDeviceStatus = null;
                _lastCloudDeviceStatusJson = null;
                NotifyRemoteDeviceDeleted();
                return;
            }

            Interlocked.Exchange(ref _remoteDeleteNotified, 0);
            NormalizeRestDeviceStatus(deviceStatus);
            LatestDeviceStatus = deviceStatus;

            if (!string.IsNullOrWhiteSpace(deviceStatus.DeviceName)
                && !string.Equals(deviceStatus.DeviceName, _localConfig.DeviceName, StringComparison.Ordinal))
            {
                _localConfig.DeviceName = deviceStatus.DeviceName;
                SaveLocalConfigSafe();
            }

            string serializedDevice = JsonSerializer.Serialize(
                DeviceStatusDto.FromModel(deviceStatus),
                FirebasePipeJson.Options);
            if (!string.Equals(serializedDevice, _lastCloudDeviceStatusJson, StringComparison.Ordinal))
            {
                _lastCloudDeviceStatusJson = serializedDevice;

                Action<DeviceStatus>? devCallback;
                lock (_cloudCallbacksLock)
                {
                    devCallback = _cloudDeviceStatusCallback;
                }

                devCallback?.Invoke(deviceStatus);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Transient REST poll failure; retry on next 3s tick
        }

        try
        {
            List<DeviceCommand> pending = await ExecuteWithRestTokenAsync(
                (projectId, idToken, pathProvider, token) =>
                    _firestoreRestClient.GetPendingCommandsAsync(projectId, idToken, pathProvider, targetDeviceId, token),
                ct).ConfigureAwait(false);

            lock (_cloudCommandsLock)
            {
                _latestPendingCommands = pending.ToList();
            }

            PendingCommandsReceived?.Invoke(pending);

            Func<DeviceCommand, Task>? cmdCallback;
            lock (_cloudCallbacksLock)
            {
                cmdCallback = _cloudCommandCallback;
            }

            if (cmdCallback is not null && pending.Count > 0)
            {
                await ProcessPendingCommandModelsAsync(pending, cmdCallback).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Transient REST poll failure; retry on next 3s tick
        }
    }

    /// <summary>
    /// Delegates durable daily history and legacy daily_stats.json persistence to KidGuard.Service (SYSTEM)
    /// over the authenticated Named Pipe so Standard Users never require NTFS Modify/Write access to history.
    /// </summary>
    public bool PersistProtectedHistoryViaService(
        DurableDailyStatRecord record,
        string? legacyDailyStatsJson,
        bool isAuthorizedParentReset = false)
    {
        if (!_useServicePipeProxy || record is null)
        {
            return false;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            FirebasePipeResponse? response = SendPipeRequestAsync(
                new FirebasePipeRequest
                {
                    Op = FirebasePipeOp.PersistProtectedHistory,
                    DeviceId = _localConfig.DeviceId,
                    DailyStatRecord = record,
                    LegacyDailyStatsJson = legacyDailyStatsJson,
                    IsAuthorizedParentReset = isAuthorizedParentReset
                },
                cts.Token).GetAwaiter().GetResult();

            return response?.Success == true;
        }
        catch
        {
            return false;
        }
    }

    private void SaveLocalConfigSafe()
    {
        try
        {
            LocalConfigManager.Save(_localConfig, _localConfigPath);
        }
        catch
        {
            // Best-effort persistence in restricted sessions
        }
    }

    private static void NormalizeRestDeviceStatus(DeviceStatus status)
    {
        status.DailyDate ??= string.Empty;
        status.DailyAppUsage ??= new Dictionary<string, int>();
        status.WeeklyUsage ??= new Dictionary<string, int>();
        status.WeeklyHistory ??= new Dictionary<string, DailyHistoryEntry>();
        status.FocusSchedules ??= [];
        foreach (FocusScheduleItem schedule in status.FocusSchedules)
        {
            schedule.DaysOfWeek ??= [];
            schedule.Id ??= string.Empty;
            schedule.Name ??= string.Empty;
            schedule.StartTime ??= string.Empty;
            schedule.EndTime ??= string.Empty;
        }

        status.LastActionSummary ??= string.Empty;
        status.CurfewStart ??= string.Empty;
        status.CurfewEnd ??= string.Empty;
        if (string.IsNullOrWhiteSpace(status.CurfewAction))
        {
            status.CurfewAction = "LOCK_SCREEN";
        }

        status.PerAppLimits ??= new Dictionary<string, int>();
        status.PendingApprovalRequests ??= [];
        foreach (ApprovalRequest req in status.PendingApprovalRequests)
        {
            req.RequestId ??= string.Empty;
            req.Type ??= string.Empty;
            req.Target ??= string.Empty;
            if (string.IsNullOrWhiteSpace(req.Status))
            {
                req.Status = ApprovalRequest.StatusPending;
            }
        }
    }
}
