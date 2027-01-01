namespace KidGuard.Shared.Constants;

/// <summary>
/// Application-wide constants for KidGuard configuration paths, Firestore identifiers, and process coordination.
/// </summary>
public static class KidGuardConstants
{
    public const string DataDirectory = @"C:\ProgramData\KidGuard";
    public const string CacheDirectory = @"C:\ProgramData\KidGuard\cache";
    public const string LogsDirectory = @"C:\ProgramData\KidGuard\logs";
    public const string LocalConfigPath = @"C:\ProgramData\KidGuard\local_config.json";
    public const string ConfigCachePath = @"C:\ProgramData\KidGuard\config_cache.json";
    public const string DailyStatsPath = @"C:\ProgramData\KidGuard\daily_stats.json";
    public const string DurableHistoryDirectory = @"C:\ProgramData\KidGuard\history";
    public const string UpgradeBackupsDirectory = @"C:\ProgramData\KidGuard_Backups";
    public const string TrayGracefulFlushEventName = @"Global\KidGuardTray_GracefulFlush";
    public const string TrayGracefulFlushAckEventName = @"Global\KidGuardTray_GracefulFlushAck";
    public const string DefaultFirebaseCredentialPath = @"C:\ProgramData\KidGuard\firebase-admin.json";
    public const string CloudSessionPath = @"C:\ProgramData\KidGuard\cloud_session.dat";
    public const string UnlockTokenPath = @"C:\ProgramData\KidGuard\uninstall_unlock.token";
    public const string RuntimeStatePath = @"C:\ProgramData\KidGuard\runtime_state.json";
    public const string OfflineQueueServicePath = @"C:\ProgramData\KidGuard\offline_queue_service.json";
    public const string OfflineQueueTrayPath = @"C:\ProgramData\KidGuard\offline_queue_tray.json";
    public const string TrayStartupLogPath = @"C:\ProgramData\KidGuard\tray_startup.log";
    public const string TotpSecretPath = @"C:\ProgramData\KidGuard\totp_secret.dat";
    public const string ApprovedFilesPath = @"C:\ProgramData\KidGuard\approved_files.json";
    public const string StudyRewardsPath = @"C:\ProgramData\KidGuard\kidstudy_rewards.json";
    public const int ProtectionUnlockMinutes = 15;

    public const string ConfigCollection = "config";
    public const string GlobalConfigDocumentId = "global";
    public const string DevicesCollection = "devices";
    public const string CommandsSubcollection = "commands";
    public const string DailyStatsSubcollection = "dailyStats";
    public const string BlockedLogsCollection = "blocked_logs";
    public const string FamiliesCollection = "families";

    public const string ConnectionModeSelfHosted = "self_hosted";
    public const string ConnectionModeCloudShared = "cloud_shared";
    public const string AutoUpdateLogPath = @"C:\ProgramData\KidGuard\logs\autoupdate.log";

    public const string CommandStatusPending = "PENDING";
    public const string CommandStatusDone = "DONE";
    public const string CommandStatusExpired = "EXPIRED";
    public const string CommandStatusFailed = "FAILED";
    public const string CommandTypeGrant15 = "GRANT_15";
    public const string CommandTypeGrant30 = "GRANT_30";
    public const string CommandTypeGrantTime = "GRANT_TIME";
    public const string CommandTypeAddTodayQuota = "ADD_TODAY_QUOTA";
    public const string CommandTypeDeny = "DENY";
    public const string CommandTypeSendMessage = "SEND_MESSAGE";
    public const string CommandTypeShutdown = "SHUTDOWN";
    public const string CommandTypeCancelShutdown = "CANCEL_SHUTDOWN";
    public const string CommandTypeUnlink = "UNLINK";
    public const string CommandTypeResetTimer = "RESET_TIMER";
    public const string CommandTypeLockNow = "LOCK_NOW";
    public const string CommandTypeUnlockNow = "UNLOCK_NOW";
    public const string CommandTypeRefreshConfig = "REFRESH_CONFIG";
    public const string CommandTypeSetParentMode = "SET_PARENT_MODE";
    public const string CommandTypeResolveApproval = "RESOLVE_APPROVAL";

    public const string ShutdownPipeName = "KidGuardShutdownPipe";
    public const string FirebaseProxyPipeName = "KidGuardFirebaseProxyPipe";
    public const string StudyBridgePipeName = "KidGuardStudyBridge";
    public const string PipeCommandShutdownNow = "SHUTDOWN_NOW";
    public const string PipeCommandUnlockProtection = "UNLOCK_PROTECTION";
    public const string PipeCommandLockProtection = "LOCK_PROTECTION";

    public const string NotificationTypeTimeLimit = "TIME_LIMIT";
    public const string NotificationTypeExtraTimeRequest = "EXTRA_TIME_REQUEST";
    public const string NotificationTypeBlockedWeb = "BLOCKED_WEB";
    public const string NotificationTypeTamperAlert = "TAMPER_ALERT";
    public const string NotificationTypeCurfewShutdown = "CURFEW_SHUTDOWN";
    public const string NotificationTypeWeeklyDigest = "WEEKLY_DIGEST";
    public const string NotificationTypeApprovalRequest = "APPROVAL_REQUEST";
    public const string NotificationTypeStudyReport = "STUDY_REPORT";

    public const string AppVersion = "3.3.0";
#if KIDGUARD_INTERNAL_ONLY
    public const bool IsInternalOnlyBuild = true;
#else
    public const bool IsInternalOnlyBuild = false;
#endif
    public const string GitHubRepo = "kazumi27861/KidGuard";

    public const string SecurityAlertCategory = "Cảnh báo bảo mật";
    public const string VpnAlertCategory = "Cảnh báo bảo mật";
    public const string FocusModeCategory = "Giờ học bài";

    public const string TrayMutexName = @"Local\KidGuardTray_SingleInstance";
    public const string TrayProcessName = "KidGuard.Tray";
    public const string TrayStartupTaskName = "KidGuardTrayStartup";
    public const string ServiceName = "KidGuardService";
    public const string DefaultParentPin = "1234";
}
