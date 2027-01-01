using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Tray.Services;

/// <summary>
/// Immutable snapshot of the current entertainment tracking counters and foreground context.
/// </summary>
public sealed record ActivitySnapshot(
    string CurrentApp,
    string CurrentWindowTitle,
    int ActiveSeconds,
    int BreakSeconds,
    int BonusSeconds,
    int LimitSeconds,
    bool IsEntertainmentOpen,
    bool IsCountingActive,
    bool IsAlertShowing,
    bool IsFocusModeGameBlocked = false,
    bool IsDailyQuotaExhausted = false,
    int DailyTotalActiveSeconds = 0,
    int DailyLimitMinutes = 0,
    string DetectedLabel = "");

/// <summary>
/// Event payload emitted when Layer 4 closes a browser tab matching blockedTitleKeywords.
/// </summary>
public sealed record SensitiveTabBlockedEvent(
    string TruncatedTitle,
    string MatchedKeyword,
    string ProcessName);

/// <summary>
/// Event payload emitted once per day when a per-app limit reaches its 5-minute or 1-minute warning threshold.
/// </summary>
public sealed record PerAppLimitWarningEvent(
    string ProcessName,
    int LimitMinutes,
    int RemainingSeconds,
    int WarningMinutes);

/// <summary>
/// Event payload emitted when a specific application exceeds its configured per-app daily limit.
/// </summary>
public sealed record PerAppLimitExceededEvent(
    string ProcessName,
    int ProcessId,
    IntPtr WindowHandle,
    int LimitMinutes,
    int UsedSecondsToday);

/// <summary>
/// Scans foreground activity every 2 seconds, enforces continuous/break timers, and emits alert &amp; Firestore sync events.
/// </summary>
public sealed class ActivityMonitor : IDisposable
{
    public const int ScanIntervalSeconds = 2;
    public const int IdlePauseThresholdSeconds = 120;
    private const uint WebBrowserIdlePauseThresholdSeconds = 45;
    public const int HeartbeatIntervalSeconds = 15;
    public const int TitleShieldCooldownSeconds = 30;
    public const int ProcessScanIntervalTicks = 2;
    public const double ClockTamperThresholdSeconds = 180.0;
    private static readonly TimeSpan TamperCooldown = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ClockTamperCooldown = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PerAppExceededNotifyCooldown = TimeSpan.FromSeconds(15);

    private static readonly string[] BrowserTitleSuffixes =
    [
        " - Google Chrome",
        " - Microsoft Edge",
        " — Mozilla Firefox",
        " - Mozilla Firefox",
        " - Brave",
        " - Cốc Cốc",
        " - Opera"
    ];

    private static readonly string[] SearchEngineTitleSuffixes =
    [
        " - Google Search",
        " - Tìm trên Google",
        " - Bing",
        " - DuckDuckGo",
        " - Cốc Cốc Search",
        " - Yahoo Search"
    ];

    private static readonly HashSet<string> GenericYouTubeSubjects = new(StringComparer.OrdinalIgnoreCase)
    {
        "trang chủ",
        "home",
        "tìm kiếm",
        "search",
        "khám phá",
        "explore",
        "kênh đăng ký",
        "subscriptions",
        "thư viện",
        "library",
        "nhật ký xem",
        "history",
        "bạn",
        "you",
        "xem sau",
        "watch later",
        "danh sách phát",
        "playlists",
        "tài khoản",
        "account",
        "cài đặt",
        "settings"
    };

    private static readonly HashSet<string> UninstallerProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "HiBitUninstaller",
        "RevoUnin",
        "RevoUninPro",
        "IObitUninstaller",
        "geek",
        "BCUninstaller",
        "UninstallTool",
        "WiseProgramUninstaller"
    };

    private static readonly string[] TamperTitleKeywords =
    [
        "Uninstall",
        "Gỡ cài đặt",
        "Remove",
        "Task Manager"
    ];

    private readonly Func<GlobalConfig> _getConfig;
    private readonly Func<DeviceStatus?>? _getDeviceStatus;
    private readonly DailyStatsManager? _dailyStatsManager;
    private readonly Func<bool>? _isParentModeActive;
    private readonly Func<TimeSpan>? _getHeartbeatInterval;
    private readonly Func<IntPtr, string, string?> _getActiveBrowserUrl;
    private readonly ConcurrentDictionary<string, DateTime> _tamperCooldowns = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _perAppExceededNotifyCooldowns = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _perAppWarnedKeys = new(StringComparer.OrdinalIgnoreCase);
    private string _perAppWarnedDate = string.Empty;
    private readonly object _stateLock = new();

    private System.Threading.Timer? _scanTimer;
    private int _isScanning;
    private int _scanTickCount;
    private bool _disposed;

    private string _currentApp = string.Empty;
    private string _currentWindowTitle = string.Empty;
    private string _currentDetectedLabel = string.Empty;
    private int _activeSeconds;
    private int _breakSeconds;
    private int _bonusSeconds;
    private bool _isEntertainmentOpen;
    private bool _isCountingActive;
    private bool _isAlertShowing;
    private bool _isFocusModeGameBlocked;
    private bool _isDailyQuotaExhausted;
    private bool _limitNotificationSentForCurrentThreshold;

    private DateTime _clockBaselineUtc = DateTime.UtcNow;
    private readonly Stopwatch _clockStopwatch = Stopwatch.StartNew();
    private DateTime _lastClockTamperAlertUtc = DateTime.MinValue;

    private DateTime _lastSyncedUtc = DateTime.MinValue;
    private DateTime _lastTitleShieldLogUtc = DateTime.MinValue;
#if KIDGUARD_INTERNAL_ONLY
    private DateTime _lastStudyAiBlockNotifyUtc = DateTime.MinValue;
    private volatile bool _studyExamAiBlockActive;
    private StudyProtectionSnapshotDto? _studyProtectionSnapshot;
#endif
    private string _lastSyncedApp = string.Empty;
    private bool _lastSyncedEntertainmentOpen;
    private IntPtr _pendingNonEduYoutubeHwnd;
    private int _pendingNonEduYoutubeTicks;
    private DateTime _pendingNonEduYoutubeFirstSeenUtc = DateTime.MinValue;

    public ActivityMonitor(
        Func<GlobalConfig> getConfig,
        Func<DeviceStatus?>? getDeviceStatus = null,
        DailyStatsManager? dailyStatsManager = null,
        Func<bool>? isParentModeActive = null,
        Func<TimeSpan>? getHeartbeatInterval = null,
        Func<IntPtr, string, string?>? getActiveBrowserUrl = null)
    {
        _getConfig = getConfig ?? throw new ArgumentNullException(nameof(getConfig));
        _getDeviceStatus = getDeviceStatus;
        _dailyStatsManager = dailyStatsManager;
        _isParentModeActive = isParentModeActive;
        _getHeartbeatInterval = getHeartbeatInterval;
        _getActiveBrowserUrl = getActiveBrowserUrl ?? BrowserUrlReader.TryGetActiveUrl;
    }

    public event Action<ActivitySnapshot>? SnapshotUpdated;

    public event Action<ActivitySnapshot>? SyncRequested;

    public event Action<ActivitySnapshot>? LimitReached;

    public event Action<ActivitySnapshot>? AlertVisibilityChanged;

    public event Action<SensitiveTabBlockedEvent>? SensitiveTabBlocked;

    public event Action<string>? NonEducationalYoutubeBlocked;

    public event Action<string, string>? TamperDetected;

    public event Action<double>? ClockTamperDetected;

    public event Action<PerAppLimitWarningEvent>? PerAppLimitWarning;

    public event Action<PerAppLimitExceededEvent>? PerAppLimitExceeded;

#if KIDGUARD_INTERNAL_ONLY
    public event Action<string>? StudyExamAiTabBlocked;

    public void SetStudyExamAiBlockActive(bool active)
    {
        _studyExamAiBlockActive = active;
    }

    public void UpdateStudyProtectionSnapshot(StudyProtectionSnapshotDto? snapshot)
    {
        Volatile.Write(ref _studyProtectionSnapshot, snapshot);
        if (snapshot is not null)
        {
            _studyExamAiBlockActive = snapshot.AiBlockActive;
        }
    }
#endif

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_stateLock)
        {
            _clockBaselineUtc = DateTime.UtcNow;
            _clockStopwatch.Restart();
        }

        _scanTimer ??= new System.Threading.Timer(
            _ => ScanTick(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(ScanIntervalSeconds));
    }

    public void Stop()
    {
        _scanTimer?.Dispose();
        _scanTimer = null;
        _dailyStatsManager?.SaveIfDirty(force: true);
    }

    public ActivitySnapshot GetCurrentSnapshot()
    {
        GlobalConfig config = _getConfig();
        (int maxContinuousMinutes, _) = GetEffectivePolicyMinutes(config);
        (_, int dailyLimitMinutes) = GetEffectiveDailyQuotaPolicy(config);
        int dailyTotalSeconds = _dailyStatsManager?.GetTodayTotalActiveSeconds() ?? 0;
        lock (_stateLock)
        {
            return CreateSnapshotLocked(maxContinuousMinutes, dailyTotalSeconds, dailyLimitMinutes);
        }
    }

    /// <summary>
    /// Resets continuous active, break, and bonus counters back to zero and requests immediate Firestore sync.
    /// </summary>
    public ActivitySnapshot ResetCounters()
    {
        GlobalConfig config = _getConfig();
        (int maxContinuousMinutes, _) = GetEffectivePolicyMinutes(config);
        (bool dailyQuotaEnabled, int dailyLimitMinutes) = GetEffectiveDailyQuotaPolicy(config);
        int dailyTotalSeconds = _dailyStatsManager?.GetTodayTotalActiveSeconds() ?? 0;
        int dailyBonusSeconds = _dailyStatsManager?.GetTodayBonusSeconds() ?? 0;
        bool parentModeActive = IsParentModeActiveNow();
        ActivitySnapshot snapshot;
        bool alertChanged;

        lock (_stateLock)
        {
            _activeSeconds = 0;
            _breakSeconds = 0;
            _bonusSeconds = 0;
            _limitNotificationSentForCurrentThreshold = false;
            int dailyLimitSeconds = ComputeDailyLimitSeconds(dailyLimitMinutes, dailyBonusSeconds);
            bool dailyQuotaReached = !parentModeActive
                && _isEntertainmentOpen
                && dailyQuotaEnabled
                && dailyTotalSeconds >= dailyLimitSeconds;
            bool previousAlert = _isAlertShowing;
            bool previousFocus = _isFocusModeGameBlocked;
            bool previousDailyQuota = _isDailyQuotaExhausted;
            _isDailyQuotaExhausted = dailyQuotaReached;
            _isFocusModeGameBlocked = false;
            _isAlertShowing = dailyQuotaReached;
            alertChanged = (_isAlertShowing != previousAlert) || previousFocus || (_isDailyQuotaExhausted != previousDailyQuota);
            _lastSyncedUtc = DateTime.UtcNow;
            snapshot = CreateSnapshotLocked(maxContinuousMinutes, dailyTotalSeconds, dailyLimitMinutes);
        }

        SnapshotUpdated?.Invoke(snapshot);
        if (alertChanged)
        {
            AlertVisibilityChanged?.Invoke(snapshot);
        }

        SyncRequested?.Invoke(snapshot);
        return snapshot;
    }

    /// <summary>
    /// Re-evaluates active time against updated global or per-device continuous limit and daily quota overrides immediately.
    /// </summary>
    public void ReevaluatePolicyLimits()
    {
        GlobalConfig config = _getConfig();
        (int maxContinuousMinutes, _) = GetEffectivePolicyMinutes(config);
        (bool dailyQuotaEnabled, int dailyLimitMinutes) = GetEffectiveDailyQuotaPolicy(config);
        int dailyTotalSeconds = _dailyStatsManager?.GetTodayTotalActiveSeconds() ?? 0;
        int dailyBonusSeconds = _dailyStatsManager?.GetTodayBonusSeconds() ?? 0;

        ActivitySnapshot snapshot;
        bool alertChanged;
        bool triggerLimitNotification;

        bool parentModeActive = IsParentModeActiveNow();
        bool isFocusModeActive = !parentModeActive
            && _getDeviceStatus?.Invoke()?.IsFocusModeActive(NetworkTimeService.Instance.GetTrustedUtcNow()) == true;

        lock (_stateLock)
        {
            if (parentModeActive || !isFocusModeActive)
            {
                _isFocusModeGameBlocked = false;
            }

            int limitSeconds = ComputeLimitSecondsLocked(maxContinuousMinutes);
            int dailyLimitSeconds = ComputeDailyLimitSeconds(dailyLimitMinutes, dailyBonusSeconds);
            bool continuousLimitReached = !parentModeActive && _isEntertainmentOpen && _activeSeconds >= limitSeconds;
            bool dailyQuotaReached = !parentModeActive && _isEntertainmentOpen && dailyQuotaEnabled && dailyTotalSeconds >= dailyLimitSeconds;
            bool timeLimitReached = continuousLimitReached || dailyQuotaReached;
            bool shouldShowAlert = !parentModeActive && (timeLimitReached || _isFocusModeGameBlocked);

            if (!timeLimitReached)
            {
                _limitNotificationSentForCurrentThreshold = false;
            }

            triggerLimitNotification = timeLimitReached && !_limitNotificationSentForCurrentThreshold;
            if (triggerLimitNotification)
            {
                _limitNotificationSentForCurrentThreshold = true;
            }

            bool dailyQuotaChanged = dailyQuotaReached != _isDailyQuotaExhausted;
            _isDailyQuotaExhausted = dailyQuotaReached;
            alertChanged = (shouldShowAlert != _isAlertShowing) || dailyQuotaChanged;
            _isAlertShowing = shouldShowAlert;
            snapshot = CreateSnapshotLocked(maxContinuousMinutes, dailyTotalSeconds, dailyLimitMinutes);
        }

        SnapshotUpdated?.Invoke(snapshot);
        if (alertChanged)
        {
            AlertVisibilityChanged?.Invoke(snapshot);
        }

        if (triggerLimitNotification)
        {
            LimitReached?.Invoke(snapshot);
        }
    }

    /// <summary>
    /// Adds granted bonus seconds (e.g. 900s or 1800s), hides the alert if below the new threshold, and requests immediate sync.
    /// </summary>
    public ActivitySnapshot AddBonusSeconds(int seconds)
    {
        if (seconds <= 0)
        {
            return GetCurrentSnapshot();
        }

        GlobalConfig config = _getConfig();
        (int maxContinuousMinutes, _) = GetEffectivePolicyMinutes(config);
        (bool dailyQuotaEnabled, int dailyLimitMinutes) = GetEffectiveDailyQuotaPolicy(config);
        int dailyTotalSeconds = _dailyStatsManager?.GetTodayTotalActiveSeconds() ?? 0;
        int dailyBonusSeconds = _dailyStatsManager?.GetTodayBonusSeconds() ?? 0;
        bool parentModeActive = IsParentModeActiveNow();
        ActivitySnapshot snapshot;
        bool alertChanged = false;

        lock (_stateLock)
        {
            _bonusSeconds += seconds;
            _limitNotificationSentForCurrentThreshold = false;

            int limitSeconds = ComputeLimitSecondsLocked(maxContinuousMinutes);
            int dailyLimitSeconds = ComputeDailyLimitSeconds(dailyLimitMinutes, dailyBonusSeconds);
            bool dailyQuotaReached = !parentModeActive && _isEntertainmentOpen && dailyQuotaEnabled && dailyTotalSeconds >= dailyLimitSeconds;
            bool continuousLimitReached = !parentModeActive && _isEntertainmentOpen && _activeSeconds >= limitSeconds;
            bool shouldShowAlert = !parentModeActive && (continuousLimitReached || dailyQuotaReached || _isFocusModeGameBlocked);

            if (dailyQuotaReached != _isDailyQuotaExhausted || shouldShowAlert != _isAlertShowing)
            {
                _isDailyQuotaExhausted = dailyQuotaReached;
                _isAlertShowing = shouldShowAlert;
                alertChanged = true;
            }

            _lastSyncedUtc = DateTime.UtcNow;
            snapshot = CreateSnapshotLocked(maxContinuousMinutes, dailyTotalSeconds, dailyLimitMinutes);
        }

        SnapshotUpdated?.Invoke(snapshot);
        if (alertChanged)
        {
            AlertVisibilityChanged?.Invoke(snapshot);
        }

        SyncRequested?.Invoke(snapshot);
        return snapshot;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    private void ScanTick()
    {
        if (_disposed || Interlocked.Exchange(ref _isScanning, 1) == 1)
        {
            return;
        }

        try
        {
            ScanOnce();
        }
        finally
        {
            Interlocked.Exchange(ref _isScanning, 0);
        }
    }

    private void ScanOnce()
    {
        GlobalConfig config = _getConfig();
        (int maxContinuousMinutes, int resetBreakMinutes) = GetEffectivePolicyMinutes(config);
        (bool dailyQuotaEnabled, int dailyLimitMinutes) = GetEffectiveDailyQuotaPolicy(config);
        CheckForClockTampering();
        ForegroundWindowInfo windowInfo = Win32WindowHelper.GetActiveExternalWindowInfo();
        double idleSeconds = Win32WindowHelper.GetIdleSeconds();

        string processName = windowInfo.ProcessName;
        string windowTitle = windowInfo.WindowTitle;
        bool parentModeActive = IsParentModeActiveNow();

        int tickNumber = Interlocked.Increment(ref _scanTickCount);
        if (!parentModeActive)
        {
            CheckForTamper(processName, windowTitle, scanProcesses: tickNumber % ProcessScanIntervalTicks == 1);
        }

        bool isBrowser = Win32WindowHelper.IsBrowserProcess(processName);
#if KIDGUARD_INTERNAL_ONLY
        StudyProtectionSnapshotDto? studySnap = Volatile.Read(ref _studyProtectionSnapshot);
        int currentWindowsSessionId = Process.GetCurrentProcess().SessionId;
        bool hasVerifiedKidStudyInSession = studySnap is not null
            && studySnap.VerifiedBackendActive
            && (studySnap.VerifiedWindowsSessionId < 0 || studySnap.VerifiedWindowsSessionId == currentWindowsSessionId);
        string? activeBrowserUrl = isBrowser
            ? _getActiveBrowserUrl(windowInfo.WindowHandle, $"{processName}\0{windowTitle}")
            : null;
        bool isKidStudy = KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
            ProcessName: processName,
            ProcessId: windowInfo.ProcessId,
            WindowsSessionId: currentWindowsSessionId,
            WindowTitle: windowTitle,
            ActiveBrowserUrl: activeBrowserUrl,
            IsBrowserProcess: isBrowser,
            HasVerifiedBackendInSameSession: hasVerifiedKidStudyInSession,
            VerifiedBackendPids: studySnap?.VerifiedBackendPids));
#else
        bool isKidStudy = false;
#endif

        bool isAlwaysAllowed = isKidStudy
            || (!string.IsNullOrWhiteSpace(processName)
                && AppQuotaEvaluator.IsAlwaysAllowed(processName, config.AlwaysAllowedApps));

        string gameMode = (config.GameMode ?? string.Empty).Trim().ToLowerInvariant();
        string youtubeMode = (config.YoutubeMode ?? string.Empty).Trim().ToLowerInvariant();
        string aiMode = (config.AiMode ?? string.Empty).Trim().ToLowerInvariant();

        bool matchesMonitoredGameList = !isAlwaysAllowed
            && !string.IsNullOrWhiteSpace(processName)
            && config.MonitoredGames.Any(game =>
                NormalizeProcessName(game).Equals(processName, StringComparison.OrdinalIgnoreCase));

        // GameMode = "block_list": actively block/close listed games (not merely quota-tracked)
        if (!parentModeActive
            && matchesMonitoredGameList
            && string.Equals(gameMode, "block_list", StringComparison.Ordinal)
            && windowInfo.ProcessId > 0)
        {
            try
            {
                using Process proc = Process.GetProcessById(windowInfo.ProcessId);
                if (!proc.HasExited)
                {
                    if (!proc.CloseMainWindow())
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
            }
            catch
            {
                // Best-effort close for blocked game process
            }
            return;
        }

        bool isMonitoredGame = matchesMonitoredGameList
            && !string.Equals(gameMode, "allow", StringComparison.Ordinal);

        bool isWhitelistedTitle = isKidStudy
            || (isBrowser
                && !string.IsNullOrWhiteSpace(windowTitle)
                && FindMatchedTitleKeyword(windowTitle, config.WhitelistTitleKeywords, minLength: 2) is not null);

#if KIDGUARD_INTERNAL_ONLY
        // KidStudy AI shield (Internal build only): closes ONLY the active AI tab (never the entire browser) or supported AI desktop app
        if (_studyExamAiBlockActive
            && !parentModeActive
            && !isKidStudy
            && ServiceBlockCatalog.IsAiAssistantTabOrApp(
                processName,
                windowTitle,
                activeBrowserUrl,
                isVerifiedKidStudy: false,
                out string matchedAiLabel,
                out _))
        {
            ResetPendingNonEduYoutube();
            bool blocked = false;
            if (isBrowser)
            {
                blocked = Win32WindowHelper.CloseActiveBrowserTab(windowInfo.WindowHandle);
            }
            else if (windowInfo.ProcessId > 0)
            {
                try
                {
                    using Process proc = Process.GetProcessById(windowInfo.ProcessId);
                    if (!proc.HasExited)
                    {
                        if (!proc.CloseMainWindow())
                        {
                            proc.Kill(entireProcessTree: true);
                        }
                        blocked = true;
                    }
                }
                catch
                {
                    // Best-effort close for AI desktop app
                }
            }

            if (blocked)
            {
                bool shouldNotify = false;
                lock (_stateLock)
                {
                    DateTime nowUtc = DateTime.UtcNow;
                    if ((nowUtc - _lastStudyAiBlockNotifyUtc).TotalSeconds >= 20)
                    {
                        _lastStudyAiBlockNotifyUtc = nowUtc;
                        shouldNotify = true;
                    }
                }

                if (shouldNotify)
                {
                    StudyExamAiTabBlocked?.Invoke(matchedAiLabel);
                }
            }

            return;
        }
#endif

        // Layer 4: Browser tab title shield (catches randomized/unlisted domains) — bypassed in Parent Mode and Whitelist
        if (!parentModeActive && isBrowser && !string.IsNullOrWhiteSpace(windowTitle) && !isWhitelistedTitle)
        {
            string? matchedTitleKeyword = FindMatchedTitleKeyword(windowTitle, config.BlockedTitleKeywords, minLength: 3);
            if (matchedTitleKeyword is not null)
            {
                ResetPendingNonEduYoutube();
                if (Win32WindowHelper.CloseActiveBrowserTab(windowInfo.WindowHandle))
                {
                    bool shouldEmitTitleEvent = false;
                    lock (_stateLock)
                    {
                        DateTime nowUtc = DateTime.UtcNow;
                        if ((nowUtc - _lastTitleShieldLogUtc).TotalSeconds >= TitleShieldCooldownSeconds)
                        {
                            _lastTitleShieldLogUtc = nowUtc;
                            shouldEmitTitleEvent = true;
                        }
                    }

                    if (shouldEmitTitleEvent)
                    {
                        string shortTitle = TruncateTitle(windowTitle, 120);
                        SensitiveTabBlocked?.Invoke(new SensitiveTabBlockedEvent(shortTitle, matchedTitleKeyword, processName));
                    }
                }

                return;
            }
        }

#if !KIDGUARD_INTERNAL_ONLY
        string? activeBrowserUrl = isBrowser && !isAlwaysAllowed
            ? _getActiveBrowserUrl(windowInfo.WindowHandle, $"{processName}\0{windowTitle}")
            : null;
#endif
        string? matchedShortVideo = isBrowser && !isAlwaysAllowed
            ? ShortVideoUrlClassifier.Classify(activeBrowserUrl)
            : null;
        bool isYouTubeShorts = string.Equals(
            matchedShortVideo,
            ShortVideoUrlClassifier.LabelYouTubeShorts,
            StringComparison.Ordinal);

        DeviceStatus? deviceStatus = _getDeviceStatus?.Invoke();
        DateTime trustedNowUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
        bool isFocusModeActive = !parentModeActive
            && deviceStatus?.IsFocusModeActive(trustedNowUtc) == true;
        bool isExamModeActive = !parentModeActive
            && deviceStatus?.IsExamAllowlistModeActive(trustedNowUtc) == true;
        bool allowEducationalYoutubeInFocus = deviceStatus?.AllowEducationalYoutubeInFocus == true;

        // Global AiMode enforcement (works on both Public & Internal; independent of KidStudy)
        bool globalAiBlockActive = !parentModeActive && !isKidStudy && (
            string.Equals(aiMode, "block_listed", StringComparison.Ordinal)
            || (string.Equals(aiMode, "block_in_study", StringComparison.Ordinal) && (isFocusModeActive || isExamModeActive))
            || (string.Equals(aiMode, "block_in_exam", StringComparison.Ordinal) && isExamModeActive));

        if (globalAiBlockActive
            && ServiceBlockCatalog.IsAiAssistantTabOrApp(
                processName,
                windowTitle,
                activeBrowserUrl,
                isVerifiedKidStudy: false,
                out _,
                out _))
        {
            ResetPendingNonEduYoutube();
            if (isBrowser)
            {
                Win32WindowHelper.CloseActiveBrowserTab(windowInfo.WindowHandle);
            }
            else if (windowInfo.ProcessId > 0)
            {
                try
                {
                    using Process proc = Process.GetProcessById(windowInfo.ProcessId);
                    if (!proc.HasExited && !proc.CloseMainWindow())
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Best-effort close
                }
            }
            return;
        }

        // YoutubeMode = "block": close already-open YouTube tabs in addition to DNS blocking
        if (!parentModeActive
            && string.Equals(youtubeMode, "block", StringComparison.Ordinal)
            && isBrowser
            && !string.IsNullOrWhiteSpace(windowTitle)
            && TryParseYouTubeTab(windowTitle, out _, out _))
        {
            ResetPendingNonEduYoutube();
            Win32WindowHelper.CloseActiveBrowserTab(windowInfo.WindowHandle);
            return;
        }

        bool enforceEduYoutubeMode = !parentModeActive && (
            string.Equals(youtubeMode, "educational_only", StringComparison.Ordinal)
            || (isFocusModeActive && allowEducationalYoutubeInFocus));

        bool exemptEducationalYoutube = false;
        if (enforceEduYoutubeMode && isBrowser && !isYouTubeShorts && !string.IsNullOrWhiteSpace(windowTitle)
            && TryParseYouTubeTab(windowTitle, out _, out bool isGenericYouTubeNav))
        {
            bool isAllowedEduYoutube = isGenericYouTubeNav
                || isWhitelistedTitle
                || FindMatchedTitleKeyword(windowTitle, config.EducationalYoutubeKeywords, minLength: 2) is not null;

            if (isAllowedEduYoutube)
            {
                ResetPendingNonEduYoutube();
                exemptEducationalYoutube = true;
            }
            else
            {
                // Require at least 2 consecutive scan ticks (~2s) before closing so transient page-load titles do not false-trigger
                DateTime nowUtc = DateTime.UtcNow;
                bool shouldCloseNonEduYoutube = false;
                lock (_stateLock)
                {
                    if (_pendingNonEduYoutubeHwnd == windowInfo.WindowHandle && windowInfo.WindowHandle != IntPtr.Zero)
                    {
                        _pendingNonEduYoutubeTicks++;
                        if (_pendingNonEduYoutubeTicks >= 2
                            && (nowUtc - _pendingNonEduYoutubeFirstSeenUtc).TotalSeconds >= 1.5)
                        {
                            shouldCloseNonEduYoutube = true;
                        }
                    }
                    else
                    {
                        _pendingNonEduYoutubeHwnd = windowInfo.WindowHandle;
                        _pendingNonEduYoutubeTicks = 1;
                        _pendingNonEduYoutubeFirstSeenUtc = nowUtc;
                    }
                }

                if (shouldCloseNonEduYoutube && Win32WindowHelper.CloseActiveBrowserTab(windowInfo.WindowHandle))
                {
                    ResetPendingNonEduYoutube();
                    NonEducationalYoutubeBlocked?.Invoke(TruncateTitle(windowTitle, 120));
                }

                exemptEducationalYoutube = true;
            }
        }
        else
        {
            ResetPendingNonEduYoutube();
        }

        string? matchedWebKeyword = !isAlwaysAllowed && !exemptEducationalYoutube && isBrowser
            ? matchedShortVideo
                ?? (!string.IsNullOrWhiteSpace(windowTitle)
                    ? config.MonitoredWebKeywords.FirstOrDefault(keyword =>
                        !string.IsNullOrWhiteSpace(keyword)
                        && windowTitle.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase))
                    : null)
            : null;
        bool isMonitoredBrowser = matchedWebKeyword is not null;

        bool isEntertainmentOpen = !isAlwaysAllowed && (isMonitoredGame || isMonitoredBrowser);
        bool isCountingActive = false;

        if (!parentModeActive && !isAlwaysAllowed && !exemptEducationalYoutube)
        {
            if (isMonitoredGame)
            {
                isCountingActive = idleSeconds <= IdlePauseThresholdSeconds;
            }
            else if (isMonitoredBrowser)
            {
                isCountingActive = AudioActivityDetector.IsProcessPlayingAudio(processName)
                    || idleSeconds <= WebBrowserIdlePauseThresholdSeconds;
            }
        }

        if (isCountingActive)
        {
            string dailyAppDisplayName = isMonitoredBrowser && !string.IsNullOrWhiteSpace(matchedWebKeyword)
                ? matchedWebKeyword.Trim()
                : processName;
            _dailyStatsManager?.RecordActiveSeconds(dailyAppDisplayName, ScanIntervalSeconds);
        }

        EvaluatePerAppLimitOnScan(
            processName,
            windowInfo,
            idleSeconds,
            isBrowser,
            isCountingActive,
            isMonitoredBrowser,
            parentModeActive,
            isAlwaysAllowed,
            deviceStatus);

        ActivitySnapshot snapshot;
        bool alertChanged;
        bool triggerLimitNotification;
        bool shouldSync;

        bool isFocusModeGameBlocked = isFocusModeActive && isMonitoredGame;
        int dailyTotalSeconds = _dailyStatsManager?.GetTodayTotalActiveSeconds() ?? 0;
        int dailyBonusSeconds = _dailyStatsManager?.GetTodayBonusSeconds() ?? 0;

        lock (_stateLock)
        {
            bool forceSync = false;

            _currentApp = processName;
            _currentWindowTitle = windowTitle;
            _currentDetectedLabel = matchedShortVideo ?? string.Empty;
            _isEntertainmentOpen = isEntertainmentOpen;
            _isCountingActive = isCountingActive;
            bool focusChanged = isFocusModeGameBlocked != _isFocusModeGameBlocked;
            _isFocusModeGameBlocked = isFocusModeGameBlocked;

            if (parentModeActive)
            {
                // Pause entertainment counting and suppress alerts while Parent Mode is active
            }
            else if (isCountingActive)
            {
                _activeSeconds += ScanIntervalSeconds;
                _breakSeconds = 0;
            }
            else
            {
                _breakSeconds += ScanIntervalSeconds;

                int resetThresholdSeconds = resetBreakMinutes * 60;
                if (_breakSeconds >= resetThresholdSeconds && (_activeSeconds > 0 || _bonusSeconds > 0))
                {
                    _activeSeconds = 0;
                    _bonusSeconds = 0;
                    _limitNotificationSentForCurrentThreshold = false;
                    forceSync = true;
                }
            }

            int limitSeconds = ComputeLimitSecondsLocked(maxContinuousMinutes);
            int dailyLimitSeconds = ComputeDailyLimitSeconds(dailyLimitMinutes, dailyBonusSeconds);
            bool continuousLimitReached = !parentModeActive && isEntertainmentOpen && _activeSeconds >= limitSeconds;
            bool dailyQuotaReached = !parentModeActive && isEntertainmentOpen && dailyQuotaEnabled && dailyTotalSeconds >= dailyLimitSeconds;
            bool timeLimitReached = continuousLimitReached || dailyQuotaReached;
            bool shouldShowAlert = !parentModeActive && (timeLimitReached || isFocusModeGameBlocked);

            if (!timeLimitReached)
            {
                _limitNotificationSentForCurrentThreshold = false;
            }

            triggerLimitNotification = timeLimitReached && !_limitNotificationSentForCurrentThreshold;
            if (triggerLimitNotification)
            {
                _limitNotificationSentForCurrentThreshold = true;
            }

            bool dailyQuotaChanged = dailyQuotaReached != _isDailyQuotaExhausted;
            _isDailyQuotaExhausted = dailyQuotaReached;
            alertChanged = (shouldShowAlert != _isAlertShowing) || focusChanged || dailyQuotaChanged;
            _isAlertShowing = shouldShowAlert;

            bool appChanged = !string.Equals(_currentApp, _lastSyncedApp, StringComparison.OrdinalIgnoreCase);
            bool entertainmentChanged = _isEntertainmentOpen != _lastSyncedEntertainmentOpen;
            double heartbeatIntervalSeconds = Math.Max(
                ScanIntervalSeconds,
                (_getHeartbeatInterval?.Invoke() ?? TimeSpan.FromSeconds(HeartbeatIntervalSeconds)).TotalSeconds);
            bool heartbeatDue = (DateTime.UtcNow - _lastSyncedUtc).TotalSeconds >= heartbeatIntervalSeconds;

            shouldSync = forceSync || alertChanged || appChanged || entertainmentChanged || heartbeatDue;
            if (shouldSync)
            {
                _lastSyncedUtc = DateTime.UtcNow;
                _lastSyncedApp = _currentApp;
                _lastSyncedEntertainmentOpen = _isEntertainmentOpen;
            }

            snapshot = CreateSnapshotLocked(maxContinuousMinutes, dailyTotalSeconds, dailyLimitMinutes);
        }

        if (shouldSync)
        {
            _dailyStatsManager?.SaveIfDirty();
        }

        SnapshotUpdated?.Invoke(snapshot);

        if (alertChanged)
        {
            AlertVisibilityChanged?.Invoke(snapshot);
        }

        if (triggerLimitNotification)
        {
            LimitReached?.Invoke(snapshot);
        }

        if (shouldSync)
        {
            SyncRequested?.Invoke(snapshot);
        }
    }

    private void EvaluatePerAppLimitOnScan(
        string processName,
        ForegroundWindowInfo windowInfo,
        double idleSeconds,
        bool isBrowser,
        bool isCountingActive,
        bool isMonitoredBrowser,
        bool parentModeActive,
        bool isAlwaysAllowed,
        DeviceStatus? deviceStatus)
    {
        if (parentModeActive
            || isAlwaysAllowed
            || string.IsNullOrWhiteSpace(processName)
            || deviceStatus?.PerAppLimits is null
            || deviceStatus.PerAppLimits.Count == 0)
        {
            return;
        }

        PerAppLimitEvaluation probe = AppQuotaEvaluator.EvaluatePerAppLimit(processName, 0, deviceStatus.PerAppLimits);
        if (!probe.HasLimit)
        {
            return;
        }

        string normalizedProcess = AppQuotaEvaluator.NormalizeProcessName(processName);
        bool isAppActiveNow = isBrowser
            ? (AudioActivityDetector.IsProcessPlayingAudio(processName) || idleSeconds <= WebBrowserIdlePauseThresholdSeconds)
            : (idleSeconds <= IdlePauseThresholdSeconds);

        bool alreadyRecordedUnderProcessName = isCountingActive && !isMonitoredBrowser;
        if (isAppActiveNow && !alreadyRecordedUnderProcessName)
        {
            _dailyStatsManager?.RecordAppUsageOnlySeconds(normalizedProcess, ScanIntervalSeconds);
        }

        int usedSecondsToday = _dailyStatsManager?.GetTodayAppUsageSeconds(processName) ?? 0;
        PerAppLimitEvaluation evaluation = AppQuotaEvaluator.EvaluatePerAppLimit(
            processName,
            usedSecondsToday,
            deviceStatus.PerAppLimits);

        if (!evaluation.HasLimit)
        {
            return;
        }

        if (evaluation.IsExceeded)
        {
            // Close ONLY this specific app — never lock the whole PC so the child can keep studying.
            Win32WindowHelper.CloseAppProcessBestEffort(windowInfo.ProcessId, processName);

            DateTime nowUtc = DateTime.UtcNow;
            bool shouldNotify = false;
            _perAppExceededNotifyCooldowns.AddOrUpdate(
                normalizedProcess,
                _ =>
                {
                    shouldNotify = true;
                    return nowUtc;
                },
                (_, previousUtc) =>
                {
                    if (nowUtc - previousUtc >= PerAppExceededNotifyCooldown)
                    {
                        shouldNotify = true;
                        return nowUtc;
                    }

                    return previousUtc;
                });

            if (shouldNotify)
            {
                PerAppLimitExceeded?.Invoke(new PerAppLimitExceededEvent(
                    processName,
                    windowInfo.ProcessId,
                    windowInfo.WindowHandle,
                    evaluation.LimitMinutes,
                    usedSecondsToday));
            }

            return;
        }

        if (evaluation.WarningMinutes.HasValue)
        {
            string todayDate = NetworkTimeService.Instance.GetTrustedLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string warningKey = $"{todayDate}|{normalizedProcess}|{evaluation.WarningMinutes.Value}";
            bool shouldEmitWarning = false;

            lock (_stateLock)
            {
                if (!string.Equals(_perAppWarnedDate, todayDate, StringComparison.Ordinal))
                {
                    _perAppWarnedKeys.Clear();
                    _perAppWarnedDate = todayDate;
                }

                shouldEmitWarning = _perAppWarnedKeys.Add(warningKey);
            }

            if (shouldEmitWarning)
            {
                PerAppLimitWarning?.Invoke(new PerAppLimitWarningEvent(
                    processName,
                    evaluation.LimitMinutes,
                    evaluation.RemainingSeconds,
                    evaluation.WarningMinutes.Value));
            }
        }
    }

    private void CheckForTamper(string foregroundProcessName, string foregroundWindowTitle, bool scanProcesses)
    {
        if (!string.IsNullOrWhiteSpace(foregroundWindowTitle)
            && foregroundWindowTitle.Contains("KidGuard", StringComparison.OrdinalIgnoreCase))
        {
            string? matchedTitleKeyword = TamperTitleKeywords.FirstOrDefault(keyword =>
                foregroundWindowTitle.Contains(keyword, StringComparison.OrdinalIgnoreCase));

            if (matchedTitleKeyword is not null)
            {
                string shortTitle = TruncateTitle(foregroundWindowTitle, 60);
                string targetName = string.IsNullOrWhiteSpace(foregroundProcessName)
                    ? shortTitle
                    : $"{foregroundProcessName} ({shortTitle})";
                EmitTamperIfNotOnCooldown(
                    $"title:{matchedTitleKeyword}:{foregroundProcessName}",
                    $"Phát hiện cửa sổ nghi vấn can thiệp KidGuard: {targetName}",
                    targetName);
            }
        }

        if (!scanProcesses)
        {
            return;
        }

        try
        {
            Process[] processes = Process.GetProcesses();
            foreach (Process process in processes)
            {
                try
                {
                    string procName = NormalizeProcessName(process.ProcessName);
                    if (UninstallerProcesses.Contains(procName))
                    {
                        EmitTamperIfNotOnCooldown(
                            $"proc:{procName}",
                            $"Phát hiện tiến trình gỡ cài đặt: {procName}",
                            procName);
                    }
                }
                catch
                {
                    // Process may have exited or denied access
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch
        {
            // Keep monitoring resilient if process enumeration fails transiently
        }
    }

    private void EmitTamperIfNotOnCooldown(string cooldownKey, string description, string targetName)
    {
        DateTime nowUtc = DateTime.UtcNow;
        bool shouldEmit = false;

        _tamperCooldowns.AddOrUpdate(
            cooldownKey,
            _ =>
            {
                shouldEmit = true;
                return nowUtc;
            },
            (_, previousUtc) =>
            {
                if (nowUtc - previousUtc >= TamperCooldown)
                {
                    shouldEmit = true;
                    return nowUtc;
                }

                return previousUtc;
            });

        if (shouldEmit)
        {
            TamperDetected?.Invoke(description, targetName);
        }
    }

    private void CheckForClockTampering()
    {
        double? detectedDriftSeconds = null;

        lock (_stateLock)
        {
            DateTime nowUtc = DateTime.UtcNow;
            TimeSpan wallDelta = nowUtc - _clockBaselineUtc;
            TimeSpan monoDelta = _clockStopwatch.Elapsed;
            double driftSeconds = (wallDelta - monoDelta).TotalSeconds;

            if (Math.Abs(driftSeconds) > ClockTamperThresholdSeconds)
            {
                _clockBaselineUtc = nowUtc;
                _clockStopwatch.Restart();

                if (nowUtc - _lastClockTamperAlertUtc >= ClockTamperCooldown)
                {
                    _lastClockTamperAlertUtc = nowUtc;
                    detectedDriftSeconds = driftSeconds;
                }
            }
        }

        if (detectedDriftSeconds.HasValue)
        {
            ClockTamperDetected?.Invoke(detectedDriftSeconds.Value);
        }
    }

    private (int MaxContinuousMinutes, int ResetBreakMinutes) GetEffectivePolicyMinutes(GlobalConfig config)
    {
        DeviceStatus? deviceStatus = _getDeviceStatus?.Invoke();
        int maxMinutes = Math.Max(1, deviceStatus?.CustomMaxContinuousMinutes ?? config.MaxContinuousMinutes);
        int resetMinutes = Math.Max(1, deviceStatus?.CustomResetBreakMinutes ?? config.ResetBreakMinutes);
        return (maxMinutes, resetMinutes);
    }

    private bool IsParentModeActiveNow()
    {
        if (_isParentModeActive is not null)
        {
            return _isParentModeActive();
        }

        DeviceStatus? status = _getDeviceStatus?.Invoke();
        return status?.IsParentModeActive(NetworkTimeService.Instance.GetTrustedUtcNow()) == true;
    }

    private (bool DailyQuotaEnabled, int DailyLimitMinutes) GetEffectiveDailyQuotaPolicy(GlobalConfig config)
    {
        DeviceStatus? deviceStatus = _getDeviceStatus?.Invoke();
        bool enabled = deviceStatus?.DailyQuotaEnabled ?? config.DailyQuotaEnabled;
        DateTime trustedLocalNow = NetworkTimeService.Instance.GetTrustedLocalNow();
        bool isWeekend = trustedLocalNow.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

        int limitMinutes;
        if (isWeekend)
        {
            int configWeekend = config.WeekendDailyQuotaMinutes > 0
                ? config.WeekendDailyQuotaMinutes
                : config.WeekendDailyLimitMinutes;
            limitMinutes = Math.Max(1,
                deviceStatus?.CustomWeekendQuotaMinutes
                ?? deviceStatus?.WeekendDailyLimitMinutes
                ?? configWeekend);
        }
        else
        {
            int configWeekday = config.WeekdayDailyQuotaMinutes > 0
                ? config.WeekdayDailyQuotaMinutes
                : config.WeekdayDailyLimitMinutes;
            limitMinutes = Math.Max(1,
                deviceStatus?.CustomWeekdayQuotaMinutes
                ?? deviceStatus?.WeekdayDailyLimitMinutes
                ?? configWeekday);
        }

        limitMinutes = AppQuotaEvaluator.ComputeEffectiveDailyQuotaMinutes(
            limitMinutes,
            deviceStatus?.TodayOverride,
            trustedLocalNow);

        return (enabled, limitMinutes);
    }

    private ActivitySnapshot CreateSnapshotLocked(int maxContinuousMinutes, int dailyTotalActiveSeconds, int dailyLimitMinutes)
    {
        return new ActivitySnapshot(
            _currentApp,
            _currentWindowTitle,
            _activeSeconds,
            _breakSeconds,
            _bonusSeconds,
            ComputeLimitSecondsLocked(maxContinuousMinutes),
            _isEntertainmentOpen,
            _isCountingActive,
            _isAlertShowing,
            _isFocusModeGameBlocked,
            _isDailyQuotaExhausted,
            dailyTotalActiveSeconds,
            dailyLimitMinutes,
            _currentDetectedLabel);
    }

    private int ComputeLimitSecondsLocked(int maxContinuousMinutes)
    {
        return (Math.Max(1, maxContinuousMinutes) * 60) + _bonusSeconds;
    }

    private static int ComputeDailyLimitSeconds(int dailyLimitMinutes, int dailyBonusSeconds)
    {
        return (Math.Max(1, dailyLimitMinutes) * 60) + Math.Max(0, dailyBonusSeconds);
    }

    private void ResetPendingNonEduYoutube()
    {
        lock (_stateLock)
        {
            _pendingNonEduYoutubeHwnd = IntPtr.Zero;
            _pendingNonEduYoutubeTicks = 0;
            _pendingNonEduYoutubeFirstSeenUtc = DateTime.MinValue;
        }
    }

    private static bool TryParseYouTubeTab(string windowTitle, out string subject, out bool isGenericNav)
    {
        subject = string.Empty;
        isGenericNav = false;

        if (string.IsNullOrWhiteSpace(windowTitle)
            || !windowTitle.Contains("YouTube", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string normalized = windowTitle
            .Replace("\u200B", string.Empty, StringComparison.Ordinal)
            .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
            .Trim();
        normalized = StripLeadingNotificationPrefix(normalized);

        foreach (string privateMarker in new[] { " (Incognito)", " [InPrivate]", " (Private Browsing)", " (Ẩn danh)" })
        {
            if (normalized.EndsWith(privateMarker, StringComparison.OrdinalIgnoreCase))
            {
                normalized = normalized[..^privateMarker.Length].TrimEnd();
            }
        }

        bool isEdge = false;
        foreach (string suffix in BrowserTitleSuffixes)
        {
            if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                isEdge = suffix.Contains("Edge", StringComparison.OrdinalIgnoreCase);
                normalized = normalized[..^suffix.Length].TrimEnd();
                break;
            }
        }

        foreach (string searchSuffix in SearchEngineTitleSuffixes)
        {
            if (normalized.EndsWith(searchSuffix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (normalized.Equals("YouTube", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("YouTube Studio", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("YouTube Kids", StringComparison.OrdinalIgnoreCase)
            || normalized.Equals("YouTube Music", StringComparison.OrdinalIgnoreCase))
        {
            isGenericNav = true;
            return true;
        }

        if (isEdge && normalized.StartsWith("YouTube - ", StringComparison.OrdinalIgnoreCase))
        {
            isGenericNav = true;
            return true;
        }

        foreach (string separator in new[] { " - YouTube", " – YouTube", " — YouTube" })
        {
            if (normalized.EndsWith(separator, StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith(separator + " Music", StringComparison.OrdinalIgnoreCase)
                || normalized.EndsWith(separator + " Kids", StringComparison.OrdinalIgnoreCase))
            {
                int sepIdx = normalized.LastIndexOf(separator, StringComparison.OrdinalIgnoreCase);
                subject = normalized[..sepIdx].Trim();
                isGenericNav = string.IsNullOrWhiteSpace(subject) || GenericYouTubeSubjects.Contains(subject);
                return true;
            }

            if (isEdge)
            {
                int edgeSepIdx = normalized.LastIndexOf(separator + " - ", StringComparison.OrdinalIgnoreCase);
                if (edgeSepIdx >= 0)
                {
                    subject = normalized[..edgeSepIdx].Trim();
                    isGenericNav = string.IsNullOrWhiteSpace(subject) || GenericYouTubeSubjects.Contains(subject);
                    return true;
                }
            }
        }

        return false;
    }

    private static string StripLeadingNotificationPrefix(string title)
    {
        if (string.IsNullOrEmpty(title) || title[0] != '(')
        {
            return title;
        }

        int closeIdx = title.IndexOf(')', 1);
        if (closeIdx <= 1 || closeIdx > 8)
        {
            return title;
        }

        for (int i = 1; i < closeIdx; i++)
        {
            if (title[i] < '0' || title[i] > '9')
            {
                return title;
            }
        }

        return title[(closeIdx + 1)..].TrimStart();
    }

    private static string? FindMatchedTitleKeyword(
        string windowTitle,
        IEnumerable<string> keywords,
        int minLength = 3)
    {
        foreach (string rawKeyword in keywords)
        {
            string keyword = rawKeyword?.Trim() ?? string.Empty;
            if (keyword.Length < minLength)
            {
                continue;
            }

            if (windowTitle.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return keyword;
            }
        }

        return null;
    }

    private static string TruncateTitle(string title, int maxLength)
    {
        string trimmed = title.Trim();
        return trimmed.Length <= maxLength
            ? trimmed
            : trimmed[..(maxLength - 3)] + "...";
    }

    private static string NormalizeProcessName(string name)
    {
        string trimmed = name.Trim();
        return trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;
    }
}
