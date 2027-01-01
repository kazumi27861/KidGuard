export type ConnectionMode = 'cloud_shared' | 'self_hosted';

export interface SavedFirebaseConfig {
  projectId: string;
  apiKey: string;
  appId: string;
  webAppId?: string;
  messagingSenderId: string;
  storageBucket?: string;
  authDomain?: string;
  vapidKey?: string;
  connectionMode: ConnectionMode;
}

export interface GlobalConfig {
  maxContinuousMinutes: number;
  resetBreakMinutes: number;
  parentPinHash: string;
  enforceSafeSearch: boolean;
  enforceYoutubeRestrictedMode: boolean;
  monitoredGames: string[];
  monitoredWebKeywords: string[];
  customBlockedDomains: string[];
  blockedDomainKeywords: string[];
  blockedTitleKeywords: string[];
  whitelistDomainKeywords: string[];
  whitelistTitleKeywords: string[];
  educationalYoutubeKeywords: string[];
  parentFcmTokens: string[];
  parentTotpSecret: string;
  requireOneTimeCodeOnPc: boolean;
  alwaysAllowedApps: string[];
  blockedServices: string[];
  examAllowedDomains: string[];
  blockIncognito: boolean;
  blockVpn: boolean;
  blockVpnAndProxy: boolean;
  blockExtraBrowsers: boolean;
  blockUntrustedDownloadsExe: boolean;
  eyeCareEnabled: boolean;
  autoUpdatePc: boolean;
  dailyQuotaEnabled: boolean;
  weekdayDailyLimitMinutes: number;
  weekendDailyLimitMinutes: number;
  weekdayDailyQuotaMinutes: number;
  weekendDailyQuotaMinutes: number;
  experimentalAuditOnlyMode?: boolean;
  experimentalAgreementMode?: boolean;
  configRevision?: number;
  youtubeMode?: 'allow' | 'educational_only' | 'block' | '';
  gameMode?: 'allow' | 'quota' | 'block_list' | '';
  aiMode?: 'allow' | 'block_in_study' | 'block_in_exam' | 'block_listed' | '';
  protectionPreset?: 'basic' | 'strict' | 'custom' | '';
  globalCurfewEnabled?: boolean;
  globalCurfewStart?: string;
  globalCurfewEnd?: string;
  globalWeekendCurfewStart?: string;
  globalWeekendCurfewEnd?: string;
  globalCurfewAction?: 'LOCK_SCREEN' | 'SHUTDOWN';
}

export interface DurableDailyStatRecord {
  date: string;
  deviceId: string;
  familyUid?: string;
  schemaVersion: number;
  timeZoneId: string;
  revision: number;
  authoritativeSource: string;
  activeSeconds: number;
  entertainmentSeconds: number;
  bonusSeconds: number;
  blockedCount: number;
  securityAlertCount: number;
  rewardMinutes: number;
  appUsage: Record<string, number>;
  updatedAtUtc: Date | null;
  deletedAtUtc: Date | null;
  deletedBy?: string;
  isFromLegacyWeeklyHistory?: boolean;
}

export type ConfigApplyState = 'applied' | 'pending' | 'unconfirmed' | 'error';

export interface DailyHistoryEntry {
  activeSeconds: number;
  blockedCount: number;
  appUsage?: Record<string, number>;
}

export interface FocusScheduleItem {
  id: string;
  name: string;
  daysOfWeek: number[]; // ISO 1=Mon .. 7=Sun
  startTime: string; // HH:mm
  endTime: string; // HH:mm
  enabled: boolean;
}

export interface WeeklyDigest {
  weekLabel: string;
  totalActiveMinutes: number;
  diffPercent: number;
  rewardBankMinutes: number;
  blockedCount: number;
  securityAlertCount: number;
  generatedAt: Date | null;
}

export interface TodayOverride {
  date: string; // yyyy-MM-dd (local)
  extraQuotaMinutes: number;
  bedtimeExtensionMinutes: number;
  disableBedtimeToday: boolean;
  updatedBy: string;
}

export type ApprovalRequestType = 'FILE_EXEC' | 'WEB_DOMAIN';

export type ApprovalRequestStatus =
  | 'PENDING'
  | 'APPROVED_ONCE'
  | 'APPROVED_ALWAYS'
  | 'DENIED';

export type ApprovalDecision = 'APPROVED_ONCE' | 'APPROVED_ALWAYS' | 'DENIED';

export interface ApprovalRequest {
  requestId: string;
  type: ApprovalRequestType;
  target: string;
  fileSha256: string;
  reason: string;
  createdAtUtc: Date | null;
  status: ApprovalRequestStatus;
  resolvedBy: string;
  resolvedAtUtc: Date | null;
}

export interface DeviceStatus {
  deviceId: string;
  deviceName: string;
  isOnline: boolean;
  lastHeartbeat: Date | null;
  currentApp: string;
  currentWindowTitle: string;
  activeSeconds: number;
  breakSeconds: number;
  bonusSeconds: number;
  isAlertShowing: boolean;
  extraTimeRequestedAt: Date | null;
  dailyDate: string;
  dailyTotalActiveSeconds: number;
  dailyAppUsage: Record<string, number>;
  weeklyUsage: Record<string, number>;
  weeklyHistory: Record<string, DailyHistoryEntry>;
  customMaxContinuousMinutes: number | null;
  customResetBreakMinutes: number | null;
  dailyQuotaEnabled: boolean | null;
  weekdayDailyLimitMinutes: number | null;
  weekendDailyLimitMinutes: number | null;
  customWeekdayQuotaMinutes: number | null;
  customWeekendQuotaMinutes: number | null;
  curfewEnabled: boolean;
  curfewStart: string;
  curfewEnd: string;
  weekendCurfewStart: string | null;
  weekendCurfewEnd: string | null;
  curfewAction: 'LOCK_SCREEN' | 'SHUTDOWN';
  isLockedByParent: boolean;
  focusModeUntil: Date | null;
  focusSchedules: FocusScheduleItem[];
  allowEducationalYoutubeInFocus: boolean;
  latestWeeklyDigest: WeeklyDigest | null;
  parentModeUntil: Date | null;
  rewardBankMinutes: number;
  lastActionSummary: string;
  perAppLimits: Record<string, number>;
  todayOverride: TodayOverride | null;
  pauseInternet: boolean;
  pauseInternetUntilUtc: Date | null;
  examAllowlistMode: boolean;
  examModeUntilUtc: Date | null;
  pendingApprovalRequests: ApprovalRequest[];
  pcVersion?: string;
  appliedConfigRevision?: number | null;
  appliedConfigAt?: Date | null;
  appliedConfigError?: string;
  deviceTimezone?: string;
  dailyStatsSchemaVersion?: number | null;
  inheritGlobalSchedule?: boolean | null;
}

export type BlockedCategoryFilter =
  | 'all'
  | 'adult'
  | 'gambling'
  | 'phishing'
  | 'securityAlert';

export interface BlockedLog {
  id: string;
  deviceId: string;
  deviceName: string;
  domain: string;
  category: string;
  timestamp: Date | null;
}

export interface DisconnectedDeviceLogGroup {
  key: string;
  displayName: string;
  isDeletedFromDevices: boolean;
  ids: string[];
  logCount: number;
}

export type CommandType =
  | 'GRANT_15'
  | 'GRANT_30'
  | 'GRANT_TIME'
  | 'ADD_TODAY_QUOTA'
  | 'DENY'
  | 'SEND_MESSAGE'
  | 'SHUTDOWN'
  | 'CANCEL_SHUTDOWN'
  | 'UNLINK'
  | 'RESET_TIMER'
  | 'LOCK_NOW'
  | 'UNLOCK_NOW'
  | 'REFRESH_CONFIG'
  | 'SET_PARENT_MODE'
  | 'RESOLVE_APPROVAL';

export type RuleFieldKey =
  | 'blockedDomainKeywords'
  | 'blockedTitleKeywords'
  | 'whitelistDomainKeywords'
  | 'whitelistTitleKeywords'
  | 'educationalYoutubeKeywords'
  | 'customBlockedDomains'
  | 'monitoredGames'
  | 'monitoredWebKeywords'
  | 'alwaysAllowedApps'
  | 'examAllowedDomains';
