using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Google.Cloud.Firestore;
using Grpc.Core;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Named Pipe proxy server running under SYSTEM in KidGuard.Service so asInvoker KidGuard.Tray
/// never needs read access to C:\ProgramData\KidGuard\firebase-admin.json.
/// </summary>
public sealed class FirebaseProxyPipeServer
{
    private const int MaxQueuedNotifications = 50;
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly LocalConfig _localConfig;
    private readonly FirebaseBridge _firebaseBridge;
    private readonly ILogger _logger;
    private readonly Action? _onDeviceLinkedOrChanged;
    private readonly Action? _onAuthStateChanged;
    private readonly TotpSecretStore? _totpSecretStore;
    private readonly DownloadApprovalManager? _downloadApprovalManager;
    private readonly LocalDnsServer? _localDnsServer;
    private readonly Action<IReadOnlyList<DeviceCommand>>? _onPendingCommandsReceived;
    private readonly Func<bool>? _isStudyExamAiBlockActive;
    private readonly Func<StudyProtectionSnapshotDto?>? _getStudyProtectionSnapshot;

    private readonly ConcurrentQueue<TrayNotificationDto> _trayNotifications = new();
    private readonly object _listenerSyncLock = new();
    private readonly object _commandsCacheLock = new();
    private DateTime _lastCommandsSnapshotFallbackUtc = DateTime.MinValue;

    private FirestoreChangeListener? _commandsListener;
    private string _listeningCommandsDeviceId = string.Empty;
    private bool _cloudCommandsSubscribed;
    private List<DeviceCommandDto> _cachedPendingCommands = [];

    public FirebaseProxyPipeServer(
        LocalConfig localConfig,
        FirebaseBridge firebaseBridge,
        ILogger logger,
        Action? onDeviceLinkedOrChanged = null,
        Action? onAuthStateChanged = null,
        TotpSecretStore? totpSecretStore = null,
        DownloadApprovalManager? downloadApprovalManager = null,
        LocalDnsServer? localDnsServer = null,
        Action<IReadOnlyList<DeviceCommand>>? onPendingCommandsReceived = null,
        Func<bool>? isStudyExamAiBlockActive = null,
        Func<StudyProtectionSnapshotDto?>? getStudyProtectionSnapshot = null)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        _firebaseBridge = firebaseBridge ?? throw new ArgumentNullException(nameof(firebaseBridge));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _onDeviceLinkedOrChanged = onDeviceLinkedOrChanged;
        _onAuthStateChanged = onAuthStateChanged;
        _totpSecretStore = totpSecretStore;
        _downloadApprovalManager = downloadApprovalManager;
        _localDnsServer = localDnsServer;
        _onPendingCommandsReceived = onPendingCommandsReceived;
        _isStudyExamAiBlockActive = isStudyExamAiBlockActive;
        _getStudyProtectionSnapshot = getStudyProtectionSnapshot;
    }

    /// <summary>
    /// Enqueues a balloon notification to be delivered to KidGuard.Tray on its next pipe poll.
    /// </summary>
    public void EnqueueTrayNotification(string title, string body)
    {
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body))
        {
            return;
        }

        EnqueueTrayNotification(new TrayNotificationDto
        {
            Title = title?.Trim() ?? string.Empty,
            Body = body?.Trim() ?? string.Empty
        });
    }

    /// <summary>
    /// Enqueues a structured notification payload (e.g., DOWNLOAD_BLOCKED) to be delivered to KidGuard.Tray.
    /// </summary>
    public void EnqueueTrayNotification(TrayNotificationDto notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (string.IsNullOrWhiteSpace(notification.Title)
            && string.IsNullOrWhiteSpace(notification.Body)
            && string.IsNullOrWhiteSpace(notification.Kind))
        {
            return;
        }

        _trayNotifications.Enqueue(notification);

        while (_trayNotifications.Count > MaxQueuedNotifications && _trayNotifications.TryDequeue(out _))
        {
        }
    }

    /// <summary>
    /// Listens continuously on <see cref="KidGuardConstants.FirebaseProxyPipeName"/> and handles client requests concurrently.
    /// </summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        PipeSecurity pipeSecurity = BuildPipeSecurity();

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                NamedPipeServerStream? server = null;
                try
                {
                    server = NamedPipeServerStreamAcl.Create(
                        KidGuardConstants.FirebaseProxyPipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        inBufferSize: 65536,
                        outBufferSize: 65536,
                        pipeSecurity);

                    await server.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);

                    NamedPipeServerStream connectedPipe = server;
                    server = null;
                    _ = HandleClientAsync(connectedPipe, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    if (server is not null)
                    {
                        await server.DisposeAsync().ConfigureAwait(false);
                    }
                    break;
                }
                catch (Exception ex)
                {
                    if (server is not null)
                    {
                        await server.DisposeAsync().ConfigureAwait(false);
                    }

                    _logger.LogWarning(ex, "Error accepting connection in FirebaseProxyPipeServer; continuing.");
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
        finally
        {
            UnsubscribeCloudCommands();
            await StopCommandsListenerAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken stoppingToken)
    {
        try
        {
            await using (pipe)
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 8192, leaveOpen: true);
                string? rawLine = await reader.ReadLineAsync(stoppingToken).ConfigureAwait(false);

                FirebasePipeResponse response;
                if (string.IsNullOrWhiteSpace(rawLine))
                {
                    response = new FirebasePipeResponse
                    {
                        Success = false,
                        ErrorMessage = "Empty pipe request."
                    };
                }
                else
                {
                    FirebasePipeRequest? request = JsonSerializer.Deserialize<FirebasePipeRequest>(
                        rawLine,
                        FirebasePipeJson.Options);

                    response = request is null
                        ? new FirebasePipeResponse { Success = false, ErrorMessage = "Invalid JSON pipe request." }
                        : await DispatchRequestAsync(request, stoppingToken).ConfigureAwait(false);
                }

                string responseJson = JsonSerializer.Serialize(response, FirebasePipeJson.Options);
                using var writer = new StreamWriter(pipe, Utf8NoBom, bufferSize: 8192, leaveOpen: true);
                await writer.WriteLineAsync(responseJson.AsMemory(), stoppingToken).ConfigureAwait(false);
                await writer.FlushAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
        catch (IOException)
        {
            // Client disconnected early
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error handling FirebaseProxyPipeServer client.");
        }
    }

    private async Task<FirebasePipeResponse> DispatchRequestAsync(
        FirebasePipeRequest request,
        CancellationToken cancellationToken)
    {
        if (string.Equals(request.Op, FirebasePipeOp.PollTrayNotifications, StringComparison.Ordinal))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                Notifications = DrainNotifications(),
                StudyExamAiBlockActive = _isStudyExamAiBlockActive?.Invoke() ?? false,
                StudyProtection = _getStudyProtectionSnapshot?.Invoke()
            };
        }

        if (string.Equals(request.Op, FirebasePipeOp.PollState, StringComparison.Ordinal))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                GlobalConfig = _firebaseBridge.CurrentConfig.CloneWithoutSecrets(),
                DeviceStatus = _firebaseBridge.LatestDeviceStatus is not null
                    ? DeviceStatusDto.FromModel(_firebaseBridge.LatestDeviceStatus)
                    : null,
                DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely,
                Notifications = DrainNotifications(),
                StudyExamAiBlockActive = _isStudyExamAiBlockActive?.Invoke() ?? false,
                StudyProtection = _getStudyProtectionSnapshot?.Invoke()
            };
        }

        if (string.Equals(request.Op, FirebasePipeOp.VerifyParentAccessCode, StringComparison.Ordinal))
        {
            return HandleVerifyParentAccessCode(request);
        }

        if (string.Equals(request.Op, FirebasePipeOp.GetRecentBlockedDomain, StringComparison.Ordinal))
        {
            return HandleGetRecentBlockedDomain(request);
        }

        if (string.Equals(request.Op, FirebasePipeOp.PersistProtectedHistory, StringComparison.Ordinal))
        {
            return HandlePersistProtectedHistory(request);
        }

        if (string.Equals(request.Op, FirebasePipeOp.Ping, StringComparison.Ordinal))
        {
            return new FirebasePipeResponse
            {
                Success = _firebaseBridge.IsInitialized,
                IsInitialized = _firebaseBridge.IsInitialized,
                NotInitialized = !_firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                AuthState = _firebaseBridge.GetAuthState(),
                ErrorMessage = _firebaseBridge.IsInitialized
                    ? null
                    : "KidGuard Service chưa khởi tạo xong Firebase.",
                Notifications = DrainNotifications()
            };
        }

        if (string.Equals(request.Op, FirebasePipeOp.GetAuthState, StringComparison.Ordinal))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                AuthState = _firebaseBridge.GetAuthState()
            };
        }

        if (string.Equals(request.Op, FirebasePipeOp.CloudSignIn, StringComparison.Ordinal)
            || string.Equals(request.Op, FirebasePipeOp.CloudSignUp, StringComparison.Ordinal))
        {
            bool isSignUp = string.Equals(request.Op, FirebasePipeOp.CloudSignUp, StringComparison.Ordinal);
            try
            {
                CloudAuthState authState = (!string.IsNullOrWhiteSpace(request.ProjectId)
                    && !string.IsNullOrWhiteSpace(request.ApiKey))
                    ? (isSignUp
                        ? await _firebaseBridge.CloudSignUpWithConfigAsync(
                            request.Email ?? string.Empty,
                            request.Password ?? string.Empty,
                            request.ProjectId,
                            request.ApiKey,
                            request.PushRelayUrl,
                            cancellationToken).ConfigureAwait(false)
                        : await _firebaseBridge.CloudSignInWithConfigAsync(
                            request.Email ?? string.Empty,
                            request.Password ?? string.Empty,
                            request.ProjectId,
                            request.ApiKey,
                            request.PushRelayUrl,
                            cancellationToken).ConfigureAwait(false))
                    : (isSignUp
                        ? await _firebaseBridge.CloudSignUpAsync(
                            request.Email ?? string.Empty,
                            request.Password ?? string.Empty,
                            cancellationToken).ConfigureAwait(false)
                        : await _firebaseBridge.CloudSignInAsync(
                            request.Email ?? string.Empty,
                            request.Password ?? string.Empty,
                            cancellationToken).ConfigureAwait(false));

                _onAuthStateChanged?.Invoke();
                _onDeviceLinkedOrChanged?.Invoke();

                return new FirebasePipeResponse
                {
                    Success = true,
                    IsInitialized = _firebaseBridge.IsInitialized,
                    IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                    AuthState = authState,
                    GlobalConfig = _firebaseBridge.CurrentConfig.CloneWithoutSecrets()
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "FirebaseProxyPipeServer failed op '{Op}'.", request.Op);
                return BuildErrorPipeResponse(ex);
            }
        }

        if (string.Equals(request.Op, FirebasePipeOp.CloudSignOut, StringComparison.Ordinal))
        {
            try
            {
                UnsubscribeCloudCommands();
                await StopCommandsListenerAsync().ConfigureAwait(false);
                lock (_commandsCacheLock)
                {
                    _cachedPendingCommands.Clear();
                }

                CloudAuthState authState = await _firebaseBridge
                    .CloudSignOutAsync(cancellationToken)
                    .ConfigureAwait(false);

                _totpSecretStore?.Clear();
                _onAuthStateChanged?.Invoke();

                return new FirebasePipeResponse
                {
                    Success = true,
                    IsInitialized = _firebaseBridge.IsInitialized,
                    IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                    AuthState = authState
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "FirebaseProxyPipeServer failed op '{Op}'.", request.Op);
                return new FirebasePipeResponse
                {
                    Success = false,
                    IsInitialized = _firebaseBridge.IsInitialized,
                    IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                    ErrorMessage = ex.Message
                };
            }
        }

        if (string.Equals(request.Op, FirebasePipeOp.CloudSendPasswordReset, StringComparison.Ordinal))
        {
            try
            {
                await _firebaseBridge
                    .SendPasswordResetEmailAsync(request.Email ?? string.Empty, cancellationToken)
                    .ConfigureAwait(false);

                return new FirebasePipeResponse
                {
                    Success = true,
                    IsInitialized = _firebaseBridge.IsInitialized,
                    IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "FirebaseProxyPipeServer failed op '{Op}'.", request.Op);
                return BuildErrorPipeResponse(ex);
            }
        }

        if (!_firebaseBridge.IsInitialized)
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = false,
                NotInitialized = true,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                ErrorMessage = "KidGuard Service chưa kết nối được Firebase."
            };
        }

        try
        {
            switch (request.Op)
            {
                case FirebasePipeOp.EnsureAndSyncGlobalConfig:
                {
                    GlobalConfig config = await _firebaseBridge
                        .EnsureAndSyncGlobalConfigAsync(cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        GlobalConfig = config.CloneWithoutSecrets()
                    };
                }

                case FirebasePipeOp.GetGlobalConfig:
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        GlobalConfig = _firebaseBridge.CurrentConfig.CloneWithoutSecrets()
                    };

                case FirebasePipeOp.GetAllDevices:
                {
                    List<DeviceStatus> devices = await _firebaseBridge
                        .GetAllDevicesAsync(cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        Devices = devices.Select(DeviceStatusDto.FromModel).ToList()
                    };
                }

                case FirebasePipeOp.VerifyParentEmailExists:
                {
                    var (exists, err) = await _firebaseBridge
                        .VerifyParentEmailExistsAsync(request.Email ?? string.Empty, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        BoolResult = exists,
                        ErrorMessage = err
                    };
                }

                case FirebasePipeOp.RegisterDevice:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    await _firebaseBridge
                        .RegisterDeviceAsync(request.ReplaceExisting, cancellationToken)
                        .ConfigureAwait(false);
                    _onDeviceLinkedOrChanged?.Invoke();
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                case FirebasePipeOp.UpdateDeviceOnlineStatus:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    bool ok = await _firebaseBridge
                        .UpdateDeviceOnlineStatusAsync(request.IsOnline, cancellationToken)
                        .ConfigureAwait(false);
                    bool deleted = !ok && _firebaseBridge.IsDeviceDeletedRemotely;
                    return new FirebasePipeResponse
                    {
                        Success = ok,
                        IsInitialized = true,
                        BoolResult = ok,
                        DeviceDeleted = deleted,
                        DeviceStatus = new DeviceStatusDto
                        {
                            DeviceId = _localConfig.DeviceId,
                            DeviceName = _localConfig.DeviceName
                        }
                    };
                }

                case FirebasePipeOp.UpdateDeviceActivity:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    await _firebaseBridge.UpdateDeviceActivityAsync(
                        request.CurrentApp ?? string.Empty,
                        request.CurrentWindowTitle ?? string.Empty,
                        request.ActiveSeconds,
                        request.BreakSeconds,
                        request.BonusSeconds,
                        request.IsAlertShowing,
                        request.IsOnline,
                        request.DailyDate,
                        request.DailyTotalActiveSeconds,
                        request.DailyAppUsage,
                        request.WeeklyUsage,
                        request.WeeklyHistory,
                        cancellationToken).ConfigureAwait(false);

                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.SetParentMode:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    Timestamp? until = request.ParentModeUntilUtc.HasValue
                        ? ToUtcTimestamp(request.ParentModeUntilUtc.Value)
                        : null;
                    await _firebaseBridge
                        .SetParentModeAsync(until, request.LastActionSummary, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.UpdateLastActionSummary:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    await _firebaseBridge
                        .UpdateLastActionSummaryAsync(request.LastActionSummary ?? string.Empty, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.SetDeviceLockedByParent:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    await _firebaseBridge
                        .SetDeviceLockedByParentAsync(request.IsLockedByParent, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.SetExtraTimeRequestedAt:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    Timestamp? requestedAt = request.ExtraTimeRequestedAtUtc.HasValue
                        ? ToUtcTimestamp(request.ExtraTimeRequestedAtUtc.Value)
                        : null;
                    await _firebaseBridge
                        .SetExtraTimeRequestedAtAsync(requestedAt, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.UpdateWeeklyDigest:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    if (request.WeeklyDigest is not null)
                    {
                        await _firebaseBridge
                            .UpdateWeeklyDigestAsync(request.WeeklyDigest.ToModel(), cancellationToken)
                            .ConfigureAwait(false);
                    }
                    return new FirebasePipeResponse
                    {
                        Success = !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.RefreshDeviceAndGlobalConfig:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    DeviceStatus? status = await _firebaseBridge
                        .RefreshDeviceAndGlobalConfigAsync(cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = status is not null || !_firebaseBridge.IsDeviceDeletedRemotely,
                        IsInitialized = true,
                        GlobalConfig = _firebaseBridge.CurrentConfig.CloneWithoutSecrets(),
                        DeviceStatus = status is not null ? DeviceStatusDto.FromModel(status) : null,
                        DeviceDeleted = _firebaseBridge.IsDeviceDeletedRemotely
                    };
                }

                case FirebasePipeOp.GetDeviceStatus:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    if (_firebaseBridge.IsDeviceDeletedRemotely)
                    {
                        return new FirebasePipeResponse
                        {
                            Success = false,
                            IsInitialized = true,
                            DeviceDeleted = true
                        };
                    }

                    DeviceStatus? cached = _firebaseBridge.LatestDeviceStatus;
                    if (cached is not null
                        && string.Equals(cached.DeviceId, _localConfig.DeviceId, StringComparison.Ordinal))
                    {
                        return new FirebasePipeResponse
                        {
                            Success = true,
                            IsInitialized = true,
                            DeviceStatus = DeviceStatusDto.FromModel(cached)
                        };
                    }

                    var (snapshotStatus, exists) = await _firebaseBridge
                        .GetDeviceStatusSnapshotAsync(cancellationToken)
                        .ConfigureAwait(false);
                    if (!exists)
                    {
                        return new FirebasePipeResponse
                        {
                            Success = false,
                            IsInitialized = true,
                            DeviceDeleted = true
                        };
                    }

                    _onDeviceLinkedOrChanged?.Invoke();
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        DeviceStatus = snapshotStatus is not null ? DeviceStatusDto.FromModel(snapshotStatus) : null
                    };
                }

                case FirebasePipeOp.GetPendingCommands:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    string targetDeviceId = string.IsNullOrWhiteSpace(request.DeviceId)
                        ? _localConfig.DeviceId
                        : request.DeviceId;

                    if (string.IsNullOrWhiteSpace(targetDeviceId))
                    {
                        return new FirebasePipeResponse
                        {
                            Success = true,
                            IsInitialized = true,
                            Commands = []
                        };
                    }

                    bool newlyAttached = EnsureCommandsListener(targetDeviceId);
                    bool shouldFallbackPoll = !_firebaseBridge.IsRestModeActive
                        && (DateTime.UtcNow - _lastCommandsSnapshotFallbackUtc) >= TimeSpan.FromSeconds(30);

                    if (newlyAttached || shouldFallbackPoll)
                    {
                        _lastCommandsSnapshotFallbackUtc = DateTime.UtcNow;
                        List<DeviceCommand> initial = await _firebaseBridge
                            .GetPendingCommandsSnapshotAsync(targetDeviceId, cancellationToken)
                            .ConfigureAwait(false);
                        lock (_commandsCacheLock)
                        {
                            _cachedPendingCommands = initial.Select(DeviceCommandDto.FromModel).ToList();
                        }

                        if (initial.Count > 0)
                        {
                            _onPendingCommandsReceived?.Invoke(initial);
                        }
                    }

                    List<DeviceCommandDto> snapshot;
                    lock (_commandsCacheLock)
                    {
                        snapshot = _cachedPendingCommands.ToList();
                    }

                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        Commands = snapshot
                    };
                }

                case FirebasePipeOp.PollPendingCommandsOnce:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    string targetDeviceId = string.IsNullOrWhiteSpace(request.DeviceId)
                        ? _localConfig.DeviceId
                        : request.DeviceId;
                    List<DeviceCommand> commands = await _firebaseBridge
                        .GetPendingCommandsSnapshotAsync(targetDeviceId, cancellationToken)
                        .ConfigureAwait(false);
                    if (commands.Count > 0)
                    {
                        _onPendingCommandsReceived?.Invoke(commands);
                    }

                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        Commands = commands.Select(DeviceCommandDto.FromModel).ToList()
                    };
                }

                case FirebasePipeOp.MarkCommandDone:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    if (!string.IsNullOrWhiteSpace(request.CommandId))
                    {
                        await _firebaseBridge
                            .MarkCommandDoneAsync(request.CommandId, cancellationToken)
                            .ConfigureAwait(false);
                        lock (_commandsCacheLock)
                        {
                            _cachedPendingCommands.RemoveAll(c =>
                                string.Equals(c.Id, request.CommandId, StringComparison.Ordinal));
                        }
                    }

                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                case FirebasePipeOp.AddBlockedLog:
                {
                    if (request.BlockedLog is not null)
                    {
                        await _firebaseBridge
                            .AddBlockedLogAsync(request.BlockedLog.ToModel(), cancellationToken)
                            .ConfigureAwait(false);
                    }

                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                case FirebasePipeOp.SendPushNotification:
                {
                    await _firebaseBridge.SendPushNotificationAsync(
                        request.PushTitle ?? string.Empty,
                        request.PushBody ?? string.Empty,
                        request.PushData,
                        cancellationToken).ConfigureAwait(false);

                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                case FirebasePipeOp.SubmitApprovalRequest:
                    return await HandleSubmitApprovalRequestAsync(request, cancellationToken).ConfigureAwait(false);

                case FirebasePipeOp.ApproveDomainAlways:
                    return await HandleApproveDomainAlwaysAsync(request, cancellationToken).ConfigureAwait(false);

                case FirebasePipeOp.UpsertDailyStat:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    bool ok = request.DailyStatRecord is not null
                        && await _firebaseBridge.UpsertDailyStatAsync(request.DailyStatRecord, cancellationToken).ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = ok,
                        IsInitialized = true,
                        BoolResult = ok
                    };
                }

                case FirebasePipeOp.GetDailyStatsRange:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    List<DurableDailyStatRecord> records = await _firebaseBridge
                        .GetDailyStatsRangeAsync(request.FromDate, request.ToDate, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true,
                        DailyStatRecords = records
                    };
                }

                case FirebasePipeOp.AcknowledgeAppliedConfig:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    await _firebaseBridge
                        .AcknowledgeAppliedConfigAsync(request.ConfigRevision ?? 0, request.ConfigError, cancellationToken)
                        .ConfigureAwait(false);
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                case FirebasePipeOp.MarkCommandExpired:
                {
                    SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);
                    if (!string.IsNullOrWhiteSpace(request.CommandId))
                    {
                        await _firebaseBridge
                            .MarkCommandExpiredAsync(request.CommandId, request.CommandResult, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    return new FirebasePipeResponse
                    {
                        Success = true,
                        IsInitialized = true
                    };
                }

                default:
                    return new FirebasePipeResponse
                    {
                        Success = false,
                        IsInitialized = _firebaseBridge.IsInitialized,
                        ErrorMessage = $"Unknown Firebase pipe operation: {request.Op}"
                    };
            }
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = _firebaseBridge.IsInitialized,
                DeviceDeleted = true,
                ErrorMessage = ex.Message
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "FirebaseProxyPipeServer failed op '{Op}'.", request.Op);
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = _firebaseBridge.IsInitialized,
                ErrorMessage = ex.Message
            };
        }
    }

    internal FirebasePipeResponse HandleVerifyParentAccessCode(FirebasePipeRequest request)
    {
        string code = request.AccessCode?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(code))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                BoolResult = false,
                VerificationMethod = "NONE",
                ErrorMessage = "Vui lòng nhập mã xác thực phụ huynh."
            };
        }

        // Never log entered access codes or the TOTP secret.
        GlobalConfig cfg = _firebaseBridge.CurrentConfig;
        string? secret = _totpSecretStore?.LoadSecret();
        if (string.IsNullOrWhiteSpace(secret))
        {
            secret = cfg.ParentTotpSecret;
        }

        DateTime trustedUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
        if (!string.IsNullOrWhiteSpace(secret)
            && TotpGenerator.VerifyCode(secret, code, trustedUtc, TotpGenerator.DefaultStepSeconds, toleranceSteps: 1))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                BoolResult = true,
                VerificationMethod = "TOTP"
            };
        }

        if (!cfg.RequireOneTimeCodeOnPc)
        {
            string effectivePinHash = string.IsNullOrWhiteSpace(cfg.ParentPinHash)
                ? PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin)
                : cfg.ParentPinHash;

            if (PinHasher.VerifyPin(code, effectivePinHash))
            {
                return new FirebasePipeResponse
                {
                    Success = true,
                    IsInitialized = _firebaseBridge.IsInitialized,
                    IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                    BoolResult = true,
                    VerificationMethod = "PIN"
                };
            }
        }

        return new FirebasePipeResponse
        {
            Success = true,
            IsInitialized = _firebaseBridge.IsInitialized,
            IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
            BoolResult = false,
            VerificationMethod = "NONE",
            ErrorMessage = cfg.RequireOneTimeCodeOnPc
                ? "Mã truy cập 1 lần không đúng hoặc đã hết hạn."
                : "Mã PIN hoặc mã truy cập 1 lần không đúng."
        };
    }

    internal FirebasePipeResponse HandleGetRecentBlockedDomain(FirebasePipeRequest request)
    {
        int maxAgeSeconds = request.MaxAgeSeconds is > 0 ? request.MaxAgeSeconds.Value : 300;
        if (_localDnsServer is not null
            && _localDnsServer.TryGetRecentBlockedDomain(
                TimeSpan.FromSeconds(maxAgeSeconds),
                out string domain,
                out string category,
                out DateTime blockedAtUtc))
        {
            return new FirebasePipeResponse
            {
                Success = true,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                RecentBlockedDomain = domain,
                RecentBlockedCategory = category,
                RecentBlockedAtUtc = blockedAtUtc
            };
        }

        return new FirebasePipeResponse
        {
            Success = true,
            IsInitialized = _firebaseBridge.IsInitialized,
            IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode
        };
    }

    private async Task<FirebasePipeResponse> HandleSubmitApprovalRequestAsync(
        FirebasePipeRequest request,
        CancellationToken cancellationToken)
    {
        SyncLocalConfigForDevice(request.DeviceId, request.DeviceName, forceLinked: true);

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = true,
                ErrorMessage = "Thiết bị chưa được liên kết với tài khoản phụ huynh."
            };
        }

        if (request.ApprovalRequest is null
            || string.IsNullOrWhiteSpace(request.ApprovalRequest.Type)
            || string.IsNullOrWhiteSpace(request.ApprovalRequest.Target))
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = true,
                ErrorMessage = "Thiếu loại hoặc đối tượng yêu cầu xin phép."
            };
        }

        ApprovalRequest model = request.ApprovalRequest.ToModel();
        model.Type = model.Type.Trim().ToUpperInvariant();
        model.Target = model.Target.Trim();
        model.FileSha256 = string.IsNullOrWhiteSpace(model.FileSha256) ? null : model.FileSha256.Trim().ToLowerInvariant();
        model.Reason = string.IsNullOrWhiteSpace(model.Reason) ? null : model.Reason.Trim();
        model.Status = ApprovalRequest.StatusPending;
        if (string.IsNullOrWhiteSpace(model.RequestId))
        {
            model.RequestId = Guid.NewGuid().ToString("N")[..12];
        }

        model.CreatedAtUtc ??= Timestamp.GetCurrentTimestamp();

        string targetKey = string.Equals(model.Type, ApprovalRequest.TypeFileExec, StringComparison.OrdinalIgnoreCase)
            ? (!string.IsNullOrWhiteSpace(model.FileSha256) ? model.FileSha256 : model.Target)
            : (DnsPolicyEvaluator.NormalizeDomain(model.Target) is { Length: > 0 } norm ? norm : model.Target);

        DeviceStatus? currentStatus = _firebaseBridge.LatestDeviceStatus;
        if (currentStatus is null
            || !string.Equals(currentStatus.DeviceId, _localConfig.DeviceId, StringComparison.Ordinal))
        {
            (DeviceStatus? snapshot, bool exists) = await _firebaseBridge
                .GetDeviceStatusSnapshotAsync(cancellationToken)
                .ConfigureAwait(false);
            if (!exists || snapshot is null)
            {
                return new FirebasePipeResponse
                {
                    Success = false,
                    IsInitialized = true,
                    DeviceDeleted = !exists,
                    ErrorMessage = "Không tìm thấy hồ sơ thiết bị trên máy chủ."
                };
            }

            currentStatus = snapshot;
        }

        List<ApprovalRequest> existingRequests = (currentStatus.PendingApprovalRequests ?? [])
            .Where(r => r is not null)
            .ToList();
        DateTime nowUtc = NetworkTimeService.Instance.GetTrustedUtcNow();

        if (_downloadApprovalManager is not null
            && !_downloadApprovalManager.CanSubmitRequest(targetKey, existingRequests, nowUtc))
        {
            int pendingCount = existingRequests.Count(r =>
                string.Equals(r.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase));
            string limitMsg = pendingCount >= DownloadApprovalManager.DefaultMaxPendingRequests
                ? $"Con đã có {pendingCount} yêu cầu đang chờ duyệt. Hãy chờ bố/mẹ phản hồi trước khi gửi thêm."
                : "Yêu cầu vừa được gửi gần đây. Vui lòng đợi 30 giây trước khi gửi lại.";

            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = true,
                ErrorMessage = limitMsg
            };
        }

        var updated = new List<ApprovalRequest>(existingRequests) { model };
        const int maxStoredRequests = 10;
        if (updated.Count > maxStoredRequests)
        {
            List<ApprovalRequest> pendingItems = updated
                .Where(r => string.Equals(r.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
                .ToList();
            List<ApprovalRequest> resolvedItems = updated
                .Where(r => !string.Equals(r.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
                .TakeLast(Math.Max(0, maxStoredRequests - pendingItems.Count))
                .ToList();
            updated = [.. resolvedItems, .. pendingItems];
        }

        await _firebaseBridge
            .UpdatePendingApprovalRequestsAsync(updated, cancellationToken)
            .ConfigureAwait(false);

        if (_firebaseBridge.IsDeviceDeletedRemotely)
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = true,
                DeviceDeleted = true,
                ErrorMessage = "Thiết bị đã bị gỡ liên kết khỏi tài khoản phụ huynh."
            };
        }

        _downloadApprovalManager?.RecordRequestSubmitted(targetKey, nowUtc);

        try
        {
            string deviceLabel = string.IsNullOrWhiteSpace(_localConfig.DeviceName)
                ? _localConfig.DeviceId
                : _localConfig.DeviceName;
            string kindLabel = string.Equals(model.Type, ApprovalRequest.TypeFileExec, StringComparison.OrdinalIgnoreCase)
                ? "chạy tệp"
                : "mở trang web";
            string reasonSuffix = string.IsNullOrWhiteSpace(model.Reason)
                ? string.Empty
                : $" — Lý do: {model.Reason}";

            await _firebaseBridge.SendPushNotificationAsync(
                $"🙋 [{deviceLabel}] Yêu cầu xin phép từ con",
                $"{deviceLabel} xin phép {kindLabel}: {model.Target}{reasonSuffix}",
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeApprovalRequest,
                    ["deviceId"] = _localConfig.DeviceId,
                    ["deviceName"] = deviceLabel,
                    ["requestId"] = model.RequestId,
                    ["approvalType"] = model.Type,
                    ["target"] = model.Target,
                    ["fileSha256"] = model.FileSha256 ?? string.Empty
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Approval request saved but push notification delivery failed.");
        }

        return new FirebasePipeResponse
        {
            Success = true,
            IsInitialized = true,
            ApprovalRequest = ApprovalRequestDto.FromModel(model)
        };
    }

    private async Task<FirebasePipeResponse> HandleApproveDomainAlwaysAsync(
        FirebasePipeRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Domain))
        {
            return new FirebasePipeResponse
            {
                Success = false,
                IsInitialized = true,
                BoolResult = false,
                ErrorMessage = "Thiếu tên miền cần phê duyệt."
            };
        }

        bool ok = await _firebaseBridge
            .AddApprovedDomainAsync(request.Domain, request.AddToExamAllowlist, cancellationToken)
            .ConfigureAwait(false);

        if (ok)
        {
            NetworkDnsManager.FlushDnsCache(_logger);
        }

        return new FirebasePipeResponse
        {
            Success = ok,
            IsInitialized = true,
            BoolResult = ok
        };
    }

    private void SyncLocalConfigForDevice(string? requestDeviceId, string? requestDeviceName, bool forceLinked)
    {
        if (string.IsNullOrWhiteSpace(requestDeviceId))
        {
            return;
        }

        lock (_listenerSyncLock)
        {
            bool changed = !string.Equals(_localConfig.DeviceId, requestDeviceId, StringComparison.Ordinal)
                || (forceLinked && !_localConfig.IsDeviceLinked);

            if (changed)
            {
                _localConfig.DeviceId = requestDeviceId.Trim();
                if (!string.IsNullOrWhiteSpace(requestDeviceName))
                {
                    _localConfig.DeviceName = requestDeviceName.Trim();
                }

                if (forceLinked)
                {
                    _localConfig.IsDeviceLinked = true;
                }

                try
                {
                    LocalConfigManager.Save(_localConfig);
                }
                catch
                {
                    // Best-effort persistence under SYSTEM
                }
            }
        }
    }

    private bool EnsureCommandsListener(string deviceId)
    {
        lock (_listenerSyncLock)
        {
            if (_firebaseBridge.IsRestModeActive)
            {
                if (_cloudCommandsSubscribed
                    && string.Equals(_listeningCommandsDeviceId, deviceId, StringComparison.Ordinal))
                {
                    return false;
                }

                _listeningCommandsDeviceId = deviceId;
                if (!_cloudCommandsSubscribed)
                {
                    _firebaseBridge.PendingCommandsReceived += OnCloudPendingCommandsReceived;
                    _cloudCommandsSubscribed = true;
                }

                return true;
            }

            if (_commandsListener is not null
                && !_commandsListener.ListenerTask.IsCompleted
                && string.Equals(_listeningCommandsDeviceId, deviceId, StringComparison.Ordinal))
            {
                return false;
            }

            FirestoreChangeListener? oldListener = Interlocked.Exchange(ref _commandsListener, null);
            if (oldListener is not null)
            {
                _ = oldListener.StopAsync();
            }

            _listeningCommandsDeviceId = deviceId;
            _commandsListener = _firebaseBridge.AttachRawPendingCommandsListener(deviceId, commands =>
            {
                lock (_commandsCacheLock)
                {
                    _cachedPendingCommands = commands.Select(DeviceCommandDto.FromModel).ToList();
                }

                if (commands.Count > 0)
                {
                    _onPendingCommandsReceived?.Invoke(commands);
                }
            });

            return true;
        }
    }

    private void OnCloudPendingCommandsReceived(IReadOnlyList<DeviceCommand> commands)
    {
        lock (_commandsCacheLock)
        {
            _cachedPendingCommands = commands.Select(DeviceCommandDto.FromModel).ToList();
        }

        if (commands.Count > 0)
        {
            _onPendingCommandsReceived?.Invoke(commands);
        }
    }

    private void UnsubscribeCloudCommands()
    {
        lock (_listenerSyncLock)
        {
            if (_cloudCommandsSubscribed)
            {
                _firebaseBridge.PendingCommandsReceived -= OnCloudPendingCommandsReceived;
                _cloudCommandsSubscribed = false;
            }
        }
    }

    private async Task StopCommandsListenerAsync()
    {
        FirestoreChangeListener? listener = Interlocked.Exchange(ref _commandsListener, null);
        if (listener is not null)
        {
            try
            {
                await listener.StopAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore listener stop exceptions during shutdown
            }
        }
    }

    private List<TrayNotificationDto> DrainNotifications()
    {
        var items = new List<TrayNotificationDto>();
        while (_trayNotifications.TryDequeue(out TrayNotificationDto? item))
        {
            items.Add(item);
        }

        return items;
    }

    private FirebasePipeResponse BuildErrorPipeResponse(Exception ex)
    {
        Exception root = ex.GetBaseException();
        string detail = ex.InnerException is not null && !ex.Message.Contains(ex.InnerException.Message, StringComparison.Ordinal)
            ? $"{ex.Message} ({ex.InnerException.Message})"
            : ex.Message;

        int? statusCode = ex switch
        {
            FirestoreRestException fsEx => (int)fsEx.StatusCode,
            HttpRequestException httpEx when httpEx.StatusCode.HasValue => (int)httpEx.StatusCode.Value,
            _ when ex.InnerException is HttpRequestException innerHttp && innerHttp.StatusCode.HasValue => (int)innerHttp.StatusCode.Value,
            _ when ex.InnerException is System.Net.Sockets.SocketException sockEx => (int)sockEx.SocketErrorCode,
            _ when root is System.Net.Sockets.SocketException rootSock => (int)rootSock.SocketErrorCode,
            _ => null
        };

        string? endpoint = ExtractSafeErrorEndpoint(ex.ToString());
        return new FirebasePipeResponse
        {
            Success = false,
            IsInitialized = _firebaseBridge.IsInitialized,
            IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
            ErrorMessage = detail,
            ErrorType = root.GetType().Name,
            ErrorEndpoint = endpoint,
            HttpStatusCode = statusCode
        };
    }

    private static string? ExtractSafeErrorEndpoint(string text)
    {
        if (text.Contains("identitytoolkit.googleapis.com", StringComparison.OrdinalIgnoreCase))
            return "identitytoolkit.googleapis.com";
        if (text.Contains("securetoken.googleapis.com", StringComparison.OrdinalIgnoreCase))
            return "securetoken.googleapis.com";
        if (text.Contains("firestore.googleapis.com", StringComparison.OrdinalIgnoreCase))
            return "firestore.googleapis.com";
        if (text.Contains("workers.dev", StringComparison.OrdinalIgnoreCase))
            return "workers.dev";
        return null;
    }

    private static Timestamp ToUtcTimestamp(DateTime dt)
    {
        DateTime utc = dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
        return Timestamp.FromDateTime(utc);
    }

    private FirebasePipeResponse HandlePersistProtectedHistory(FirebasePipeRequest request)
    {
        try
        {
            string expectedDeviceId = _localConfig.DeviceId ?? string.Empty;
            var store = new DurableDailyHistoryStore(
                string.IsNullOrWhiteSpace(expectedDeviceId)
                    ? (request.DailyStatRecord?.DeviceId ?? "unlinked")
                    : expectedDeviceId,
                _localConfig.CloudFamilyUid);

            (bool ok, string? error) = ValidateAndPersistProtectedHistory(
                expectedDeviceId,
                _localConfig.CloudFamilyUid,
                request.DailyStatRecord,
                request.LegacyDailyStatsJson,
                request.IsAuthorizedParentReset,
                store,
                KidGuardConstants.DailyStatsPath);

            return new FirebasePipeResponse
            {
                Success = ok,
                BoolResult = ok,
                IsInitialized = _firebaseBridge.IsInitialized,
                IsCloudSharedMode = _firebaseBridge.IsCloudSharedMode,
                ErrorMessage = error
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HandlePersistProtectedHistory failed.");
            return BuildErrorPipeResponse(ex);
        }
    }

    /// <summary>
    /// Validates and atomically persists durable daily history and legacy daily_stats.json under the
    /// privileged KidGuard.Service (SYSTEM) context so Standard Users cannot tamper with or delete history.
    /// </summary>
    public static (bool Success, string? ErrorMessage) ValidateAndPersistProtectedHistory(
        string expectedDeviceId,
        string? familyUid,
        DurableDailyStatRecord? record,
        string? legacyDailyStatsJson,
        bool isAuthorizedParentReset,
        DurableDailyHistoryStore durableStore,
        string legacyStatsPath)
    {
        if (record is null)
        {
            return (false, "Missing dailyStatRecord payload.");
        }

        if (!DurableDailyHistoryStore.IsValidDateKey(record.Date))
        {
            return (false, $"Invalid date key '{record.Date}'.");
        }

        if (!string.IsNullOrWhiteSpace(expectedDeviceId)
            && !string.IsNullOrWhiteSpace(record.DeviceId)
            && !string.Equals(expectedDeviceId.Trim(), record.DeviceId.Trim(), StringComparison.Ordinal))
        {
            return (false, "DeviceId mismatch rejected by protected history service.");
        }

        if (record.ActiveSeconds is < 0 or > 86400
            || record.EntertainmentSeconds is < 0 or > 86400
            || record.BonusSeconds is < 0 or > 86400
            || record.BlockedCount is < 0 or > 100000
            || record.SecurityAlertCount is < 0 or > 100000
            || record.RewardMinutes is < 0 or > 100000)
        {
            return (false, "Daily stat counters out of valid bounds.");
        }

        // Anti-tamper check: refuse non-parent-authorized downgrades of recorded active time.
        DurableDailyStatRecord? existing = durableStore.GetDay(record.Date);
        if (!isAuthorizedParentReset && existing is not null && !existing.IsDeleted)
        {
            if (record.ActiveSeconds < existing.ActiveSeconds)
            {
                return (false, $"Rejected unauthorized downgrade of ActiveSeconds for {record.Date} ({record.ActiveSeconds} < {existing.ActiveSeconds}).");
            }

            if (record.BlockedCount < existing.BlockedCount)
            {
                return (false, $"Rejected unauthorized downgrade of BlockedCount for {record.Date} ({record.BlockedCount} < {existing.BlockedCount}).");
            }
        }

        var cleanApps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (record.AppUsage is not null)
        {
            foreach ((string app, int secs) in record.AppUsage)
            {
                if (!string.IsNullOrWhiteSpace(app) && secs is > 0 and <= 86400 && cleanApps.Count < 200)
                {
                    cleanApps[app.Trim()] = secs;
                }
            }
        }

        durableStore.UpsertAuthoritativePcDay(
            record.Date,
            record.ActiveSeconds,
            record.EntertainmentSeconds,
            record.BonusSeconds,
            record.BlockedCount,
            record.SecurityAlertCount,
            record.RewardMinutes,
            cleanApps);

        if (!string.IsNullOrWhiteSpace(legacyDailyStatsJson))
        {
            // Verify JSON parses cleanly before atomically writing daily_stats.json
            using JsonDocument _ = JsonDocument.Parse(legacyDailyStatsJson);

            string? dir = Path.GetDirectoryName(legacyStatsPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tmpPath = legacyStatsPath + ".tmp";
            string bakPath = legacyStatsPath + ".bak";
            using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var sw = new StreamWriter(fs, Utf8NoBom))
            {
                sw.Write(legacyDailyStatsJson);
                sw.Flush();
                fs.Flush(flushToDisk: true);
            }

            // Read-back verification before replacing live daily_stats.json
            using (JsonDocument __ = JsonDocument.Parse(File.ReadAllText(tmpPath, Utf8NoBom)))
            {
            }

            if (File.Exists(legacyStatsPath))
            {
                File.Replace(tmpPath, legacyStatsPath, bakPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tmpPath, legacyStatsPath, overwrite: true);
            }
        }

        return (true, null);
    }

    private static PipeSecurity BuildPipeSecurity()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return security;
    }
}
