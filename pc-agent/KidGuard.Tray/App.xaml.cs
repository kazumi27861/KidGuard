using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using KidGuard.Tray.Services;
using KidGuard.Tray.Windows;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace KidGuard.Tray;

/// <summary>
/// Hidden WPF tray application managing activity tracking, alert dialogs, FCM alerts, device linking, and 2-way Firestore commands.
/// </summary>
public partial class App : System.Windows.Application
{
    private readonly SemaphoreSlim _firestoreSyncGate = new(1, 1);
    private readonly SemaphoreSlim _unlinkGate = new(1, 1);
    private readonly SemaphoreSlim _weeklyDigestGate = new(1, 1);
    private readonly SemaphoreSlim _monitoringGate = new(1, 1);
    private readonly object _tamperCsvLock = new();

    private Mutex? _singleInstanceMutex;
    private bool _mutexOwned;
    private WinForms.NotifyIcon? _notifyIcon;
    private WinForms.ToolStripMenuItem? _linkMenuItem;
    private WinForms.ToolStripMenuItem? _requestWebApprovalMenuItem;
    private WinForms.ToolStripMenuItem? _startupMenuItem;
    private WinForms.ToolStripMenuItem? _parentModeMenuItem;
    private WinForms.ToolStripMenuItem? _disableParentModeMenuItem;
    private WinForms.ToolStripMenuItem? _protectionMenuItem;
    private WinForms.ToolStripMenuItem? _uninstallMenuItem;
    private Drawing.Icon? _trayIcon;
    private TrayIconFactory? _trayIconFactory;
    private TrayVisualState? _lastTrayVisualState;
    private DateTime _lastTrayToggleUtc = DateTime.MinValue;

    private LocalConfig _localConfig = null!;
    private FirebaseBridge? _firebaseBridge;
    private OfflineQueueService? _offlineQueueService;
    private BlockedAccessRecorder? _tabBlockedRecorder;
    private DailyStatsManager? _dailyStatsManager;
    private ActivityMonitor? _activityMonitor;
    private DeviceStatus? _latestDeviceStatus;
    private StatusWindow? _statusWindow;
    private QrPairingWindow? _qrPairingWindow;
    private AlertWindow? _alertWindow;
    private LoginWindow? _activeLoginWindow;
    private DownloadApprovalWindow? _downloadApprovalWindow;
    private DateTime _lastServiceApprovalNotificationUtc = DateTime.MinValue;
    private string? _lastServiceApprovalNotificationTarget;

    private DispatcherTimer? _shutdownCountdownTimer;
    private DispatcherTimer? _fastCommandPollTimer;
    private DispatcherTimer? _curfewCheckTimer;
    private DispatcherTimer? _offlineQueueFlushTimer;
    private DispatcherTimer? _networkTimeSyncTimer;
    private DispatcherTimer? _eyeCareTimer;
    private DispatcherTimer? _weeklyDigestTimer;
    private int _isFastPolling;
    private int _isFlushingOfflineQueue;

    private DateTime? _extraTimeCooldownUntilUtc;
    private DateTime _curfewBypassUntilLocal = DateTime.MinValue;
    private bool _curfewShutdownTriggeredForPeriod;
    private string? _parentLockMessage;
    private string? _lastDisplayedLockMessage;
    private string _lastKnownDeviceName = string.Empty;
    private bool _isFocusModeCurrentlyActive;
    private DateTime? _lastAnnouncedFocusUntilUtc;
    private bool _lastAutoFocusScheduleActive;
    private bool _lastAllowEducationalYoutubeInFocus;
    private DateTime? _parentModeUntilUtc;
    private bool _isParentModeCurrentlyActive;
    private DateTime? _lastAnnouncedParentUntilUtc;
    private int _eyeCareContinuousSeconds;
    private volatile bool _isSessionLocked;
    private bool _hasPendingExtraTimeRequest;
    private bool _isShutdownCountdownActive;
    private int _shutdownRemainingSeconds;
    private bool _activeParentMessageRequireClose;
    private bool _requireCloseSawEntertainmentOpen;
    private string _connectionStatus = "Đang kết nối Firebase...";
    private bool _isAutoStart;
    private CancellationTokenSource? _startupCts;
    private bool _isProtectionUnlocked;
    private DateTime _protectionUnlockedUntilUtc = DateTime.MinValue;
    private bool _isMonitoringStarted;
    private CloudAuthState? _lastAuthState;
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        try
        {
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        }
        catch
        {
            // Ignore if current directory cannot be updated
        }

        RegisterGlobalExceptionHandlers();
        base.OnStartup(e);

        _isAutoStart = e.Args.Any(arg => string.Equals(arg, "--autostart", StringComparison.OrdinalIgnoreCase));

        _singleInstanceMutex = new Mutex(true, KidGuardConstants.TrayMutexName, out bool createdNew);
        if (!createdNew)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown(0);
            return;
        }

        _mutexOwned = true;
        try
        {
            _localConfig = LocalConfigManager.LoadOrCreate();
        }
        catch (Exception ex)
        {
            LogStartupError("LocalConfigManager.LoadOrCreate", ex);
            _localConfig = new LocalConfig
            {
                DeviceId = HardwareIdProvider.GenerateHardwareDeviceId(),
                DeviceName = Environment.MachineName,
                FirebaseCredentialPath = KidGuardConstants.DefaultFirebaseCredentialPath,
                AutoStartWithWindows = true
            };
        }

        _lastKnownDeviceName = _localConfig.DeviceName;
        WindowsStartupManager.EnsureEnabledOnFirstRunIfUnset(_localConfig);

        _firebaseBridge = new FirebaseBridge(_localConfig, useServicePipeProxy: true);
        _firebaseBridge.DeviceDeletedRemotely += OnDeviceDeletedRemotely;
        _firebaseBridge.DetailedServiceNotificationReceived += OnDetailedServiceNotificationReceived;
#if KIDGUARD_INTERNAL_ONLY
        _firebaseBridge.StudyExamAiBlockStateChanged += OnStudyExamAiBlockStateChanged;
        _firebaseBridge.StudyProtectionSnapshotUpdated += OnStudyProtectionSnapshotUpdated;
#endif
        _firebaseBridge.GlobalConfigChanged += OnGlobalConfigUpdated;

        _dailyStatsManager = new DailyStatsManager(
            durableStore: new DurableDailyHistoryStore(
                _localConfig.DeviceId,
                _localConfig.CloudFamilyUid),
            protectedWriter: (record, legacyJson, isReset) =>
                _firebaseBridge?.PersistProtectedHistoryViaService(record, legacyJson, isReset) ?? false);
        _dailyStatsManager.DateRolledOver += OnDailyStatsDateRolledOver;
        StartGracefulFlushWatcher();
        SystemEvents.SessionEnding += OnSystemSessionEnding;
        _offlineQueueService = new OfflineQueueService(KidGuardConstants.OfflineQueueTrayPath);
        _tabBlockedRecorder = new BlockedAccessRecorder(
            _localConfig,
            _firebaseBridge,
            TimeSpan.FromSeconds(ActivityMonitor.TitleShieldCooldownSeconds),
            offlineQueue: _offlineQueueService);

        // Step A: Show Tray icon immediately before any network/Firestore operation
        InitializeNotifyIcon();
        UpdateLinkMenuVisibility();

        SystemEvents.SessionSwitch += OnSystemSessionSwitch;
        RestorePersistedRuntimeStateOnStartup();

        InitializeTimers();
        _offlineQueueFlushTimer?.Start();
        _networkTimeSyncTimer?.Start();
        _eyeCareTimer?.Start();
        _weeklyDigestTimer?.Start();

        if (_localConfig.IsDeviceLinked && !string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            InitializeActivityMonitor();
            UpdateDefaultTrayTooltip();
        }
        else
        {
            _connectionStatus = "Chưa liên kết thiết bị";
            UpdateTrayTooltip("KidGuard - Chưa liên kết");
        }

        // Step B: Move all network/Firestore startup checks onto background tasks with 5s retry
        _startupCts = new CancellationTokenSource();
        CancellationToken startupToken = _startupCts.Token;
        _ = Task.Run(() => SyncNetworkTimeAsync(), startupToken);
        _ = Task.Run(() => InitializeFirebaseWithRetryAsync(startupToken), startupToken);
        _ = Task.Run(() => CheckForUpdatesSilentlyOnStartupAsync(), startupToken);
    }

    private void RegisterGlobalExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            LogStartupError("AppDomain.UnhandledException", args.ExceptionObject as Exception, args.ExceptionObject?.ToString());
        };

        DispatcherUnhandledException += (_, args) =>
        {
            LogStartupError("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogStartupError("TaskScheduler.UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
    }

    private static void LogStartupError(string source, Exception? ex, string? detail = null)
    {
        try
        {
            string message = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex?.ToString() ?? detail ?? "Unknown error"}{Environment.NewLine}";
            string primaryPath = KidGuardConstants.TrayStartupLogPath;
            try
            {
                string? dir = Path.GetDirectoryName(primaryPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.AppendAllText(primaryPath, message, Encoding.UTF8);
                return;
            }
            catch
            {
                // Fallback to per-user LocalAppData if ProgramData is not writable
            }

            string fallbackDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KidGuard");
            Directory.CreateDirectory(fallbackDir);
            File.AppendAllText(Path.Combine(fallbackDir, "tray_startup.log"), message, Encoding.UTF8);
        }
        catch
        {
            // Logging must never crash the tray application
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupResources();
        base.OnExit(e);
    }

    private void InitializeTimers()
    {
        _shutdownCountdownTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _shutdownCountdownTimer.Tick += ShutdownCountdownTimer_Tick;

        _fastCommandPollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2.5)
        };
        _fastCommandPollTimer.Tick += (_, _) => _ = FastCommandPollTickAsync();

        _curfewCheckTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _curfewCheckTimer.Tick += (_, _) =>
        {
            EvaluateParentModeState(_latestDeviceStatus, syncFromRemote: false);
            EvaluateFocusModeState(_latestDeviceStatus);
            EvaluateDeviceLockAndCurfewOnUiThread();
        };

        _offlineQueueFlushTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _offlineQueueFlushTimer.Tick += (_, _) => _ = FlushOfflineQueueTickAsync();

        _networkTimeSyncTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(15)
        };
        _networkTimeSyncTimer.Tick += (_, _) => _ = SyncNetworkTimeAsync();

        _eyeCareTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10)
        };
        _eyeCareTimer.Tick += (_, _) => EyeCareTimer_Tick();

        _weeklyDigestTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(10)
        };
        _weeklyDigestTimer.Tick += (_, _) => _ = EvaluateWeeklyDigestTickAsync();
    }

    private void InitializeNotifyIcon()
    {
        _trayIconFactory = new TrayIconFactory();
        _lastTrayVisualState = TrayVisualState.OfflineOrUnlinked;
        _trayIcon = _trayIconFactory.GetIcon(TrayVisualState.OfflineOrUnlinked);

        var contextMenu = new WinForms.ContextMenuStrip();

        // 1. Mở KidGuard
        var openItem = new WinForms.ToolStripMenuItem("Mở KidGuard");
        openItem.Click += (_, _) => Dispatcher.Invoke(() => ShowStatusWindow(toggleIfVisible: false));

        // 2. Gửi yêu cầu
        _requestWebApprovalMenuItem = new WinForms.ToolStripMenuItem("Gửi yêu cầu");
        _requestWebApprovalMenuItem.Click += (_, _) => Dispatcher.Invoke(() => _ = RequestRecentBlockedWebApprovalAsync());

        // 3. Chế độ bố mẹ (inactive: 30/60/120 phút; active: remaining + Kết thúc)
        _parentModeMenuItem = new WinForms.ToolStripMenuItem("Chế độ bố mẹ");
        var parentMode30Item = new WinForms.ToolStripMenuItem("30 phút");
        parentMode30Item.Click += (_, _) => Dispatcher.Invoke(() => EnableParentModeFromTrayWithPin(30));
        var parentMode60Item = new WinForms.ToolStripMenuItem("60 phút");
        parentMode60Item.Click += (_, _) => Dispatcher.Invoke(() => EnableParentModeFromTrayWithPin(60));
        var parentMode120Item = new WinForms.ToolStripMenuItem("120 phút");
        parentMode120Item.Click += (_, _) => Dispatcher.Invoke(() => EnableParentModeFromTrayWithPin(120));
        _parentModeMenuItem.DropDownItems.Add(parentMode30Item);
        _parentModeMenuItem.DropDownItems.Add(parentMode60Item);
        _parentModeMenuItem.DropDownItems.Add(parentMode120Item);

        _disableParentModeMenuItem = new WinForms.ToolStripMenuItem("Chế độ bố mẹ (Đang bật)")
        {
            Visible = false
        };
        var endParentModeItem = new WinForms.ToolStripMenuItem("Kết thúc chế độ bố mẹ");
        endParentModeItem.Click += (_, _) => Dispatcher.Invoke(DisableParentModeFromTray);
        _disableParentModeMenuItem.DropDownItems.Add(endParentModeItem);

        // 4. Quản lý phụ huynh >
        var parentManageMenu = new WinForms.ToolStripMenuItem("Quản lý phụ huynh");

        _linkMenuItem = new WinForms.ToolStripMenuItem("Liên kết tài khoản")
        {
            Visible = true
        };
        _linkMenuItem.Click += (_, _) => Dispatcher.Invoke(() => _ = ShowLoginWindowFromUserActionAsync());

        var qrPairingItem = new WinForms.ToolStripMenuItem("Tạo mã QR ghép đôi");
        qrPairingItem.Click += (_, _) => Dispatcher.Invoke(ShowQrPairingWindow);

        _startupMenuItem = new WinForms.ToolStripMenuItem("Khởi động cùng Windows")
        {
            Checked = WindowsStartupManager.IsEnabled()
        };
        _startupMenuItem.Click += (_, _) => Dispatcher.Invoke(ToggleAutoStartup);

        var diagnosticsItem = new WinForms.ToolStripMenuItem("Chẩn đoán hệ thống");
        diagnosticsItem.Click += (_, _) => Dispatcher.Invoke(() => ShowStatusWindow(toggleIfVisible: false));

        _protectionMenuItem = new WinForms.ToolStripMenuItem("Bảo trì (Cần PIN)");
        _protectionMenuItem.Click += (_, _) => Dispatcher.Invoke(ToggleProtectionLock);

        _uninstallMenuItem = new WinForms.ToolStripMenuItem("Gỡ cài đặt")
        {
            Visible = false
        };
        _uninstallMenuItem.Click += (_, _) => Dispatcher.Invoke(LaunchUninstaller);

        parentManageMenu.DropDownItems.Add(_linkMenuItem);
        parentManageMenu.DropDownItems.Add(qrPairingItem);
        parentManageMenu.DropDownItems.Add(_startupMenuItem);
        parentManageMenu.DropDownItems.Add(diagnosticsItem);
        parentManageMenu.DropDownItems.Add(_protectionMenuItem);
        parentManageMenu.DropDownItems.Add(_uninstallMenuItem);

        // 5. Kiểm tra cập nhật
        var checkUpdateItem = new WinForms.ToolStripMenuItem("Kiểm tra cập nhật");
        checkUpdateItem.Click += (_, _) => Dispatcher.Invoke(() => _ = CheckForUpdatesManuallyAsync());

        // 6. Thoát KidGuard
        var exitItem = new WinForms.ToolStripMenuItem("Thoát KidGuard");
        exitItem.Click += (_, _) => Dispatcher.Invoke(PromptAndExit);

        contextMenu.Opening += (_, _) =>
        {
            RefreshStartupMenuCheckedState();
            RefreshParentModeMenuState();
            RefreshProtectionMenuState();
        };

        // Strictly 6 visible top-level items (only one of _parentModeMenuItem / _disableParentModeMenuItem is visible)
        contextMenu.Items.Add(openItem);
        contextMenu.Items.Add(_requestWebApprovalMenuItem);
        contextMenu.Items.Add(_parentModeMenuItem);
        contextMenu.Items.Add(_disableParentModeMenuItem);
        contextMenu.Items.Add(parentManageMenu);
        contextMenu.Items.Add(checkUpdateItem);
        contextMenu.Items.Add(new WinForms.ToolStripSeparator());
        contextMenu.Items.Add(exitItem);

        _notifyIcon = new WinForms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = TrayIconFactory.BuildSafeTooltip("KidGuard • Đang khởi động..."),
            ContextMenuStrip = contextMenu,
            Visible = true
        };

        // Single left-click toggles Quick Status Panel with debounce to prevent double-click collision
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button != WinForms.MouseButtons.Left)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if ((now - _lastTrayToggleUtc).TotalMilliseconds < 250)
            {
                return;
            }

            _lastTrayToggleUtc = now;
            Dispatcher.Invoke(() => ShowStatusWindow(toggleIfVisible: true));
        };
    }

    private void InitializeActivityMonitor()
    {
        if (_firebaseBridge is null || _activityMonitor is not null)
        {
            return;
        }

        _dailyStatsManager ??= new DailyStatsManager(
            durableStore: new DurableDailyHistoryStore(
                _localConfig.DeviceId,
                _localConfig.CloudFamilyUid),
            protectedWriter: (record, legacyJson, isReset) =>
                _firebaseBridge?.PersistProtectedHistoryViaService(record, legacyJson, isReset) ?? false);
        _activityMonitor = new ActivityMonitor(
            () => _firebaseBridge.CurrentConfig,
            () => _latestDeviceStatus,
            _dailyStatsManager,
            IsParentModeActive,
            () => _firebaseBridge.RecommendedHeartbeatInterval);
        _activityMonitor.SnapshotUpdated += OnActivitySnapshotUpdated;
        _activityMonitor.AlertVisibilityChanged += OnAlertVisibilityChanged;
        _activityMonitor.LimitReached += OnLimitReached;
        _activityMonitor.SyncRequested += OnActivitySyncRequested;
        _activityMonitor.SensitiveTabBlocked += OnSensitiveTabBlocked;
        _activityMonitor.NonEducationalYoutubeBlocked += OnNonEducationalYoutubeBlocked;
        _activityMonitor.TamperDetected += OnTamperDetected;
        _activityMonitor.ClockTamperDetected += OnClockTamperDetected;
        _activityMonitor.PerAppLimitWarning += OnPerAppLimitWarning;
        _activityMonitor.PerAppLimitExceeded += OnPerAppLimitExceeded;
#if KIDGUARD_INTERNAL_ONLY
        _activityMonitor.StudyExamAiTabBlocked += OnStudyExamAiTabBlocked;
        _activityMonitor.UpdateStudyProtectionSnapshot(_firebaseBridge.LatestStudyProtection);
        _activityMonitor.SetStudyExamAiBlockActive(_firebaseBridge.IsStudyExamAiBlockActive);
#endif
        _activityMonitor.Start();
    }

    private void StopAndDisposeActivityMonitor()
    {
        if (_activityMonitor is null)
        {
            return;
        }

        _activityMonitor.SnapshotUpdated -= OnActivitySnapshotUpdated;
        _activityMonitor.AlertVisibilityChanged -= OnAlertVisibilityChanged;
        _activityMonitor.LimitReached -= OnLimitReached;
        _activityMonitor.SyncRequested -= OnActivitySyncRequested;
        _activityMonitor.SensitiveTabBlocked -= OnSensitiveTabBlocked;
        _activityMonitor.NonEducationalYoutubeBlocked -= OnNonEducationalYoutubeBlocked;
        _activityMonitor.TamperDetected -= OnTamperDetected;
        _activityMonitor.ClockTamperDetected -= OnClockTamperDetected;
        _activityMonitor.PerAppLimitWarning -= OnPerAppLimitWarning;
        _activityMonitor.PerAppLimitExceeded -= OnPerAppLimitExceeded;
#if KIDGUARD_INTERNAL_ONLY
        _activityMonitor.StudyExamAiTabBlocked -= OnStudyExamAiTabBlocked;
#endif
        _activityMonitor.Stop();
        _activityMonitor.Dispose();
        _activityMonitor = null;
    }

    private Task InitializeFirebaseAsync()
    {
        return InitializeFirebaseWithRetryAsync(_startupCts?.Token ?? CancellationToken.None);
    }

    private async Task InitializeFirebaseWithRetryAsync(CancellationToken cancellationToken)
    {
        bool notifiedCloudAuth = false;
        bool promptedLoginOnce = false;
        bool notifiedMissingKey = false;

        while (_firebaseBridge is not null && !_isExiting && !cancellationToken.IsCancellationRequested)
        {
            if (_isMonitoringStarted)
            {
                return;
            }

            try
            {
                CloudAuthState authState = await _firebaseBridge.GetAuthStateAsync(cancellationToken).ConfigureAwait(false);
                _lastAuthState = authState;

                if (authState.IsCloudSharedMode && !authState.IsAuthenticated)
                {
                    bool alreadyLinkedToCloudFamily = _localConfig.IsDeviceLinked
                        && !string.IsNullOrWhiteSpace(_localConfig.DeviceId)
                        && !string.IsNullOrWhiteSpace(authState.CloudFamilyUid);

                    if (alreadyLinkedToCloudFamily)
                    {
                        _connectionStatus = "Đang kết nối lại Cloud (Chờ mạng hoặc đồng bộ phiên)...";
                        UpdateDefaultTrayTooltip();
                        UpdateLinkMenuVisibility();
                        _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());
                    }
                    else
                    {
                        _connectionStatus = authState.CloudDefaultsConfigured
                            ? "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"
                            : "Chưa cấu hình CloudDefaults (chạy apply-cloud-config.ps1 hoặc dùng Firebase riêng)";
                        UpdateTrayTooltip("KidGuard - Chờ đăng nhập phụ huynh");
                        UpdateLinkMenuVisibility();
                        _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());

                        if (!notifiedCloudAuth)
                        {
                            notifiedCloudAuth = true;
                            ShowBalloon(
                                5000,
                                "KidGuard đã sẵn sàng",
                                "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh",
                                WinForms.ToolTipIcon.Info);
                        }

                        if (!_isAutoStart && !promptedLoginOnce)
                        {
                            promptedLoginOnce = true;
                            await (await Dispatcher.InvokeAsync(() => ShowLoginWindowAndActivateAsync())).ConfigureAwait(false);
                            if (_isMonitoringStarted || _isExiting)
                            {
                                return;
                            }
                        }
                    }

                    await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!authState.IsCloudSharedMode && !authState.IsInitialized)
                {
                    if (!notifiedMissingKey)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false);
                        authState = await _firebaseBridge.GetAuthStateAsync(cancellationToken).ConfigureAwait(false);
                        _lastAuthState = authState;
                    }

                    if (!authState.IsCloudSharedMode && !authState.IsInitialized)
                    {
                        bool alreadyLinkedSelfHosted = _localConfig.IsDeviceLinked
                            && !string.IsNullOrWhiteSpace(_localConfig.DeviceId);

                        if (alreadyLinkedSelfHosted)
                        {
                            _connectionStatus = "Đang chờ kết nối Firebase (Ngoại tuyến tạm thời)...";
                            UpdateDefaultTrayTooltip();
                            UpdateLinkMenuVisibility();
                            _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());
                        }
                        else
                        {
                            _connectionStatus = authState.CloudDefaultsConfigured
                                ? "Đang chờ kết nối Firebase..."
                                : "Chưa kết nối Firebase — hãy đăng nhập hoặc cấu hình Firebase riêng";
                            UpdateTrayTooltip("KidGuard - Chờ cấu hình Firebase");
                            UpdateLinkMenuVisibility();
                            _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());

                            if (!notifiedMissingKey)
                            {
                                notifiedMissingKey = true;
                                ShowBalloon(
                                    5000,
                                    "KidGuard đã sẵn sàng",
                                    "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh hoặc cấu hình Firebase riêng.",
                                    WinForms.ToolTipIcon.Info);
                            }

                            if (!_isAutoStart && !promptedLoginOnce)
                            {
                                promptedLoginOnce = true;
                                await (await Dispatcher.InvokeAsync(() => ShowLoginWindowAndActivateAsync())).ConfigureAwait(false);
                                if (_isMonitoringStarted || _isExiting)
                                {
                                    return;
                                }
                            }
                        }

                        await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
                        continue;
                    }
                }

                await _firebaseBridge.InitializeAsync(cancellationToken).ConfigureAwait(false);
                if (_isExiting || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    _lastAuthState = await _firebaseBridge.GetAuthStateAsync(cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    // Keep previously retrieved auth state on transient pipe error
                }

                if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
                {
                    UpdateLinkMenuVisibility();
                    if (!_isAutoStart && !promptedLoginOnce)
                    {
                        promptedLoginOnce = true;
                        await (await Dispatcher.InvokeAsync(() => ShowLoginWindowAndActivateAsync())).ConfigureAwait(false);
                    }
                    else
                    {
                        _connectionStatus = "Chưa liên kết thiết bị (đang chờ đăng nhập)";
                        UpdateTrayTooltip("KidGuard - Chưa liên kết");
                        _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());
                    }

                    return;
                }

                await StartLinkedMonitoringAsync().ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _isExiting)
            {
                return;
            }
            catch (CloudAuthRequiredException)
            {
                _connectionStatus = "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh";
                UpdateTrayTooltip("KidGuard - Chờ đăng nhập phụ huynh");
                UpdateLinkMenuVisibility();
                _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());

                if (!notifiedCloudAuth)
                {
                    notifiedCloudAuth = true;
                    ShowBalloon(
                        5000,
                        "KidGuard đã sẵn sàng",
                        "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh",
                        WinForms.ToolTipIcon.Info);
                }

                if (!_isAutoStart && !promptedLoginOnce)
                {
                    promptedLoginOnce = true;
                    await (await Dispatcher.InvokeAsync(() => ShowLoginWindowAndActivateAsync())).ConfigureAwait(false);
                    if (_isMonitoringStarted || _isExiting)
                    {
                        return;
                    }
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            catch (FileNotFoundException ex)
            {
                string friendlyMissingKey = FirebaseErrorFormatter.FormatFriendlyError(ex);
                _connectionStatus = friendlyMissingKey;
                UpdateTrayTooltip("KidGuard - Ngoại tuyến (Thiếu key)");
                if (!_isAutoStart && !notifiedMissingKey)
                {
                    notifiedMissingKey = true;
                    ShowBalloon(
                        4000,
                        "KidGuard chạy ngoại tuyến",
                        friendlyMissingKey,
                        WinForms.ToolTipIcon.Warning);
                }
                _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            catch (Exception ex)
            {
                LogStartupError("InitializeFirebaseWithRetry", ex);
                _connectionStatus = FirebaseErrorFormatter.FormatFriendlyError(ex);
                UpdateTrayTooltip("KidGuard - Đang chờ kết nối mạng...");
                _ = Dispatcher.BeginInvoke(() => RefreshStatusWindowIfOpen());

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task StartLinkedMonitoringAsync(bool restartIfRunning = false)
    {
        if (_firebaseBridge is null || _isExiting || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        await _monitoringGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isExiting || _firebaseBridge is null || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
            {
                return;
            }

            if (_isMonitoringStarted && !restartIfRunning)
            {
                return;
            }

            if (restartIfRunning && _isMonitoringStarted)
            {
                await _firebaseBridge.StopListeningGlobalConfigAsync().ConfigureAwait(false);
                await _firebaseBridge.StopListeningDeviceDocumentAsync().ConfigureAwait(false);
                await _firebaseBridge.StopListeningPendingCommandsAsync().ConfigureAwait(false);
                StopAndDisposeActivityMonitor();
                _isMonitoringStarted = false;
            }

            bool onlineOk = await _firebaseBridge.UpdateDeviceOnlineStatusAsync(true).ConfigureAwait(false);
            if (!onlineOk || !_localConfig.IsDeviceLinked || _isExiting)
            {
                return;
            }

            try
            {
                _lastAuthState = await _firebaseBridge.GetAuthStateAsync().ConfigureAwait(false);
            }
            catch
            {
                // Keep existing auth state if GetAuthState fails transiently
            }

            InitializeActivityMonitor();
            _firebaseBridge.StartListeningGlobalConfig();
            _firebaseBridge.StartListeningDeviceDocument(OnRemoteDeviceStatusChanged);
            _firebaseBridge.StartListeningPendingCommands(HandlePendingCommandAsync);

            _isMonitoringStarted = true;
            _lastKnownDeviceName = _localConfig.DeviceName;
            _connectionStatus = _firebaseBridge.IsCloudSharedMode
                ? "Đã kết nối Cloud (Trực tuyến)"
                : "Đã kết nối (Trực tuyến)";
            UpdateDefaultTrayTooltip();
            UpdateLinkMenuVisibility();
            RefreshStatusWindowIfOpen();
            _ = Dispatcher.BeginInvoke(() => _curfewCheckTimer?.Start());
            _ = FlushOfflineQueueTickAsync();
            _ = EvaluateWeeklyDigestTickAsync();

            if (_activityMonitor is not null)
            {
                await HydrateDailyStatsFromCloudAsync().ConfigureAwait(false);
                await SyncActivityToFirestoreAsync(_activityMonitor.GetCurrentSnapshot(), waitForGate: true).ConfigureAwait(false);
            }
        }
        finally
        {
            _monitoringGate.Release();
        }
    }

    private async Task ShowLoginWindowFromUserActionAsync()
    {
        if (_firebaseBridge is null || _isExiting)
        {
            return;
        }

        try
        {
            _lastAuthState = await _firebaseBridge.GetAuthStateAsync();
        }
        catch
        {
            // Use cached auth state if Service is temporarily unavailable
        }

        bool needsAuthOrLink = !_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId)
            || (_firebaseBridge.IsCloudSharedMode && _lastAuthState?.IsAuthenticated != true);

        if (!needsAuthOrLink)
        {
            if (!PromptParentAccessCode("Nhập mã truy cập phụ huynh để đăng nhập lại hoặc thay đổi liên kết thiết bị:"))
            {
                return;
            }
        }

        await ShowLoginWindowAndActivateAsync();
    }

    private async Task ShowLoginWindowAndActivateAsync()
    {
        if (_firebaseBridge is null || _isExiting)
        {
            return;
        }

        if (_activeLoginWindow is not null)
        {
            _activeLoginWindow.Activate();
            return;
        }

        var loginWindow = new LoginWindow(_localConfig, _firebaseBridge);
        _activeLoginWindow = loginWindow;

        bool? result;
        try
        {
            result = loginWindow.ShowDialog();
        }
        finally
        {
            _activeLoginWindow = null;
        }

        try
        {
            _lastAuthState = await _firebaseBridge.GetAuthStateAsync();
        }
        catch
        {
            // Keep existing auth state if pipe query fails
        }

        if (result == true && _localConfig.IsDeviceLinked && !string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            await StartLinkedMonitoringAsync(restartIfRunning: true);
            ShowBalloon(
                5000,
                "KidGuard đã kích hoạt",
                $"Máy tính \"{_localConfig.DeviceName}\" đã sẵn sàng bảo vệ.",
                WinForms.ToolTipIcon.Info);
        }
        else
        {
            if (!_localConfig.IsDeviceLinked
                || string.IsNullOrWhiteSpace(_localConfig.DeviceId)
                || (_firebaseBridge.IsCloudSharedMode && _lastAuthState?.IsAuthenticated != true))
            {
                _isMonitoringStarted = false;
                StopAndDisposeActivityMonitor();
                _connectionStatus = _firebaseBridge.IsCloudSharedMode && _lastAuthState?.IsAuthenticated != true
                    ? "KidGuard đã sẵn sàng — hãy đăng nhập tài khoản phụ huynh"
                    : "Chưa liên kết thiết bị (đang chờ đăng nhập)";
                UpdateTrayTooltip("KidGuard - Chưa liên kết");
            }

            UpdateLinkMenuVisibility();
            RefreshStatusWindowIfOpen();
        }
    }

    private void OnRemoteDeviceStatusChanged(DeviceStatus status)
    {
        _latestDeviceStatus = status;
        _parentModeUntilUtc = status.ParentModeUntil?.ToDateTime();
        WriteRuntimeStateAtomic();
        _activityMonitor?.ReevaluatePolicyLimits();

        Dispatcher.BeginInvoke(() =>
        {
            if (!string.IsNullOrWhiteSpace(status.DeviceName)
                && !string.Equals(status.DeviceName, _lastKnownDeviceName, StringComparison.Ordinal))
            {
                _lastKnownDeviceName = status.DeviceName;
                if (!IsParentModeActive())
                {
                    UpdateTrayTooltip($"KidGuard - {status.DeviceName}");
                }
            }

            _alertWindow?.UpdateRewardBank(status.RewardBankMinutes);
            EvaluateParentModeState(status, syncFromRemote: true);
            EvaluateFocusModeState(status);
            EvaluateDeviceLockAndCurfewOnUiThread();
            RefreshStatusWindowIfOpen();
        });
    }

    private int _confirmingRemoteDelete;

    private void OnDeviceDeletedRemotely()
    {
        if (Interlocked.CompareExchange(ref _confirmingRemoteDelete, 1, 0) != 0)
        {
            return;
        }

        _ = ConfirmAndHandleRemoteDeleteAsync();
    }

    private async Task ConfirmAndHandleRemoteDeleteAsync()
    {
        try
        {
            if (_isExiting || _firebaseBridge is null || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
            {
                return;
            }

            // Guard against transient NotFound / startup races: confirm 3 times spaced 10s apart.
            const int confirmAttempts = 3;
            for (int i = 0; i < confirmAttempts; i++)
            {
                await Task.Delay(TimeSpan.FromSeconds(10));
                if (_isExiting || _firebaseBridge is null || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
                {
                    return;
                }

                try
                {
                    bool exists = await _firebaseBridge.UpdateDeviceOnlineStatusAsync(isOnline: true);
                    if (exists)
                    {
                        return;
                    }
                }
                catch
                {
                    // Transient network/pipe error is inconclusive; never wipe local link on error.
                    return;
                }
            }

            // On Self-Hosted (including private builds with embedded firebase-admin.json),
            // preserve local_config.json and auto-restore the device document instead of forcing re-login.
            // Only an explicit UNLINK command from the parent app should wipe local_config.json immediately.
            if (!_firebaseBridge.IsCloudSharedMode)
            {
                try
                {
                    await _firebaseBridge.RegisterDeviceAsync(replaceExisting: true);
                    return;
                }
                catch
                {
                    // Keep local_config.json intact and retry on the next online cycle.
                    return;
                }
            }

            await HandleDeviceUnlinkedAsync("Thiết bị đã bị phụ huynh xóa khỏi hệ thống");
        }
        finally
        {
            Interlocked.Exchange(ref _confirmingRemoteDelete, 0);
        }
    }

    private async Task HandleDeviceUnlinkedAsync(string reason)
    {
        if (_isExiting)
        {
            return;
        }

        if (!await _unlinkGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            StopAndDisposeActivityMonitor();
            _isMonitoringStarted = false;
            _latestDeviceStatus = null;
            _isFocusModeCurrentlyActive = false;
            _lastAnnouncedFocusUntilUtc = null;
            _lastAutoFocusScheduleActive = false;
            _lastAllowEducationalYoutubeInFocus = false;
            _parentModeUntilUtc = null;
            _isParentModeCurrentlyActive = false;
            _lastAnnouncedParentUntilUtc = null;
            WriteRuntimeStateAtomic();
            _parentLockMessage = null;
            _curfewBypassUntilLocal = DateTime.MinValue;
            _curfewShutdownTriggeredForPeriod = false;
            _hasPendingExtraTimeRequest = false;
            _activeParentMessageRequireClose = false;
            _requireCloseSawEntertainmentOpen = false;

            if (_firebaseBridge is not null)
            {
                await _firebaseBridge.StopListeningDeviceDocumentAsync();
                await _firebaseBridge.StopListeningPendingCommandsAsync();
                await _firebaseBridge.StopListeningGlobalConfigAsync();

                if (_firebaseBridge.IsCloudSharedMode)
                {
                    try
                    {
                        _lastAuthState = await _firebaseBridge.CloudSignOutAsync();
                    }
                    catch
                    {
                        // Best-effort Cloud sign-out when Service pipe is unavailable
                    }
                }
            }

            LocalConfigManager.ClearDeviceLink(_localConfig);
            if (_firebaseBridge is not null)
            {
                try
                {
                    _lastAuthState = await _firebaseBridge.GetAuthStateAsync();
                }
                catch
                {
                    // Keep last known auth state
                }
            }

            await Dispatcher.InvokeAsync(async () =>
            {
                _curfewCheckTimer?.Stop();
                CancelShutdownCountdownState();
                CloseAlertWindow();
                _connectionStatus = reason;
                UpdateTrayTooltip("KidGuard - Chưa liên kết");
                UpdateLinkMenuVisibility();
                RefreshStatusWindowIfOpen();

                ShowBalloon(
                    5000,
                    "KidGuard đã hủy liên kết",
                    "Thiết bị này vừa được gỡ khỏi tài khoản phụ huynh. Vui lòng đăng nhập lại để tiếp tục.",
                    WinForms.ToolTipIcon.Warning);

                await ShowLoginWindowAndActivateAsync();
            });
        }
        finally
        {
            _unlinkGate.Release();
        }
    }

    private void OnGlobalConfigUpdated(GlobalConfig updatedConfig)
    {
        _activityMonitor?.ReevaluatePolicyLimits();
        RefreshStatusWindowIfOpen();
    }

    private void OnActivitySnapshotUpdated(ActivitySnapshot snapshot)
    {
        Dispatcher.BeginInvoke(() =>
        {
            _alertWindow?.UpdateActivity(snapshot.ActiveSeconds, snapshot.CurrentApp, snapshot.CurrentWindowTitle);

            if (_alertWindow is not null
                && !_isShutdownCountdownActive
                && _alertWindow.CurrentMode == AlertDisplayMode.ParentMessage
                && _activeParentMessageRequireClose)
            {
                if (snapshot.IsEntertainmentOpen)
                {
                    _requireCloseSawEntertainmentOpen = true;
                }
                else if (_requireCloseSawEntertainmentOpen)
                {
                    _activeParentMessageRequireClose = false;
                    _requireCloseSawEntertainmentOpen = false;
                    if (IsParentOrCurfewLockBlockingAutoClose())
                    {
                        EvaluateDeviceLockAndCurfewOnUiThread();
                    }
                    else if (snapshot.IsAlertShowing)
                    {
                        ShowOrUpdateTimeLimitAlertWindow(snapshot);
                    }
                    else
                    {
                        CloseAlertWindow();
                    }
                }
            }

            RefreshStatusWindowIfOpen(snapshot);
        });
    }

    private void OnAlertVisibilityChanged(ActivitySnapshot snapshot)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_isShutdownCountdownActive)
            {
                return;
            }

            if (IsParentModeActive())
            {
                if (_alertWindow?.CurrentMode is AlertDisplayMode.TimeLimit
                    or AlertDisplayMode.DailyQuotaExhausted
                    or AlertDisplayMode.PerAppLimitExceeded
                    or AlertDisplayMode.CurfewLock
                    or AlertDisplayMode.FocusLock)
                {
                    CloseAlertWindow();
                }

                return;
            }

            if (IsParentOrCurfewLockBlockingAutoClose())
            {
                return;
            }

            if (snapshot.IsFocusModeGameBlocked)
            {
                ShowLockAlertWindow(
                    AlertDisplayMode.FocusLock,
                    "Đang trong giờ học bài, con hoàn thành bài tập trước nhé!");
                _alertWindow?.UpdateActivity(snapshot.ActiveSeconds, snapshot.CurrentApp, snapshot.CurrentWindowTitle);
            }
            else if (snapshot.IsAlertShowing)
            {
                ShowOrUpdateTimeLimitAlertWindow(snapshot);
            }
            else if (_alertWindow?.CurrentMode is AlertDisplayMode.TimeLimit
                or AlertDisplayMode.DailyQuotaExhausted
                or AlertDisplayMode.FocusLock)
            {
                CloseAlertWindow();
            }
        });
    }

    private void OnLimitReached(ActivitySnapshot snapshot)
    {
        _ = SendLimitReachedNotificationAsync(snapshot);
    }

    private void OnActivitySyncRequested(ActivitySnapshot snapshot)
    {
        _ = SyncActivityToFirestoreAsync(snapshot);
    }

    private void OnSensitiveTabBlocked(SensitiveTabBlockedEvent evt)
    {
        string category = IsGamblingTitleKeyword(evt.MatchedKeyword)
            ? "Cờ bạc (Tiêu đề web)"
            : "Người lớn (Tiêu đề web)";

        _dailyStatsManager?.RecordBlockedEvent();
        _tabBlockedRecorder?.RecordBlockedAccess(evt.TruncatedTitle, category, evt.MatchedKeyword);

        ShowBalloon(
            5000,
            "KidGuard - Bảo vệ nội dung",
            "🛡️ KidGuard đã đóng tab có nội dung không phù hợp.",
            WinForms.ToolTipIcon.Warning);
    }

    private void OnNonEducationalYoutubeBlocked(string truncatedTitle)
    {
        ShowBalloon(
            5000,
            "KidGuard - Giờ học bài",
            "📚 Đang trong Giờ học bài, chỉ được xem video học tập trên YouTube!",
            WinForms.ToolTipIcon.Info);
    }

    private void OnPerAppLimitWarning(PerAppLimitWarningEvent evt)
    {
        if (_isExiting)
        {
            return;
        }

        string title = evt.WarningMinutes <= 1
            ? "KidGuard - Sắp hết giờ ứng dụng"
            : "KidGuard - Nhắc thời gian ứng dụng";
        string body = evt.WarningMinutes <= 1
            ? $"⏳ Ứng dụng {evt.ProcessName} chỉ còn khoảng 1 phút nữa (giới hạn {evt.LimitMinutes} phút/ngày)."
            : $"⏳ Ứng dụng {evt.ProcessName} còn khoảng {evt.WarningMinutes} phút nữa (giới hạn {evt.LimitMinutes} phút/ngày).";

        ShowBalloon(6000, title, body, WinForms.ToolTipIcon.Info);
    }

    private void OnPerAppLimitExceeded(PerAppLimitExceededEvent evt)
    {
        if (_isExiting)
        {
            return;
        }

        string body = $"⏳ Ứng dụng {evt.ProcessName} đã hết giới hạn {evt.LimitMinutes} phút hôm nay và đã được đóng lại. Con vẫn có thể dùng các ứng dụng học tập khác!";
        ShowBalloon(6000, $"KidGuard - Đã hết giờ dùng {evt.ProcessName}", body, WinForms.ToolTipIcon.Warning);

        Dispatcher.BeginInvoke(() =>
        {
            if (_isExiting
                || _isShutdownCountdownActive
                || IsParentModeActive()
                || IsParentOrCurfewLockBlockingAutoClose())
            {
                return;
            }

            if (_alertWindow is not null
                && _alertWindow.IsVisible
                && _alertWindow.CurrentMode is AlertDisplayMode.ParentLock
                    or AlertDisplayMode.CurfewLock
                    or AlertDisplayMode.ShutdownCountdown
                    or AlertDisplayMode.TimeLimit
                    or AlertDisplayMode.DailyQuotaExhausted
                    or AlertDisplayMode.FocusLock)
            {
                return;
            }

            AlertWindow window = EnsureAlertWindowCreated();
            window.ConfigureMode(
                AlertDisplayMode.PerAppLimitExceeded,
                parentMessage: $"Ứng dụng \"{evt.ProcessName}\" đã dùng hết giới hạn {evt.LimitMinutes} phút hôm nay và đã được đóng lại.\nCon vẫn có thể mở các ứng dụng học tập khác trên máy nhé!",
                headerTitle: $"⏳ Hết giờ dùng {evt.ProcessName}!");

            if (!window.IsVisible)
            {
                window.Show();
            }

            window.Activate();
        });
    }

    private void OnDetailedServiceNotificationReceived(TrayNotificationDto notification)
    {
        if (_isExiting || notification is null)
        {
            return;
        }

        string kind = notification.Kind?.Trim().ToUpperInvariant() ?? string.Empty;
        string safeTitle = string.IsNullOrWhiteSpace(notification.Title) ? "KidGuard" : notification.Title.Trim();
        string safeBody = notification.Body?.Trim() ?? string.Empty;

        if (string.Equals(kind, "DOWNLOAD_BLOCKED", StringComparison.Ordinal))
        {
            _dailyStatsManager?.RecordSecurityAlertEvent();

            if (!string.IsNullOrWhiteSpace(notification.Target))
            {
                string blockedTarget = notification.Target.Trim();
                string? sourceLabel = string.IsNullOrWhiteSpace(notification.SourceLabel)
                    ? "Downloads / USB"
                    : notification.SourceLabel.Trim();
                string? sha256 = string.IsNullOrWhiteSpace(notification.FileSha256)
                    ? null
                    : notification.FileSha256.Trim();

                Dispatcher.BeginInvoke(() => ShowDownloadApprovalDialog(
                    ApprovalRequest.TypeFileExec,
                    blockedTarget,
                    sourceLabel,
                    sha256));
                return;
            }
        }

        if (kind.StartsWith("APPROVAL", StringComparison.Ordinal))
        {
            _lastServiceApprovalNotificationUtc = DateTime.UtcNow;
            _lastServiceApprovalNotificationTarget = notification.Target?.Trim();

            bool approved = !safeBody.Contains("từ chối", StringComparison.OrdinalIgnoreCase)
                && !safeBody.Contains("chưa đồng ý", StringComparison.OrdinalIgnoreCase);

            Dispatcher.BeginInvoke(() =>
            {
                if (_downloadApprovalWindow is not null
                    && _downloadApprovalWindow.IsVisible
                    && (string.IsNullOrWhiteSpace(notification.Target)
                        || string.Equals(_downloadApprovalWindow.Target, notification.Target.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    _downloadApprovalWindow.MarkResolvedExternally(
                        string.IsNullOrWhiteSpace(safeBody) ? safeTitle : safeBody,
                        approved);
                }

                _notifyIcon?.ShowBalloonTip(6000, safeTitle, safeBody, WinForms.ToolTipIcon.Info);
            });
            return;
        }

#if KIDGUARD_INTERNAL_ONLY
        if (string.Equals(kind, "STUDY_REWARD_GRANTED", StringComparison.Ordinal))
        {
            int grantedMinutes = StudyRewardLedger.DefaultRewardMinutesPerPerfectRun;
            if (!string.IsNullOrWhiteSpace(notification.Target)
                && int.TryParse(notification.Target.Trim(), out int parsedMinutes))
            {
                grantedMinutes = Math.Clamp(parsedMinutes, 1, StudyRewardLedger.DefaultRewardMinutesPerPerfectRun);
            }

            int grantSeconds = grantedMinutes * 60;
            _dailyStatsManager?.AddDailyBonusSeconds(grantSeconds);
            _activityMonitor?.AddBonusSeconds(grantSeconds);

            string summary = string.IsNullOrWhiteSpace(notification.SourceLabel)
                ? $"KidStudy thưởng +{grantedMinutes} phút (10/10)"
                : $"KidStudy thưởng +{grantedMinutes}p ({notification.SourceLabel.Trim()})";
            if (_firebaseBridge is { IsInitialized: true })
            {
                _ = _firebaseBridge.UpdateLastActionSummaryAsync(summary);
            }

            Dispatcher.BeginInvoke(() =>
            {
                _notifyIcon?.ShowBalloonTip(7000, safeTitle, safeBody, WinForms.ToolTipIcon.Info);
            });
            return;
        }
#endif

        if (string.Equals(kind, "PAUSE_INTERNET", StringComparison.Ordinal)
            || string.Equals(kind, "EXAM_MODE", StringComparison.Ordinal)
            || string.Equals(kind, "INFO", StringComparison.Ordinal))
        {
            Dispatcher.BeginInvoke(() =>
            {
                _notifyIcon?.ShowBalloonTip(6000, safeTitle, safeBody, WinForms.ToolTipIcon.Info);
            });
            return;
        }

        _dailyStatsManager?.RecordSecurityAlertEvent();
        Dispatcher.BeginInvoke(() =>
        {
            _notifyIcon?.ShowBalloonTip(5000, safeTitle, safeBody, WinForms.ToolTipIcon.Warning);
        });
    }

#if KIDGUARD_INTERNAL_ONLY
    private void OnStudyExamAiBlockStateChanged(bool active)
    {
        if (_isExiting)
        {
            return;
        }

        _activityMonitor?.SetStudyExamAiBlockActive(active);
    }

    private void OnStudyProtectionSnapshotUpdated(StudyProtectionSnapshotDto snapshot)
    {
        if (_isExiting)
        {
            return;
        }

        _activityMonitor?.UpdateStudyProtectionSnapshot(snapshot);
    }

    private void OnStudyExamAiTabBlocked(string aiLabel)
    {
        if (_isExiting)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            _notifyIcon?.ShowBalloonTip(
                5000,
                "🛡️ Đang hạn chế trợ lý AI",
                "Con hãy tự suy nghĩ và hoàn thành bài trước nhé!",
                WinForms.ToolTipIcon.Info);
        });
    }
#endif

    private void ShowDownloadApprovalDialog(
        string requestType,
        string target,
        string? sourceOrCategoryLabel,
        string? fileSha256)
    {
        if (_isExiting)
        {
            return;
        }

        if (_downloadApprovalWindow is not null)
        {
            bool sameTarget = string.Equals(_downloadApprovalWindow.RequestType, requestType, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_downloadApprovalWindow.Target, target, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_downloadApprovalWindow.FileSha256 ?? string.Empty, fileSha256 ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            if (sameTarget && _downloadApprovalWindow.IsVisible)
            {
                _downloadApprovalWindow.Activate();
                return;
            }

            try
            {
                _downloadApprovalWindow.Close();
            }
            catch
            {
                // Ignore if already closing
            }

            _downloadApprovalWindow = null;
        }

        var dialog = new DownloadApprovalWindow(
            requestType,
            target,
            sourceOrCategoryLabel,
            fileSha256,
            reason => SubmitApprovalFromDialogAsync(requestType, target, fileSha256, reason));

        dialog.Closed += (_, _) =>
        {
            if (ReferenceEquals(_downloadApprovalWindow, dialog))
            {
                _downloadApprovalWindow = null;
            }
        };

        _downloadApprovalWindow = dialog;
        dialog.Show();
        dialog.Activate();
    }

    private async Task<(bool Submitted, string? ErrorMessage)> SubmitApprovalFromDialogAsync(
        string requestType,
        string target,
        string? fileSha256,
        string? reason)
    {
        if (_firebaseBridge is null || !_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return (false, "Thiết bị chưa được liên kết với tài khoản phụ huynh.");
        }

        var request = new ApprovalRequest
        {
            Type = requestType,
            Target = target,
            FileSha256 = fileSha256,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            Status = ApprovalRequest.StatusPending,
            CreatedAtUtc = Timestamp.GetCurrentTimestamp()
        };

        (bool submitted, _, string? errorMessage) = await _firebaseBridge.SubmitApprovalRequestAsync(request);
        if (submitted)
        {
            string kindText = string.Equals(requestType, ApprovalRequest.TypeWebDomain, StringComparison.OrdinalIgnoreCase)
                ? $"mở trang web {target}"
                : $"chạy tệp {target}";
            ShowBalloon(
                5000,
                "Đã gửi yêu cầu xin phép",
                $"🙋 Đã gửi yêu cầu {kindText} tới điện thoại bố/mẹ.",
                WinForms.ToolTipIcon.Info);
        }

        return (submitted, errorMessage);
    }

    private async Task RequestRecentBlockedWebApprovalAsync()
    {
        if (_isExiting || _firebaseBridge is null)
        {
            return;
        }

        if (!_localConfig.IsDeviceLinked || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            ShowBalloon(
                4000,
                "KidGuard - Xin mở trang web",
                "Thiết bị chưa được liên kết với tài khoản phụ huynh.",
                WinForms.ToolTipIcon.Info);
            return;
        }

        (string? domain, string? category, DateTime? _) = await _firebaseBridge.GetRecentBlockedDomainAsync(300);
        if (string.IsNullOrWhiteSpace(domain)
            || string.Equals(category?.Trim(), KidGuardConstants.SecurityAlertCategory, StringComparison.OrdinalIgnoreCase))
        {
            ShowBalloon(
                5000,
                "KidGuard - Xin mở trang web",
                "Không có trang web nào vừa bị chặn trong 5 phút gần đây.",
                WinForms.ToolTipIcon.Info);
            return;
        }

        string cleanDomain = domain.Trim();
        string? cleanCategory = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        Dispatcher.Invoke(() => ShowDownloadApprovalDialog(
            ApprovalRequest.TypeWebDomain,
            cleanDomain,
            cleanCategory,
            fileSha256: null));
    }

    private void OnDailyStatsDateRolledOver(DailyStatsSnapshot rolledSnapshot)
    {
        ActivitySnapshot snapshot = _activityMonitor?.GetCurrentSnapshot()
            ?? new ActivitySnapshot(string.Empty, string.Empty, 0, 0, 0, 1800, false, false, false);
        _ = SyncActivityToFirestoreAsync(snapshot, waitForGate: true);
    }

    private void OnTamperDetected(string description, string targetName)
    {
        _ = HandleTamperDetectedAsync(description, targetName);
    }

    private void OnClockTamperDetected(double driftSeconds)
    {
        _ = HandleClockTamperDetectedAsync(driftSeconds);
    }

    private async Task HandleClockTamperDetectedAsync(double driftSeconds)
    {
        if (_isExiting || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        const string clockTamperMessage = "Phát hiện thay đổi đồng hồ hệ thống trái phép";
        _dailyStatsManager?.RecordSecurityAlertEvent();

        try
        {
            AppendTamperCsvLine(clockTamperMessage, KidGuardConstants.SecurityAlertCategory);
        }
        catch
        {
            // Keep monitoring resilient if CSV write fails
        }

        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized)
        {
            return;
        }

        try
        {
            var logEntry = new BlockedLog
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = clockTamperMessage,
                Category = KidGuardConstants.SecurityAlertCategory,
                Timestamp = Timestamp.GetCurrentTimestamp()
            };

            await _firebaseBridge.AddBlockedLogAsync(logEntry);
        }
        catch
        {
            // Best-effort Firestore security alert log
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                $"⚠️ [{_localConfig.DeviceName}] Cảnh báo can thiệp hệ thống",
                clockTamperMessage,
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
                    ["deviceId"] = _localConfig.DeviceId,
                    ["deviceName"] = _localConfig.DeviceName,
                    ["category"] = KidGuardConstants.SecurityAlertCategory,
                    ["driftSeconds"] = ((int)Math.Round(driftSeconds)).ToString(CultureInfo.InvariantCulture)
                });
        }
        catch
        {
            // Best-effort urgent FCM notification
        }
    }

    private async Task HandleTamperDetectedAsync(string description, string targetName)
    {
        if (_isExiting || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        string safeTarget = string.IsNullOrWhiteSpace(targetName) ? "Unknown" : targetName.Trim();
        string domain = $"Phát hiện công cụ gỡ/can thiệp: {safeTarget}";
        _dailyStatsManager?.RecordSecurityAlertEvent();

        try
        {
            AppendTamperCsvLine(domain, KidGuardConstants.SecurityAlertCategory);
        }
        catch
        {
            // Keep monitoring resilient if CSV write fails
        }

        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized)
        {
            return;
        }

        try
        {
            var logEntry = new BlockedLog
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = domain,
                Category = KidGuardConstants.SecurityAlertCategory,
                Timestamp = Timestamp.GetCurrentTimestamp()
            };

            await _firebaseBridge.AddBlockedLogAsync(logEntry);
        }
        catch
        {
            // Best-effort Firestore security alert log
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                $"⚠️ [{_localConfig.DeviceName}] Cảnh báo can thiệp hệ thống",
                domain,
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeTamperAlert,
                    ["deviceId"] = _localConfig.DeviceId,
                    ["target"] = safeTarget,
                    ["description"] = description ?? string.Empty
                });
        }
        catch
        {
            // Best-effort urgent FCM notification
        }
    }

    private void AppendTamperCsvLine(string domainOrReason, string category)
    {
        DateTime nowLocal = DateTime.Now;
        string filePath = Path.Combine(KidGuardConstants.LogsDirectory, $"blocked_{nowLocal:yyyy-MM}.csv");

        lock (_tamperCsvLock)
        {
            Directory.CreateDirectory(KidGuardConstants.LogsDirectory);
            bool writeHeader = !File.Exists(filePath) || new FileInfo(filePath).Length == 0;

            using var writer = new StreamWriter(filePath, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            if (writeHeader)
            {
                writer.WriteLine("Timestamp,DeviceName,Domain,Category,Action");
            }

            writer.WriteLine(string.Join(",",
                EscapeCsv(nowLocal.ToString("yyyy-MM-dd HH:mm:ss")),
                EscapeCsv(_localConfig.DeviceName),
                EscapeCsv(domainOrReason),
                EscapeCsv(category),
                "BLOCKED"));
        }
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }

    private static bool IsGamblingTitleKeyword(string keyword)
    {
        string lower = keyword.Trim().ToLowerInvariant();
        return lower.Contains("tài xỉu", StringComparison.Ordinal)
            || lower.Contains("tai xiu", StringComparison.Ordinal)
            || lower.Contains("nổ hũ", StringComparison.Ordinal)
            || lower.Contains("no hu", StringComparison.Ordinal)
            || lower.Contains("xóc đĩa", StringComparison.Ordinal)
            || lower.Contains("xoc dia", StringComparison.Ordinal)
            || lower.Contains("cá độ", StringComparison.Ordinal)
            || lower.Contains("nhà cái", StringComparison.Ordinal)
            || lower.Contains("đá gà", StringComparison.Ordinal)
            || lower.Contains("lô đề", StringComparison.Ordinal);
    }

    private async Task SyncActivityToFirestoreAsync(ActivitySnapshot snapshot, bool waitForGate = false)
    {
        if (_isExiting
            || _firebaseBridge is null
            || !_firebaseBridge.IsInitialized
            || !_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId))
        {
            return;
        }

        if (waitForGate)
        {
            await _firestoreSyncGate.WaitAsync();
        }
        else if (!await _firestoreSyncGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            DailyStatsSnapshot? daily = _dailyStatsManager?.GetSnapshot(5);

            // Guard against pushing an empty/degraded local history map over Cloud before hydration completes.
            bool allowWeeklyPush = _dailyStatsManager is null || !_dailyStatsManager.IsDegradedLoad;

            await _firebaseBridge.UpdateDeviceActivityAsync(
                snapshot.CurrentApp,
                snapshot.CurrentWindowTitle,
                snapshot.ActiveSeconds,
                snapshot.BreakSeconds,
                snapshot.BonusSeconds,
                snapshot.IsAlertShowing,
                isOnline: true,
                dailyDate: daily?.DailyDate,
                dailyTotalActiveSeconds: daily?.DailyTotalActiveSeconds,
                dailyAppUsage: daily?.AppUsage,
                weeklyUsage: allowWeeklyPush ? daily?.WeeklyUsage : null,
                weeklyHistory: allowWeeklyPush ? daily?.WeeklyHistory : null);

            await SyncPendingDailyStatsToCloudAsync().ConfigureAwait(false);
        }
        catch
        {
            // Keep local monitoring resilient on transient network errors
        }
        finally
        {
            _firestoreSyncGate.Release();
        }
    }

    private async Task SendLimitReachedNotificationAsync(ActivitySnapshot snapshot)
    {
        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        try
        {
            string appDisplay = FormatAppDisplay(snapshot.CurrentApp);
            string title;
            string body;

            if (snapshot.IsDailyQuotaExhausted)
            {
                int dailyMinutes = Math.Max(1, snapshot.DailyTotalActiveSeconds / 60);
                title = $"⏳ {_localConfig.DeviceName} đã hết hạn mức ngày";
                body = $"Hôm nay đã dùng {dailyMinutes}/{snapshot.DailyLimitMinutes} phút ({appDisplay})";
            }
            else
            {
                int activeMinutes = Math.Max(1, snapshot.ActiveSeconds / 60);
                title = $"⏰ {_localConfig.DeviceName} đã hết giờ";
                body = $"Đang mở {appDisplay} ({activeMinutes} phút)";
            }

            await _firebaseBridge.SendPushNotificationAsync(
                title,
                body,
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeTimeLimit,
                    ["deviceId"] = _localConfig.DeviceId
                });
        }
        catch
        {
            // Best-effort push notification
        }
    }

    private async Task HandleRequestExtraTimeAsync()
    {
        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        _hasPendingExtraTimeRequest = true;
        _ = Dispatcher.BeginInvoke(UpdateFastPollTimerState);

        ActivitySnapshot? snapshot = _activityMonitor?.GetCurrentSnapshot();
        string appDisplay = FormatAppDisplay(snapshot?.CurrentApp);

        await _firebaseBridge.SetExtraTimeRequestedAtAsync(Timestamp.GetCurrentTimestamp());
        await _firebaseBridge.SendPushNotificationAsync(
            $"🙏 {_localConfig.DeviceName} xin thêm giờ",
            $"Con đang mở {appDisplay} và muốn xin thêm thời gian.",
            new Dictionary<string, string>
            {
                ["type"] = KidGuardConstants.NotificationTypeExtraTimeRequest,
                ["deviceId"] = _localConfig.DeviceId
            });
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _executedCommandIds = new(StringComparer.Ordinal);
    private DateTime _lastDurableCloudSyncUtc = DateTime.MinValue;
    private EventWaitHandle? _gracefulFlushEvent;
    private RegisteredWaitHandle? _gracefulFlushRegistration;

    private void StartGracefulFlushWatcher()
    {
        try
        {
            string eventName = KidGuardConstants.TrayGracefulFlushEventName;
            try
            {
                _gracefulFlushEvent = new EventWaitHandle(false, EventResetMode.ManualReset, eventName);
            }
            catch (UnauthorizedAccessException)
            {
                _gracefulFlushEvent = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\KidGuardTray_GracefulFlush");
            }

            _gracefulFlushRegistration = ThreadPool.RegisterWaitForSingleObject(
                _gracefulFlushEvent,
                (_, timedOut) =>
                {
                    if (timedOut || _isExiting)
                    {
                        return;
                    }

                    try
                    {
                        bool flushed = _dailyStatsManager is null
                            || (_dailyStatsManager.FlushPendingFinalizedDays()
                                && _dailyStatsManager.PendingFinalizedDaysCount == 0
                                && _dailyStatsManager.LastDiskError is null);
                        if (_dailyStatsManager is not null)
                        {
                            _dailyStatsManager.FlushOnShutdown();
                            flushed = _dailyStatsManager.PendingFinalizedDaysCount == 0
                                && _dailyStatsManager.LastDiskError is null;
                        }

                        // P0-01: ONLY signal GracefulFlushAck when data is durably persisted!
                        if (!flushed)
                        {
                            return;
                        }

                        try
                        {
                            using var ack = EventWaitHandle.OpenExisting(KidGuardConstants.TrayGracefulFlushAckEventName);
                            ack.Set();
                        }
                        catch
                        {
                            try
                            {
                                using var localAck = EventWaitHandle.OpenExisting(@"Local\KidGuardTray_GracefulFlushAck");
                                localAck.Set();
                            }
                            catch
                            {
                                // Best-effort ack
                            }
                        }

                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            _isExiting = true;
                            Shutdown(0);
                        });
                    }
                    catch
                    {
                        // Ignore during shutdown
                    }
                },
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: true);
        }
        catch
        {
            // Non-fatal if OS rejects global event creation
        }
    }

    private void OnSystemSessionEnding(object? sender, SessionEndingEventArgs e)
    {
        try
        {
            _dailyStatsManager?.FlushOnShutdown();
        }
        catch
        {
            // Best-effort flush before Windows logoff/shutdown
        }
    }

    private async Task HydrateDailyStatsFromCloudAsync()
    {
        if (_firebaseBridge is null || _dailyStatsManager is null || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        try
        {
            List<DurableDailyStatRecord> cloudDaily = [];
            try
            {
                cloudDaily = await _firebaseBridge.GetDailyStatsRangeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Best-effort if older rules or offline
            }

            DeviceStatus? remoteStatus = _firebaseBridge.LatestDeviceStatus;
            if (remoteStatus is null)
            {
                try
                {
                    (DeviceStatus? snap, bool exists) = await _firebaseBridge.GetDeviceStatusSnapshotAsync().ConfigureAwait(false);
                    if (exists)
                    {
                        remoteStatus = snap;
                    }
                }
                catch
                {
                    // Ignore transient failure
                }
            }

            _dailyStatsManager.HydrateFromCloud(cloudDaily, remoteStatus?.WeeklyHistory);
            await SyncPendingDailyStatsToCloudAsync(force: true).ConfigureAwait(false);
        }
        catch
        {
            // Keep local history resilient on transient network errors
        }
    }

    private async Task SyncPendingDailyStatsToCloudAsync(bool force = false)
    {
        if (_isExiting
            || _firebaseBridge is null
            || !_firebaseBridge.IsInitialized
            || !_localConfig.IsDeviceLinked
            || _dailyStatsManager is null)
        {
            return;
        }

        DateTime nowUtc = DateTime.UtcNow;
        if (!force && (nowUtc - _lastDurableCloudSyncUtc) < TimeSpan.FromSeconds(45))
        {
            return;
        }

        _lastDurableCloudSyncUtc = nowUtc;
        try
        {
            List<DurableDailyStatRecord> pending = _dailyStatsManager.GetPendingCloudSyncRecords(maxCount: 10);
            foreach (DurableDailyStatRecord rec in pending)
            {
                if (_isExiting)
                {
                    break;
                }

                try
                {
                    bool ok = await _firebaseBridge.UpsertDailyStatAsync(rec).ConfigureAwait(false);
                    if (ok)
                    {
                        _dailyStatsManager.MarkCloudDaySynced(rec.Date, rec.Revision);
                    }
                }
                catch
                {
                    // Stop batch on first network failure and retry with backoff next cycle
                    break;
                }
            }
        }
        catch
        {
            // Keep heartbeat resilient
        }
    }

    private async Task HandlePendingCommandAsync(DeviceCommand command)
    {
        if (_firebaseBridge is null || _isExiting || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        string effectiveCmdId = command.EffectiveCommandId;
        if (!string.IsNullOrWhiteSpace(effectiveCmdId) && !_executedCommandIds.TryAdd(effectiveCmdId, 0))
        {
            return;
        }

        DateTime trustedUtcNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        if (command.IsExpiredAt(trustedUtcNow))
        {
            try
            {
                await _firebaseBridge.MarkCommandExpiredAsync(command.Id, "expired_before_execution").ConfigureAwait(false);
            }
            catch
            {
                // Best-effort mark expired
            }
            return;
        }

        string commandType = command.Type?.Trim().ToUpperInvariant() ?? string.Empty;
        DateTime? sentLocalTime = command.CreatedAt?.ToDateTime().ToLocalTime();

        switch (commandType)
        {
            case KidGuardConstants.CommandTypeGrant15:
            case KidGuardConstants.CommandTypeGrant30:
            case KidGuardConstants.CommandTypeGrantTime:
            case KidGuardConstants.CommandTypeAddTodayQuota:
            {
                int minutes = commandType switch
                {
                    KidGuardConstants.CommandTypeGrant15 => 15,
                    KidGuardConstants.CommandTypeGrant30 => 30,
                    _ => Math.Max(1, command.Minutes ?? 15)
                };

                bool useRewardBank = command.UseRewardBank == true;
                bool isTodayQuotaOnly = string.Equals(commandType, KidGuardConstants.CommandTypeAddTodayQuota, StringComparison.Ordinal)
                    || string.Equals(command.GrantTarget?.Trim(), "today_quota", StringComparison.OrdinalIgnoreCase);
                string actor = string.IsNullOrWhiteSpace(command.ActedBy) ? "Bố/mẹ" : command.ActedBy.Trim();
                int grantSeconds = minutes * 60;

                _hasPendingExtraTimeRequest = false;
                _activeParentMessageRequireClose = false;
                _requireCloseSawEntertainmentOpen = false;

                // Persist daily bonus seconds first so ActivityMonitor immediately sees the updated daily quota.
                // CRITICAL: NEVER deduct rewardBankMinutes on PC (Android/Web deducts it atomically via Transaction).
                _dailyStatsManager?.AddDailyBonusSeconds(grantSeconds);
                if (!isTodayQuotaOnly)
                {
                    _activityMonitor?.AddBonusSeconds(grantSeconds);
                }
                else
                {
                    _activityMonitor?.ReevaluatePolicyLimits();
                }
                await _firebaseBridge.SetExtraTimeRequestedAtAsync(null);

                string balloonTitle = useRewardBank
                    ? $"{actor} đã đổi {minutes} phút thưởng"
                    : (isTodayQuotaOnly
                        ? $"{actor} đã tăng hạn mức hôm nay thêm {minutes} phút"
                        : $"{actor} đã cho thêm {minutes} phút");
                string customMsg = command.Message?.Trim() ?? string.Empty;
                string balloonBody = string.IsNullOrWhiteSpace(customMsg)
                    ? (useRewardBank
                        ? $"Con được dùng thêm {minutes} phút từ ngân hàng phút thưởng."
                        : $"Con được sử dụng thêm {minutes} phút.")
                    : customMsg;

                if (!string.IsNullOrWhiteSpace(command.ActedBy))
                {
                    await _firebaseBridge.UpdateLastActionSummaryAsync(balloonTitle);
                }

                Dispatcher.Invoke(() =>
                {
                    UpdateFastPollTimerState();
                    if (!_isShutdownCountdownActive && !IsParentOrCurfewLockBlockingAutoClose())
                    {
                        CloseAlertWindow();
                    }

                    ShowBalloon(
                        6000,
                        balloonTitle,
                        balloonBody,
                        WinForms.ToolTipIcon.Info);
                });
                break;
            }

            case KidGuardConstants.CommandTypeSetParentMode:
            {
                int minutes = command.Minutes ?? 0;
                string actor = string.IsNullOrWhiteSpace(command.ActedBy) ? "Bố/mẹ" : command.ActedBy.Trim();

                if (minutes > 0)
                {
                    DateTime untilUtc = NetworkTimeService.Instance.GetTrustedUtcNow().AddMinutes(minutes);
                    DateTime untilLocal = untilUtc.ToLocalTime();
                    string summary = $"{actor} đã bật chế độ Phụ huynh {minutes} phút (đến {untilLocal:HH:mm})";

                    _parentModeUntilUtc = untilUtc;
                    if (_latestDeviceStatus is not null)
                    {
                        _latestDeviceStatus.ParentModeUntil = Timestamp.FromDateTime(untilUtc);
                        _latestDeviceStatus.LastActionSummary = summary;
                    }

                    _isParentModeCurrentlyActive = true;
                    _lastAnnouncedParentUntilUtc = untilUtc;
                    WriteRuntimeStateAtomic();

                    await _firebaseBridge.SetParentModeAsync(Timestamp.FromDateTime(untilUtc), summary);
                    _activityMonitor?.ReevaluatePolicyLimits();

                    Dispatcher.Invoke(() =>
                    {
                        SuppressAlertsForParentMode();
                        UpdateTrayTooltip($"KidGuard - Chế độ Phụ huynh đến {untilLocal:HH:mm}");
                        RefreshParentModeMenuState();
                        RefreshStatusWindowIfOpen();
                        ShowBalloon(
                            5000,
                            "Chế độ Phụ huynh đã bật",
                            summary,
                            WinForms.ToolTipIcon.Info);
                    });
                }
                else
                {
                    string summary = $"{actor} đã tắt chế độ Phụ huynh";

                    _parentModeUntilUtc = null;
                    if (_latestDeviceStatus is not null)
                    {
                        _latestDeviceStatus.ParentModeUntil = null;
                        _latestDeviceStatus.LastActionSummary = summary;
                    }

                    _isParentModeCurrentlyActive = false;
                    _lastAnnouncedParentUntilUtc = null;
                    WriteRuntimeStateAtomic();

                    await _firebaseBridge.SetParentModeAsync(null, summary);
                    _activityMonitor?.ReevaluatePolicyLimits();

                    Dispatcher.Invoke(() =>
                    {
                        UpdateDefaultTrayTooltip();
                        RefreshParentModeMenuState();
                        EvaluateDeviceLockAndCurfewOnUiThread();
                        RefreshStatusWindowIfOpen();
                        ShowBalloon(
                            5000,
                            "Chế độ Phụ huynh đã tắt",
                            summary,
                            WinForms.ToolTipIcon.Info);
                    });
                }

                break;
            }

            case KidGuardConstants.CommandTypeDeny:
            {
                _hasPendingExtraTimeRequest = false;
                string denyMessage = string.IsNullOrWhiteSpace(command.Message)
                    ? "Bố/mẹ chưa đồng ý thêm giờ, con nghỉ ngơi nhé!"
                    : command.Message.Trim();

                Dispatcher.Invoke(() =>
                {
                    UpdateFastPollTimerState();
                    if (!_isShutdownCountdownActive)
                    {
                        EvaluateDeviceLockAndCurfewOnUiThread();
                    }

                    if (_alertWindow is null && !_isShutdownCountdownActive && _activityMonitor is not null)
                    {
                        ActivitySnapshot snap = _activityMonitor.GetCurrentSnapshot();
                        if (snap.IsAlertShowing)
                        {
                            ShowOrUpdateTimeLimitAlertWindow(snap);
                        }
                    }

                    _alertWindow?.ShowDenyMessage(denyMessage, sentLocalTime);
                });

                await _firebaseBridge.SetExtraTimeRequestedAtAsync(null);
                if (!string.IsNullOrWhiteSpace(command.ActedBy))
                {
                    await _firebaseBridge.UpdateLastActionSummaryAsync($"{command.ActedBy.Trim()} đã từ chối yêu cầu thêm giờ");
                }
                break;
            }

            case KidGuardConstants.CommandTypeSendMessage:
            {
                string message = command.Message?.Trim() ?? string.Empty;
                bool requireClose = command.RequireClose ?? false;

                Dispatcher.Invoke(() =>
                {
                    if (_isShutdownCountdownActive
                        || _alertWindow?.CurrentMode is AlertDisplayMode.ParentLock or AlertDisplayMode.CurfewLock)
                    {
                        _alertWindow?.UpdateParentMessage(message, sentLocalTime);
                        return;
                    }

                    _activeParentMessageRequireClose = requireClose;
                    ActivitySnapshot? snap = _activityMonitor?.GetCurrentSnapshot();
                    _requireCloseSawEntertainmentOpen = requireClose && (snap?.IsEntertainmentOpen ?? false);

                    AlertWindow window = EnsureAlertWindowCreated();
                    if (snap is not null)
                    {
                        window.UpdateActivity(snap.ActiveSeconds, snap.CurrentApp, snap.CurrentWindowTitle);
                    }

                    window.ConfigureMode(
                        AlertDisplayMode.ParentMessage,
                        parentMessage: message,
                        sentLocalTime: sentLocalTime,
                        requireClose: requireClose,
                        isOverTimeLimit: snap?.IsAlertShowing ?? false);

                    if (!window.IsVisible)
                    {
                        window.Show();
                    }

                    window.Activate();
                });
                break;
            }

            case KidGuardConstants.CommandTypeShutdown:
            {
                int delaySeconds = Math.Max(0, command.DelaySeconds ?? 60);
                string? message = string.IsNullOrWhiteSpace(command.Message) ? null : command.Message.Trim();

                Dispatcher.Invoke(() => StartShutdownCountdown(delaySeconds, message, sentLocalTime));
                break;
            }

            case KidGuardConstants.CommandTypeCancelShutdown:
            {
                Dispatcher.Invoke(() =>
                {
                    bool wasActive = _isShutdownCountdownActive;
                    CancelShutdownCountdownState();

                    if (wasActive)
                    {
                        if (IsParentOrCurfewLockBlockingAutoClose())
                        {
                            EvaluateDeviceLockAndCurfewOnUiThread();
                        }
                        else
                        {
                            ActivitySnapshot? snap = _activityMonitor?.GetCurrentSnapshot();
                            if (snap is not null && snap.IsAlertShowing)
                            {
                                ShowOrUpdateTimeLimitAlertWindow(snap);
                            }
                            else
                            {
                                CloseAlertWindow();
                            }
                        }

                        ShowBalloon(
                            5000,
                            "Đã hủy tắt máy",
                            "Bố/mẹ đã hủy lệnh tắt máy.",
                            WinForms.ToolTipIcon.Info);
                    }
                });
                break;
            }

            case KidGuardConstants.CommandTypeResetTimer:
            {
                _hasPendingExtraTimeRequest = false;
                _activeParentMessageRequireClose = false;
                _requireCloseSawEntertainmentOpen = false;
                ActivitySnapshot? resetSnapshot = _activityMonitor?.ResetCounters();
                await _firebaseBridge.SetExtraTimeRequestedAtAsync(null);

                Dispatcher.Invoke(() =>
                {
                    UpdateFastPollTimerState();
                    if (!_isShutdownCountdownActive && !IsParentOrCurfewLockBlockingAutoClose())
                    {
                        CloseAlertWindow();
                    }

                    ShowBalloon(
                        5000,
                        "Đã đặt lại bộ đếm",
                        "Bố/mẹ đã đặt lại thời gian giải trí về 0.",
                        WinForms.ToolTipIcon.Info);
                });

                if (resetSnapshot is not null)
                {
                    await SyncActivityToFirestoreAsync(resetSnapshot, waitForGate: true);
                }

                if (!string.IsNullOrWhiteSpace(command.ActedBy))
                {
                    await _firebaseBridge.UpdateLastActionSummaryAsync($"{command.ActedBy.Trim()} đã đặt lại bộ đếm thời gian");
                }

                break;
            }

            case KidGuardConstants.CommandTypeLockNow:
            {
                string lockMessage = string.IsNullOrWhiteSpace(command.Message)
                    ? "Thiết bị đang tạm khóa theo yêu cầu của bố/mẹ."
                    : command.Message.Trim();

                _parentLockMessage = lockMessage;
                if (_latestDeviceStatus is not null)
                {
                    _latestDeviceStatus.IsLockedByParent = true;
                }

                await _firebaseBridge.SetDeviceLockedByParentAsync(true);
                if (!string.IsNullOrWhiteSpace(command.ActedBy))
                {
                    await _firebaseBridge.UpdateLastActionSummaryAsync($"{command.ActedBy.Trim()} đã khóa thiết bị");
                }

                Dispatcher.Invoke(() =>
                {
                    if (!_isShutdownCountdownActive)
                    {
                        ShowLockAlertWindow(AlertDisplayMode.ParentLock, lockMessage, sentLocalTime);
                    }

                    RefreshStatusWindowIfOpen();
                });
                break;
            }

            case KidGuardConstants.CommandTypeUnlockNow:
            {
                int bypassMinutes = Math.Max(1, command.Minutes ?? 30);
                _curfewBypassUntilLocal = NetworkTimeService.Instance.GetTrustedLocalNow().AddMinutes(bypassMinutes);
                _curfewShutdownTriggeredForPeriod = false;
                _parentLockMessage = null;
                if (_latestDeviceStatus is not null)
                {
                    _latestDeviceStatus.IsLockedByParent = false;
                }

                await _firebaseBridge.SetDeviceLockedByParentAsync(false);
                if (!string.IsNullOrWhiteSpace(command.ActedBy))
                {
                    await _firebaseBridge.UpdateLastActionSummaryAsync($"{command.ActedBy.Trim()} đã mở khóa thiết bị");
                }

                Dispatcher.Invoke(() =>
                {
                    CancelShutdownCountdownState();
                    CloseAlertWindow();
                    RefreshStatusWindowIfOpen();
                    ShowBalloon(
                        5000,
                        "Thiết bị đã được mở khóa",
                        $"Bố/mẹ đã mở khóa thiết bị (tạm bỏ qua giới nghiêm {bypassMinutes} phút).",
                        WinForms.ToolTipIcon.Info);
                });
                break;
            }

            case KidGuardConstants.CommandTypeRefreshConfig:
            {
                DeviceStatus? refreshed = await _firebaseBridge.RefreshDeviceAndGlobalConfigAsync();
                if (refreshed is not null)
                {
                    OnRemoteDeviceStatusChanged(refreshed);
                }

                break;
            }

            case KidGuardConstants.CommandTypeResolveApproval:
            {
                string decision = command.Decision?.Trim().ToUpperInvariant() ?? string.Empty;
                string targetLabel = string.IsNullOrWhiteSpace(command.Target)
                    ? "yêu cầu của con"
                    : command.Target.Trim();
                string actor = string.IsNullOrWhiteSpace(command.ActedBy) ? "Bố/mẹ" : command.ActedBy.Trim();

                bool approved = decision is ApprovalRequest.StatusApprovedOnce or ApprovalRequest.StatusApprovedAlways;
                string title = approved
                    ? "Bố/mẹ đã duyệt yêu cầu"
                    : "Bố/mẹ chưa đồng ý yêu cầu";
                string body = decision switch
                {
                    ApprovalRequest.StatusApprovedOnce => $"✅ {actor} đã cho phép dùng 1 lần (15 phút): {targetLabel}",
                    ApprovalRequest.StatusApprovedAlways => $"✅ {actor} đã cho phép luôn: {targetLabel}",
                    ApprovalRequest.StatusDenied => $"❌ {actor} chưa đồng ý yêu cầu: {targetLabel}",
                    _ => string.IsNullOrWhiteSpace(command.Message)
                        ? $"{actor} đã phản hồi yêu cầu: {targetLabel}"
                        : command.Message.Trim()
                };

                try
                {
                    if (!string.IsNullOrWhiteSpace(command.Id))
                    {
                        await _firebaseBridge.MarkCommandDoneAsync(command.Id);
                    }
                }
                catch
                {
                    // Best-effort mark done (ProcessPendingCommandModelsAsync also marks done)
                }

                bool recentlyNotifiedByService = (DateTime.UtcNow - _lastServiceApprovalNotificationUtc).TotalSeconds <= 10
                    && (string.IsNullOrWhiteSpace(_lastServiceApprovalNotificationTarget)
                        || string.Equals(_lastServiceApprovalNotificationTarget, command.Target?.Trim(), StringComparison.OrdinalIgnoreCase));

                Dispatcher.Invoke(() =>
                {
                    if (_downloadApprovalWindow is not null
                        && _downloadApprovalWindow.IsVisible
                        && (string.IsNullOrWhiteSpace(command.Target)
                            || string.Equals(_downloadApprovalWindow.Target, command.Target.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        _downloadApprovalWindow.MarkResolvedExternally(body, approved);
                    }

                    if (!recentlyNotifiedByService)
                    {
                        ShowBalloon(6000, title, body, WinForms.ToolTipIcon.Info);
                    }
                });
                break;
            }

            case KidGuardConstants.CommandTypeUnlink:
                try
                {
                    if (!string.IsNullOrWhiteSpace(command.Id))
                    {
                        await _firebaseBridge.MarkCommandDoneAsync(command.Id);
                    }
                }
                catch
                {
                    // Ignore if device/command document was already deleted
                }

                await HandleDeviceUnlinkedAsync("Thiết bị đã được gỡ liên kết theo lệnh phụ huynh");
                break;
        }
    }

    private void StartShutdownCountdown(int delaySeconds, string? message, DateTime? sentLocalTime, string? headerTitle = null)
    {
        if (delaySeconds == 0)
        {
            ExecuteMachineShutdown();
            return;
        }

        _isShutdownCountdownActive = true;
        _shutdownRemainingSeconds = delaySeconds;

        AlertWindow window = EnsureAlertWindowCreated();
        window.ConfigureMode(
            AlertDisplayMode.ShutdownCountdown,
            parentMessage: message,
            sentLocalTime: sentLocalTime,
            requireClose: true,
            shutdownRemainingSeconds: _shutdownRemainingSeconds,
            headerTitle: headerTitle);

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();
        _shutdownCountdownTimer?.Start();
        UpdateFastPollTimerState();
    }

    private void CancelShutdownCountdownState()
    {
        _isShutdownCountdownActive = false;
        _shutdownRemainingSeconds = 0;
        _shutdownCountdownTimer?.Stop();
        UpdateFastPollTimerState();
    }

    private void ShutdownCountdownTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isShutdownCountdownActive)
        {
            _shutdownCountdownTimer?.Stop();
            return;
        }

        _shutdownRemainingSeconds--;
        _alertWindow?.UpdateShutdownCountdown(_shutdownRemainingSeconds);

        if (_shutdownRemainingSeconds <= 0)
        {
            _shutdownCountdownTimer?.Stop();
            _isShutdownCountdownActive = false;
            UpdateFastPollTimerState();
            ExecuteMachineShutdown();
        }
    }

    private void UpdateFastPollTimerState()
    {
        if (_fastCommandPollTimer is null)
        {
            return;
        }

        bool shouldPollFast = _isShutdownCountdownActive || _hasPendingExtraTimeRequest;
        if (shouldPollFast && !_fastCommandPollTimer.IsEnabled)
        {
            _fastCommandPollTimer.Start();
        }
        else if (!shouldPollFast && _fastCommandPollTimer.IsEnabled)
        {
            _fastCommandPollTimer.Stop();
        }
    }

    private async Task FastCommandPollTickAsync()
    {
        if (_isExiting
            || _firebaseBridge is null
            || !_firebaseBridge.IsInitialized
            || !_localConfig.IsDeviceLinked
            || (!_isShutdownCountdownActive && !_hasPendingExtraTimeRequest))
        {
            return;
        }

        if (Interlocked.Exchange(ref _isFastPolling, 1) == 1)
        {
            return;
        }

        try
        {
            await _firebaseBridge.PollPendingCommandsOnceAsync(HandlePendingCommandAsync);
        }
        catch
        {
            // Ignore transient polling errors
        }
        finally
        {
            Interlocked.Exchange(ref _isFastPolling, 0);
        }
    }

    private static void ExecuteMachineShutdown()
    {
        if (TryRequestShutdownViaServicePipe())
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/s /f /t 0",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch
        {
            // Best-effort shutdown fallback
        }
    }

    private static bool TryRequestShutdownViaServicePipe()
    {
        return TrySendPipeCommand(KidGuardConstants.PipeCommandShutdownNow);
    }

    private static bool TrySendPipeCommand(string commandLine)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", KidGuardConstants.ShutdownPipeName, PipeDirection.Out);
            client.Connect(1000);
            using var writer = new StreamWriter(client, Encoding.UTF8, bufferSize: 512, leaveOpen: false);
            writer.WriteLine(commandLine);
            writer.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void EvaluateDeviceLockAndCurfewOnUiThread()
    {
        if (_isExiting || !_localConfig.IsDeviceLinked || _isShutdownCountdownActive)
        {
            return;
        }

        if (IsParentModeActive())
        {
            SuppressAlertsForParentMode();
            return;
        }

        DeviceStatus? status = _latestDeviceStatus;
        if (status?.IsLockedByParent == true)
        {
            string lockMessage = string.IsNullOrWhiteSpace(_parentLockMessage)
                ? "Thiết bị đang tạm khóa theo yêu cầu của bố/mẹ."
                : _parentLockMessage;
            ShowLockAlertWindow(AlertDisplayMode.ParentLock, lockMessage);
            return;
        }

        _parentLockMessage = null;
        if (_alertWindow?.CurrentMode == AlertDisplayMode.ParentLock)
        {
            CloseAlertWindow();
        }

        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        bool isCurfewActive = TryGetActiveCurfewWindow(status, trustedLocalNow, out string startText, out string endText);
        if (!isCurfewActive)
        {
            _curfewShutdownTriggeredForPeriod = false;
            RestoreAfterCurfewCleared();
            return;
        }

        if (_curfewBypassUntilLocal > trustedLocalNow)
        {
            RestoreAfterCurfewCleared();
            return;
        }

        if (string.Equals(status?.CurfewAction?.Trim(), "SHUTDOWN", StringComparison.OrdinalIgnoreCase))
        {
            if (!_curfewShutdownTriggeredForPeriod)
            {
                _curfewShutdownTriggeredForPeriod = true;
                string body = $"Đã đến giờ giới nghiêm ({startText} - {endText}). Máy tính sẽ tự động tắt sau 60 giây.";
                _ = SendCurfewShutdownNotificationAsync(body);
                StartShutdownCountdown(60, body, trustedLocalNow, headerTitle: "🌙 Tắt máy theo giờ giới nghiêm");
            }

            return;
        }

        string curfewMessage = $"Đã đến giờ giới nghiêm ({startText} - {endText}), con đi ngủ nhé!";
        ShowLockAlertWindow(AlertDisplayMode.CurfewLock, curfewMessage);
    }

    private void RestoreAfterCurfewCleared()
    {
        if (_alertWindow?.CurrentMode != AlertDisplayMode.CurfewLock)
        {
            return;
        }

        ActivitySnapshot? snap = _activityMonitor?.GetCurrentSnapshot();
        if (snap is not null && snap.IsAlertShowing)
        {
            ShowOrUpdateTimeLimitAlertWindow(snap);
        }
        else
        {
            CloseAlertWindow();
        }
    }

    private void EvaluateFocusModeState(DeviceStatus? status)
    {
        DateTime utcNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        DateTime localNow = utcNow.ToLocalTime();

        DateTime? manualUntilUtc = status?.FocusModeUntil?.ToDateTime();
        bool manualActive = manualUntilUtc.HasValue && utcNow < manualUntilUtc.Value;
        bool autoActive = status?.IsAutoFocusScheduleActive(localNow) == true;
        bool allowEduYoutube = status?.AllowEducationalYoutubeInFocus == true;
        bool activeNow = !IsParentModeActive() && (manualActive || autoActive);

        bool wasActive = _isFocusModeCurrentlyActive;
        bool wasAutoActive = _lastAutoFocusScheduleActive;
        bool wasAllowEduYoutube = _lastAllowEducationalYoutubeInFocus;
        DateTime? prevManualUntilUtc = _lastAnnouncedFocusUntilUtc;

        DateTime? trackedManualUntil = manualActive ? manualUntilUtc : null;
        bool stateChanged = activeNow != wasActive
            || autoActive != wasAutoActive
            || allowEduYoutube != wasAllowEduYoutube
            || trackedManualUntil != prevManualUntilUtc;

        if (!stateChanged)
        {
            return;
        }

        _isFocusModeCurrentlyActive = activeNow;
        _lastAutoFocusScheduleActive = autoActive;
        _lastAllowEducationalYoutubeInFocus = allowEduYoutube;
        _lastAnnouncedFocusUntilUtc = trackedManualUntil;

        WriteRuntimeStateAtomic();
        _activityMonitor?.ReevaluatePolicyLimits();
        RefreshStatusWindowIfOpen();

        if (!wasActive && activeNow)
        {
            if (autoActive)
            {
                FocusScheduleItem? activeSchedule = status?.FocusSchedules
                    .FirstOrDefault(s => s is not null && s.IsActiveAt(localNow));
                string scheduleName = activeSchedule is not null && !string.IsNullOrWhiteSpace(activeSchedule.Name)
                    ? activeSchedule.Name.Trim()
                    : "Lịch học bài tự động";
                string endPart = activeSchedule is not null && !string.IsNullOrWhiteSpace(activeSchedule.EndTime)
                    ? $" đến {activeSchedule.EndTime.Trim()}"
                    : string.Empty;
                ShowBalloon(
                    6000,
                    "Giờ học bài tự động đã bắt đầu",
                    $"📚 {scheduleName}{endPart} đã kích hoạt.",
                    WinForms.ToolTipIcon.Info);
            }
            else if (manualActive)
            {
                DateTime localEnd = manualUntilUtc!.Value.ToLocalTime();
                ShowBalloon(
                    6000,
                    "Giờ học bài đã bắt đầu",
                    $"📚 Bố/mẹ đã bật Giờ học bài đến {localEnd:HH:mm}",
                    WinForms.ToolTipIcon.Info);
            }
        }
        else if (activeNow && wasActive)
        {
            if (autoActive && !wasAutoActive)
            {
                ShowBalloon(
                    5000,
                    "Giờ học bài tự động đã bắt đầu",
                    "📚 Lịch Giờ học bài định kỳ đã kích hoạt.",
                    WinForms.ToolTipIcon.Info);
            }
            else if (!autoActive && wasAutoActive)
            {
                ShowBalloon(
                    5000,
                    "Giờ học bài tự động đã kết thúc",
                    "Giờ học bài thủ công vẫn đang được bật.",
                    WinForms.ToolTipIcon.Info);
            }
            else if (manualActive && prevManualUntilUtc != manualUntilUtc)
            {
                DateTime localEnd = manualUntilUtc!.Value.ToLocalTime();
                ShowBalloon(
                    6000,
                    "Giờ học bài đã cập nhật",
                    $"📚 Bố/mẹ đã gia hạn Giờ học bài đến {localEnd:HH:mm}",
                    WinForms.ToolTipIcon.Info);
            }
        }
        else if (wasActive && !activeNow)
        {
            if (_alertWindow?.CurrentMode == AlertDisplayMode.FocusLock)
            {
                ActivitySnapshot? snap = _activityMonitor?.GetCurrentSnapshot();
                if (snap is not null && snap.IsAlertShowing)
                {
                    ShowOrUpdateTimeLimitAlertWindow(snap);
                }
                else
                {
                    CloseAlertWindow();
                }
            }

            if (!IsParentModeActive())
            {
                string endTitle = wasAutoActive && !prevManualUntilUtc.HasValue
                    ? "Giờ học bài tự động đã kết thúc"
                    : "Giờ học bài đã kết thúc";
                ShowBalloon(
                    5000,
                    endTitle,
                    "Con có thể sử dụng máy tính bình thường trở lại.",
                    WinForms.ToolTipIcon.Info);
            }
        }
    }

    private static Drawing.Icon LoadAppTrayIcon()
    {
        try
        {
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app_icon.ico");
            if (File.Exists(iconPath))
            {
                return new Drawing.Icon(iconPath);
            }

            var resourceStream = GetResourceStream(new Uri("pack://application:,,,/Assets/app_icon.ico"));
            if (resourceStream?.Stream is not null)
            {
                using Stream stream = resourceStream.Stream;
                return new Drawing.Icon(stream);
            }

            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(processPath) && File.Exists(processPath))
            {
                Drawing.Icon? extracted = Drawing.Icon.ExtractAssociatedIcon(processPath);
                if (extracted is not null)
                {
                    return extracted;
                }
            }
        }
        catch
        {
            // Fallback to embedded shield icon
        }

        return (Drawing.Icon)Drawing.SystemIcons.Shield.Clone();
    }

    private bool IsParentOrCurfewLockBlockingAutoClose()
    {
        if (IsParentModeActive())
        {
            return false;
        }

        if (_latestDeviceStatus?.IsLockedByParent == true)
        {
            return true;
        }

        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        return TryGetActiveCurfewWindow(_latestDeviceStatus, trustedLocalNow, out _, out _)
            && _curfewBypassUntilLocal <= trustedLocalNow;
    }

    private static bool TryGetActiveCurfewWindow(
        DeviceStatus? status,
        DateTime localNow,
        out string startText,
        out string endText)
    {
        startText = string.Empty;
        endText = string.Empty;

        if (status is null || !status.CurfewEnabled)
        {
            return false;
        }

        bool isWeekend = localNow.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        string? rawStart = isWeekend
            ? (!string.IsNullOrWhiteSpace(status.WeekendCurfewStart) ? status.WeekendCurfewStart : "22:30")
            : status.CurfewStart;
        string? rawEnd = isWeekend
            ? (!string.IsNullOrWhiteSpace(status.WeekendCurfewEnd) ? status.WeekendCurfewEnd : "07:00")
            : status.CurfewEnd;

        EffectiveCurfewResult effectiveCurfew = AppQuotaEvaluator.ComputeEffectiveCurfew(
            rawStart,
            rawEnd,
            status.TodayOverride,
            localNow);
        if (effectiveCurfew.IsDisabledToday)
        {
            return false;
        }

        if (!TryParseHourMinute(effectiveCurfew.EffectiveStartHHmm, out TimeSpan start)
            || !TryParseHourMinute(effectiveCurfew.EffectiveEndHHmm, out TimeSpan end)
            || start == end)
        {
            return false;
        }

        TimeSpan now = localNow.TimeOfDay;
        bool isActive = start > end
            ? (now >= start || now < end)
            : (now >= start && now < end);

        startText = $"{start.Hours:D2}:{start.Minutes:D2}";
        endText = $"{end.Hours:D2}:{end.Minutes:D2}";
        return isActive;
    }

    private static bool TryParseHourMinute(string? raw, out TimeSpan result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return TimeSpan.TryParseExact(
            raw.Trim(),
            [@"hh\:mm", @"h\:mm"],
            CultureInfo.InvariantCulture,
            out result);
    }

    private async Task SendCurfewShutdownNotificationAsync(string body)
    {
        if (_firebaseBridge is null || !_firebaseBridge.IsInitialized || !_localConfig.IsDeviceLinked)
        {
            return;
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                $"🌙 [{_localConfig.DeviceName}] Tắt máy theo giờ giới nghiêm",
                body,
                new Dictionary<string, string>
                {
                    ["type"] = KidGuardConstants.NotificationTypeCurfewShutdown,
                    ["deviceId"] = _localConfig.DeviceId
                });
        }
        catch
        {
            // Best-effort curfew shutdown notification
        }
    }

    private void ShowLockAlertWindow(AlertDisplayMode lockMode, string message, DateTime? sentLocalTime = null)
    {
        if (_isExiting || _isShutdownCountdownActive)
        {
            return;
        }

        AlertWindow window = EnsureAlertWindowCreated();
        if (window.CurrentMode != lockMode
            || !window.IsVisible
            || !string.Equals(_lastDisplayedLockMessage, message, StringComparison.Ordinal))
        {
            _lastDisplayedLockMessage = message;
            window.ConfigureMode(
                lockMode,
                parentMessage: message,
                sentLocalTime: sentLocalTime,
                requireClose: true);
        }

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();
    }

    private AlertWindow EnsureAlertWindowCreated()
    {
        if (_alertWindow is null)
        {
            _alertWindow = new AlertWindow(
                HandleRequestExtraTimeAsync,
                () => _extraTimeCooldownUntilUtc,
                cooldownUntil => _extraTimeCooldownUntilUtc = cooldownUntil);
            _alertWindow.Closed += (_, _) => _alertWindow = null;
        }

        _alertWindow.UpdateRewardBank(_latestDeviceStatus?.RewardBankMinutes ?? 0);
        return _alertWindow;
    }

    private void ShowOrUpdateTimeLimitAlertWindow(ActivitySnapshot snapshot)
    {
        if (_isExiting || _isShutdownCountdownActive || IsParentModeActive())
        {
            return;
        }

        AlertWindow window = EnsureAlertWindowCreated();
        if (snapshot.IsDailyQuotaExhausted)
        {
            string quotaMessage = $"Con đã dùng hết hạn mức giải trí hôm nay ({snapshot.DailyLimitMinutes} phút). Hãy nghỉ ngơi hoặc xin bố/mẹ đổi phút thưởng nhé!";
            if (window.CurrentMode != AlertDisplayMode.DailyQuotaExhausted
                || !window.IsVisible
                || !string.Equals(_lastDisplayedLockMessage, quotaMessage, StringComparison.Ordinal))
            {
                _lastDisplayedLockMessage = quotaMessage;
                window.ConfigureMode(AlertDisplayMode.DailyQuotaExhausted, parentMessage: quotaMessage);
            }
        }
        else if (window.CurrentMode != AlertDisplayMode.TimeLimit || !window.IsVisible)
        {
            window.ConfigureMode(AlertDisplayMode.TimeLimit);
        }

        window.UpdateRewardBank(_latestDeviceStatus?.RewardBankMinutes ?? 0);
        window.UpdateActivity(snapshot.ActiveSeconds, snapshot.CurrentApp, snapshot.CurrentWindowTitle);

        if (!window.IsVisible)
        {
            window.Show();
        }

        window.Activate();
    }

    private void CloseAlertWindow()
    {
        if (_alertWindow is null)
        {
            return;
        }

        AlertWindow window = _alertWindow;
        _alertWindow = null;
        _lastDisplayedLockMessage = null;
        window.CloseFromCode();
    }

    private void ShowStatusWindow() => ShowStatusWindow(toggleIfVisible: false);

    private void ShowStatusWindow(bool toggleIfVisible)
    {
        if (_firebaseBridge is null)
        {
            return;
        }

        if (_statusWindow is not null && _statusWindow.IsVisible && toggleIfVisible)
        {
            _statusWindow.Hide();
            return;
        }

        if (_statusWindow is null)
        {
            _statusWindow = new StatusWindow(
                ShowQrPairingWindow,
                () => _ = ShowLoginWindowFromUserActionAsync());
            _statusWindow.Closed += (_, _) => _statusWindow = null;
        }

        _statusWindow.UpdateInfo(
            _localConfig,
            _firebaseBridge.CurrentConfig,
            _connectionStatus,
            _firebaseBridge.LastConfigSyncUtc,
            _activityMonitor?.GetCurrentSnapshot(),
            _latestDeviceStatus,
            _dailyStatsManager?.GetSnapshot(5),
            _lastAuthState);

        _statusWindow.PositionNearTray();

        if (!_statusWindow.IsVisible)
        {
            _statusWindow.Show();
        }

        if (_statusWindow.WindowState == WindowState.Minimized)
        {
            _statusWindow.WindowState = WindowState.Normal;
        }

        _statusWindow.PositionNearTray();
        _statusWindow.Activate();
    }

    private void ShowQrPairingWindow()
    {
        if (_isExiting)
        {
            return;
        }

        if (_qrPairingWindow is null)
        {
            _qrPairingWindow = new QrPairingWindow(_localConfig);
            _qrPairingWindow.Closed += (_, _) => _qrPairingWindow = null;
        }

        if (!_qrPairingWindow.IsVisible)
        {
            _qrPairingWindow.Show();
        }

        if (_qrPairingWindow.WindowState == WindowState.Minimized)
        {
            _qrPairingWindow.WindowState = WindowState.Normal;
        }

        _qrPairingWindow.Activate();
    }

    private async Task CheckForUpdatesSilentlyOnStartupAsync()
    {
        if (_isExiting)
        {
            return;
        }

        DateTime nowUtc = DateTime.UtcNow;
        if (_localConfig.LastUpdateCheckUtc.HasValue
            && (nowUtc - _localConfig.LastUpdateCheckUtc.Value) < TimeSpan.FromHours(24))
        {
            return;
        }

        (bool hasUpdate, string latestVersion, string releaseUrl) = await GitHubUpdateChecker.CheckForUpdateAsync();
        if (_isExiting)
        {
            return;
        }

        _localConfig.LastUpdateCheckUtc = DateTime.UtcNow;
        try
        {
            LocalConfigManager.Save(_localConfig);
        }
        catch
        {
            // Non-critical if local config write fails
        }

        if (hasUpdate && !string.IsNullOrWhiteSpace(releaseUrl))
        {
            ShowBalloon(
                6000,
                $"KidGuard có phiên bản mới (v{latestVersion})",
                "Nhấp chuột phải vào biểu tượng KidGuard -> Kiểm tra cập nhật để tải về.",
                WinForms.ToolTipIcon.Info);
        }
    }

    private async Task CheckForUpdatesManuallyAsync()
    {
        if (_isExiting)
        {
            return;
        }

        (bool hasUpdate, string latestVersion, string releaseUrl) = await GitHubUpdateChecker.CheckForUpdateAsync();
        if (_isExiting)
        {
            return;
        }

        _localConfig.LastUpdateCheckUtc = DateTime.UtcNow;
        try
        {
            LocalConfigManager.Save(_localConfig);
        }
        catch
        {
            // Non-critical if local config write fails
        }

        Dispatcher.Invoke(() =>
        {
            if (hasUpdate && !string.IsNullOrWhiteSpace(releaseUrl))
            {
                MessageBoxResult answer = System.Windows.MessageBox.Show(
                    $"Đã có phiên bản KidGuard mới: v{latestVersion} (hiện tại: v{KidGuardConstants.AppVersion}).\n\nBạn có muốn mở trang tải về không?",
                    "KidGuard - Có bản cập nhật mới",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);

                if (answer == MessageBoxResult.Yes)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = releaseUrl,
                            UseShellExecute = true
                        });
                    }
                    catch
                    {
                        // Ignore browser launch errors
                    }
                }
            }
            else
            {
                System.Windows.MessageBox.Show(
                    $"Bạn đang sử dụng phiên bản KidGuard mới nhất (v{KidGuardConstants.AppVersion}).",
                    "KidGuard - Kiểm tra cập nhật",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        });
    }

    private void ToggleAutoStartup()
    {
        if (_isExiting || _firebaseBridge is null)
        {
            return;
        }

        if (WindowsStartupManager.IsEnabled())
        {
            if (!PromptParentAccessCode("Nhập mã truy cập phụ huynh để tắt khởi động cùng Windows:"))
            {
                RefreshStartupMenuCheckedState();
                return;
            }

            bool disabled = WindowsStartupManager.SetEnabled(false);
            _localConfig.AutoStartWithWindows = !disabled;
            LocalConfigManager.Save(_localConfig);
            RefreshStartupMenuCheckedState();

            if (!disabled)
            {
                ShowBalloon(
                    4000,
                    "KidGuard",
                    "Không thể tắt khởi động cấp hệ thống do thiếu quyền Administrator.",
                    WinForms.ToolTipIcon.Warning);
            }

            return;
        }

        WindowsStartupManager.SetEnabled(true);
        _localConfig.AutoStartWithWindows = true;
        LocalConfigManager.Save(_localConfig);
        RefreshStartupMenuCheckedState();
    }

    private void RefreshStartupMenuCheckedState()
    {
        if (_startupMenuItem is null)
        {
            return;
        }

        bool enabled = WindowsStartupManager.IsEnabled();
        if (Dispatcher.CheckAccess())
        {
            _startupMenuItem.Checked = enabled;
        }
        else
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_startupMenuItem is not null)
                {
                    _startupMenuItem.Checked = enabled;
                }
            });
        }
    }

    private string ResolveExpectedPinHash()
    {
        string? configuredHash = _firebaseBridge?.CurrentConfig.ParentPinHash;
        return !string.IsNullOrWhiteSpace(configuredHash)
            ? configuredHash
            : PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin);
    }

    private bool PromptParentAccessCode(string promptMessage)
    {
        bool requireOneTimeOnly = _firebaseBridge?.CurrentConfig.RequireOneTimeCodeOnPc == true;
        var pinDialog = new PinPromptWindow(
            VerifyParentAccessCodeForUiAsync,
            promptMessage,
            requireOneTimeOnly);
        return pinDialog.ShowDialog() == true;
    }

    private async Task<(bool IsValid, string? ErrorMessage)> VerifyParentAccessCodeForUiAsync(string enteredCode)
    {
        if (string.IsNullOrWhiteSpace(enteredCode))
        {
            return (false, "Vui lòng nhập mã truy cập phụ huynh.");
        }

        string trimmedCode = enteredCode.Trim();
        bool requireOneTimeOnly = _firebaseBridge?.CurrentConfig.RequireOneTimeCodeOnPc == true;

        if (_firebaseBridge is not null)
        {
            (bool isValid, string method, string? errorMessage) =
                await _firebaseBridge.VerifyParentAccessCodeAsync(trimmedCode);

            if (isValid)
            {
                return (true, null);
            }

            bool pipeUnreachable = string.Equals(method, "NONE", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(errorMessage)
                && errorMessage.StartsWith("Không thể xác thực qua dịch vụ KidGuard:", StringComparison.OrdinalIgnoreCase);

            if (pipeUnreachable)
            {
                if (!requireOneTimeOnly && PinHasher.VerifyPin(trimmedCode, ResolveExpectedPinHash()))
                {
                    return (true, null);
                }

                return (false, requireOneTimeOnly
                    ? "Không kết nối được dịch vụ KidGuard để kiểm tra mã 6 số 1 lần."
                    : "Không kết nối được dịch vụ KidGuard và mã PIN cục bộ không đúng.");
            }

            return (false, string.IsNullOrWhiteSpace(errorMessage)
                ? (requireOneTimeOnly
                    ? "Mã 6 số 1 lần không đúng hoặc đã hết hạn."
                    : "Mã truy cập phụ huynh không đúng hoặc đã hết hạn.")
                : errorMessage);
        }

        if (!requireOneTimeOnly && PinHasher.VerifyPin(trimmedCode, ResolveExpectedPinHash()))
        {
            return (true, null);
        }

        return (false, requireOneTimeOnly
            ? "Không thể kiểm tra mã 6 số 1 lần khi dịch vụ chưa sẵn sàng."
            : "Mã truy cập phụ huynh không đúng.");
    }

    private bool IsCurrentlyUnlocked()
    {
        if (ProtectionUnlockTokenManager.IsProtectionUnlocked(_localConfig.DeviceId, out DateTime fileExpiresUtc))
        {
            _isProtectionUnlocked = true;
            _protectionUnlockedUntilUtc = fileExpiresUtc;
            return true;
        }

        if (_isProtectionUnlocked && DateTime.UtcNow < _protectionUnlockedUntilUtc)
        {
            return true;
        }

        _isProtectionUnlocked = false;
        _protectionUnlockedUntilUtc = DateTime.MinValue;
        return false;
    }

    private void RefreshProtectionMenuState()
    {
        if (_protectionMenuItem is null || _uninstallMenuItem is null)
        {
            return;
        }

        bool unlocked = IsCurrentlyUnlocked();
        Action apply = () =>
        {
            if (_protectionMenuItem is not null)
            {
                _protectionMenuItem.Text = unlocked
                    ? "Khóa lại bảo vệ ngay"
                    : "Mở khóa bảo vệ để gỡ/bảo trì (Cần PIN)";
            }

            if (_uninstallMenuItem is not null)
            {
                _uninstallMenuItem.Visible = unlocked;
            }
        };

        if (Dispatcher.CheckAccess())
        {
            apply();
        }
        else
        {
            Dispatcher.BeginInvoke(apply);
        }
    }

    private void UnlockProtectionForMaintenance()
    {
        ProtectionUnlockTokenManager.CreateSignedToken(
            _localConfig.DeviceId,
            TimeSpan.FromMinutes(KidGuardConstants.ProtectionUnlockMinutes),
            out long expiresUnix,
            out string signature);

        ProtectionUnlockTokenManager.TryWriteTokenFile(_localConfig.DeviceId, expiresUnix, signature);
        TrySendPipeCommand($"{KidGuardConstants.PipeCommandUnlockProtection}|{expiresUnix}|{_localConfig.DeviceId}|{signature}");

        _isProtectionUnlocked = true;
        _protectionUnlockedUntilUtc = DateTimeOffset.FromUnixTimeSeconds(expiresUnix).UtcDateTime;
        RefreshProtectionMenuState();
    }

    private void LockProtectionNow()
    {
        TrySendPipeCommand(KidGuardConstants.PipeCommandLockProtection);
        ProtectionUnlockTokenManager.TryDeleteTokenFile();
        _isProtectionUnlocked = false;
        _protectionUnlockedUntilUtc = DateTime.MinValue;
        RefreshProtectionMenuState();

        ShowBalloon(
            3500,
            "KidGuard - Đã bật khóa bảo vệ",
            "Lá chắn chống gỡ cài đặt và bảo vệ DNS đã được kích hoạt trở lại.",
            WinForms.ToolTipIcon.Info);
    }

    private void ToggleProtectionLock()
    {
        if (_isExiting)
        {
            return;
        }

        if (IsCurrentlyUnlocked())
        {
            LockProtectionNow();
            return;
        }

        if (!PromptParentAccessCode("Nhập mã truy cập phụ huynh để mở khóa bảo vệ (15 phút):"))
        {
            return;
        }

        UnlockProtectionForMaintenance();
        System.Windows.MessageBox.Show(
            "Đã mở khóa bảo vệ trong 15 phút. Bạn có thể tắt ứng dụng hoặc gỡ cài đặt KidGuard ngay bây giờ.",
            "KidGuard - Đã mở khóa bảo vệ",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void LaunchUninstaller()
    {
        if (!IsCurrentlyUnlocked())
        {
            System.Windows.MessageBox.Show(
                "Vui lòng chọn 'Mở khóa bảo vệ để gỡ/bảo trì (Cần PIN)' và nhập mã PIN phụ huynh trước khi gỡ cài đặt.",
                "KidGuard đang được bảo vệ",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        string candidate = Path.Combine(AppContext.BaseDirectory, "unins000.exe");
        if (!File.Exists(candidate))
        {
            candidate = @"C:\Program Files\KidGuard\unins000.exe";
        }

        if (!File.Exists(candidate))
        {
            System.Windows.MessageBox.Show(
                "Không tìm thấy trình gỡ cài đặt unins000.exe. Bạn có thể gỡ KidGuard trong Windows Settings -> Installed Apps.",
                "KidGuard",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = candidate,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Không thể khởi chạy trình gỡ cài đặt: {ex.Message}",
                "KidGuard",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void PromptAndExit()
    {
        if (_isExiting)
        {
            return;
        }

        if (IsCurrentlyUnlocked())
        {
            _ = ExitApplicationAsync();
            return;
        }

        if (PromptParentAccessCode("Nhập mã truy cập phụ huynh để thoát KidGuard:"))
        {
            UnlockProtectionForMaintenance();
            _ = ExitApplicationAsync();
        }
    }

    private async Task ExitApplicationAsync()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _startupCts?.Cancel();
        _shutdownCountdownTimer?.Stop();
        _fastCommandPollTimer?.Stop();
        _curfewCheckTimer?.Stop();
        _offlineQueueFlushTimer?.Stop();
        _networkTimeSyncTimer?.Stop();
        _eyeCareTimer?.Stop();
        _weeklyDigestTimer?.Stop();
        StopAndDisposeActivityMonitor();

        try
        {
            if (_firebaseBridge is not null)
            {
                if (_firebaseBridge.IsInitialized && _localConfig.IsDeviceLinked)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    try
                    {
                        await _firebaseBridge.UpdateDeviceOnlineStatusAsync(false, cts.Token);
                    }
                    catch
                    {
                        // Best-effort offline mark on exit
                    }
                }

                _firebaseBridge.DeviceDeletedRemotely -= OnDeviceDeletedRemotely;
                _firebaseBridge.DetailedServiceNotificationReceived -= OnDetailedServiceNotificationReceived;
#if KIDGUARD_INTERNAL_ONLY
                _firebaseBridge.StudyExamAiBlockStateChanged -= OnStudyExamAiBlockStateChanged;
                _firebaseBridge.StudyProtectionSnapshotUpdated -= OnStudyProtectionSnapshotUpdated;
#endif
                _firebaseBridge.GlobalConfigChanged -= OnGlobalConfigUpdated;
                await _firebaseBridge.DisposeAsync();
                _firebaseBridge = null;
            }
        }
        finally
        {
            Dispatcher.Invoke(() =>
            {
                CloseAlertWindow();
                _downloadApprovalWindow?.Close();
                _statusWindow?.Close();
                _qrPairingWindow?.Close();
                _activeLoginWindow?.Close();
                CleanupResources();
                Shutdown(0);
            });
        }
    }

    private void RefreshStatusWindowIfOpen(ActivitySnapshot? snapshot = null)
    {
        if (_statusWindow is null || _firebaseBridge is null)
        {
            return;
        }

        _statusWindow.UpdateInfo(
            _localConfig,
            _firebaseBridge.CurrentConfig,
            _connectionStatus,
            _firebaseBridge.LastConfigSyncUtc,
            snapshot ?? _activityMonitor?.GetCurrentSnapshot(),
            _latestDeviceStatus,
            _dailyStatsManager?.GetSnapshot(5),
            _lastAuthState);
    }

    private void UpdateLinkMenuVisibility()
    {
        if (_linkMenuItem is null)
        {
            return;
        }

        bool needsLinkOrLogin = !_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId)
            || (_firebaseBridge?.IsCloudSharedMode == true && _lastAuthState?.IsAuthenticated != true);

        Dispatcher.BeginInvoke(() =>
        {
            if (_linkMenuItem is not null)
            {
                _linkMenuItem.Visible = true;
                _linkMenuItem.Text = needsLinkOrLogin
                    ? "Đăng nhập / Liên kết tài khoản"
                    : "Đăng nhập / Liên kết tài khoản (Cần PIN)";
            }
        });
    }

    private void UpdateTrayTooltip(string text)
    {
        if (_notifyIcon is null)
        {
            return;
        }

        string safeText = TrayIconFactory.BuildSafeTooltip(text);
        Dispatcher.BeginInvoke(() =>
        {
            if (_notifyIcon is not null)
            {
                _notifyIcon.Text = safeText;
            }
        });
    }

    private void UpdateTrayVisualState(TrayVisualState state, string line1, string? line2 = null, string? line3 = null)
    {
        if (_notifyIcon is null)
        {
            return;
        }

        string tooltip = TrayIconFactory.BuildSafeTooltip(line1, line2, line3);
        Dispatcher.BeginInvoke(() =>
        {
            if (_notifyIcon is null)
            {
                return;
            }

            if (_lastTrayVisualState != state && _trayIconFactory is not null)
            {
                _lastTrayVisualState = state;
                _trayIcon = _trayIconFactory.GetIcon(state);
                _notifyIcon.Icon = _trayIcon;
            }

            _notifyIcon.Text = tooltip;
        });
    }

    private void ShowBalloon(int timeoutMs, string title, string message, WinForms.ToolTipIcon icon)
    {
        if (_notifyIcon is null)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            _notifyIcon?.ShowBalloonTip(timeoutMs, title, message, icon);
        });
    }

    private static string FormatAppDisplay(string? currentApp)
    {
        return string.IsNullOrWhiteSpace(currentApp) ? "ứng dụng giải trí" : currentApp;
    }

    private bool IsParentModeActive()
    {
        DateTime? untilUtc = _parentModeUntilUtc;
        if (!untilUtc.HasValue)
        {
            return false;
        }

        DateTime parentModeUntilLocal = untilUtc.Value.ToLocalTime();
        return NetworkTimeService.Instance.GetTrustedLocalNow() < parentModeUntilLocal;
    }

    private void RestorePersistedRuntimeStateOnStartup()
    {
        try
        {
            RuntimeState persisted = RuntimeStateManager.ReadOrDefault();
            if (persisted.ParentModeUntilUtc.HasValue)
            {
                DateTime utc = DateTime.SpecifyKind(persisted.ParentModeUntilUtc.Value, DateTimeKind.Utc);
                if (NetworkTimeService.Instance.GetTrustedLocalNow() < utc.ToLocalTime())
                {
                    _parentModeUntilUtc = utc;
                    _isParentModeCurrentlyActive = true;
                    _lastAnnouncedParentUntilUtc = utc;
                }
            }
        }
        catch
        {
            // Ignore unreadable persisted runtime state
        }
    }

    private void WriteRuntimeStateAtomic()
    {
        try
        {
            DateTime? activeParentUntilUtc = IsParentModeActive() ? _parentModeUntilUtc : null;
            DateTime? activeFocusUntilUtc = _latestDeviceStatus?.FocusModeUntil?.ToDateTime();
            DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
            bool isAutoFocusActive = _latestDeviceStatus?.IsAutoFocusScheduleActive(trustedLocalNow) == true;
            bool allowEduYoutube = _latestDeviceStatus?.AllowEducationalYoutubeInFocus == true;

            var state = new RuntimeState
            {
                ParentModeUntilUtc = activeParentUntilUtc,
                FocusModeUntilUtc = activeFocusUntilUtc,
                TimeOffsetSeconds = NetworkTimeService.Instance.TimeOffsetSeconds,
                AllowEducationalYoutubeInFocus = allowEduYoutube,
                IsAutoFocusScheduleActive = isAutoFocusActive
            };

            RuntimeStateManager.WriteAtomic(state);
        }
        catch
        {
            // Best-effort runtime state sync to Service
        }
    }

    private async Task EvaluateWeeklyDigestTickAsync()
    {
        if (_isExiting
            || _firebaseBridge is null
            || !_firebaseBridge.IsInitialized
            || !_localConfig.IsDeviceLinked
            || string.IsNullOrWhiteSpace(_localConfig.DeviceId)
            || _dailyStatsManager is null)
        {
            return;
        }

        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        if (trustedLocalNow.DayOfWeek != DayOfWeek.Sunday || trustedLocalNow.Hour < 20)
        {
            return;
        }

        string weekLabel = $"{ISOWeek.GetYear(trustedLocalNow)}-W{ISOWeek.GetWeekOfYear(trustedLocalNow):D2}";
        if (string.Equals(_dailyStatsManager.GetLastSentDigestWeekLabel(), weekLabel, StringComparison.Ordinal))
        {
            return;
        }

        if (!await _weeklyDigestGate.WaitAsync(0))
        {
            return;
        }

        try
        {
            if (_isExiting
                || _firebaseBridge is null
                || !_firebaseBridge.IsInitialized
                || !_localConfig.IsDeviceLinked)
            {
                return;
            }

            if (string.Equals(_dailyStatsManager.GetLastSentDigestWeekLabel(), weekLabel, StringComparison.Ordinal))
            {
                return;
            }

            WeeklyDigest digest = _dailyStatsManager.BuildWeeklyDigest(
                trustedLocalNow,
                _latestDeviceStatus?.RewardBankMinutes ?? 0);

            await _firebaseBridge.UpdateWeeklyDigestAsync(digest);
            _dailyStatsManager.MarkDigestSent(weekLabel, digest.TotalActiveMinutes);

            try
            {
                string diffText = digest.DiffPercent switch
                {
                    > 0 => $" (+{digest.DiffPercent}% so với tuần trước)",
                    < 0 => $" ({digest.DiffPercent}% so với tuần trước)",
                    _ => string.Empty
                };

                await _firebaseBridge.SendPushNotificationAsync(
                    $"📊 Báo cáo tuần {weekLabel} - {_localConfig.DeviceName}",
                    $"Giải trí: {digest.TotalActiveMinutes} phút{diffText} | Chặn web: {digest.BlockedCount} | Cảnh báo: {digest.SecurityAlertCount}",
                    new Dictionary<string, string>
                    {
                        ["type"] = KidGuardConstants.NotificationTypeWeeklyDigest,
                        ["deviceId"] = _localConfig.DeviceId,
                        ["weekLabel"] = weekLabel
                    });
            }
            catch
            {
                // Best-effort FCM push notification after WeeklyDigest document update
            }
        }
        catch
        {
            // Keep resilient; will retry on the next 10-minute timer tick
        }
        finally
        {
            _weeklyDigestGate.Release();
        }
    }

    private void EvaluateParentModeState(DeviceStatus? status, bool syncFromRemote)
    {
        if (syncFromRemote && status is not null)
        {
            _parentModeUntilUtc = status.ParentModeUntil?.ToDateTime();
        }

        bool activeNow = IsParentModeActive();
        if (activeNow)
        {
            DateTime untilUtc = _parentModeUntilUtc!.Value;
            DateTime untilLocal = untilUtc.ToLocalTime();
            UpdateTrayTooltip($"KidGuard - Chế độ Phụ huynh đến {untilLocal:HH:mm}");
            SuppressAlertsForParentMode();

            if (!_isParentModeCurrentlyActive || _lastAnnouncedParentUntilUtc != untilUtc)
            {
                _isParentModeCurrentlyActive = true;
                _lastAnnouncedParentUntilUtc = untilUtc;
                WriteRuntimeStateAtomic();
                RefreshParentModeMenuState();
                _activityMonitor?.ReevaluatePolicyLimits();
            }
        }
        else if (_isParentModeCurrentlyActive)
        {
            _isParentModeCurrentlyActive = false;
            _lastAnnouncedParentUntilUtc = null;
            _parentModeUntilUtc = null;
            if (_latestDeviceStatus is not null)
            {
                _latestDeviceStatus.ParentModeUntil = null;
            }

            WriteRuntimeStateAtomic();
            RefreshParentModeMenuState();
            UpdateDefaultTrayTooltip();
            _activityMonitor?.ReevaluatePolicyLimits();
            EvaluateDeviceLockAndCurfewOnUiThread();
            RefreshStatusWindowIfOpen();

            ShowBalloon(
                5000,
                "Chế độ Phụ huynh đã kết thúc",
                "KidGuard đã tự động kích hoạt lại chế độ bảo vệ.",
                WinForms.ToolTipIcon.Info);
        }
    }

    private void SuppressAlertsForParentMode()
    {
        if (_isShutdownCountdownActive)
        {
            return;
        }

        if (_alertWindow?.CurrentMode is AlertDisplayMode.TimeLimit
            or AlertDisplayMode.DailyQuotaExhausted
            or AlertDisplayMode.PerAppLimitExceeded
            or AlertDisplayMode.CurfewLock
            or AlertDisplayMode.FocusLock)
        {
            CloseAlertWindow();
        }
    }

    private void RefreshParentModeMenuState()
    {
        if (_parentModeMenuItem is null || _disableParentModeMenuItem is null)
        {
            return;
        }

        bool active = IsParentModeActive();
        Action apply = () =>
        {
            if (_parentModeMenuItem is not null)
            {
                _parentModeMenuItem.Visible = !active;
            }

            if (_disableParentModeMenuItem is not null)
            {
                _disableParentModeMenuItem.Visible = active;
                if (active && _parentModeUntilUtc.HasValue)
                {
                    int remMin = Math.Max(0, (int)Math.Ceiling((_parentModeUntilUtc.Value - NetworkTimeService.Instance.GetTrustedUtcNow()).TotalMinutes));
                    _disableParentModeMenuItem.Text = $"Chế độ bố mẹ (còn {remMin}p)";
                }
            }
        };

        if (Dispatcher.CheckAccess())
        {
            apply();
        }
        else
        {
            Dispatcher.BeginInvoke(apply);
        }
    }

    private void EnableParentModeFromTrayWithPin(int minutes)
    {
        if (_isExiting || minutes <= 0)
        {
            return;
        }

        if (!PromptParentAccessCode($"Nhập mã truy cập phụ huynh để bật chế độ Bố/mẹ dùng máy ({minutes} phút):"))
        {
            return;
        }

        DateTime untilUtc = NetworkTimeService.Instance.GetTrustedUtcNow().AddMinutes(minutes);
        DateTime untilLocal = untilUtc.ToLocalTime();
        string summary = $"Bố/mẹ bật chế độ Phụ huynh {minutes} phút từ PC (đến {untilLocal:HH:mm})";

        _parentModeUntilUtc = untilUtc;
        if (_latestDeviceStatus is not null)
        {
            _latestDeviceStatus.ParentModeUntil = Timestamp.FromDateTime(untilUtc);
            _latestDeviceStatus.LastActionSummary = summary;
        }

        _isParentModeCurrentlyActive = true;
        _lastAnnouncedParentUntilUtc = untilUtc;
        WriteRuntimeStateAtomic();

        SuppressAlertsForParentMode();
        UpdateTrayTooltip($"KidGuard - Chế độ Phụ huynh đến {untilLocal:HH:mm}");
        RefreshParentModeMenuState();
        _activityMonitor?.ReevaluatePolicyLimits();
        RefreshStatusWindowIfOpen();

        ShowBalloon(
            5000,
            "Chế độ Phụ huynh đã bật",
            $"KidGuard tạm dừng giám sát đến {untilLocal:HH:mm}.",
            WinForms.ToolTipIcon.Info);

        if (_firebaseBridge is not null && _firebaseBridge.IsInitialized && _localConfig.IsDeviceLinked)
        {
            _ = UpdateParentModeOnFirestoreBestEffortAsync(Timestamp.FromDateTime(untilUtc), summary);
        }
    }

    private void DisableParentModeFromTray()
    {
        if (_isExiting)
        {
            return;
        }

        const string summary = "Bố/mẹ đã tắt chế độ Phụ huynh từ PC";
        _parentModeUntilUtc = null;
        if (_latestDeviceStatus is not null)
        {
            _latestDeviceStatus.ParentModeUntil = null;
            _latestDeviceStatus.LastActionSummary = summary;
        }

        _isParentModeCurrentlyActive = false;
        _lastAnnouncedParentUntilUtc = null;
        WriteRuntimeStateAtomic();

        UpdateDefaultTrayTooltip();
        RefreshParentModeMenuState();
        _activityMonitor?.ReevaluatePolicyLimits();
        EvaluateDeviceLockAndCurfewOnUiThread();
        RefreshStatusWindowIfOpen();

        ShowBalloon(
            5000,
            "Chế độ Phụ huynh đã tắt",
            "KidGuard đã bật lại chế độ bảo vệ ngay lập tức.",
            WinForms.ToolTipIcon.Info);

        if (_firebaseBridge is not null && _firebaseBridge.IsInitialized && _localConfig.IsDeviceLinked)
        {
            _ = UpdateParentModeOnFirestoreBestEffortAsync(null, summary);
        }
    }

    private async Task UpdateParentModeOnFirestoreBestEffortAsync(Timestamp? parentModeUntil, string summary)
    {
        try
        {
            if (_firebaseBridge is not null && _firebaseBridge.IsInitialized)
            {
                await _firebaseBridge.SetParentModeAsync(parentModeUntil, summary);
            }
        }
        catch
        {
            // Keep local Parent Mode resilient when offline
        }
    }

    private void UpdateDefaultTrayTooltip()
    {
        DateTime trustedUtcNow = NetworkTimeService.Instance.GetTrustedUtcNow();
        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        bool isParentMode = IsParentModeActive();
        bool isLinked = _localConfig.IsDeviceLinked && !string.IsNullOrWhiteSpace(_localConfig.DeviceId);
        bool isOffline = _connectionStatus.Contains("Ngoại tuyến", StringComparison.OrdinalIgnoreCase)
            || _connectionStatus.Contains("Chờ kết nối", StringComparison.OrdinalIgnoreCase);
        bool isLocked = _latestDeviceStatus?.IsLockedByParent == true;
        bool isStudy = _latestDeviceStatus?.FocusModeUntil.HasValue == true && trustedUtcNow < _latestDeviceStatus.FocusModeUntil.Value.ToDateTime()
            || _latestDeviceStatus?.IsAutoFocusScheduleActive(trustedLocalNow) == true
            || _latestDeviceStatus?.IsExamAllowlistModeActive(trustedUtcNow) == true;

        ActivitySnapshot? snap = _activityMonitor?.GetCurrentSnapshot();
        int effectiveLimit = snap is not null && snap.LimitSeconds > 0 ? snap.LimitSeconds + Math.Max(0, snap.BonusSeconds) : 0;
        int? remainingSec = effectiveLimit > 0 && snap is not null ? Math.Max(0, effectiveLimit - snap.ActiveSeconds) : null;
        bool isExhausted = remainingSec.HasValue && remainingSec.Value <= 0 && effectiveLimit > 0;
        bool isLowTime = remainingSec.HasValue && remainingSec.Value > 0 && remainingSec.Value <= 300;
        bool isBreak = snap is not null && snap.BreakSeconds > 0 && snap.ActiveSeconds > 0;

        TrayVisualState state = TrayIconFactory.ResolveVisualState(
            isLinked,
            !isOffline,
            isParentMode,
            isLocked,
            isStudy,
            isExhausted,
            isLowTime,
            snap is not null && snap.ActiveSeconds > 0 && !isBreak,
            isBreak);

        if (isParentMode && _parentModeUntilUtc.HasValue)
        {
            UpdateTrayVisualState(
                state,
                "KidGuard • Chế độ bố mẹ",
                $"Kết thúc lúc {_parentModeUntilUtc.Value.ToLocalTime():HH:mm}");
            return;
        }

        if (!isLinked)
        {
            UpdateTrayVisualState(state, "KidGuard • Chưa liên kết");
            return;
        }

        string line2 = isOffline
            ? "Bảo vệ cục bộ vẫn hoạt động"
            : (remainingSec.HasValue
                ? $"Còn {Math.Max(0, remainingSec.Value / 60)} phút giải trí"
                : _localConfig.DeviceName);
        string? line3 = _latestDeviceStatus?.CurfewEnabled == true && !string.IsNullOrWhiteSpace(_latestDeviceStatus.CurfewStart)
            ? $"Giờ ngủ {_latestDeviceStatus.CurfewStart}"
            : null;
        UpdateTrayVisualState(state, $"KidGuard • {TrayIconFactory.GetStateShortLabel(state)}", line2, line3);
    }

    private async Task SyncNetworkTimeAsync()
    {
        if (_isExiting)
        {
            return;
        }

        try
        {
            bool synced = await NetworkTimeService.Instance.SyncAsync();
            if (synced && !_isExiting)
            {
                WriteRuntimeStateAtomic();
            }
        }
        catch
        {
            // Preserve last valid offset when offline
        }
    }

    private async Task FlushOfflineQueueTickAsync()
    {
        if (_isExiting
            || _offlineQueueService is null
            || _firebaseBridge is null
            || !_firebaseBridge.IsInitialized)
        {
            return;
        }

        if (Interlocked.Exchange(ref _isFlushingOfflineQueue, 1) == 1)
        {
            return;
        }

        try
        {
            await _offlineQueueService.FlushAsync(_firebaseBridge);
        }
        catch
        {
            // Retry on next 30-second tick
        }
        finally
        {
            Interlocked.Exchange(ref _isFlushingOfflineQueue, 0);
        }
    }

    private void OnSystemSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            _isSessionLocked = true;
            _eyeCareContinuousSeconds = 0;
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            _isSessionLocked = false;
            _eyeCareContinuousSeconds = 0;
        }
    }

    private void EyeCareTimer_Tick()
    {
        if (_isExiting)
        {
            return;
        }

        GlobalConfig? config = _firebaseBridge?.CurrentConfig;
        if (config is null
            || !config.EyeCareEnabled
            || IsParentModeActive()
            || _isSessionLocked
            || _isShutdownCountdownActive
            || (_alertWindow is not null && _alertWindow.IsVisible)
            || _latestDeviceStatus?.IsLockedByParent == true)
        {
            _eyeCareContinuousSeconds = 0;
            return;
        }

        double idleSeconds = Win32WindowHelper.GetIdleSeconds();
        if (idleSeconds >= 120.0)
        {
            _eyeCareContinuousSeconds = 0;
            return;
        }

        _eyeCareContinuousSeconds += 10;
        if (_eyeCareContinuousSeconds >= 1200)
        {
            _eyeCareContinuousSeconds = 0;
            ShowBalloon(
                8000,
                "KidGuard - Bảo vệ mắt 20-20-20",
                "👀 Nghỉ mắt 20 giây nhé! Hãy nhìn ra xa 6 mét để bảo vệ mắt.",
                WinForms.ToolTipIcon.Info);
        }
    }

    private void CleanupResources()
    {
        SystemEvents.SessionSwitch -= OnSystemSessionSwitch;
        SystemEvents.SessionEnding -= OnSystemSessionEnding;
        try
        {
            _gracefulFlushRegistration?.Unregister(null);
            _gracefulFlushRegistration = null;
            _gracefulFlushEvent?.Dispose();
            _gracefulFlushEvent = null;
        }
        catch
        {
            // Ignore cleanup errors
        }

        _startupCts?.Cancel();
        _startupCts?.Dispose();
        _startupCts = null;

        if (_dailyStatsManager is not null)
        {
            _dailyStatsManager.FlushOnShutdown();
            _dailyStatsManager.DateRolledOver -= OnDailyStatsDateRolledOver;
        }

        _shutdownCountdownTimer?.Stop();
        _shutdownCountdownTimer = null;

        _fastCommandPollTimer?.Stop();
        _fastCommandPollTimer = null;

        _curfewCheckTimer?.Stop();
        _curfewCheckTimer = null;

        _offlineQueueFlushTimer?.Stop();
        _offlineQueueFlushTimer = null;

        _networkTimeSyncTimer?.Stop();
        _networkTimeSyncTimer = null;

        _eyeCareTimer?.Stop();
        _eyeCareTimer = null;

        _weeklyDigestTimer?.Stop();
        _weeklyDigestTimer = null;

        _offlineQueueService?.Dispose();
        _offlineQueueService = null;

        StopAndDisposeActivityMonitor();

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip?.Dispose();
            _notifyIcon.Dispose();
            _notifyIcon = null;
            _linkMenuItem = null;
            _requestWebApprovalMenuItem = null;
            _startupMenuItem = null;
            _parentModeMenuItem = null;
            _disableParentModeMenuItem = null;
            _protectionMenuItem = null;
            _uninstallMenuItem = null;
        }

        _statusWindow?.CloseFromCode();
        _statusWindow = null;

        _trayIconFactory?.Dispose();
        _trayIconFactory = null;
        _trayIcon = null;

        if (_singleInstanceMutex is not null)
        {
            if (_mutexOwned)
            {
                try
                {
                    _singleInstanceMutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // Ignore if mutex was not owned by the exiting thread
                }

                _mutexOwned = false;
            }

            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
    }
}
