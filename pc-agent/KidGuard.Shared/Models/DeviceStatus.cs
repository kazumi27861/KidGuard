using System.Globalization;
using System.Text.Json.Serialization;
using Google.Cloud.Firestore;

namespace KidGuard.Shared.Models;

/// <summary>
/// Device telemetry and state schema stored at Firestore document "devices/{deviceId}".
/// </summary>
[FirestoreData]
public sealed class DeviceStatus
{
    [FirestoreProperty("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [FirestoreProperty("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [FirestoreProperty("isOnline")]
    public bool IsOnline { get; set; }

    [FirestoreProperty("lastHeartbeat")]
    public Timestamp LastHeartbeat { get; set; }

    [FirestoreProperty("currentApp")]
    public string CurrentApp { get; set; } = string.Empty;

    [FirestoreProperty("currentWindowTitle")]
    public string CurrentWindowTitle { get; set; } = string.Empty;

    [FirestoreProperty("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [FirestoreProperty("breakSeconds")]
    public int BreakSeconds { get; set; }

    [FirestoreProperty("bonusSeconds")]
    public int BonusSeconds { get; set; }

    [FirestoreProperty("isAlertShowing")]
    public bool IsAlertShowing { get; set; }

    [FirestoreProperty("extraTimeRequestedAt")]
    public Timestamp? ExtraTimeRequestedAt { get; set; }

    [FirestoreProperty("dailyDate")]
    public string DailyDate { get; set; } = string.Empty;

    [FirestoreProperty("dailyTotalActiveSeconds")]
    public int DailyTotalActiveSeconds { get; set; }

    [FirestoreProperty("dailyAppUsage")]
    public Dictionary<string, int> DailyAppUsage { get; set; } = new Dictionary<string, int>();

    [FirestoreProperty("weeklyUsage")]
    public Dictionary<string, int> WeeklyUsage { get; set; } = new Dictionary<string, int>();

    [FirestoreProperty("dailyQuotaEnabled")]
    public bool? DailyQuotaEnabled { get; set; }

    [FirestoreProperty("weekdayDailyLimitMinutes")]
    public int? WeekdayDailyLimitMinutes { get; set; }

    [FirestoreProperty("weekendDailyLimitMinutes")]
    public int? WeekendDailyLimitMinutes { get; set; }

    [FirestoreProperty("customMaxContinuousMinutes")]
    public int? CustomMaxContinuousMinutes { get; set; }

    [FirestoreProperty("customResetBreakMinutes")]
    public int? CustomResetBreakMinutes { get; set; }

    [FirestoreProperty("curfewEnabled")]
    public bool CurfewEnabled { get; set; }

    [FirestoreProperty("curfewStart")]
    public string CurfewStart { get; set; } = string.Empty;

    [FirestoreProperty("curfewEnd")]
    public string CurfewEnd { get; set; } = string.Empty;

    [FirestoreProperty("weekendCurfewStart")]
    public string? WeekendCurfewStart { get; set; }

    [FirestoreProperty("weekendCurfewEnd")]
    public string? WeekendCurfewEnd { get; set; }

    [FirestoreProperty("curfewAction")]
    public string CurfewAction { get; set; } = "LOCK_SCREEN";

    [FirestoreProperty("isLockedByParent")]
    public bool IsLockedByParent { get; set; }

    [FirestoreProperty("focusModeUntil")]
    public Timestamp? FocusModeUntil { get; set; }

    [FirestoreProperty("focusSchedules")]
    [JsonPropertyName("focusSchedules")]
    public List<FocusScheduleItem> FocusSchedules { get; set; } = [];

    [FirestoreProperty("allowEducationalYoutubeInFocus")]
    [JsonPropertyName("allowEducationalYoutubeInFocus")]
    public bool AllowEducationalYoutubeInFocus { get; set; }

    [FirestoreProperty("latestWeeklyDigest")]
    [JsonPropertyName("latestWeeklyDigest")]
    public WeeklyDigest? LatestWeeklyDigest { get; set; }

    [FirestoreProperty("parentModeUntil")]
    public Timestamp? ParentModeUntil { get; set; }

    [FirestoreProperty("rewardBankMinutes")]
    public int RewardBankMinutes { get; set; }

    [FirestoreProperty("customWeekdayQuotaMinutes")]
    public int? CustomWeekdayQuotaMinutes { get; set; }

    [FirestoreProperty("customWeekendQuotaMinutes")]
    public int? CustomWeekendQuotaMinutes { get; set; }

    [FirestoreProperty("lastActionSummary")]
    public string LastActionSummary { get; set; } = string.Empty;

    [FirestoreProperty("weeklyHistory")]
    public Dictionary<string, DailyHistoryEntry> WeeklyHistory { get; set; } = new Dictionary<string, DailyHistoryEntry>();

    [FirestoreProperty("perAppLimits")]
    [JsonPropertyName("perAppLimits")]
    public Dictionary<string, int> PerAppLimits { get; set; } = new Dictionary<string, int>();

    [FirestoreProperty("todayOverride")]
    [JsonPropertyName("todayOverride")]
    public TodayOverride? TodayOverride { get; set; }

    [FirestoreProperty("pauseInternet")]
    [JsonPropertyName("pauseInternet")]
    public bool PauseInternet { get; set; }

    [FirestoreProperty("pauseInternetUntilUtc")]
    [JsonPropertyName("pauseInternetUntilUtc")]
    public Timestamp? PauseInternetUntilUtc { get; set; }

    [FirestoreProperty("examAllowlistMode")]
    [JsonPropertyName("examAllowlistMode")]
    public bool ExamAllowlistMode { get; set; }

    [FirestoreProperty("examModeUntilUtc")]
    [JsonPropertyName("examModeUntilUtc")]
    public Timestamp? ExamModeUntilUtc { get; set; }

    [FirestoreProperty("pendingApprovalRequests")]
    [JsonPropertyName("pendingApprovalRequests")]
    public List<ApprovalRequest> PendingApprovalRequests { get; set; } = [];

    [FirestoreProperty("pcVersion")]
    [JsonPropertyName("pcVersion")]
    public string? PcVersion { get; set; }

    [FirestoreProperty("appliedConfigRevision")]
    [JsonPropertyName("appliedConfigRevision")]
    public long? AppliedConfigRevision { get; set; }

    [FirestoreProperty("appliedConfigAt")]
    [JsonPropertyName("appliedConfigAt")]
    public Timestamp? AppliedConfigAt { get; set; }

    [FirestoreProperty("appliedConfigError")]
    [JsonPropertyName("appliedConfigError")]
    public string? AppliedConfigError { get; set; }

    [FirestoreProperty("deviceTimezone")]
    [JsonPropertyName("deviceTimezone")]
    public string? DeviceTimezone { get; set; }

    [FirestoreProperty("dailyStatsSchemaVersion")]
    [JsonPropertyName("dailyStatsSchemaVersion")]
    public int? DailyStatsSchemaVersion { get; set; }

    [FirestoreProperty("inheritGlobalSchedule")]
    [JsonPropertyName("inheritGlobalSchedule")]
    public bool? InheritGlobalSchedule { get; set; }

    public bool IsAutoFocusScheduleActive(DateTime localNow)
    {
        if (FocusSchedules is null || FocusSchedules.Count == 0)
        {
            return false;
        }

        DateTime normalizedLocal = localNow.Kind == DateTimeKind.Utc ? localNow.ToLocalTime() : localNow;
        foreach (FocusScheduleItem item in FocusSchedules)
        {
            if (item is not null && item.IsActiveAt(normalizedLocal))
            {
                return true;
            }
        }

        return false;
    }

    public bool IsFocusModeActive(DateTime utcNow)
    {
        DateTime normalizedUtc = utcNow.Kind == DateTimeKind.Local
            ? utcNow.ToUniversalTime()
            : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        DateTime localNow = utcNow.Kind == DateTimeKind.Local
            ? utcNow
            : normalizedUtc.ToLocalTime();

        return (FocusModeUntil.HasValue && normalizedUtc < FocusModeUntil.Value.ToDateTime())
            || IsAutoFocusScheduleActive(localNow);
    }

    public bool IsParentModeActive(DateTime utcNow) =>
        ParentModeUntil.HasValue && utcNow < ParentModeUntil.Value.ToDateTime();

    public bool IsPauseInternetActive(DateTime utcNow)
    {
        if (!PauseInternet)
        {
            return false;
        }

        if (!PauseInternetUntilUtc.HasValue)
        {
            return true;
        }

        DateTime normalizedUtc = utcNow.Kind == DateTimeKind.Local
            ? utcNow.ToUniversalTime()
            : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return normalizedUtc < PauseInternetUntilUtc.Value.ToDateTime();
    }

    public bool IsExamAllowlistModeActive(DateTime utcNow)
    {
        if (!ExamAllowlistMode)
        {
            return false;
        }

        if (!ExamModeUntilUtc.HasValue)
        {
            return true;
        }

        DateTime normalizedUtc = utcNow.Kind == DateTimeKind.Local
            ? utcNow.ToUniversalTime()
            : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return normalizedUtc < ExamModeUntilUtc.Value.ToDateTime();
    }
}

/// <summary>
/// Recurring weekly Focus Mode ("Giờ học bài") schedule stored under "devices/{deviceId}.focusSchedules".
/// </summary>
[FirestoreData]
public sealed class FocusScheduleItem
{
    [FirestoreProperty("id")]
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [FirestoreProperty("name")]
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [FirestoreProperty("daysOfWeek")]
    [JsonPropertyName("daysOfWeek")]
    public List<int> DaysOfWeek { get; set; } = [];

    [FirestoreProperty("startTime")]
    [JsonPropertyName("startTime")]
    public string StartTime { get; set; } = string.Empty;

    [FirestoreProperty("endTime")]
    [JsonPropertyName("endTime")]
    public string EndTime { get; set; } = string.Empty;

    [FirestoreProperty("enabled")]
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Evaluates whether this schedule is active at <paramref name="localNow"/> (ISO weekday 1=Mon..7=Sun),
    /// supporting both same-day and overnight time windows.
    /// </summary>
    public bool IsActiveAt(DateTime localNow)
    {
        if (!Enabled || DaysOfWeek is null || DaysOfWeek.Count == 0)
        {
            return false;
        }

        if (!TryParseTimeMinutes(StartTime, out int startMinutes)
            || !TryParseTimeMinutes(EndTime, out int endMinutes)
            || startMinutes == endMinutes)
        {
            return false;
        }

        DateTime normalizedLocal = localNow.Kind == DateTimeKind.Utc ? localNow.ToLocalTime() : localNow;
        int nowMinutes = normalizedLocal.Hour * 60 + normalizedLocal.Minute;
        int weekday = ToIsoWeekday(normalizedLocal.DayOfWeek);

        if (startMinutes < endMinutes)
        {
            return DaysOfWeek.Contains(weekday)
                && nowMinutes >= startMinutes
                && nowMinutes < endMinutes;
        }

        // Overnight window (e.g., 22:00 -> 06:00)
        if (nowMinutes >= startMinutes && DaysOfWeek.Contains(weekday))
        {
            return true;
        }

        if (nowMinutes < endMinutes)
        {
            int prevWeekday = weekday == 1 ? 7 : weekday - 1;
            return DaysOfWeek.Contains(prevWeekday);
        }

        return false;
    }

    /// <summary>
    /// Returns remaining seconds until this active schedule ends at <paramref name="localNow"/>, or 0 if inactive.
    /// </summary>
    public int RemainingSecondsUntilEnd(DateTime localNow)
    {
        DateTime normalizedLocal = localNow.Kind == DateTimeKind.Utc ? localNow.ToLocalTime() : localNow;
        if (!IsActiveAt(normalizedLocal))
        {
            return 0;
        }

        if (!TryParseTimeMinutes(StartTime, out int startMinutes)
            || !TryParseTimeMinutes(EndTime, out int endMinutes))
        {
            return 0;
        }

        int nowMinutes = normalizedLocal.Hour * 60 + normalizedLocal.Minute;
        int nowSecondsOfDay = nowMinutes * 60 + normalizedLocal.Second;
        if (startMinutes < endMinutes || nowMinutes < endMinutes)
        {
            int remaining = (endMinutes * 60) - nowSecondsOfDay;
            return remaining > 0 ? remaining : 0;
        }

        int overnightRemaining = ((24 * 60 + endMinutes) * 60) - nowSecondsOfDay;
        return overnightRemaining > 0 ? overnightRemaining : 0;
    }

    private static int ToIsoWeekday(DayOfWeek dayOfWeek) =>
        dayOfWeek == DayOfWeek.Sunday ? 7 : (int)dayOfWeek;

    private static bool TryParseTimeMinutes(string? raw, out int totalMinutes)
    {
        totalMinutes = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string[] parts = raw.Trim().Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour)
            || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int minute))
        {
            return false;
        }

        if (hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return false;
        }

        totalMinutes = hour * 60 + minute;
        return true;
    }
}

/// <summary>
/// Weekly summary digest stored under "devices/{deviceId}.latestWeeklyDigest".
/// </summary>
[FirestoreData]
public sealed class WeeklyDigest
{
    [FirestoreProperty("weekLabel")]
    [JsonPropertyName("weekLabel")]
    public string WeekLabel { get; set; } = string.Empty;

    [FirestoreProperty("totalActiveMinutes")]
    [JsonPropertyName("totalActiveMinutes")]
    public int TotalActiveMinutes { get; set; }

    [FirestoreProperty("diffPercent")]
    [JsonPropertyName("diffPercent")]
    public int DiffPercent { get; set; }

    [FirestoreProperty("rewardBankMinutes")]
    [JsonPropertyName("rewardBankMinutes")]
    public int RewardBankMinutes { get; set; }

    [FirestoreProperty("blockedCount")]
    [JsonPropertyName("blockedCount")]
    public int BlockedCount { get; set; }

    [FirestoreProperty("securityAlertCount")]
    [JsonPropertyName("securityAlertCount")]
    public int SecurityAlertCount { get; set; }

    [FirestoreProperty("generatedAt")]
    [JsonPropertyName("generatedAt")]
    public Timestamp? GeneratedAt { get; set; }
}

/// <summary>
/// Per-day summary entry stored under "devices/{deviceId}.weeklyHistory[yyyy-MM-dd]".
/// </summary>
[FirestoreData]
public sealed class DailyHistoryEntry
{
    [FirestoreProperty("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [FirestoreProperty("blockedCount")]
    public int BlockedCount { get; set; }

    /// <summary>
    /// Per-day entertainment app usage breakdown (app/web label -> active seconds).
    /// </summary>
    [FirestoreProperty("appUsage")]
    public Dictionary<string, int> AppUsage { get; set; } = new Dictionary<string, int>();
}
