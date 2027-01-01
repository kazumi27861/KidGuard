using System.Collections.Concurrent;
using System.Diagnostics;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Service;

/// <summary>
/// Windows Service host running the local DNS proxy, 24h blocklist updater, DoH policies, anti-uninstaller shield, and Tray watchdog.
/// </summary>
public sealed class Worker : BackgroundService
{
    private const string DnsTamperAlertMessage = "DNS hệ thống bị thay đổi trái phép - đã tự khôi phục";
    private static readonly TimeSpan DnsTamperPollInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan DnsTamperAlertCooldown = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan UninstallerShieldPollInterval = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan UninstallerAlertCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan VpnShieldPollInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan VpnAlertCooldown = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ExtraBrowserShieldPollInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ExtraBrowserAlertCooldown = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DownloadGuardPollInterval = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan DownloadGuardAlertCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RuntimeStatePollInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan OfflineQueueFlushInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NetworkTimeSyncInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ClockTamperAlertCooldown = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AutoUpdateInitialDelay = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan AutoUpdateInterval = TimeSpan.FromHours(6);

    private readonly ILogger<Worker> _logger;
    private readonly ILoggerFactory _loggerFactory;

    private LocalConfig? _localConfig;
    private FirebaseBridge? _firebaseBridge;
    private FirebaseProxyPipeServer? _firebaseProxyPipeServer;
    private OfflineQueueService? _offlineQueue;
    private BlocklistManager? _blocklistManager;
    private BlockedLogService? _blockedLogService;
    private LocalDnsServer? _dnsServer;
    private AutoUpdateService? _autoUpdateService;
    private TotpSecretStore? _totpSecretStore;
    private DownloadApprovalManager? _downloadApprovalManager;
    private TamperProtectionCoordinator? _tamperProtection;
#if KIDGUARD_INTERNAL_ONLY
    private StudyRewardLedger? _studyRewardLedger;
    private KidStudySessionManager? _kidStudySessionManager;
    private IKidStudyProcessProbe? _kidStudyProcessProbe;
    private StudyBridgePipeServer? _studyBridgePipeServer;
    private KidStudyProcessSnapshot _lastKidStudyProcessSnapshot = KidStudyProcessSnapshot.Empty;
#endif
    private volatile bool _watchdogPausedForMaintenance;
    private volatile bool _isServiceStopping;
    private CloudSessionStore? _cloudSessionStore;
    private BypassEventLogger? _bypassEventLogger;
    private string _lastSourceSignature = string.Empty;
    private string _lastMirroredTotpSecret = string.Empty;
    private string _lastDnsPolicySignature = string.Empty;
    private string? _cachedPushRelayHost;
    private bool _hasAppliedInitialDnsPolicy;
    private bool _wasPauseInternetActive;
    private bool _hasProcessedInitialApprovalSnapshot;
    private bool _deviceFocusListenerAttached;
    private readonly object _deviceListenerLock = new();
    private readonly SemaphoreSlim _firebaseWakeSignal = new(0, 1);
    private DateTime _lastDnsTamperAlertUtc = DateTime.MinValue;
    private DateTime _lastUninstallerAlertUtc = DateTime.MinValue;
    private DateTime _lastClockTamperAlertUtc = DateTime.MinValue;
    private readonly ConcurrentDictionary<string, DateTime> _vpnAlertCooldownByProcess = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _extraBrowserAlertCooldownByProcess = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _downloadGuardCooldownByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _processedApprovalDecisions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _processedResolveCommandIds = new(StringComparer.Ordinal);

    private volatile bool _isParentMode;
    private volatile bool _isRuntimeFocusMode;
    private volatile bool _isEffectiveFocusMode;
    private volatile bool _isAutoFocusScheduleActive;
    private volatile bool _allowEducationalYoutubeInFocus;
    private DeviceStatus? _lastDeviceStatus;
    private DateTime? _firestoreFocusModeUntilUtc;
    private DateTime? _runtimeFocusModeUntilUtc;
    private readonly object _modeSyncLock = new();

    public Worker(ILogger<Worker> logger, ILoggerFactory loggerFactory)
    {
        _logger = logger;
        _loggerFactory = loggerFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("KidGuard Service starting at: {Time}", DateTimeOffset.Now);

        _localConfig = LocalConfigManager.LoadOrCreate();
        _bypassEventLogger = new BypassEventLogger();
        _tamperProtection = new TamperProtectionCoordinator(
            new SystemDaclGuard(KidGuardConstants.ServiceName),
            new MaintenanceUnlockState(),
            markHealthyStop: () => _bypassEventLogger?.MarkHealthyStop(),
            setWatchdogPaused: paused => _watchdogPausedForMaintenance = paused);
        _tamperProtection.InitializeOnStartup();
        WatchdogCheckRunner.EnsureServiceRecoveryConfigured(_logger);
        _cloudSessionStore = new CloudSessionStore();
        _cachedPushRelayHost = ResolvePushRelayHost();
        _totpSecretStore = new TotpSecretStore();
        _downloadApprovalManager = new DownloadApprovalManager(KidGuardConstants.ApprovedFilesPath);
        TotpSecretStore.TryApplyLockedFileAcl(KidGuardConstants.ApprovedFilesPath);
#if KIDGUARD_INTERNAL_ONLY
        _studyRewardLedger = new StudyRewardLedger(
            KidGuardConstants.StudyRewardsPath,
            TotpSecretStore.TryApplyLockedFileAcl);
        _kidStudySessionManager = new KidStudySessionManager();
        _kidStudyProcessProbe = new WindowsKidStudyProcessProbe(
            _loggerFactory.CreateLogger<WindowsKidStudyProcessProbe>());
#endif

        _firebaseBridge = new FirebaseBridge(_localConfig);
        _bypassEventLogger?.HandleServiceStart(
            auditOnlyModeEnabled: _firebaseBridge.CurrentConfig.ExperimentalAuditOnlyMode,
            isAutoStartConfigured: true);
        _firebaseBridge.Initialized += SignalFirebaseWake;
        _offlineQueue = new OfflineQueueService(
            KidGuardConstants.OfflineQueueServicePath,
            onWarning: (msg, ex) => _logger.LogWarning(ex, "{Message}", msg));
        _blocklistManager = new BlocklistManager(_loggerFactory.CreateLogger<BlocklistManager>());
        _blockedLogService = new BlockedLogService(
            _localConfig,
            _firebaseBridge,
            _loggerFactory.CreateLogger<BlockedLogService>(),
            offlineQueue: _offlineQueue);
        _dnsServer = new LocalDnsServer(
            _blocklistManager,
            _blockedLogService,
            _loggerFactory.CreateLogger<LocalDnsServer>());
        _firebaseProxyPipeServer = new FirebaseProxyPipeServer(
            _localConfig,
            _firebaseBridge,
            _loggerFactory.CreateLogger<FirebaseProxyPipeServer>(),
            onDeviceLinkedOrChanged: () => AttachDeviceFocusListenerIfLinked(stoppingToken),
            onAuthStateChanged: OnServiceAuthStateChanged,
            totpSecretStore: _totpSecretStore,
            downloadApprovalManager: _downloadApprovalManager,
            localDnsServer: _dnsServer,
            onPendingCommandsReceived: cmds => _ = HandlePendingApprovalCommandsAsync(cmds, stoppingToken),
            isStudyExamAiBlockActive: IsStudyExamAiBlockActiveNow,
            getStudyProtectionSnapshot: BuildStudyProtectionSnapshot);
        Task firebaseProxyPipeTask = _firebaseProxyPipeServer.RunAsync(stoppingToken);
#if KIDGUARD_INTERNAL_ONLY
        _studyBridgePipeServer = new StudyBridgePipeServer(
            _loggerFactory.CreateLogger<StudyBridgePipeServer>(),
            onSessionEvent: HandleStudySessionEvent,
            onStudyCompleted: (payload, targetSessionOrRun, protoVer, callerPid, ct) =>
                HandleStudyCompletedAsync(payload, targetSessionOrRun, protoVer, callerPid, ct),
            getEffectivePolicy: GetKidStudyEffectivePolicyNow,
            isParentVerifiedOnService: () => _isParentMode || IsProtectionUnlocked(),
            processProbe: _kidStudyProcessProbe);
        Task studyBridgePipeTask = _studyBridgePipeServer.RunAsync(stoppingToken);
#else
        Task studyBridgePipeTask = Task.CompletedTask;
#endif
        _autoUpdateService = new AutoUpdateService(
            _loggerFactory.CreateLogger<AutoUpdateService>(),
            (title, body) => _firebaseProxyPipeServer?.EnqueueTrayNotification(title, body),
            prepareForInstall: () => _tamperProtection?.PrepareAndLaunchOtaUpdate(() => true));

        // 1. Enforce browser DoH & Incognito policies so Chrome/Edge/Firefox use the local DNS proxy
        GlobalConfig initialConfig = _firebaseBridge.CurrentConfig;
        MirrorTotpSecretIfPresent(initialConfig.ParentTotpSecret);
        BrowserPolicyManager.DisableBrowserDoH(_logger);
        BrowserPolicyManager.ApplyIncognitoPolicy(initialConfig.BlockIncognito, _logger);

        // 2. Load local cached blocklists & keyword rules, then start UDP 127.0.0.1:53 & [::1]:53 BEFORE Firebase calls
        _lastSourceSignature = BuildSourceSignature(initialConfig.BlocklistSources);
        _blocklistManager.UpdateKeywordRules(
            initialConfig.BlockedDomainKeywords,
            initialConfig.WhitelistDomainKeywords);
        _blocklistManager.LoadFromCache(initialConfig.BlocklistSources, initialConfig.CustomBlockedDomains);
        _dnsServer.EnforceSafeSearch = initialConfig.EnforceSafeSearch;
        RefreshRuntimeStateAndPolicies(flushDnsOnTransition: false);

        if (_dnsServer.TryStart(stoppingToken))
        {
            NetworkDnsManager.SetActiveAdaptersDnsToLoopback(_logger);
            _ = _dnsServer.WarmUpSafeSearchAsync(stoppingToken);
        }

        // 3. Run Firebase sync, 24h blocklist refresh, 3s runtime-state poll, 15m network time sync, 30s offline queue flush,
        //    5s Tray watchdog, 30s DNS tamper watchdog, 1.5s Uninstaller shield, 3s VPN shield, and SYSTEM pipe server concurrently
        Task firebaseTask = InitializeFirebaseAsync(stoppingToken);
        Task refreshTask = RunBlocklistRefreshLoopAsync(stoppingToken);
        Task runtimeStateTask = RunRuntimeStatePollLoopAsync(stoppingToken);
        Task networkTimeTask = RunNetworkTimeSyncLoopAsync(stoppingToken);
        Task offlineQueueTask = RunOfflineQueueFlushLoopAsync(stoppingToken);
        Task watchdogTask = RunTrayWatchdogLoopAsync(stoppingToken);
        Task dnsTamperTask = RunDnsTamperWatchdogLoopAsync(stoppingToken);
        Task uninstallerShieldTask = RunUninstallerShieldLoopAsync(stoppingToken);
        Task vpnShieldTask = RunVpnShieldLoopAsync(stoppingToken);
        Task extraBrowserShieldTask = RunExtraBrowserShieldLoopAsync(stoppingToken);
        Task downloadGuardTask = RunDownloadGuardLoopAsync(stoppingToken);
        Task autoUpdateTask = RunAutoUpdateLoopAsync(stoppingToken);
        Task shutdownPipeTask = ShutdownPipeServer.RunAsync(
            _logger,
            stoppingToken,
            defaultDeviceId: _localConfig.DeviceId,
            onUnlockProtection: expiresUtc =>
            {
                _logger.LogInformation("Protection unlocked via Tray until {ExpiresUtc:O}.", expiresUtc);
                TimeSpan remaining = expiresUtc > DateTime.UtcNow
                    ? expiresUtc - DateTime.UtcNow
                    : TimeSpan.FromMinutes(KidGuardConstants.ProtectionUnlockMinutes);
                _tamperProtection?.ActivateMaintenanceUnlock(remaining);
                ApplyEffectiveProtectionPolicies(flushDnsOnTransition: true);
            },
            onLockProtection: () =>
            {
                _logger.LogInformation("Protection re-locked via Tray.");
                _tamperProtection?.ClearAndRelock();
                ApplyEffectiveProtectionPolicies(flushDnsOnTransition: true);
            });

        try
        {
            await Task.WhenAll(
                firebaseProxyPipeTask,
                firebaseTask,
                refreshTask,
                runtimeStateTask,
                networkTimeTask,
                offlineQueueTask,
                watchdogTask,
                dnsTamperTask,
                uninstallerShieldTask,
                vpnShieldTask,
                extraBrowserShieldTask,
                downloadGuardTask,
                autoUpdateTask,
                shutdownPipeTask,
                studyBridgePipeTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected on service stop
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _isServiceStopping = true;
        _logger.LogInformation("KidGuard Service stopping; restoring adapter DNS to DHCP...");
        try
        {
            _bypassEventLogger?.MarkHealthyStop();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not write healthy_stop.flag on shutdown.");
        }

        try
        {
            await base.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (_dnsServer is not null)
            {
                await _dnsServer.StopAsync().ConfigureAwait(false);
                _dnsServer.Dispose();
                _dnsServer = null;
            }

            // Fail-safe: always restore DHCP DNS on active adapters so the machine never loses internet
            NetworkDnsManager.RestoreActiveAdaptersDnsToDhcp(_logger);

            if (_firebaseBridge is not null)
            {
                _firebaseBridge.Initialized -= SignalFirebaseWake;
                await _firebaseBridge.DisposeAsync().ConfigureAwait(false);
                _firebaseBridge = null;
            }

            _firebaseWakeSignal.Dispose();

            _blocklistManager?.Dispose();
            _blocklistManager = null;

            _offlineQueue?.Dispose();
            _offlineQueue = null;

            _autoUpdateService?.Dispose();
            _autoUpdateService = null;
        }
    }

    private async Task InitializeFirebaseAsync(CancellationToken stoppingToken)
    {
        if (_firebaseBridge is null)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            if (!_firebaseBridge.IsInitialized)
            {
                try
                {
                    await _firebaseBridge.InitializeAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (CloudAuthRequiredException ex)
                {
                    _logger.LogInformation("{Message} Offline DNS filter remains active.", ex.Message);
                }
                catch (FileNotFoundException ex)
                {
                    _logger.LogWarning("{Message} Running in offline DNS filter mode.", ex.Message);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Firebase initialization failed; retrying in 60s (offline cache remains active).");
                }
            }

            if (_firebaseBridge.IsInitialized)
            {
                _firebaseBridge.StartListeningGlobalConfig(updatedConfig =>
                {
                    OnGlobalConfigChanged(updatedConfig, stoppingToken);
                });

                AttachDeviceFocusListenerIfLinked(stoppingToken);
                OnGlobalConfigChanged(_firebaseBridge.CurrentConfig, stoppingToken);
                _logger.LogInformation(
                    "KidGuard Service connected to Firebase ({Mode}) and listening on config/global.",
                    _firebaseBridge.IsCloudSharedMode ? "cloud_shared" : "self_hosted");

                // Wait for future auth state changes (e.g. CloudSignOut -> CloudSignIn) or service stop
                try
                {
                    await _firebaseWakeSignal.WaitAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            try
            {
                await _firebaseWakeSignal.WaitAsync(TimeSpan.FromSeconds(60), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void SignalFirebaseWake()
    {
        try
        {
            if (_firebaseWakeSignal.CurrentCount == 0)
            {
                _firebaseWakeSignal.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already signaled
        }
    }

    private void OnServiceAuthStateChanged()
    {
        _cachedPushRelayHost = ResolvePushRelayHost();

        if (_firebaseBridge is not null && !_firebaseBridge.IsInitialized)
        {
            lock (_deviceListenerLock)
            {
                _deviceFocusListenerAttached = false;
            }

            lock (_modeSyncLock)
            {
                _lastDeviceStatus = null;
                _firestoreFocusModeUntilUtc = null;
                _hasProcessedInitialApprovalSnapshot = false;
            }

            _lastMirroredTotpSecret = string.Empty;
            _processedApprovalDecisions.Clear();
            _processedResolveCommandIds.Clear();

            RefreshRuntimeStateAndPolicies(flushDnsOnTransition: true);
        }

        SignalFirebaseWake();
    }

    private void AttachDeviceFocusListenerIfLinked(CancellationToken stoppingToken = default)
    {
        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized || _localConfig is null)
        {
            return;
        }

        lock (_deviceListenerLock)
        {
            if (_deviceFocusListenerAttached)
            {
                return;
            }

            if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
            {
                LocalConfig reloaded = LocalConfigManager.LoadOrCreate();
                if (!reloaded.IsDeviceLinked || string.IsNullOrWhiteSpace(reloaded.DeviceId))
                {
                    return;
                }

                _localConfig.DeviceId = reloaded.DeviceId;
                _localConfig.DeviceName = reloaded.DeviceName;
                _localConfig.IsDeviceLinked = reloaded.IsDeviceLinked;
                _localConfig.LinkedParentEmail = reloaded.LinkedParentEmail;
                _localConfig.ConnectionMode = reloaded.ConnectionMode;
                _localConfig.CloudFamilyUid = reloaded.CloudFamilyUid;
            }

            _deviceFocusListenerAttached = true;
            _firebaseBridge.StartListeningDeviceDocument(status =>
            {
                lock (_modeSyncLock)
                {
                    _lastDeviceStatus = status;
                    _firestoreFocusModeUntilUtc = status.FocusModeUntil?.ToDateTime();
                }

                RefreshRuntimeStateAndPolicies(flushDnsOnTransition: true);
                _ = ProcessApprovalRequestsFromDeviceStatusAsync(status, stoppingToken);
            });
        }
    }

    private void OnGlobalConfigChanged(GlobalConfig updatedConfig, CancellationToken stoppingToken)
    {
        if (_blocklistManager is null)
        {
            return;
        }

        MirrorTotpSecretIfPresent(updatedConfig.ParentTotpSecret);

        _blocklistManager.UpdateKeywordRules(
            updatedConfig.BlockedDomainKeywords,
            updatedConfig.WhitelistDomainKeywords);
        _blocklistManager.UpdateCustomBlockedDomains(updatedConfig.CustomBlockedDomains);
        BrowserPolicyManager.ApplyIncognitoPolicy(updatedConfig.BlockIncognito, _logger);

        ApplyEffectiveProtectionPolicies(flushDnsOnTransition: true);

        string newSignature = BuildSourceSignature(updatedConfig.BlocklistSources);
        if (!string.Equals(newSignature, _lastSourceSignature, StringComparison.Ordinal))
        {
            _lastSourceSignature = newSignature;
            _ = _blocklistManager.RefreshSourcesAsync(updatedConfig.BlocklistSources, forceDownload: false, stoppingToken);
        }

        if (_firebaseBridge is not null && _firebaseBridge.IsInitialized && _localConfig?.IsDeviceLinked == true)
        {
            long rev = updatedConfig.ConfigRevision;
            _ = Task.Run(async () =>
            {
                try
                {
                    await _firebaseBridge.AcknowledgeAppliedConfigAsync(rev, error: null, stoppingToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "Could not acknowledge appliedConfigRevision={Rev}.", rev);
                }
            }, stoppingToken);
        }
    }

    private void ApplyEffectiveProtectionPolicies(bool flushDnsOnTransition = false)
    {
        GlobalConfig? config = _firebaseBridge?.CurrentConfig;
        bool bypass = _isParentMode || IsProtectionUnlocked();
        DateTime trustedUtc = NetworkTimeService.Instance.GetTrustedUtcNow();

        bool effectiveBlockVpn = !bypass && (config?.BlockVpnAndProxy ?? true);
        _blocklistManager?.UpdateBlockVpn(effectiveBlockVpn);

        DeviceStatus? deviceSnapshot;
        lock (_modeSyncLock)
        {
            deviceSnapshot = _lastDeviceStatus;
        }

        bool pauseInternet = deviceSnapshot?.PauseInternet ?? false;
        DateTime? pauseUntilUtc = deviceSnapshot?.PauseInternetUntilUtc?.ToDateTime();
        bool isPauseActive = deviceSnapshot?.IsPauseInternetActive(trustedUtc) ?? false;

        bool examAllowlistMode = deviceSnapshot?.ExamAllowlistMode ?? false;
        DateTime? examUntilUtc = deviceSnapshot?.ExamModeUntilUtc?.ToDateTime();
        bool isExamActive = deviceSnapshot?.IsExamAllowlistModeActive(trustedUtc) ?? false;

        bool enforceSafeSearch = config?.EnforceSafeSearch ?? true;
        bool enforceYoutubeRestricted = !bypass && (config?.EnforceYoutubeRestrictedMode ?? true);
        bool autoUpdatePc = config?.AutoUpdatePc ?? true;
        IReadOnlyList<string> examAllowedDomains = config?.ExamAllowedDomains ?? [];
        bool studyExamAiBlockActive = !bypass && IsStudyExamAiBlockActiveNow();
        IReadOnlyList<string> configuredBlockedServices = config?.BlockedServices ?? [];
        var modeRestrictions = new List<string>();
        if (!bypass && config is not null)
        {
            string ytMode = (config.YoutubeMode ?? string.Empty).Trim().ToLowerInvariant();
            if (string.Equals(ytMode, "block", StringComparison.Ordinal))
            {
                modeRestrictions.Add(ServiceBlockCatalog.ServiceYouTube);
            }

            string gameMode = (config.GameMode ?? string.Empty).Trim().ToLowerInvariant();
            if (string.Equals(gameMode, "block_list", StringComparison.Ordinal))
            {
                modeRestrictions.Add(ServiceBlockCatalog.ServiceRoblox);
                modeRestrictions.Add(ServiceBlockCatalog.ServiceSteam);
            }

            string aiMode = (config.AiMode ?? string.Empty).Trim().ToLowerInvariant();
            if (string.Equals(aiMode, "block_listed", StringComparison.Ordinal)
                || (string.Equals(aiMode, "block_in_study", StringComparison.Ordinal) && (_isEffectiveFocusMode || isExamActive))
                || (string.Equals(aiMode, "block_in_exam", StringComparison.Ordinal) && isExamActive))
            {
                modeRestrictions.Add(ServiceBlockCatalog.ServiceAiChat);
            }
        }

        IReadOnlyList<string> blockedServices = EffectivePolicyComposer.ComposeBlockedServices(
            configuredBlockedServices,
            existingScheduleRestrictions: modeRestrictions.Count > 0 ? modeRestrictions : null,
            kidStudyBlockExternalAi: studyExamAiBlockActive);
        string? pushRelayHost = _cachedPushRelayHost;

        if (_dnsServer is not null)
        {
            _dnsServer.EnforceYoutubeRestrictedMode = enforceYoutubeRestricted;
            _dnsServer.UpdatePolicyState(
                isBypassed: bypass,
                pauseInternet: pauseInternet,
                pauseInternetUntilUtc: pauseUntilUtc,
                examAllowlistMode: examAllowlistMode,
                examModeUntilUtc: examUntilUtc,
                examAllowedDomains: examAllowedDomains,
                blockedServices: blockedServices,
                enforceSafeSearch: enforceSafeSearch,
                autoUpdatePc: autoUpdatePc,
                pushRelayHost: pushRelayHost);
        }

        string newPolicySignature = BuildDnsPolicySignature(
            bypass,
            isPauseActive,
            isExamActive,
            enforceSafeSearch,
            enforceYoutubeRestricted,
            autoUpdatePc,
            pushRelayHost,
            blockedServices,
            examAllowedDomains);

        bool dnsPolicyTransitioned = false;
        bool pauseActivated = false;
        lock (_modeSyncLock)
        {
            if (_hasAppliedInitialDnsPolicy
                && !string.Equals(newPolicySignature, _lastDnsPolicySignature, StringComparison.Ordinal))
            {
                dnsPolicyTransitioned = true;
            }

            if (isPauseActive && !_wasPauseInternetActive)
            {
                pauseActivated = true;
            }

            _lastDnsPolicySignature = newPolicySignature;
            _hasAppliedInitialDnsPolicy = true;
            _wasPauseInternetActive = isPauseActive;
        }

        if (pauseActivated)
        {
            _firebaseProxyPipeServer?.EnqueueTrayNotification(
                "KidGuard — Tạm ngắt Internet",
                "🌐 Bố/mẹ đang tạm ngắt Internet — máy vẫn mở để con làm bài offline.");
        }

        if (flushDnsOnTransition && dnsPolicyTransitioned)
        {
            _logger.LogInformation(
                "DNS policy transition detected (Bypass={Bypass}, PauseInternet={PauseInternet}, ExamMode={ExamMode}, BlockedServices={BlockedCount}); flushing DNS cache.",
                bypass,
                isPauseActive,
                isExamActive,
                blockedServices.Count);
            NetworkDnsManager.FlushDnsCache(_logger);
        }
    }

    private void MirrorTotpSecretIfPresent(string? base32Secret)
    {
        if (_totpSecretStore is null || string.IsNullOrWhiteSpace(base32Secret))
        {
            return;
        }

        string trimmed = base32Secret.Trim();
        if (string.Equals(trimmed, _lastMirroredTotpSecret, StringComparison.Ordinal) && _totpSecretStore.Exists)
        {
            return;
        }

        try
        {
            _totpSecretStore.SaveSecret(trimmed);
            _lastMirroredTotpSecret = trimmed;
            _logger.LogDebug("Synchronized encrypted TOTP secret store.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to mirror encrypted TOTP secret to local DPAPI store.");
        }
    }

    private string? ResolvePushRelayHost()
    {
        string? relayUrl = _cloudSessionStore?.Load()?.PushRelayUrl;
        if (string.IsNullOrWhiteSpace(relayUrl))
        {
            relayUrl = CloudDefaults.PushRelayUrl;
        }

        string host = DnsPolicyEvaluator.NormalizeDomain(relayUrl);
        return host.Length > 0 ? host : null;
    }

    private static string BuildDnsPolicySignature(
        bool isBypassed,
        bool isPauseActive,
        bool isExamActive,
        bool enforceSafeSearch,
        bool enforceYoutubeRestricted,
        bool autoUpdatePc,
        string? pushRelayHost,
        IEnumerable<string> blockedServices,
        IEnumerable<string> examAllowedDomains)
    {
        string servicesKey = string.Join(",", blockedServices
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(s => s, StringComparer.Ordinal));
        string examKey = string.Join(",", examAllowedDomains
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(DnsPolicyEvaluator.NormalizeDomain)
            .Where(d => d.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(d => d, StringComparer.Ordinal));

        return $"{isBypassed}|{isPauseActive}|{isExamActive}|{enforceSafeSearch}|{enforceYoutubeRestricted}|{autoUpdatePc}|{pushRelayHost ?? string.Empty}|{servicesKey}|{examKey}";
    }

    private void RefreshRuntimeStateAndPolicies(bool flushDnsOnTransition)
    {
        RuntimeState state = RuntimeStateManager.ReadOrDefault();
        DateTime trustedUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
        DateTime trustedLocal = NetworkTimeService.Instance.GetTrustedLocalNow();
#if KIDGUARD_INTERNAL_ONLY
        ReconcileKidStudySessions(trustedUtc);
#endif

        bool newParentMode = state.ParentModeUntilUtc.HasValue && state.ParentModeUntilUtc.Value > trustedUtc;
        bool newFocusMode = state.FocusModeUntilUtc.HasValue && state.FocusModeUntilUtc.Value > trustedUtc;

        bool parentTransitioned;
        bool focusTransitioned;
        bool autoScheduleTransitioned;
        bool allowEduYoutubeTransitioned;
        bool newAutoSchedule;
        bool newAllowEduYoutube;
        bool newEffectiveFocus;

        lock (_modeSyncLock)
        {
            newAutoSchedule = _lastDeviceStatus is not null
                ? _lastDeviceStatus.IsAutoFocusScheduleActive(trustedLocal)
                : state.IsAutoFocusScheduleActive;
            newAllowEduYoutube = _lastDeviceStatus is not null
                ? _lastDeviceStatus.AllowEducationalYoutubeInFocus
                : state.AllowEducationalYoutubeInFocus;

            _runtimeFocusModeUntilUtc = state.FocusModeUntilUtc;
            DateTime? effectiveUntil = GetEffectiveFocusUntilLocked();
            bool manualFocusActive = effectiveUntil.HasValue && trustedUtc < effectiveUntil.Value;
            newEffectiveFocus = manualFocusActive || newAutoSchedule;

            parentTransitioned = newParentMode != _isParentMode;
            focusTransitioned = newEffectiveFocus != _isEffectiveFocusMode || newFocusMode != _isRuntimeFocusMode;
            autoScheduleTransitioned = newAutoSchedule != _isAutoFocusScheduleActive;
            allowEduYoutubeTransitioned = newAllowEduYoutube != _allowEducationalYoutubeInFocus;

            _isParentMode = newParentMode;
            _isRuntimeFocusMode = newFocusMode;
            _isEffectiveFocusMode = newEffectiveFocus;
            _isAutoFocusScheduleActive = newAutoSchedule;
            _allowEducationalYoutubeInFocus = newAllowEduYoutube;

            _blocklistManager?.UpdateFocusModeState(effectiveUntil, newAutoSchedule, newAllowEduYoutube);
        }

        ApplyEffectiveProtectionPolicies(flushDnsOnTransition);

        if (flushDnsOnTransition
            && (parentTransitioned || focusTransitioned || autoScheduleTransitioned || allowEduYoutubeTransitioned))
        {
            _logger.LogInformation(
                "Mode/Focus transition detected (ParentMode={ParentMode}, FocusMode={FocusMode}, AutoSchedule={AutoSchedule}, AllowEduYouTube={AllowEduYouTube}); flushing DNS cache.",
                newParentMode,
                newEffectiveFocus,
                newAutoSchedule,
                newAllowEduYoutube);
            NetworkDnsManager.FlushDnsCache(_logger);
        }
    }

    private DateTime? GetEffectiveFocusUntilLocked()
    {
        DateTime? effectiveUntil = _firestoreFocusModeUntilUtc;
        if (_runtimeFocusModeUntilUtc.HasValue
            && (!effectiveUntil.HasValue || _runtimeFocusModeUntilUtc.Value > effectiveUntil.Value))
        {
            effectiveUntil = _runtimeFocusModeUntilUtc;
        }

        return effectiveUntil;
    }

    private async Task ProcessApprovalRequestsFromDeviceStatusAsync(
        DeviceStatus status,
        CancellationToken stoppingToken)
    {
        List<ApprovalRequest> requests = status.PendingApprovalRequests ?? [];
        bool isInitialSnapshot;
        lock (_modeSyncLock)
        {
            isInitialSnapshot = !_hasProcessedInitialApprovalSnapshot;
            _hasProcessedInitialApprovalSnapshot = true;
        }

        DateTime nowUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
        foreach (ApprovalRequest req in requests)
        {
            if (req is null
                || string.IsNullOrWhiteSpace(req.RequestId)
                || string.IsNullOrWhiteSpace(req.Status)
                || string.Equals(req.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string normalizedStatus = req.Status.Trim().ToUpperInvariant();
            DateTime resolvedAtUtc = req.ResolvedAtUtc?.ToDateTime() ?? nowUtc;
            bool isStaleOnStartup = isInitialSnapshot
                && (!req.ResolvedAtUtc.HasValue || (nowUtc - resolvedAtUtc) > TimeSpan.FromMinutes(2));

            await ApplyApprovalResolutionAsync(
                req.RequestId,
                req.Type,
                req.Target,
                req.FileSha256,
                normalizedStatus,
                req.ResolvedBy,
                resolvedAtUtc,
                suppressNotification: isStaleOnStartup,
                stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task HandlePendingApprovalCommandsAsync(
        IReadOnlyList<DeviceCommand> commands,
        CancellationToken stoppingToken)
    {
        foreach (DeviceCommand cmd in commands)
        {
            if (cmd is null
                || !string.Equals(cmd.Type, KidGuardConstants.CommandTypeResolveApproval, StringComparison.OrdinalIgnoreCase)
                || string.Equals(cmd.Status, KidGuardConstants.CommandStatusDone, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(cmd.Id) && !_processedResolveCommandIds.TryAdd(cmd.Id, 0))
            {
                continue;
            }

            string requestId = !string.IsNullOrWhiteSpace(cmd.RequestId) ? cmd.RequestId.Trim() : (cmd.Id ?? string.Empty);
            string decision = (cmd.Decision ?? string.Empty).Trim().ToUpperInvariant();
            string? target = cmd.Target;
            string? fileSha256 = cmd.FileSha256;
            string approvalType = !string.IsNullOrWhiteSpace(fileSha256)
                ? ApprovalRequest.TypeFileExec
                : ApprovalRequest.TypeWebDomain;

            DeviceStatus? deviceSnapshot;
            lock (_modeSyncLock)
            {
                deviceSnapshot = _lastDeviceStatus;
            }

            ApprovalRequest? matched = deviceSnapshot?.PendingApprovalRequests?.FirstOrDefault(r =>
                r is not null && string.Equals(r.RequestId, requestId, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                approvalType = string.IsNullOrWhiteSpace(matched.Type) ? approvalType : matched.Type;
                target = string.IsNullOrWhiteSpace(target) ? matched.Target : target;
                fileSha256 = string.IsNullOrWhiteSpace(fileSha256) ? matched.FileSha256 : fileSha256;
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(requestId) && !string.IsNullOrWhiteSpace(decision))
                {
                    await ApplyApprovalResolutionAsync(
                        requestId,
                        approvalType,
                        target ?? string.Empty,
                        fileSha256,
                        decision,
                        cmd.ActedBy,
                        NetworkTimeService.Instance.GetTrustedUtcNow(),
                        suppressNotification: false,
                        stoppingToken).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(cmd.Id) && _firebaseBridge is { IsInitialized: true })
                {
                    await _firebaseBridge.MarkCommandDoneAsync(cmd.Id, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Failed to apply RESOLVE_APPROVAL command '{CommandId}'.", cmd.Id);
            }
        }
    }

    private async Task ApplyApprovalResolutionAsync(
        string requestId,
        string type,
        string target,
        string? fileSha256,
        string decision,
        string? resolvedBy,
        DateTime resolvedAtUtc,
        bool suppressNotification,
        CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(requestId) || string.IsNullOrWhiteSpace(decision))
        {
            return;
        }

        string normalizedDecision = decision.Trim().ToUpperInvariant();
        if (_processedApprovalDecisions.TryGetValue(requestId, out string? existingDecision)
            && string.Equals(existingDecision, normalizedDecision, StringComparison.Ordinal))
        {
            return;
        }

        _processedApprovalDecisions[requestId] = normalizedDecision;
        string displayTarget = string.IsNullOrWhiteSpace(target) ? "yêu cầu" : target.Trim();
        string actor = string.IsNullOrWhiteSpace(resolvedBy) ? "Phụ huynh" : resolvedBy.Trim();
        bool isFileExec = string.Equals(type, ApprovalRequest.TypeFileExec, StringComparison.OrdinalIgnoreCase);
        bool isWebDomain = string.Equals(type, ApprovalRequest.TypeWebDomain, StringComparison.OrdinalIgnoreCase);

        if (string.Equals(normalizedDecision, ApprovalRequest.StatusApprovedOnce, StringComparison.Ordinal))
        {
            if (isFileExec && !string.IsNullOrWhiteSpace(fileSha256))
            {
                _downloadApprovalManager?.ApproveOnce(fileSha256, resolvedAtUtc);
            }
            else if (isWebDomain && !string.IsNullOrWhiteSpace(target))
            {
                TimeSpan remaining = (resolvedAtUtc + DownloadApprovalManager.DefaultApproveOnceDuration)
                    - NetworkTimeService.Instance.GetTrustedUtcNow();
                if (remaining > TimeSpan.Zero)
                {
                    _dnsServer?.ApproveDomainTemporarily(target, remaining);
                    NetworkDnsManager.FlushDnsCache(_logger);
                }
            }

            if (!suppressNotification)
            {
                string body = isFileExec
                    ? $"{actor} đã cho phép chạy tạm thời tệp '{displayTarget}' (15 phút). Con có thể mở lại ngay!"
                    : $"{actor} đã cho phép mở tạm thời trang '{displayTarget}' (15 phút). Con có thể tải lại trang!";
                _firebaseProxyPipeServer?.EnqueueTrayNotification("✅ Yêu cầu đã được duyệt", body);
            }
        }
        else if (string.Equals(normalizedDecision, ApprovalRequest.StatusApprovedAlways, StringComparison.Ordinal))
        {
            if (isFileExec && !string.IsNullOrWhiteSpace(fileSha256))
            {
                _downloadApprovalManager?.ApproveAlways(fileSha256, displayTarget);
                TotpSecretStore.TryApplyLockedFileAcl(KidGuardConstants.ApprovedFilesPath);
            }
            else if (isWebDomain && !string.IsNullOrWhiteSpace(target) && _firebaseBridge is { IsInitialized: true })
            {
                string normalizedDomain = DnsPolicyEvaluator.NormalizeDomain(target);
                bool addToExam = _lastDeviceStatus?.IsExamAllowlistModeActive(NetworkTimeService.Instance.GetTrustedUtcNow()) ?? false;
                GlobalConfig cfg = _firebaseBridge.CurrentConfig;
                bool alreadyWhitelisted = cfg.WhitelistDomainKeywords.Any(d =>
                    string.Equals(DnsPolicyEvaluator.NormalizeDomain(d), normalizedDomain, StringComparison.Ordinal));
                bool alreadyExamAllowed = !addToExam || cfg.ExamAllowedDomains.Any(d =>
                    string.Equals(DnsPolicyEvaluator.NormalizeDomain(d), normalizedDomain, StringComparison.Ordinal));

                if (!alreadyWhitelisted || !alreadyExamAllowed)
                {
                    try
                    {
                        await _firebaseBridge
                            .AddApprovedDomainAsync(normalizedDomain, addToExamAllowlist: addToExam, stoppingToken)
                            .ConfigureAwait(false);
                    }
                    catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                    {
                        _logger.LogWarning(ex, "Failed to persist approved web domain '{Domain}'.", normalizedDomain);
                    }
                }

                NetworkDnsManager.FlushDnsCache(_logger);
            }

            if (!suppressNotification)
            {
                string body = isFileExec
                    ? $"{actor} đã cho phép vĩnh viễn tệp '{displayTarget}'. Con có thể mở lại ngay!"
                    : $"{actor} đã cho phép vĩnh viễn trang '{displayTarget}'. Con có thể tải lại trang!";
                _firebaseProxyPipeServer?.EnqueueTrayNotification("✅ Yêu cầu đã được duyệt vĩnh viễn", body);
            }
        }
        else if (string.Equals(normalizedDecision, ApprovalRequest.StatusDenied, StringComparison.Ordinal))
        {
            if (!suppressNotification)
            {
                _firebaseProxyPipeServer?.EnqueueTrayNotification(
                    "❌ Yêu cầu chưa được duyệt",
                    $"{actor} đã từ chối yêu cầu mở '{displayTarget}'.");
            }
        }
    }

    private async Task RunRuntimeStatePollLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RuntimeStatePollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                RefreshRuntimeStateAndPolicies(flushDnsOnTransition: true);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunOfflineQueueFlushLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(OfflineQueueFlushInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested
                    || _offlineQueue is null
                    || _firebaseBridge is not { IsInitialized: true })
                {
                    continue;
                }

                int flushed = await _offlineQueue.FlushAsync(_firebaseBridge, stoppingToken).ConfigureAwait(false);
                if (flushed > 0)
                {
                    _logger.LogInformation("Flushed {Count} queued offline log entries to Firestore.", flushed);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task RunNetworkTimeSyncLoopAsync(CancellationToken stoppingToken)
    {
        await SyncNetworkTimeAndCheckTamperAsync(stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(NetworkTimeSyncInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                await SyncNetworkTimeAndCheckTamperAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task SyncNetworkTimeAndCheckTamperAsync(CancellationToken stoppingToken)
    {
        bool synced = await NetworkTimeService.Instance.SyncAsync(stoppingToken).ConfigureAwait(false);
        if (!synced || stoppingToken.IsCancellationRequested)
        {
            return;
        }

        if (!NetworkTimeService.Instance.IsClockTampered)
        {
            return;
        }

        DateTime trustedNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        if (trustedNow - _lastClockTamperAlertUtc < ClockTamperAlertCooldown)
        {
            return;
        }

        _lastClockTamperAlertUtc = trustedNow;
        int offsetMinutes = NetworkTimeService.Instance.OffsetMinutes;
        string alertMessage = $"Phát hiện đồng hồ hệ thống bị chỉnh lệch {Math.Abs(offsetMinutes)} phút";
        string pushTitle = $"⚠️ [{_localConfig?.DeviceName ?? Environment.MachineName}] Cảnh báo chỉnh giờ hệ thống";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = _localConfig?.DeviceId ?? string.Empty,
            ["deviceName"] = _localConfig?.DeviceName ?? Environment.MachineName,
            ["category"] = KidGuardConstants.SecurityAlertCategory,
            ["offsetMinutes"] = offsetMinutes.ToString()
        };

        bool writtenDirectly = false;
        if (_blockedLogService is not null)
        {
            writtenDirectly = await _blockedLogService.RecordSecurityAlertAsync(
                alertMessage,
                KidGuardConstants.SecurityAlertCategory,
                stoppingToken,
                pushTitle,
                alertMessage,
                pushData).ConfigureAwait(false);
        }

        if (writtenDirectly && _firebaseBridge is { IsInitialized: true })
        {
            try
            {
                await _firebaseBridge.SendPushNotificationAsync(
                    pushTitle,
                    alertMessage,
                    pushData,
                    stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Failed to send clock tamper push notification.");
            }
        }
    }

    private async Task RunBlocklistRefreshLoopAsync(CancellationToken stoppingToken)
    {
        if (_blocklistManager is null || _firebaseBridge is null)
        {
            return;
        }

        await _blocklistManager.RefreshSourcesAsync(
            _firebaseBridge.CurrentConfig.BlocklistSources,
            forceDownload: false,
            stoppingToken).ConfigureAwait(false);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await _blocklistManager.RefreshSourcesAsync(
                    _firebaseBridge.CurrentConfig.BlocklistSources,
                    forceDownload: true,
                    stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private bool IsProtectionUnlocked()
    {
        _tamperProtection?.EnforceLockIfExpired();
        return _watchdogPausedForMaintenance
            || ProtectionUnlockTokenManager.IsProtectionUnlocked(_localConfig?.DeviceId, out _);
    }

    private async Task RunTrayWatchdogLoopAsync(CancellationToken stoppingToken)
    {
        var monitor = new TrayWatchdogMonitor(
            new UserSessionTrayLauncher(
                logInfo: msg => _logger.LogWarning("{Message}", msg),
                logDebug: msg => _logger.LogDebug("{Message}", msg)),
            isSuppressed: () => _isServiceStopping || IsProtectionUnlocked(),
            onTrayKilledAlert: () => _ = HandleTrayKilledAlertAsync(stoppingToken));

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(4));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                monitor.Tick();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task HandleTrayKilledAlertAsync(CancellationToken stoppingToken)
    {
        try
        {
            _bypassEventLogger?.TryLog(
                _firebaseBridge?.CurrentConfig.ExperimentalAuditOnlyMode ?? false,
                "tray_killed",
                "KidGuard.Tray.exe was terminated and automatically relaunched by KidGuardService.",
                severity: "warn");

            const string pushTitle = "⚠️ Cảnh báo tắt ứng dụng bảo vệ";
            const string alertMessage = "KidGuard Tray vừa bị đóng đột ngột và đã tự động mở lại.";
            var pushData = new Dictionary<string, string>
            {
                ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
                ["deviceId"] = _localConfig?.DeviceId ?? string.Empty,
                ["deviceName"] = _localConfig?.DeviceName ?? Environment.MachineName,
                ["category"] = KidGuardConstants.SecurityAlertCategory
            };

            bool writtenDirectly = false;
            if (_blockedLogService is not null)
            {
                writtenDirectly = await _blockedLogService.RecordSecurityAlertAsync(
                    alertMessage,
                    KidGuardConstants.SecurityAlertCategory,
                    stoppingToken,
                    pushTitle,
                    alertMessage,
                    pushData).ConfigureAwait(false);
            }

            if (writtenDirectly && _firebaseBridge is { IsInitialized: true })
            {
                await _firebaseBridge.SendPushNotificationAsync(
                    pushTitle,
                    alertMessage,
                    pushData,
                    stoppingToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Failed to report tray_killed alert.");
        }
    }

    private async Task RunUninstallerShieldLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(UninstallerShieldPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested || IsProtectionUnlocked())
                {
                    continue;
                }

                IReadOnlyList<string> killed = UninstallerShield.ScanAndKillUninstallers(_logger);
                if (killed.Count == 0 || stoppingToken.IsCancellationRequested)
                {
                    continue;
                }

                DateTime nowUtc = DateTime.UtcNow;
                if (nowUtc - _lastUninstallerAlertUtc >= UninstallerAlertCooldown)
                {
                    _lastUninstallerAlertUtc = nowUtc;
                    await ReportUninstallerBlockedAsync(killed, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task ReportUninstallerBlockedAsync(
        IReadOnlyList<string> processNames,
        CancellationToken stoppingToken)
    {
        string joinedNames = string.Join(", ", processNames.Distinct(StringComparer.OrdinalIgnoreCase));
        string alertMessage = $"Đã chặn công cụ gỡ cài đặt: {joinedNames}";
        string deviceName = _localConfig?.DeviceName ?? Environment.MachineName;
        string deviceId = _localConfig?.DeviceId ?? string.Empty;
        string pushTitle = $"⚠️ [{deviceName}] Cảnh báo can thiệp hệ thống";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
            ["category"] = KidGuardConstants.SecurityAlertCategory,
            ["processNames"] = joinedNames
        };

        bool writtenDirectly = false;
        if (_blockedLogService is not null)
        {
            writtenDirectly = await _blockedLogService.RecordSecurityAlertAsync(
                alertMessage,
                KidGuardConstants.SecurityAlertCategory,
                stoppingToken,
                pushTitle,
                alertMessage,
                pushData).ConfigureAwait(false);
        }

        if (!writtenDirectly || _firebaseBridge is not { IsInitialized: true })
        {
            return;
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                pushTitle,
                alertMessage,
                pushData,
                stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to send uninstaller shield push notification.");
        }
    }

    private async Task RunVpnShieldLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(VpnShieldPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested
                    || IsProtectionUnlocked()
                    || _isParentMode
                    || !(_firebaseBridge?.CurrentConfig.BlockVpnAndProxy ?? true))
                {
                    continue;
                }

                IReadOnlyList<string> killed = VpnShield.ScanAndKillVpnProcesses(_logger);
                if (killed.Count == 0 || stoppingToken.IsCancellationRequested)
                {
                    continue;
                }

                DateTime nowUtc = DateTime.UtcNow;
                foreach (string processName in killed.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (_vpnAlertCooldownByProcess.TryGetValue(processName, out DateTime lastAlertUtc)
                        && nowUtc - lastAlertUtc < VpnAlertCooldown)
                    {
                        continue;
                    }

                    _vpnAlertCooldownByProcess[processName] = nowUtc;
                    await ReportVpnBlockedAsync(processName, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task ReportVpnBlockedAsync(
        string processName,
        CancellationToken stoppingToken)
    {
        string alertMessage = $"Đã chặn phần mềm VPN/Proxy: {processName}";
        string deviceName = _localConfig?.DeviceName ?? Environment.MachineName;
        string deviceId = _localConfig?.DeviceId ?? string.Empty;
        string pushTitle = $"⚠️ [{deviceName}] Cảnh báo VPN/Proxy";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
            ["category"] = KidGuardConstants.VpnAlertCategory,
            ["processName"] = processName
        };

        await ReportSecurityAlertWithPushAsync(
            alertMessage,
            KidGuardConstants.VpnAlertCategory,
            pushTitle,
            pushData,
            $"VPN shield ({processName})",
            stoppingToken).ConfigureAwait(false);
    }

    private async Task RunExtraBrowserShieldLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ExtraBrowserShieldPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested
                    || IsProtectionUnlocked()
                    || _isParentMode
                    || !(_firebaseBridge?.CurrentConfig.BlockExtraBrowsers ?? true))
                {
                    continue;
                }

                IReadOnlyList<string> killed = ExtraBrowserShield.ScanAndKillExtraBrowsers(_logger);
                if (killed.Count == 0 || stoppingToken.IsCancellationRequested)
                {
                    continue;
                }

                DateTime nowUtc = DateTime.UtcNow;
                foreach (string processName in killed.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (_extraBrowserAlertCooldownByProcess.TryGetValue(processName, out DateTime lastAlertUtc)
                        && nowUtc - lastAlertUtc < ExtraBrowserAlertCooldown)
                    {
                        continue;
                    }

                    _extraBrowserAlertCooldownByProcess[processName] = nowUtc;
                    await ReportExtraBrowserBlockedAsync(processName, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task ReportExtraBrowserBlockedAsync(
        string processName,
        CancellationToken stoppingToken)
    {
        string alertMessage = $"Đã chặn trình duyệt VPN: {processName}";
        string deviceName = _localConfig?.DeviceName ?? Environment.MachineName;
        string deviceId = _localConfig?.DeviceId ?? string.Empty;
        string pushTitle = $"⚠️ [{deviceName}] Cảnh báo trình duyệt VPN";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
            ["category"] = KidGuardConstants.SecurityAlertCategory,
            ["processName"] = processName
        };

        _firebaseProxyPipeServer?.EnqueueTrayNotification(
            "KidGuard đã chặn trình duyệt không hỗ trợ",
            $"Trình duyệt '{processName}' có tích hợp VPN đã bị đóng để bảo vệ kết nối an toàn.");

        await ReportSecurityAlertWithPushAsync(
            alertMessage,
            KidGuardConstants.SecurityAlertCategory,
            pushTitle,
            pushData,
            $"ExtraBrowserShield ({processName})",
            stoppingToken).ConfigureAwait(false);
    }

    private async Task RunDownloadGuardLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(DownloadGuardPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested
                    || IsProtectionUnlocked()
                    || _isParentMode
                    || !(_firebaseBridge?.CurrentConfig.BlockUntrustedDownloadsExe ?? true))
                {
                    continue;
                }

                DateTime trustedUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
                IReadOnlyList<BlockedDownloadProcess> blocked = DownloadGuard.ScanAndKillUntrustedDownloads(
                    _logger,
                    sha256 => _downloadApprovalManager?.IsSha256Approved(sha256, trustedUtc) == true);
                if (blocked.Count == 0 || stoppingToken.IsCancellationRequested)
                {
                    continue;
                }

                DateTime nowUtc = DateTime.UtcNow;
                foreach (BlockedDownloadProcess item in blocked.DistinctBy(x => x.NormalizedPath, StringComparer.OrdinalIgnoreCase))
                {
                    if (_downloadGuardCooldownByPath.TryGetValue(item.NormalizedPath, out DateTime lastAlertUtc)
                        && nowUtc - lastAlertUtc < DownloadGuardAlertCooldown)
                    {
                        continue;
                    }

                    _downloadGuardCooldownByPath[item.NormalizedPath] = nowUtc;
                    await ReportDownloadBlockedAsync(item, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task ReportDownloadBlockedAsync(
        BlockedDownloadProcess item,
        CancellationToken stoppingToken)
    {
        string fileName = item.FileName;
        string normalizedPath = item.NormalizedPath;
        string sourceLabel = string.IsNullOrWhiteSpace(item.SourceLabel) ? "Downloads/USB" : item.SourceLabel;
        string alertMessage = $"Đã chặn file lạ từ {sourceLabel}: {fileName}";
        string deviceName = _localConfig?.DeviceName ?? Environment.MachineName;
        string deviceId = _localConfig?.DeviceId ?? string.Empty;
        string pushTitle = $"🛡️ [{deviceName}] Chặn file cài đặt / thực thi lạ";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
            ["category"] = KidGuardConstants.SecurityAlertCategory,
            ["fileName"] = fileName,
            ["filePath"] = normalizedPath,
            ["fileSha256"] = item.FileSha256 ?? string.Empty,
            ["sourceLabel"] = sourceLabel
        };

        _firebaseProxyPipeServer?.EnqueueTrayNotification(new TrayNotificationDto
        {
            Title = "KidGuard đã chặn tệp thực thi không tin cậy",
            Body = $"Tệp '{fileName}' chạy từ {sourceLabel} đã bị chặn vì lý do an toàn.",
            Kind = "DOWNLOAD_BLOCKED",
            Target = fileName,
            FileSha256 = string.IsNullOrWhiteSpace(item.FileSha256) ? null : item.FileSha256,
            SourceLabel = sourceLabel
        });

        await ReportSecurityAlertWithPushAsync(
            alertMessage,
            KidGuardConstants.SecurityAlertCategory,
            pushTitle,
            pushData,
            $"DownloadGuard ({fileName})",
            stoppingToken).ConfigureAwait(false);
    }

    private async Task ReportSecurityAlertWithPushAsync(
        string alertMessage,
        string category,
        string pushTitle,
        Dictionary<string, string> pushData,
        string logContext,
        CancellationToken stoppingToken)
    {
        bool writtenDirectly = false;
        if (_blockedLogService is not null)
        {
            writtenDirectly = await _blockedLogService.RecordSecurityAlertAsync(
                alertMessage,
                category,
                stoppingToken,
                pushTitle,
                alertMessage,
                pushData).ConfigureAwait(false);
        }

        if (!writtenDirectly || _firebaseBridge is not { IsInitialized: true })
        {
            return;
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                pushTitle,
                alertMessage,
                pushData,
                stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to send push notification for {Context}.", logContext);
        }
    }

    private async Task RunDnsTamperWatchdogLoopAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(DnsTamperPollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested || _dnsServer is not { IsRunning: true })
                {
                    continue;
                }

                if (!_deviceFocusListenerAttached)
                {
                    AttachDeviceFocusListenerIfLinked(stoppingToken);
                }

                if (IsProtectionUnlocked())
                {
                    continue;
                }

                IReadOnlyList<string> tamperedAdapters = NetworkDnsManager.CheckAndRestoreTamperedIPv4Dns(_logger);
                if (tamperedAdapters.Count == 0 || stoppingToken.IsCancellationRequested)
                {
                    continue;
                }

                BrowserPolicyManager.DisableBrowserDoH(_logger);

                DateTime nowUtc = DateTime.UtcNow;
                if (nowUtc - _lastDnsTamperAlertUtc >= DnsTamperAlertCooldown)
                {
                    _lastDnsTamperAlertUtc = nowUtc;
                    await ReportDnsTamperAlertAsync(tamperedAdapters, stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private async Task ReportDnsTamperAlertAsync(
        IReadOnlyList<string> tamperedAdapters,
        CancellationToken stoppingToken)
    {
        string deviceName = _localConfig?.DeviceName ?? Environment.MachineName;
        string deviceId = _localConfig?.DeviceId ?? string.Empty;
        string pushTitle = $"⚠️ [{deviceName}] Cảnh báo can thiệp hệ thống";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
            ["category"] = KidGuardConstants.SecurityAlertCategory,
            ["adapters"] = string.Join(", ", tamperedAdapters)
        };

        bool writtenDirectly = false;
        if (_blockedLogService is not null)
        {
            writtenDirectly = await _blockedLogService.RecordSecurityAlertAsync(
                DnsTamperAlertMessage,
                KidGuardConstants.SecurityAlertCategory,
                stoppingToken,
                pushTitle,
                DnsTamperAlertMessage,
                pushData).ConfigureAwait(false);
        }

        if (!writtenDirectly || _firebaseBridge is not { IsInitialized: true })
        {
            return;
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                pushTitle,
                DnsTamperAlertMessage,
                pushData,
                stoppingToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to send DNS tamper push notification.");
        }
    }

    private async Task RunAutoUpdateLoopAsync(CancellationToken stoppingToken)
    {
        if (_autoUpdateService is null)
        {
            return;
        }

        try
        {
            await Task.Delay(AutoUpdateInitialDelay, stoppingToken).ConfigureAwait(false);

            if (!stoppingToken.IsCancellationRequested && ShouldRunPublicOtaUpdate())
            {
                await _autoUpdateService.CheckAndApplyUpdateIfAvailableAsync(stoppingToken).ConfigureAwait(false);
            }

            using var timer = new PeriodicTimer(AutoUpdateInterval);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    break;
                }

                if (ShouldRunPublicOtaUpdate())
                {
                    await _autoUpdateService.CheckAndApplyUpdateIfAvailableAsync(stoppingToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }
    }

    private bool ShouldRunPublicOtaUpdate()
    {
        if (KidGuardConstants.IsInternalOnlyBuild)
        {
            return false;
        }

        if (!(_firebaseBridge?.CurrentConfig.AutoUpdatePc ?? true))
        {
            return false;
        }

        // Do not overwrite internal self-hosted installations (with embedded firebase-admin.json)
        // using public GitHub Release installers.
        if (!(_firebaseBridge?.IsCloudSharedMode ?? false))
        {
            string keyPath = !string.IsNullOrWhiteSpace(_localConfig?.FirebaseCredentialPath)
                ? _localConfig.FirebaseCredentialPath
                : KidGuardConstants.DefaultFirebaseCredentialPath;
            if (File.Exists(keyPath))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsStudyExamAiBlockActiveNow()
    {
#if KIDGUARD_INTERNAL_ONLY
        return GetKidStudyEffectivePolicyNow().BlockExternalAi;
#else
        return false;
#endif
    }

    private StudyProtectionSnapshotDto? BuildStudyProtectionSnapshot()
    {
#if KIDGUARD_INTERNAL_ONLY
        KidStudyEffectivePolicy policy = GetKidStudyEffectivePolicyNow();
        KidStudyProcessSnapshot procSnap = Volatile.Read(ref _lastKidStudyProcessSnapshot);
        return new StudyProtectionSnapshotDto
        {
            AiBlockActive = policy.BlockExternalAi,
            SessionState = KidStudySessionManager.ToProtocolStateName(policy.EffectiveState),
            InternalAiDecision = policy.InternalAiDecision,
            ConnectionUnstable = policy.ConnectionUnstable,
            VerifiedBackendActive = procSnap.HasVerifiedKidStudyBackend,
            VerifiedWindowsSessionId = procSnap.ActiveWindowsSessionId,
            VerifiedBackendPids = procSnap.VerifiedProcessIds.Count > 0
                ? [.. procSnap.VerifiedProcessIds]
                : null
        };
#else
        return null;
#endif
    }

#if KIDGUARD_INTERNAL_ONLY
    private KidStudyEffectivePolicy GetKidStudyEffectivePolicyNow()
    {
        KidStudySessionManager? mgr = _kidStudySessionManager;
        return mgr is not null
            ? mgr.GetEffectivePolicy(DateTime.UtcNow)
            : new KidStudyEffectivePolicy(
                KidStudySessionState.Inactive,
                false,
                KidStudyInternalAiPolicy.DefaultParentPolicy,
                "DEFAULT",
                false,
                0,
                null,
                false,
                "NOT_INITIALIZED");
    }

    private void ReconcileKidStudySessions(DateTime utcNow)
    {
        if (_kidStudySessionManager is null || _kidStudyProcessProbe is null)
        {
            return;
        }

        KidStudyProcessSnapshot probe = _kidStudyProcessProbe.Probe();
        Volatile.Write(ref _lastKidStudyProcessSnapshot, probe);

        KidStudySessionUpdateResult result = _kidStudySessionManager.Reconcile(utcNow, probe);
        HandleKidStudyTransitionNotifications(result);
    }

    private KidStudySessionUpdateResult HandleStudySessionEvent(KidStudySessionEvent ev)
    {
        KidStudySessionManager mgr = _kidStudySessionManager ??= new KidStudySessionManager();
        if (_kidStudyProcessProbe is not null)
        {
            Volatile.Write(ref _lastKidStudyProcessSnapshot, _kidStudyProcessProbe.Probe());
        }

        KidStudySessionUpdateResult result = mgr.ApplyEvent(ev, DateTime.UtcNow);
        HandleKidStudyTransitionNotifications(result);
        if (result.TransitionedProtectionOn || result.TransitionedProtectionOff)
        {
            ApplyEffectiveProtectionPolicies(flushDnsOnTransition: true);
        }

        return result;
    }

    private void HandleKidStudyTransitionNotifications(KidStudySessionUpdateResult result)
    {
        if (result.TransitionedProtectionOn)
        {
            _logger.LogInformation(
                "KidStudy protection activated (State={State}, Reason={Reason}, Sessions={Count}).",
                KidStudySessionManager.ToProtocolStateName(result.Policy.EffectiveState),
                result.ReasonCode,
                result.Policy.ActiveSessionCount);
            _firebaseProxyPipeServer?.EnqueueTrayNotification(new TrayNotificationDto
            {
                Kind = "INFO",
                Title = "📝 Phiên học KidStudy",
                Body = "KidStudy đang hoạt động. Các trợ lý AI bên ngoài đang được hạn chế."
            });
        }
        else if (result.TransitionedProtectionOff)
        {
            _logger.LogInformation(
                "KidStudy protection deactivated (Reason={Reason}); parent base policy restored.",
                result.ReasonCode);
            _firebaseProxyPipeServer?.EnqueueTrayNotification(new TrayNotificationDto
            {
                Kind = "INFO",
                Title = "✅ Kết thúc phiên học",
                Body = "Đã kết thúc phiên học KidStudy."
            });
        }
    }

    private async Task<StudyRewardDecision> HandleStudyCompletedAsync(
        StudyCompletionPayload payload,
        string? targetSessionOrRun,
        int protocolVersion,
        int callerPid,
        CancellationToken cancellationToken)
    {
        // Close ONLY the matching completed session/run — NEVER weaken another concurrent active exam session (KG-AI-08)
        if (_kidStudySessionManager is not null)
        {
            var closeEvent = new KidStudySessionEvent(
                ProtocolVersion: protocolVersion,
                SessionId: targetSessionOrRun ?? string.Empty,
                RunId: targetSessionOrRun,
                RequestedState: KidStudySessionState.Inactive,
                SequenceNumber: 0,
                EventId: null,
                IsHeartbeat: false,
                IsExplicitEnd: true,
                IsCompletionEvent: true,
                CallerProcessId: callerPid,
                CallerWindowsSessionId: -1,
                IsParentVerifiedOnService: _isParentMode || IsProtectionUnlocked());
            KidStudySessionUpdateResult closeRes = _kidStudySessionManager.ApplyEvent(closeEvent, DateTime.UtcNow);
            HandleKidStudyTransitionNotifications(closeRes);
            if (closeRes.TransitionedProtectionOff)
            {
                ApplyEffectiveProtectionPolicies(flushDnsOnTransition: true);
            }
        }

        StudyRewardLedger ledger = _studyRewardLedger ??= new StudyRewardLedger(
            KidGuardConstants.StudyRewardsPath,
            TotpSecretStore.TryApplyLockedFileAcl);

        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedUtcNow().ToLocalTime();
        StudyRewardDecision decision = ledger.EvaluateAndRecord(payload, trustedLocalNow);

        if (decision.GrantedMinutes > 0)
        {
            string subjectName = payload.Subject == StudyRewardLedger.SubjectVietnamese ? "Tiếng Việt" : "Toán";
            _firebaseProxyPipeServer?.EnqueueTrayNotification(new TrayNotificationDto
            {
                Kind = "STUDY_REWARD_GRANTED",
                Target = decision.GrantedMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                SourceLabel = payload.Label,
                Title = $"🎓 Thưởng +{decision.GrantedMinutes} phút từ KidStudy!",
                Body = $"Chúc mừng con đạt 10/10 môn {subjectName}! Đã cộng +{decision.GrantedMinutes} phút (hôm nay: {decision.MathGrantedToday}/{StudyRewardLedger.DefaultMaxMathPerDay} Toán, {decision.VietnameseGrantedToday}/{StudyRewardLedger.DefaultMaxVietnamesePerDay} TV)."
            });
        }

        if (_firebaseBridge is { IsInitialized: true } && _localConfig is not null)
        {
            string deviceName = string.IsNullOrWhiteSpace(_localConfig.DeviceName)
                ? Environment.MachineName
                : _localConfig.DeviceName;
            (string pushTitle, string pushBody) = StudyRewardLedger.FormatParentNotification(
                deviceName,
                payload,
                decision);

            var pushData = new Dictionary<string, string>
            {
                ["type"] = KidGuardConstants.NotificationTypeStudyReport,
                ["deviceId"] = _localConfig.DeviceId ?? string.Empty,
                ["subject"] = payload.Subject.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["rewardMinutes"] = decision.GrantedMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
            if (payload.Score.HasValue)
            {
                pushData["score"] = payload.Score.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }

            try
            {
                await _firebaseBridge.SendPushNotificationAsync(
                    pushTitle,
                    pushBody,
                    pushData,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogDebug(ex, "Failed to push KidStudy report notification.");
            }
        }

        return decision;
    }
#endif

    private static string BuildSourceSignature(IEnumerable<BlocklistSource> sources)
    {
        return string.Join("|", sources.Select(s => $"{s.Category}:{s.Url}"));
    }
}
