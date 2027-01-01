using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Operation names and JSON DTOs for the KidGuard Service Named Pipe Firebase proxy.
/// </summary>
public static class FirebasePipeOp
{
    public const string Ping = "Ping";
    public const string EnsureAndSyncGlobalConfig = "EnsureAndSyncGlobalConfig";
    public const string GetGlobalConfig = "GetGlobalConfig";
    public const string GetAllDevices = "GetAllDevices";
    public const string VerifyParentEmailExists = "VerifyParentEmailExists";
    public const string RegisterDevice = "RegisterDevice";
    public const string UpdateDeviceOnlineStatus = "UpdateDeviceOnlineStatus";
    public const string UpdateDeviceActivity = "UpdateDeviceActivity";
    public const string SetParentMode = "SetParentMode";
    public const string UpdateLastActionSummary = "UpdateLastActionSummary";
    public const string SetDeviceLockedByParent = "SetDeviceLockedByParent";
    public const string SetExtraTimeRequestedAt = "SetExtraTimeRequestedAt";
    public const string RefreshDeviceAndGlobalConfig = "RefreshDeviceAndGlobalConfig";
    public const string GetDeviceStatus = "GetDeviceStatus";
    public const string GetPendingCommands = "GetPendingCommands";
    public const string PollPendingCommandsOnce = "PollPendingCommandsOnce";
    public const string MarkCommandDone = "MarkCommandDone";
    public const string AddBlockedLog = "AddBlockedLog";
    public const string SendPushNotification = "SendPushNotification";
    public const string UpdateWeeklyDigest = "UpdateWeeklyDigest";
    public const string PollTrayNotifications = "PollTrayNotifications";
    public const string PollState = "PollState";
    public const string CloudSignIn = "CloudSignIn";
    public const string CloudSignUp = "CloudSignUp";
    public const string CloudSignOut = "CloudSignOut";
    public const string CloudSendPasswordReset = "CloudSendPasswordReset";
    public const string GetAuthState = "GetAuthState";
    public const string VerifyParentAccessCode = "VerifyParentAccessCode";
    public const string SubmitApprovalRequest = "SubmitApprovalRequest";
    public const string GetRecentBlockedDomain = "GetRecentBlockedDomain";
    public const string ApproveDomainAlways = "ApproveDomainAlways";
    public const string UpsertDailyStat = "UpsertDailyStat";
    public const string GetDailyStatsRange = "GetDailyStatsRange";
    public const string AcknowledgeAppliedConfig = "AcknowledgeAppliedConfig";
    public const string MarkCommandExpired = "MarkCommandExpired";
    public const string PersistProtectedHistory = "PersistProtectedHistory";
}

/// <summary>
/// Current connection and Cloud Shared authentication state returned by <see cref="FirebaseBridge.GetAuthState"/>
/// and the <see cref="FirebasePipeOp.GetAuthState"/> / auth pipe operations.
/// </summary>
public sealed class CloudAuthState
{
    [JsonPropertyName("connectionMode")]
    public string ConnectionMode { get; set; } = KidGuardConstants.ConnectionModeSelfHosted;

    [JsonPropertyName("isCloudSharedMode")]
    public bool IsCloudSharedMode { get; set; }

    [JsonPropertyName("isAuthenticated")]
    public bool IsAuthenticated { get; set; }

    [JsonPropertyName("isInitialized")]
    public bool IsInitialized { get; set; }

    [JsonPropertyName("cloudDefaultsConfigured")]
    public bool CloudDefaultsConfigured { get; set; }

    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("cloudFamilyUid")]
    public string? CloudFamilyUid { get; set; }

    [JsonPropertyName("projectId")]
    public string ProjectId { get; set; } = string.Empty;

    [JsonPropertyName("hasPushRelay")]
    public bool HasPushRelay { get; set; }
}

public static class FirebasePipeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public sealed class StudyProtectionSnapshotDto
{
    [JsonPropertyName("aiBlockActive")]
    public bool AiBlockActive { get; set; }

    [JsonPropertyName("sessionState")]
    public string SessionState { get; set; } = "INACTIVE";

    [JsonPropertyName("internalAiDecision")]
    public string InternalAiDecision { get; set; } = "DEFAULT";

    [JsonPropertyName("connectionUnstable")]
    public bool ConnectionUnstable { get; set; }

    [JsonPropertyName("verifiedBackendActive")]
    public bool VerifiedBackendActive { get; set; }

    [JsonPropertyName("verifiedWindowsSessionId")]
    public int VerifiedWindowsSessionId { get; set; } = -1;

    [JsonPropertyName("verifiedBackendPids")]
    public List<int>? VerifiedBackendPids { get; set; }
}

public sealed class TrayNotificationDto
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("target")]
    public string? Target { get; set; }

    [JsonPropertyName("fileSha256")]
    public string? FileSha256 { get; set; }

    [JsonPropertyName("sourceLabel")]
    public string? SourceLabel { get; set; }
}

public sealed class ApprovalRequestDto
{
    [JsonPropertyName("requestId")]
    public string RequestId { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;

    [JsonPropertyName("fileSha256")]
    public string? FileSha256 { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("createdAtUtc")]
    public DateTime? CreatedAtUtc { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = ApprovalRequest.StatusPending;

    [JsonPropertyName("resolvedBy")]
    public string? ResolvedBy { get; set; }

    [JsonPropertyName("resolvedAtUtc")]
    public DateTime? ResolvedAtUtc { get; set; }

    public static ApprovalRequestDto FromModel(ApprovalRequest model) => new()
    {
        RequestId = model.RequestId ?? string.Empty,
        Type = model.Type ?? string.Empty,
        Target = model.Target ?? string.Empty,
        FileSha256 = model.FileSha256,
        Reason = model.Reason,
        CreatedAtUtc = model.CreatedAtUtc?.ToDateTime(),
        Status = string.IsNullOrWhiteSpace(model.Status) ? ApprovalRequest.StatusPending : model.Status,
        ResolvedBy = model.ResolvedBy,
        ResolvedAtUtc = model.ResolvedAtUtc?.ToDateTime()
    };

    public ApprovalRequest ToModel() => new()
    {
        RequestId = RequestId ?? string.Empty,
        Type = Type ?? string.Empty,
        Target = Target ?? string.Empty,
        FileSha256 = FileSha256,
        Reason = Reason,
        CreatedAtUtc = CreatedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(CreatedAtUtc.Value)
            : null,
        Status = string.IsNullOrWhiteSpace(Status) ? ApprovalRequest.StatusPending : Status,
        ResolvedBy = ResolvedBy,
        ResolvedAtUtc = ResolvedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ResolvedAtUtc.Value)
            : null
    };
}

public sealed class WeeklyDigestDto
{
    [JsonPropertyName("weekLabel")]
    public string WeekLabel { get; set; } = string.Empty;

    [JsonPropertyName("totalActiveMinutes")]
    public int TotalActiveMinutes { get; set; }

    [JsonPropertyName("diffPercent")]
    public int DiffPercent { get; set; }

    [JsonPropertyName("rewardBankMinutes")]
    public int RewardBankMinutes { get; set; }

    [JsonPropertyName("blockedCount")]
    public int BlockedCount { get; set; }

    [JsonPropertyName("securityAlertCount")]
    public int SecurityAlertCount { get; set; }

    [JsonPropertyName("generatedAtUtc")]
    public DateTime? GeneratedAtUtc { get; set; }

    public static WeeklyDigestDto FromModel(WeeklyDigest model) => new()
    {
        WeekLabel = model.WeekLabel ?? string.Empty,
        TotalActiveMinutes = model.TotalActiveMinutes,
        DiffPercent = model.DiffPercent,
        RewardBankMinutes = model.RewardBankMinutes,
        BlockedCount = model.BlockedCount,
        SecurityAlertCount = model.SecurityAlertCount,
        GeneratedAtUtc = model.GeneratedAt?.ToDateTime()
    };

    public WeeklyDigest ToModel() => new()
    {
        WeekLabel = WeekLabel ?? string.Empty,
        TotalActiveMinutes = TotalActiveMinutes,
        DiffPercent = DiffPercent,
        RewardBankMinutes = RewardBankMinutes,
        BlockedCount = BlockedCount,
        SecurityAlertCount = SecurityAlertCount,
        GeneratedAt = GeneratedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(GeneratedAtUtc.Value)
            : null
    };
}

public sealed class DeviceStatusDto
{
    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("isOnline")]
    public bool IsOnline { get; set; }

    [JsonPropertyName("lastHeartbeatUtc")]
    public DateTime LastHeartbeatUtc { get; set; }

    [JsonPropertyName("currentApp")]
    public string CurrentApp { get; set; } = string.Empty;

    [JsonPropertyName("currentWindowTitle")]
    public string CurrentWindowTitle { get; set; } = string.Empty;

    [JsonPropertyName("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [JsonPropertyName("breakSeconds")]
    public int BreakSeconds { get; set; }

    [JsonPropertyName("bonusSeconds")]
    public int BonusSeconds { get; set; }

    [JsonPropertyName("isAlertShowing")]
    public bool IsAlertShowing { get; set; }

    [JsonPropertyName("extraTimeRequestedAtUtc")]
    public DateTime? ExtraTimeRequestedAtUtc { get; set; }

    [JsonPropertyName("dailyDate")]
    public string DailyDate { get; set; } = string.Empty;

    [JsonPropertyName("dailyTotalActiveSeconds")]
    public int DailyTotalActiveSeconds { get; set; }

    [JsonPropertyName("dailyAppUsage")]
    public Dictionary<string, int> DailyAppUsage { get; set; } = new();

    [JsonPropertyName("weeklyUsage")]
    public Dictionary<string, int> WeeklyUsage { get; set; } = new();

    [JsonPropertyName("dailyQuotaEnabled")]
    public bool? DailyQuotaEnabled { get; set; }

    [JsonPropertyName("weekdayDailyLimitMinutes")]
    public int? WeekdayDailyLimitMinutes { get; set; }

    [JsonPropertyName("weekendDailyLimitMinutes")]
    public int? WeekendDailyLimitMinutes { get; set; }

    [JsonPropertyName("customMaxContinuousMinutes")]
    public int? CustomMaxContinuousMinutes { get; set; }

    [JsonPropertyName("customResetBreakMinutes")]
    public int? CustomResetBreakMinutes { get; set; }

    [JsonPropertyName("curfewEnabled")]
    public bool CurfewEnabled { get; set; }

    [JsonPropertyName("curfewStart")]
    public string CurfewStart { get; set; } = string.Empty;

    [JsonPropertyName("curfewEnd")]
    public string CurfewEnd { get; set; } = string.Empty;

    [JsonPropertyName("weekendCurfewStart")]
    public string? WeekendCurfewStart { get; set; }

    [JsonPropertyName("weekendCurfewEnd")]
    public string? WeekendCurfewEnd { get; set; }

    [JsonPropertyName("curfewAction")]
    public string CurfewAction { get; set; } = "LOCK_SCREEN";

    [JsonPropertyName("isLockedByParent")]
    public bool IsLockedByParent { get; set; }

    [JsonPropertyName("focusModeUntilUtc")]
    public DateTime? FocusModeUntilUtc { get; set; }

    [JsonPropertyName("focusSchedules")]
    public List<FocusScheduleItem> FocusSchedules { get; set; } = [];

    [JsonPropertyName("allowEducationalYoutubeInFocus")]
    public bool AllowEducationalYoutubeInFocus { get; set; }

    [JsonPropertyName("latestWeeklyDigest")]
    public WeeklyDigestDto? LatestWeeklyDigest { get; set; }

    [JsonPropertyName("parentModeUntilUtc")]
    public DateTime? ParentModeUntilUtc { get; set; }

    [JsonPropertyName("rewardBankMinutes")]
    public int RewardBankMinutes { get; set; }

    [JsonPropertyName("customWeekdayQuotaMinutes")]
    public int? CustomWeekdayQuotaMinutes { get; set; }

    [JsonPropertyName("customWeekendQuotaMinutes")]
    public int? CustomWeekendQuotaMinutes { get; set; }

    [JsonPropertyName("lastActionSummary")]
    public string LastActionSummary { get; set; } = string.Empty;

    [JsonPropertyName("weeklyHistory")]
    public Dictionary<string, DailyHistoryEntry> WeeklyHistory { get; set; } = new();

    [JsonPropertyName("perAppLimits")]
    public Dictionary<string, int> PerAppLimits { get; set; } = new();

    [JsonPropertyName("todayOverride")]
    public TodayOverride? TodayOverride { get; set; }

    [JsonPropertyName("pauseInternet")]
    public bool PauseInternet { get; set; }

    [JsonPropertyName("pauseInternetUntilUtc")]
    public DateTime? PauseInternetUntilUtc { get; set; }

    [JsonPropertyName("examAllowlistMode")]
    public bool ExamAllowlistMode { get; set; }

    [JsonPropertyName("examModeUntilUtc")]
    public DateTime? ExamModeUntilUtc { get; set; }

    [JsonPropertyName("pendingApprovalRequests")]
    public List<ApprovalRequestDto> PendingApprovalRequests { get; set; } = [];

    [JsonPropertyName("pcVersion")]
    public string? PcVersion { get; set; }

    [JsonPropertyName("appliedConfigRevision")]
    public long? AppliedConfigRevision { get; set; }

    [JsonPropertyName("appliedConfigAtUtc")]
    public DateTime? AppliedConfigAtUtc { get; set; }

    [JsonPropertyName("appliedConfigError")]
    public string? AppliedConfigError { get; set; }

    [JsonPropertyName("deviceTimezone")]
    public string? DeviceTimezone { get; set; }

    [JsonPropertyName("dailyStatsSchemaVersion")]
    public int? DailyStatsSchemaVersion { get; set; }

    [JsonPropertyName("inheritGlobalSchedule")]
    public bool? InheritGlobalSchedule { get; set; }

    public static DeviceStatusDto FromModel(DeviceStatus status) => new()
    {
        DeviceId = status.DeviceId ?? string.Empty,
        DeviceName = status.DeviceName ?? string.Empty,
        IsOnline = status.IsOnline,
        LastHeartbeatUtc = status.LastHeartbeat.ToDateTime(),
        CurrentApp = status.CurrentApp ?? string.Empty,
        CurrentWindowTitle = status.CurrentWindowTitle ?? string.Empty,
        ActiveSeconds = status.ActiveSeconds,
        BreakSeconds = status.BreakSeconds,
        BonusSeconds = status.BonusSeconds,
        IsAlertShowing = status.IsAlertShowing,
        ExtraTimeRequestedAtUtc = status.ExtraTimeRequestedAt?.ToDateTime(),
        DailyDate = status.DailyDate ?? string.Empty,
        DailyTotalActiveSeconds = status.DailyTotalActiveSeconds,
        DailyAppUsage = status.DailyAppUsage ?? new Dictionary<string, int>(),
        WeeklyUsage = status.WeeklyUsage ?? new Dictionary<string, int>(),
        DailyQuotaEnabled = status.DailyQuotaEnabled,
        WeekdayDailyLimitMinutes = status.WeekdayDailyLimitMinutes,
        WeekendDailyLimitMinutes = status.WeekendDailyLimitMinutes,
        CustomMaxContinuousMinutes = status.CustomMaxContinuousMinutes,
        CustomResetBreakMinutes = status.CustomResetBreakMinutes,
        CurfewEnabled = status.CurfewEnabled,
        CurfewStart = status.CurfewStart ?? string.Empty,
        CurfewEnd = status.CurfewEnd ?? string.Empty,
        WeekendCurfewStart = status.WeekendCurfewStart,
        WeekendCurfewEnd = status.WeekendCurfewEnd,
        CurfewAction = string.IsNullOrWhiteSpace(status.CurfewAction) ? "LOCK_SCREEN" : status.CurfewAction,
        IsLockedByParent = status.IsLockedByParent,
        FocusModeUntilUtc = status.FocusModeUntil?.ToDateTime(),
        FocusSchedules = status.FocusSchedules ?? [],
        AllowEducationalYoutubeInFocus = status.AllowEducationalYoutubeInFocus,
        LatestWeeklyDigest = status.LatestWeeklyDigest is not null
            ? WeeklyDigestDto.FromModel(status.LatestWeeklyDigest)
            : null,
        ParentModeUntilUtc = status.ParentModeUntil?.ToDateTime(),
        RewardBankMinutes = status.RewardBankMinutes,
        CustomWeekdayQuotaMinutes = status.CustomWeekdayQuotaMinutes,
        CustomWeekendQuotaMinutes = status.CustomWeekendQuotaMinutes,
        LastActionSummary = status.LastActionSummary ?? string.Empty,
        WeeklyHistory = status.WeeklyHistory ?? new Dictionary<string, DailyHistoryEntry>(),
        PerAppLimits = status.PerAppLimits ?? new Dictionary<string, int>(),
        TodayOverride = status.TodayOverride,
        PauseInternet = status.PauseInternet,
        PauseInternetUntilUtc = status.PauseInternetUntilUtc?.ToDateTime(),
        ExamAllowlistMode = status.ExamAllowlistMode,
        ExamModeUntilUtc = status.ExamModeUntilUtc?.ToDateTime(),
        PendingApprovalRequests = (status.PendingApprovalRequests ?? [])
            .Where(r => r is not null)
            .Select(ApprovalRequestDto.FromModel)
            .ToList(),
        PcVersion = status.PcVersion,
        AppliedConfigRevision = status.AppliedConfigRevision,
        AppliedConfigAtUtc = status.AppliedConfigAt?.ToDateTime(),
        AppliedConfigError = status.AppliedConfigError,
        DeviceTimezone = status.DeviceTimezone,
        DailyStatsSchemaVersion = status.DailyStatsSchemaVersion,
        InheritGlobalSchedule = status.InheritGlobalSchedule
    };

    public DeviceStatus ToModel() => new()
    {
        DeviceId = DeviceId ?? string.Empty,
        DeviceName = DeviceName ?? string.Empty,
        IsOnline = IsOnline,
        LastHeartbeat = FirebasePipeConversion.ToTimestamp(LastHeartbeatUtc),
        CurrentApp = CurrentApp ?? string.Empty,
        CurrentWindowTitle = CurrentWindowTitle ?? string.Empty,
        ActiveSeconds = ActiveSeconds,
        BreakSeconds = BreakSeconds,
        BonusSeconds = BonusSeconds,
        IsAlertShowing = IsAlertShowing,
        ExtraTimeRequestedAt = ExtraTimeRequestedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ExtraTimeRequestedAtUtc.Value)
            : null,
        DailyDate = DailyDate ?? string.Empty,
        DailyTotalActiveSeconds = DailyTotalActiveSeconds,
        DailyAppUsage = DailyAppUsage ?? new Dictionary<string, int>(),
        WeeklyUsage = WeeklyUsage ?? new Dictionary<string, int>(),
        DailyQuotaEnabled = DailyQuotaEnabled,
        WeekdayDailyLimitMinutes = WeekdayDailyLimitMinutes,
        WeekendDailyLimitMinutes = WeekendDailyLimitMinutes,
        CustomMaxContinuousMinutes = CustomMaxContinuousMinutes,
        CustomResetBreakMinutes = CustomResetBreakMinutes,
        CurfewEnabled = CurfewEnabled,
        CurfewStart = CurfewStart ?? string.Empty,
        CurfewEnd = CurfewEnd ?? string.Empty,
        WeekendCurfewStart = WeekendCurfewStart,
        WeekendCurfewEnd = WeekendCurfewEnd,
        CurfewAction = string.IsNullOrWhiteSpace(CurfewAction) ? "LOCK_SCREEN" : CurfewAction,
        IsLockedByParent = IsLockedByParent,
        FocusModeUntil = FocusModeUntilUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(FocusModeUntilUtc.Value)
            : null,
        FocusSchedules = FocusSchedules ?? [],
        AllowEducationalYoutubeInFocus = AllowEducationalYoutubeInFocus,
        LatestWeeklyDigest = LatestWeeklyDigest?.ToModel(),
        ParentModeUntil = ParentModeUntilUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ParentModeUntilUtc.Value)
            : null,
        RewardBankMinutes = RewardBankMinutes,
        CustomWeekdayQuotaMinutes = CustomWeekdayQuotaMinutes,
        CustomWeekendQuotaMinutes = CustomWeekendQuotaMinutes,
        LastActionSummary = LastActionSummary ?? string.Empty,
        WeeklyHistory = WeeklyHistory ?? new Dictionary<string, DailyHistoryEntry>(),
        PerAppLimits = PerAppLimits ?? new Dictionary<string, int>(),
        TodayOverride = TodayOverride,
        PauseInternet = PauseInternet,
        PauseInternetUntilUtc = PauseInternetUntilUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(PauseInternetUntilUtc.Value)
            : null,
        ExamAllowlistMode = ExamAllowlistMode,
        ExamModeUntilUtc = ExamModeUntilUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ExamModeUntilUtc.Value)
            : null,
        PendingApprovalRequests = (PendingApprovalRequests ?? [])
            .Where(r => r is not null)
            .Select(r => r.ToModel())
            .ToList(),
        PcVersion = PcVersion,
        AppliedConfigRevision = AppliedConfigRevision,
        AppliedConfigAt = AppliedConfigAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(AppliedConfigAtUtc.Value)
            : null,
        AppliedConfigError = AppliedConfigError,
        DeviceTimezone = DeviceTimezone,
        DailyStatsSchemaVersion = DailyStatsSchemaVersion,
        InheritGlobalSchedule = InheritGlobalSchedule
    };
}

public sealed class DeviceCommandDto
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("createdAtUtc")]
    public DateTime? CreatedAtUtc { get; set; }

    [JsonPropertyName("minutes")]
    public int? Minutes { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }

    [JsonPropertyName("requireClose")]
    public bool? RequireClose { get; set; }

    [JsonPropertyName("delaySeconds")]
    public int? DelaySeconds { get; set; }

    [JsonPropertyName("actedBy")]
    public string? ActedBy { get; set; }

    [JsonPropertyName("useRewardBank")]
    public bool? UseRewardBank { get; set; }

    [JsonPropertyName("requestId")]
    public string? RequestId { get; set; }

    [JsonPropertyName("decision")]
    public string? Decision { get; set; }

    [JsonPropertyName("fileSha256")]
    public string? FileSha256 { get; set; }

    [JsonPropertyName("target")]
    public string? Target { get; set; }

    [JsonPropertyName("commandId")]
    public string? CommandId { get; set; }

    [JsonPropertyName("expiresAtUtc")]
    public DateTime? ExpiresAtUtc { get; set; }

    [JsonPropertyName("grantTarget")]
    public string? GrantTarget { get; set; }

    [JsonPropertyName("result")]
    public string? Result { get; set; }

    [JsonPropertyName("executedAtUtc")]
    public DateTime? ExecutedAtUtc { get; set; }

    public static DeviceCommandDto FromModel(DeviceCommand cmd) => new()
    {
        Id = cmd.Id ?? string.Empty,
        Type = cmd.Type ?? string.Empty,
        Status = cmd.Status ?? string.Empty,
        CreatedAtUtc = cmd.CreatedAt?.ToDateTime(),
        Minutes = cmd.Minutes,
        Message = cmd.Message,
        RequireClose = cmd.RequireClose,
        DelaySeconds = cmd.DelaySeconds,
        ActedBy = cmd.ActedBy,
        UseRewardBank = cmd.UseRewardBank,
        RequestId = cmd.RequestId,
        Decision = cmd.Decision,
        FileSha256 = cmd.FileSha256,
        Target = cmd.Target,
        CommandId = cmd.CommandId,
        ExpiresAtUtc = cmd.ExpiresAt?.ToDateTime(),
        GrantTarget = cmd.GrantTarget,
        Result = cmd.Result,
        ExecutedAtUtc = cmd.ExecutedAt?.ToDateTime()
    };

    public DeviceCommand ToModel() => new()
    {
        Id = Id ?? string.Empty,
        Type = Type ?? string.Empty,
        Status = Status ?? string.Empty,
        CreatedAt = CreatedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(CreatedAtUtc.Value)
            : null,
        Minutes = Minutes,
        Message = Message,
        RequireClose = RequireClose,
        DelaySeconds = DelaySeconds,
        ActedBy = ActedBy,
        UseRewardBank = UseRewardBank,
        RequestId = RequestId,
        Decision = Decision,
        FileSha256 = FileSha256,
        Target = Target,
        CommandId = CommandId,
        ExpiresAt = ExpiresAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ExpiresAtUtc.Value)
            : null,
        GrantTarget = GrantTarget,
        Result = Result,
        ExecutedAt = ExecutedAtUtc.HasValue
            ? FirebasePipeConversion.ToTimestamp(ExecutedAtUtc.Value)
            : null
    };
}

public sealed class BlockedLogDto
{
    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("domain")]
    public string Domain { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("timestampUtc")]
    public DateTime TimestampUtc { get; set; }

    public static BlockedLogDto FromModel(BlockedLog log) => new()
    {
        DeviceId = log.DeviceId ?? string.Empty,
        DeviceName = log.DeviceName ?? string.Empty,
        Domain = log.Domain ?? string.Empty,
        Category = log.Category ?? string.Empty,
        TimestampUtc = log.Timestamp.ToDateTime()
    };

    public BlockedLog ToModel() => new()
    {
        DeviceId = DeviceId ?? string.Empty,
        DeviceName = DeviceName ?? string.Empty,
        Domain = Domain ?? string.Empty,
        Category = Category ?? string.Empty,
        Timestamp = FirebasePipeConversion.ToTimestamp(TimestampUtc)
    };
}

public sealed class FirebasePipeRequest
{
    [JsonPropertyName("op")]
    public string Op { get; set; } = string.Empty;

    [JsonPropertyName("deviceId")]
    public string? DeviceId { get; set; }

    [JsonPropertyName("deviceName")]
    public string? DeviceName { get; set; }

    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    [JsonPropertyName("projectId")]
    public string? ProjectId { get; set; }

    [JsonPropertyName("apiKey")]
    public string? ApiKey { get; set; }

    [JsonPropertyName("pushRelayUrl")]
    public string? PushRelayUrl { get; set; }

    [JsonPropertyName("replaceExisting")]
    public bool ReplaceExisting { get; set; }

    [JsonPropertyName("isOnline")]
    public bool IsOnline { get; set; }

    [JsonPropertyName("currentApp")]
    public string? CurrentApp { get; set; }

    [JsonPropertyName("currentWindowTitle")]
    public string? CurrentWindowTitle { get; set; }

    [JsonPropertyName("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [JsonPropertyName("breakSeconds")]
    public int BreakSeconds { get; set; }

    [JsonPropertyName("bonusSeconds")]
    public int BonusSeconds { get; set; }

    [JsonPropertyName("isAlertShowing")]
    public bool IsAlertShowing { get; set; }

    [JsonPropertyName("dailyDate")]
    public string? DailyDate { get; set; }

    [JsonPropertyName("dailyTotalActiveSeconds")]
    public int? DailyTotalActiveSeconds { get; set; }

    [JsonPropertyName("dailyAppUsage")]
    public Dictionary<string, int>? DailyAppUsage { get; set; }

    [JsonPropertyName("weeklyUsage")]
    public Dictionary<string, int>? WeeklyUsage { get; set; }

    [JsonPropertyName("weeklyHistory")]
    public Dictionary<string, DailyHistoryEntry>? WeeklyHistory { get; set; }

    [JsonPropertyName("parentModeUntilUtc")]
    public DateTime? ParentModeUntilUtc { get; set; }

    [JsonPropertyName("lastActionSummary")]
    public string? LastActionSummary { get; set; }

    [JsonPropertyName("isLockedByParent")]
    public bool IsLockedByParent { get; set; }

    [JsonPropertyName("extraTimeRequestedAtUtc")]
    public DateTime? ExtraTimeRequestedAtUtc { get; set; }

    [JsonPropertyName("commandId")]
    public string? CommandId { get; set; }

    [JsonPropertyName("blockedLog")]
    public BlockedLogDto? BlockedLog { get; set; }

    [JsonPropertyName("pushTitle")]
    public string? PushTitle { get; set; }

    [JsonPropertyName("pushBody")]
    public string? PushBody { get; set; }

    [JsonPropertyName("pushData")]
    public Dictionary<string, string>? PushData { get; set; }

    [JsonPropertyName("weeklyDigest")]
    public WeeklyDigestDto? WeeklyDigest { get; set; }

    [JsonPropertyName("accessCode")]
    public string? AccessCode { get; set; }

    [JsonPropertyName("approvalRequest")]
    public ApprovalRequestDto? ApprovalRequest { get; set; }

    [JsonPropertyName("domain")]
    public string? Domain { get; set; }

    [JsonPropertyName("addToExamAllowlist")]
    public bool AddToExamAllowlist { get; set; }

    [JsonPropertyName("maxAgeSeconds")]
    public int? MaxAgeSeconds { get; set; }

    [JsonPropertyName("dailyStatRecord")]
    public DurableDailyStatRecord? DailyStatRecord { get; set; }

    [JsonPropertyName("fromDate")]
    public string? FromDate { get; set; }

    [JsonPropertyName("toDate")]
    public string? ToDate { get; set; }

    [JsonPropertyName("configRevision")]
    public long? ConfigRevision { get; set; }

    [JsonPropertyName("configError")]
    public string? ConfigError { get; set; }

    [JsonPropertyName("commandResult")]
    public string? CommandResult { get; set; }

    [JsonPropertyName("legacyDailyStatsJson")]
    public string? LegacyDailyStatsJson { get; set; }

    [JsonPropertyName("isAuthorizedParentReset")]
    public bool IsAuthorizedParentReset { get; set; }
}

public sealed class FirebasePipeResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("isInitialized")]
    public bool IsInitialized { get; set; }

    [JsonPropertyName("notInitialized")]
    public bool NotInitialized { get; set; }

    [JsonPropertyName("deviceDeleted")]
    public bool DeviceDeleted { get; set; }

    [JsonPropertyName("boolResult")]
    public bool BoolResult { get; set; }

    [JsonPropertyName("errorMessage")]
    public string? ErrorMessage { get; set; }

    [JsonPropertyName("errorType")]
    public string? ErrorType { get; set; }

    [JsonPropertyName("errorEndpoint")]
    public string? ErrorEndpoint { get; set; }

    [JsonPropertyName("httpStatusCode")]
    public int? HttpStatusCode { get; set; }

    [JsonPropertyName("globalConfig")]
    public GlobalConfig? GlobalConfig { get; set; }

    [JsonPropertyName("deviceStatus")]
    public DeviceStatusDto? DeviceStatus { get; set; }

    [JsonPropertyName("devices")]
    public List<DeviceStatusDto>? Devices { get; set; }

    [JsonPropertyName("commands")]
    public List<DeviceCommandDto>? Commands { get; set; }

    [JsonPropertyName("notifications")]
    public List<TrayNotificationDto>? Notifications { get; set; }

    [JsonPropertyName("isCloudSharedMode")]
    public bool IsCloudSharedMode { get; set; }

    [JsonPropertyName("authState")]
    public CloudAuthState? AuthState { get; set; }

    [JsonPropertyName("verificationMethod")]
    public string? VerificationMethod { get; set; }

    [JsonPropertyName("recentBlockedDomain")]
    public string? RecentBlockedDomain { get; set; }

    [JsonPropertyName("recentBlockedCategory")]
    public string? RecentBlockedCategory { get; set; }

    [JsonPropertyName("recentBlockedAtUtc")]
    public DateTime? RecentBlockedAtUtc { get; set; }

    [JsonPropertyName("approvalRequest")]
    public ApprovalRequestDto? ApprovalRequest { get; set; }

    [JsonPropertyName("studyExamAiBlockActive")]
    public bool? StudyExamAiBlockActive { get; set; }

    [JsonPropertyName("studyProtection")]
    public StudyProtectionSnapshotDto? StudyProtection { get; set; }

    [JsonPropertyName("dailyStatRecords")]
    public List<DurableDailyStatRecord>? DailyStatRecords { get; set; }
}

internal static class FirebasePipeConversion
{
    public static Timestamp ToTimestamp(DateTime dateTime)
    {
        if (dateTime == default)
        {
            return default;
        }

        DateTime utc = dateTime.Kind switch
        {
            DateTimeKind.Utc => dateTime,
            DateTimeKind.Local => dateTime.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
        };

        return Timestamp.FromDateTime(utc);
    }
}
