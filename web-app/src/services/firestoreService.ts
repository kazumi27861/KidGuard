import {
  addDoc,
  arrayRemove,
  arrayUnion,
  collection,
  doc,
  documentId,
  getDoc,
  getDocs,
  increment,
  limit,
  onSnapshot,
  orderBy,
  query,
  runTransaction,
  serverTimestamp,
  setDoc,
  Timestamp,
  updateDoc,
  where,
  writeBatch,
  type DocumentData,
  type DocumentReference,
  type Firestore,
} from 'firebase/firestore';

import type {
  ApprovalDecision,
  ApprovalRequest,
  ApprovalRequestStatus,
  ApprovalRequestType,
  BlockedCategoryFilter,
  BlockedLog,
  CommandType,
  DailyHistoryEntry,
  DeviceStatus,
  DisconnectedDeviceLogGroup,
  DurableDailyStatRecord,
  FocusScheduleItem,
  GlobalConfig,
  RuleFieldKey,
  TodayOverride,
  WeeklyDigest,
} from '../types/models';
import {
  buildMissingGlobalConfigDefaults,
  createDefaultGlobalConfig,
  DEFAULT_ALWAYS_ALLOWED_APPS,
  validateNewParentPin,
  DEFAULT_BLOCKED_DOMAIN_KEYWORDS,
  DEFAULT_BLOCKED_TITLE_KEYWORDS,
  DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS,
  DEFAULT_EXAM_ALLOWED_DOMAINS,
  DEFAULT_MONITORED_GAMES,
  DEFAULT_MONITORED_WEB_KEYWORDS,
  DEFAULT_WHITELIST_DOMAIN_KEYWORDS,
  DEFAULT_WHITELIST_TITLE_KEYWORDS,
  isEffectivelyOnline,
  isExamModeActive,
  matchesBlockedFilter,
  normalizeAppProcessName,
  normalizeDomain,
  normalizeKeywordInput,
  parseAndValidateBackupJson,
  sha256Hex,
} from '../utils/defaults';
import { cacheTotpSecret, generateBase32Secret } from '../utils/totpGenerator';
import { firebaseClient } from './firebaseClient';
import { firestorePathProvider } from './firestorePathProvider';
import { preferencesService } from './preferencesService';

function readTimestamp(raw: unknown): Date | null {
  if (raw instanceof Timestamp) return raw.toDate();
  if (raw && typeof (raw as { toDate?: () => Date }).toDate === 'function') {
    return (raw as { toDate: () => Date }).toDate();
  }
  if (typeof raw === 'string' && raw.trim()) {
    const parsed = new Date(raw);
    return Number.isNaN(parsed.getTime()) ? null : parsed;
  }
  return null;
}

function readNum(raw: unknown, fallback = 0): number {
  return typeof raw === 'number' && Number.isFinite(raw) ? raw : fallback;
}

function readNullableInt(raw: unknown): number | null {
  return typeof raw === 'number' && Number.isFinite(raw) ? Math.round(raw) : null;
}

function readStringList(raw: unknown, fallback?: readonly string[]): string[] {
  if (!Array.isArray(raw)) {
    return fallback ? [...fallback] : [];
  }
  return raw
    .filter((item): item is string => typeof item === 'string')
    .map((item) => item.trim())
    .filter(Boolean);
}

function mapGlobalConfig(data: DocumentData | undefined): GlobalConfig {
  if (!data) return createDefaultGlobalConfig();
  const blockVpnAndProxy =
    typeof data.blockVpnAndProxy === 'boolean'
      ? data.blockVpnAndProxy
      : typeof data.blockVpn === 'boolean'
        ? data.blockVpn
        : true;
  const weekdayQuota =
    typeof data.weekdayDailyQuotaMinutes === 'number'
      ? Math.round(data.weekdayDailyQuotaMinutes)
      : typeof data.weekdayDailyLimitMinutes === 'number'
        ? Math.round(data.weekdayDailyLimitMinutes)
        : 60;
  const weekendQuota =
    typeof data.weekendDailyQuotaMinutes === 'number'
      ? Math.round(data.weekendDailyQuotaMinutes)
      : typeof data.weekendDailyLimitMinutes === 'number'
        ? Math.round(data.weekendDailyLimitMinutes)
        : 120;

  return {
    maxContinuousMinutes: Math.max(1, Math.round(readNum(data.maxContinuousMinutes, 30))),
    resetBreakMinutes: Math.max(1, Math.round(readNum(data.resetBreakMinutes, 15))),
    parentPinHash: typeof data.parentPinHash === 'string' ? data.parentPinHash : '',
    enforceSafeSearch: typeof data.enforceSafeSearch === 'boolean' ? data.enforceSafeSearch : true,
    enforceYoutubeRestrictedMode:
      typeof data.enforceYoutubeRestrictedMode === 'boolean'
        ? data.enforceYoutubeRestrictedMode
        : true,
    monitoredGames: readStringList(data.monitoredGames),
    monitoredWebKeywords: readStringList(data.monitoredWebKeywords),
    customBlockedDomains: readStringList(data.customBlockedDomains),
    blockedDomainKeywords: readStringList(
      data.blockedDomainKeywords,
      DEFAULT_BLOCKED_DOMAIN_KEYWORDS,
    ),
    blockedTitleKeywords: readStringList(
      data.blockedTitleKeywords,
      DEFAULT_BLOCKED_TITLE_KEYWORDS,
    ),
    whitelistDomainKeywords: readStringList(
      data.whitelistDomainKeywords,
      DEFAULT_WHITELIST_DOMAIN_KEYWORDS,
    ),
    whitelistTitleKeywords: readStringList(
      data.whitelistTitleKeywords,
      DEFAULT_WHITELIST_TITLE_KEYWORDS,
    ),
    educationalYoutubeKeywords: readStringList(
      data.educationalYoutubeKeywords,
      DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS,
    ),
    parentFcmTokens: readStringList(data.parentFcmTokens),
    parentTotpSecret: typeof data.parentTotpSecret === 'string' ? data.parentTotpSecret.trim() : '',
    requireOneTimeCodeOnPc: data.requireOneTimeCodeOnPc === true,
    alwaysAllowedApps: readStringList(data.alwaysAllowedApps, DEFAULT_ALWAYS_ALLOWED_APPS),
    blockedServices: readStringList(data.blockedServices),
    examAllowedDomains: readStringList(data.examAllowedDomains, DEFAULT_EXAM_ALLOWED_DOMAINS),
    blockIncognito: typeof data.blockIncognito === 'boolean' ? data.blockIncognito : true,
    blockVpn: blockVpnAndProxy,
    blockVpnAndProxy,
    blockExtraBrowsers:
      typeof data.blockExtraBrowsers === 'boolean' ? data.blockExtraBrowsers : true,
    blockUntrustedDownloadsExe:
      typeof data.blockUntrustedDownloadsExe === 'boolean'
        ? data.blockUntrustedDownloadsExe
        : true,
    eyeCareEnabled: typeof data.eyeCareEnabled === 'boolean' ? data.eyeCareEnabled : true,
    autoUpdatePc: typeof data.autoUpdatePc === 'boolean' ? data.autoUpdatePc : true,
    dailyQuotaEnabled:
      typeof data.dailyQuotaEnabled === 'boolean' ? data.dailyQuotaEnabled : true,
    weekdayDailyLimitMinutes: Math.max(0, weekdayQuota),
    weekendDailyLimitMinutes: Math.max(0, weekendQuota),
    weekdayDailyQuotaMinutes: Math.max(0, weekdayQuota),
    weekendDailyQuotaMinutes: Math.max(0, weekendQuota),
    configRevision: Math.max(0, Math.round(readNum(data.configRevision, 0))),
    youtubeMode:
      data.youtubeMode === 'allow' ||
      data.youtubeMode === 'educational_only' ||
      data.youtubeMode === 'block'
        ? data.youtubeMode
        : '',
    gameMode:
      data.gameMode === 'allow' ||
      data.gameMode === 'quota' ||
      data.gameMode === 'block_list'
        ? data.gameMode
        : '',
    aiMode:
      data.aiMode === 'allow' ||
      data.aiMode === 'block_in_study' ||
      data.aiMode === 'block_in_exam' ||
      data.aiMode === 'block_listed'
        ? data.aiMode
        : '',
    protectionPreset:
      data.protectionPreset === 'basic' ||
      data.protectionPreset === 'strict' ||
      data.protectionPreset === 'custom'
        ? data.protectionPreset
        : '',
    globalCurfewEnabled: data.globalCurfewEnabled === true,
    globalCurfewStart: typeof data.globalCurfewStart === 'string' ? data.globalCurfewStart.trim() : '',
    globalCurfewEnd: typeof data.globalCurfewEnd === 'string' ? data.globalCurfewEnd.trim() : '',
    globalWeekendCurfewStart:
      typeof data.globalWeekendCurfewStart === 'string' ? data.globalWeekendCurfewStart.trim() : '',
    globalWeekendCurfewEnd:
      typeof data.globalWeekendCurfewEnd === 'string' ? data.globalWeekendCurfewEnd.trim() : '',
    globalCurfewAction: data.globalCurfewAction === 'SHUTDOWN' ? 'SHUTDOWN' : 'LOCK_SCREEN',
  };
}

function mapDeviceStatus(id: string, data: DocumentData | undefined): DeviceStatus {
  const d = data ?? {};

  const dailyAppUsage: Record<string, number> = {};
  if (d.dailyAppUsage && typeof d.dailyAppUsage === 'object') {
    for (const [k, v] of Object.entries(d.dailyAppUsage as Record<string, unknown>)) {
      if (typeof v === 'number' && Number.isFinite(v) && v >= 0) {
        dailyAppUsage[k] = Math.round(v);
      }
    }
  }

  const weeklyUsage: Record<string, number> = {};
  if (d.weeklyUsage && typeof d.weeklyUsage === 'object') {
    for (const [k, v] of Object.entries(d.weeklyUsage as Record<string, unknown>)) {
      if (typeof v === 'number' && Number.isFinite(v) && v >= 0) {
        weeklyUsage[k] = Math.round(v);
      }
    }
  }

  const weeklyHistory: Record<string, DailyHistoryEntry> = {};
  if (d.weeklyHistory && typeof d.weeklyHistory === 'object') {
    for (const [k, v] of Object.entries(d.weeklyHistory as Record<string, unknown>)) {
      if (v && typeof v === 'object') {
        const entry = v as Record<string, unknown>;
        const appUsage: Record<string, number> = {};
        if (entry.appUsage && typeof entry.appUsage === 'object') {
          for (const [appKey, secs] of Object.entries(entry.appUsage as Record<string, unknown>)) {
            const cleanKey = appKey.trim();
            const parsedSecs = Math.max(0, Math.round(readNum(secs, 0)));
            if (cleanKey && parsedSecs > 0) {
              appUsage[cleanKey] = parsedSecs;
            }
          }
        }
        weeklyHistory[k] = {
          activeSeconds: Math.max(0, Math.round(readNum(entry.activeSeconds, 0))),
          blockedCount: Math.max(0, Math.round(readNum(entry.blockedCount, 0))),
          appUsage,
        };
      }
    }
  }

  const focusSchedules: FocusScheduleItem[] = [];
  if (Array.isArray(d.focusSchedules)) {
    for (const rawItem of d.focusSchedules) {
      if (!rawItem || typeof rawItem !== 'object') continue;
      const item = rawItem as Record<string, unknown>;
      const days = Array.isArray(item.daysOfWeek)
        ? Array.from(
            new Set(
              item.daysOfWeek
                .filter((x): x is number => typeof x === 'number' && x >= 1 && x <= 7)
                .map((x) => Math.round(x)),
            ),
          ).sort((a, b) => a - b)
        : [];
      focusSchedules.push({
        id: typeof item.id === 'string' ? item.id.trim() : '',
        name:
          typeof item.name === 'string' && item.name.trim()
            ? item.name.trim()
            : 'Giờ học bài',
        daysOfWeek: days,
        startTime:
          typeof item.startTime === 'string' && item.startTime.trim()
            ? item.startTime.trim()
            : '19:00',
        endTime:
          typeof item.endTime === 'string' && item.endTime.trim()
            ? item.endTime.trim()
            : '21:00',
        enabled: typeof item.enabled === 'boolean' ? item.enabled : true,
      });
    }
  }

  let latestWeeklyDigest: WeeklyDigest | null = null;
  if (d.latestWeeklyDigest && typeof d.latestWeeklyDigest === 'object') {
    const rawDigest = d.latestWeeklyDigest as Record<string, unknown>;
    latestWeeklyDigest = {
      weekLabel: typeof rawDigest.weekLabel === 'string' ? rawDigest.weekLabel.trim() : '',
      totalActiveMinutes: Math.max(0, Math.round(readNum(rawDigest.totalActiveMinutes, 0))),
      diffPercent: Math.round(readNum(rawDigest.diffPercent, 0)),
      rewardBankMinutes: Math.max(0, Math.round(readNum(rawDigest.rewardBankMinutes, 0))),
      blockedCount: Math.max(0, Math.round(readNum(rawDigest.blockedCount, 0))),
      securityAlertCount: Math.max(0, Math.round(readNum(rawDigest.securityAlertCount, 0))),
      generatedAt: readTimestamp(rawDigest.generatedAt),
    };
  }

  const perAppLimits: Record<string, number> = {};
  if (d.perAppLimits && typeof d.perAppLimits === 'object' && !Array.isArray(d.perAppLimits)) {
    for (const [k, v] of Object.entries(d.perAppLimits as Record<string, unknown>)) {
      const cleanKey = normalizeAppProcessName(k);
      if (cleanKey && typeof v === 'number' && Number.isFinite(v) && v > 0) {
        perAppLimits[cleanKey] = Math.min(1440, Math.round(v));
      }
    }
  }

  let todayOverride: TodayOverride | null = null;
  if (d.todayOverride && typeof d.todayOverride === 'object' && !Array.isArray(d.todayOverride)) {
    const rawOverride = d.todayOverride as Record<string, unknown>;
    const dateStr = typeof rawOverride.date === 'string' ? rawOverride.date.trim() : '';
    if (dateStr) {
      todayOverride = {
        date: dateStr,
        extraQuotaMinutes: Math.max(0, Math.round(readNum(rawOverride.extraQuotaMinutes, 0))),
        bedtimeExtensionMinutes: Math.max(
          0,
          Math.round(readNum(rawOverride.bedtimeExtensionMinutes, 0)),
        ),
        disableBedtimeToday: rawOverride.disableBedtimeToday === true,
        updatedBy: typeof rawOverride.updatedBy === 'string' ? rawOverride.updatedBy.trim() : '',
      };
    }
  }

  const pendingApprovalRequests: ApprovalRequest[] = [];
  if (Array.isArray(d.pendingApprovalRequests)) {
    for (const rawReq of d.pendingApprovalRequests) {
      if (!rawReq || typeof rawReq !== 'object') continue;
      const item = rawReq as Record<string, unknown>;
      const requestId = typeof item.requestId === 'string' ? item.requestId.trim() : '';
      const target = typeof item.target === 'string' ? item.target.trim() : '';
      if (!requestId || !target) continue;
      const rawType = typeof item.type === 'string' ? item.type.trim().toUpperCase() : '';
      const reqType: ApprovalRequestType = rawType === 'WEB_DOMAIN' ? 'WEB_DOMAIN' : 'FILE_EXEC';
      const rawStatus = typeof item.status === 'string' ? item.status.trim().toUpperCase() : '';
      const status: ApprovalRequestStatus =
        rawStatus === 'APPROVED_ONCE' ||
        rawStatus === 'APPROVED_ALWAYS' ||
        rawStatus === 'DENIED'
          ? rawStatus
          : 'PENDING';
      pendingApprovalRequests.push({
        requestId,
        type: reqType,
        target,
        fileSha256: typeof item.fileSha256 === 'string' ? item.fileSha256.trim() : '',
        reason: typeof item.reason === 'string' ? item.reason.trim() : '',
        createdAtUtc: readTimestamp(item.createdAtUtc),
        status,
        resolvedBy: typeof item.resolvedBy === 'string' ? item.resolvedBy.trim() : '',
        resolvedAtUtc: readTimestamp(item.resolvedAtUtc),
      });
    }
  }

  return {
    deviceId: typeof d.deviceId === 'string' && d.deviceId.trim() ? d.deviceId : id,
    deviceName: typeof d.deviceName === 'string' && d.deviceName.trim() ? d.deviceName : id,
    isOnline: d.isOnline === true,
    lastHeartbeat: readTimestamp(d.lastHeartbeat),
    currentApp: typeof d.currentApp === 'string' ? d.currentApp : '',
    currentWindowTitle: typeof d.currentWindowTitle === 'string' ? d.currentWindowTitle : '',
    activeSeconds: Math.max(0, Math.round(readNum(d.activeSeconds, 0))),
    breakSeconds: Math.max(0, Math.round(readNum(d.breakSeconds, 0))),
    bonusSeconds: Math.max(0, Math.round(readNum(d.bonusSeconds, 0))),
    isAlertShowing: d.isAlertShowing === true,
    extraTimeRequestedAt: readTimestamp(d.extraTimeRequestedAt),
    dailyDate: typeof d.dailyDate === 'string' ? d.dailyDate : '',
    dailyTotalActiveSeconds: Math.max(0, Math.round(readNum(d.dailyTotalActiveSeconds, 0))),
    dailyAppUsage,
    weeklyUsage,
    weeklyHistory,
    customMaxContinuousMinutes: readNullableInt(d.customMaxContinuousMinutes),
    customResetBreakMinutes: readNullableInt(d.customResetBreakMinutes),
    dailyQuotaEnabled: typeof d.dailyQuotaEnabled === 'boolean' ? d.dailyQuotaEnabled : null,
    weekdayDailyLimitMinutes: readNullableInt(d.weekdayDailyLimitMinutes),
    weekendDailyLimitMinutes: readNullableInt(d.weekendDailyLimitMinutes),
    customWeekdayQuotaMinutes: readNullableInt(d.customWeekdayQuotaMinutes),
    customWeekendQuotaMinutes: readNullableInt(d.customWeekendQuotaMinutes),
    curfewEnabled: d.curfewEnabled === true,
    curfewStart: typeof d.curfewStart === 'string' && d.curfewStart.trim() ? d.curfewStart : '22:00',
    curfewEnd: typeof d.curfewEnd === 'string' && d.curfewEnd.trim() ? d.curfewEnd : '06:00',
    weekendCurfewStart:
      typeof d.weekendCurfewStart === 'string' && d.weekendCurfewStart.trim()
        ? d.weekendCurfewStart
        : null,
    weekendCurfewEnd:
      typeof d.weekendCurfewEnd === 'string' && d.weekendCurfewEnd.trim()
        ? d.weekendCurfewEnd
        : null,
    curfewAction:
      typeof d.curfewAction === 'string' && d.curfewAction.trim().toUpperCase() === 'SHUTDOWN'
        ? 'SHUTDOWN'
        : 'LOCK_SCREEN',
    isLockedByParent: d.isLockedByParent === true,
    focusModeUntil: readTimestamp(d.focusModeUntil),
    focusSchedules,
    allowEducationalYoutubeInFocus: d.allowEducationalYoutubeInFocus === true,
    latestWeeklyDigest,
    parentModeUntil: readTimestamp(d.parentModeUntil),
    rewardBankMinutes: Math.max(0, Math.round(readNum(d.rewardBankMinutes, 0))),
    lastActionSummary: typeof d.lastActionSummary === 'string' ? d.lastActionSummary : '',
    perAppLimits,
    todayOverride,
    pauseInternet: d.pauseInternet === true,
    pauseInternetUntilUtc: readTimestamp(d.pauseInternetUntilUtc),
    examAllowlistMode: d.examAllowlistMode === true,
    examModeUntilUtc: readTimestamp(d.examModeUntilUtc),
    pendingApprovalRequests,
    pcVersion: typeof d.pcVersion === 'string' ? d.pcVersion.trim() : '',
    appliedConfigRevision: readNullableInt(d.appliedConfigRevision),
    appliedConfigAt: readTimestamp(d.appliedConfigAt),
    appliedConfigError: typeof d.appliedConfigError === 'string' ? d.appliedConfigError.trim() : '',
    deviceTimezone: typeof d.deviceTimezone === 'string' ? d.deviceTimezone.trim() : '',
    dailyStatsSchemaVersion: readNullableInt(d.dailyStatsSchemaVersion),
    inheritGlobalSchedule: typeof d.inheritGlobalSchedule === 'boolean' ? d.inheritGlobalSchedule : null,
  };
}

function mapBlockedLog(id: string, data: DocumentData | undefined): BlockedLog {
  const d = data ?? {};
  return {
    id,
    deviceId: typeof d.deviceId === 'string' ? d.deviceId : '',
    deviceName:
      typeof d.deviceName === 'string' && d.deviceName.trim()
        ? d.deviceName.trim()
        : 'Không rõ máy',
    domain: typeof d.domain === 'string' ? d.domain : '',
    category: typeof d.category === 'string' ? d.category : '',
    timestamp: readTimestamp(d.timestamp),
  };
}

function formatClockHHmm(date: Date = new Date()): string {
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

function isPermissionDeniedError(err: unknown): boolean {
  if (!err || typeof err !== 'object') return false;
  const code = String((err as { code?: unknown }).code ?? '').toLowerCase();
  return code === 'permission-denied' || code.endsWith('/permission-denied');
}

class FirestoreService {
  private get db(): Firestore {
    const instance = firebaseClient.db;
    if (!instance) {
      throw new Error('Firebase Firestore chưa được khởi tạo.');
    }
    return instance;
  }

  private get globalConfigRef() {
    return doc(this.db, firestorePathProvider.globalConfigDocPath);
  }

  private get devicesCol() {
    return collection(this.db, firestorePathProvider.devicesCollectionPath);
  }

  private deviceRef(deviceId: string) {
    return doc(this.db, firestorePathProvider.deviceDocPath(deviceId));
  }

  private commandsCol(deviceId: string) {
    return collection(this.db, firestorePathProvider.deviceCommandsCollectionPath(deviceId));
  }

  private get blockedLogsCol() {
    return collection(this.db, firestorePathProvider.blockedLogsCollectionPath);
  }

  async ensureGlobalConfigInitialized(): Promise<void> {
    const snap = await getDoc(this.globalConfigRef);
    const data = snap.exists() ? snap.data() : null;
    const missing = buildMissingGlobalConfigDefaults(data);
    const existingSecret =
      data && typeof data.parentTotpSecret === 'string' ? data.parentTotpSecret.trim() : '';
    if (!existingSecret) {
      const generated = generateBase32Secret(20);
      missing.parentTotpSecret = generated;
      cacheTotpSecret(generated);
    } else {
      cacheTotpSecret(existingSecret);
    }
    if (Object.keys(missing).length > 0) {
      await setDoc(this.globalConfigRef, missing, { merge: true });
    }
  }

  async ensureTotpSecretIfMissing(currentSecret?: string): Promise<string> {
    const clean = (currentSecret ?? '').trim();
    if (clean) {
      cacheTotpSecret(clean);
      return clean;
    }
    const snap = await getDoc(this.globalConfigRef);
    const remote =
      snap.exists() && typeof snap.data().parentTotpSecret === 'string'
        ? snap.data().parentTotpSecret.trim()
        : '';
    if (remote) {
      cacheTotpSecret(remote);
      return remote;
    }
    const generated = generateBase32Secret(20);
    await setDoc(this.globalConfigRef, { parentTotpSecret: generated }, { merge: true });
    cacheTotpSecret(generated);
    return generated;
  }

  watchGlobalConfig(
    onData: (config: GlobalConfig) => void,
    onError?: (err: unknown) => void,
  ): () => void {
    return onSnapshot(
      this.globalConfigRef,
      (snap) => {
        const mapped = mapGlobalConfig(snap.data());
        if (mapped.parentTotpSecret) {
          cacheTotpSecret(mapped.parentTotpSecret);
        }
        onData(mapped);
      },
      onError,
    );
  }

  watchDevices(
    onData: (devices: DeviceStatus[]) => void,
    onError?: (err: unknown) => void,
  ): () => void {
    return onSnapshot(
      this.devicesCol,
      (snap) => {
        const list = snap.docs.map((d) => mapDeviceStatus(d.id, d.data()));
        onData(list);
      },
      onError,
    );
  }

  watchDevice(
    deviceId: string,
    onData: (device: DeviceStatus | null) => void,
    onError?: (err: unknown) => void,
  ): () => void {
    return onSnapshot(
      this.deviceRef(deviceId),
      (snap) => onData(snap.exists() ? mapDeviceStatus(snap.id, snap.data()) : null),
      onError,
    );
  }

  watchBlockedLogs(
    limitCount: number,
    onData: (logs: BlockedLog[]) => void,
    onError?: (err: unknown) => void,
  ): () => void {
    const q = query(this.blockedLogsCol, orderBy('timestamp', 'desc'), limit(limitCount));
    return onSnapshot(
      q,
      (snap) => onData(snap.docs.map((d) => mapBlockedLog(d.id, d.data()))),
      onError,
    );
  }

  private async updateDeviceWithBestEffortSummary(
    deviceId: string,
    fields: Record<string, unknown>,
    summary: string,
  ): Promise<void> {
    const ref = this.deviceRef(deviceId);
    const cleanSummary = summary.trim();
    if (!cleanSummary) {
      await updateDoc(ref, fields);
      return;
    }

    try {
      await updateDoc(ref, {
        ...fields,
        lastActionSummary: cleanSummary,
      });
    } catch (err) {
      if (!isPermissionDeniedError(err)) {
        throw err;
      }
      // Retry without non-essential lastActionSummary when rules only reject the summary field
      await updateDoc(ref, fields);
    }
  }

  async sendCommand(params: {
    deviceId: string;
    type: CommandType;
    minutes?: number;
    message?: string;
    requireClose?: boolean;
    delaySeconds?: number;
    useRewardBank?: boolean;
    requestId?: string;
    decision?: ApprovalDecision;
    fileSha256?: string;
    target?: string;
    lastActionSummary?: string;
  }): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clientCommandId =
      typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `cmd_${Date.now()}_${Math.random().toString(36).slice(2, 10)}`;
    const instantExpiring = new Set<CommandType>([
      'SHUTDOWN',
      'LOCK_NOW',
      'UNLOCK_NOW',
      'SEND_MESSAGE',
      'GRANT_TIME',
      'GRANT_15',
      'GRANT_30',
      'ADD_TODAY_QUOTA',
      'RESET_TIMER',
    ]);
    const payload: Record<string, unknown> = {
      commandId: clientCommandId,
      type: params.type,
      status: 'PENDING',
      createdAt: serverTimestamp(),
      actedBy,
    };
    if (instantExpiring.has(params.type)) {
      payload.expiresAt = Timestamp.fromDate(new Date(Date.now() + 5 * 60 * 1000));
    }

    if (params.minutes !== undefined) payload.minutes = params.minutes;
    if (params.message !== undefined && params.message.trim()) {
      payload.message = params.message.trim();
    }
    if (params.requireClose !== undefined) payload.requireClose = params.requireClose;
    if (params.delaySeconds !== undefined) payload.delaySeconds = params.delaySeconds;
    if (params.useRewardBank !== undefined) payload.useRewardBank = params.useRewardBank;
    if (params.requestId?.trim()) payload.requestId = params.requestId.trim();
    if (params.decision) payload.decision = params.decision;
    if (params.fileSha256?.trim()) payload.fileSha256 = params.fileSha256.trim();
    if (params.target?.trim()) payload.target = params.target.trim();

    await addDoc(this.commandsCol(params.deviceId), payload);

    if (params.lastActionSummary?.trim()) {
      try {
        await updateDoc(this.deviceRef(params.deviceId), {
          lastActionSummary: params.lastActionSummary.trim(),
        });
      } catch {
        // Non-fatal if summary write is denied or device doc was concurrently deleted
      }
    }
  }

  async grantTime(params: {
    deviceId: string;
    minutes: number;
    message?: string;
    useRewardBank?: boolean;
    grantTarget?: 'use_now' | 'today_quota';
  }): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const cleanMinutes = Math.max(1, Math.min(180, Math.round(params.minutes)));
    const normalizedTarget = params.grantTarget === 'today_quota' ? 'today_quota' : 'use_now';
    const cmdType: CommandType =
      normalizedTarget === 'today_quota' ? 'ADD_TODAY_QUOTA' : 'GRANT_TIME';
    const clientCommandId =
      typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
        ? crypto.randomUUID()
        : `cmd_${Date.now()}_${Math.random().toString(36).slice(2, 10)}`;

    const commandPayload: Record<string, unknown> = {
      commandId: clientCommandId,
      type: cmdType,
      grantTarget: normalizedTarget,
      status: 'PENDING',
      createdAt: serverTimestamp(),
      expiresAt: Timestamp.fromDate(new Date(Date.now() + 5 * 60 * 1000)),
      minutes: cleanMinutes,
      actedBy,
      useRewardBank: Boolean(params.useRewardBank),
      ...(params.message?.trim() ? { message: params.message.trim() } : {}),
    };

    const targetLabel =
      normalizedTarget === 'today_quota'
        ? `tăng hạn mức hôm nay +${cleanMinutes} phút`
        : `cho thêm ${cleanMinutes} phút dùng ngay`;

    if (params.useRewardBank) {
      const cmdRef = doc(this.commandsCol(params.deviceId));
      await runTransaction(this.db, async (tx) => {
        const ref = this.deviceRef(params.deviceId);
        const snap = await tx.get(ref);
        if (!snap.exists()) {
          throw new Error('Thiết bị không còn tồn tại.');
        }
        const currentBalance = Math.max(
          0,
          Math.round(readNum(snap.data().rewardBankMinutes, 0)),
        );
        if (currentBalance < cleanMinutes) {
          throw new Error(
            `Ngân hàng phút thưởng chỉ còn ${currentBalance} phút, không đủ để trừ ${cleanMinutes} phút.`,
          );
        }
        tx.update(ref, {
          rewardBankMinutes: currentBalance - cleanMinutes,
          lastActionSummary: `${actedBy} vừa đổi ${cleanMinutes} phút thưởng lúc ${clock}`,
        });
        tx.set(cmdRef, commandPayload);
      });
      return;
    }

    await addDoc(this.commandsCol(params.deviceId), commandPayload);

    try {
      await updateDoc(this.deviceRef(params.deviceId), {
        lastActionSummary: `${actedBy} vừa ${targetLabel} lúc ${clock}`,
      });
    } catch {
      // Ignore
    }
  }

  async adjustRewardBank(params: {
    deviceId: string;
    deltaMinutes: number;
    reason: string;
  }): Promise<number> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const cleanReason = params.reason.trim() || 'Thưởng hành vi tốt';

    return runTransaction(this.db, async (tx) => {
      const ref = this.deviceRef(params.deviceId);
      const snap = await tx.get(ref);
      if (!snap.exists()) {
        throw new Error('Thiết bị không còn tồn tại.');
      }
      const current = Math.max(0, Math.round(readNum(snap.data().rewardBankMinutes, 0)));
      const nextBalance = Math.max(0, current + Math.round(params.deltaMinutes));
      const verb =
        params.deltaMinutes >= 0
          ? `thưởng +${params.deltaMinutes} phút (${cleanReason})`
          : `trừ ${Math.abs(params.deltaMinutes)} phút (${cleanReason})`;

      tx.update(ref, {
        rewardBankMinutes: nextBalance,
        lastActionSummary: `${actedBy} vừa ${verb} lúc ${clock}`,
      });
      return nextBalance;
    });
  }

  async setFocusMode(deviceId: string, durationMinutes: number | null): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const until =
      durationMinutes && durationMinutes > 0
        ? Timestamp.fromDate(new Date(Date.now() + durationMinutes * 60_000))
        : null;
    const summary =
      durationMinutes && durationMinutes > 0
        ? `${actedBy} vừa bật Giờ học bài ${durationMinutes} phút lúc ${clock}`
        : `${actedBy} vừa tắt Giờ học bài lúc ${clock}`;

    await this.updateDeviceWithBestEffortSummary(deviceId, { focusModeUntil: until }, summary);
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async saveFocusSchedules(deviceId: string, schedules: FocusScheduleItem[]): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      {
        focusSchedules: schedules.map((s) => ({
          id: s.id,
          name: s.name,
          daysOfWeek: s.daysOfWeek,
          startTime: s.startTime,
          endTime: s.endTime,
          enabled: s.enabled,
        })),
      },
      `${actedBy} vừa cập nhật lịch Giờ học bài lúc ${clock}`,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setAllowEducationalYoutubeInFocus(deviceId: string, allow: boolean): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      { allowEducationalYoutubeInFocus: allow },
      `${actedBy} đã ${allow ? 'bật' : 'tắt'} YouTube học tập lúc ${clock}`,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setParentMode(deviceId: string, durationMinutes: number | null): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const mins = durationMinutes && durationMinutes > 0 ? durationMinutes : 0;
    const until =
      mins > 0 ? Timestamp.fromDate(new Date(Date.now() + mins * 60_000)) : null;

    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      { parentModeUntil: until },
      mins > 0
        ? `${actedBy} vừa bật Chế độ Bố/mẹ (${mins} phút) lúc ${clock}`
        : `${actedBy} vừa tắt Chế độ Bố/mẹ lúc ${clock}`,
    );
    await this.sendCommand({
      deviceId,
      type: 'SET_PARENT_MODE',
      minutes: mins,
    });
  }

  async updateDeviceSettings(
    deviceId: string,
    fields: Record<string, unknown>,
  ): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      fields,
      `${actedBy} vừa cập nhật giới hạn máy lúc ${clock}`,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setPauseInternet(
    deviceId: string,
    options: { paused: boolean; durationMinutes?: number | null },
  ): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const mins =
      options.paused && options.durationMinutes && options.durationMinutes > 0
        ? Math.round(options.durationMinutes)
        : null;
    const until = mins ? Timestamp.fromDate(new Date(Date.now() + mins * 60_000)) : null;
    const summary = options.paused
      ? mins
        ? `${actedBy} vừa cắt mạng ${mins} phút lúc ${clock}`
        : `${actedBy} vừa cắt mạng (đến khi bật lại) lúc ${clock}`
      : `${actedBy} vừa mở lại mạng Internet lúc ${clock}`;

    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      {
        pauseInternet: options.paused,
        pauseInternetUntilUtc: until,
      },
      summary,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setExamAllowlistMode(
    deviceId: string,
    options: { enabled: boolean; durationMinutes?: number | null },
  ): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const mins =
      options.enabled && options.durationMinutes && options.durationMinutes > 0
        ? Math.round(options.durationMinutes)
        : null;
    const until = mins ? Timestamp.fromDate(new Date(Date.now() + mins * 60_000)) : null;
    const summary = options.enabled
      ? mins
        ? `${actedBy} vừa bật Chế độ Mùa thi (${mins} phút) lúc ${clock}`
        : `${actedBy} vừa bật Chế độ Mùa thi (không giới hạn) lúc ${clock}`
      : `${actedBy} vừa tắt Chế độ Mùa thi lúc ${clock}`;

    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      {
        examAllowlistMode: options.enabled,
        examModeUntilUtc: until,
      },
      summary,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setTodayOverride(deviceId: string, override: TodayOverride | null): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const payload = override
      ? {
          date: override.date,
          extraQuotaMinutes: Math.max(0, Math.round(override.extraQuotaMinutes)),
          bedtimeExtensionMinutes: Math.max(0, Math.round(override.bedtimeExtensionMinutes)),
          disableBedtimeToday: Boolean(override.disableBedtimeToday),
          updatedBy: override.updatedBy.trim() || actedBy,
        }
      : null;

    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      { todayOverride: payload },
      payload
        ? `${actedBy} vừa chỉnh ngoại lệ "Chỉ hôm nay" lúc ${clock}`
        : `${actedBy} vừa đặt lại ngoại lệ hôm nay về lịch gốc lúc ${clock}`,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setPerAppLimits(
    deviceId: string,
    perAppLimits: Record<string, number>,
  ): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const sanitized: Record<string, number> = {};
    for (const [key, val] of Object.entries(perAppLimits)) {
      const clean = normalizeAppProcessName(key);
      if (clean && Number.isFinite(val) && val > 0) {
        sanitized[clean] = Math.min(1440, Math.round(val));
      }
    }
    await this.updateDeviceWithBestEffortSummary(
      deviceId,
      { perAppLimits: sanitized },
      `${actedBy} vừa cập nhật hạn mức từng ứng dụng lúc ${clock}`,
    );
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async resolveApprovalRequest(params: {
    device: DeviceStatus;
    request: ApprovalRequest;
    decision: ApprovalDecision;
  }): Promise<void> {
    const { device, request, decision } = params;
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const resolvedAt = Timestamp.fromDate(new Date());

    const updatedRequests = device.pendingApprovalRequests.map((item) => {
      if (item.requestId !== request.requestId) {
        return {
          requestId: item.requestId,
          type: item.type,
          target: item.target,
          fileSha256: item.fileSha256,
          reason: item.reason,
          createdAtUtc: item.createdAtUtc ? Timestamp.fromDate(item.createdAtUtc) : null,
          status: item.status,
          resolvedBy: item.resolvedBy,
          resolvedAtUtc: item.resolvedAtUtc ? Timestamp.fromDate(item.resolvedAtUtc) : null,
        };
      }
      return {
        requestId: item.requestId,
        type: item.type,
        target: item.target,
        fileSha256: item.fileSha256,
        reason: item.reason,
        createdAtUtc: item.createdAtUtc ? Timestamp.fromDate(item.createdAtUtc) : null,
        status: decision,
        resolvedBy: actedBy,
        resolvedAtUtc: resolvedAt,
      };
    });

    const decisionVerb =
      decision === 'APPROVED_ALWAYS'
        ? 'luôn cho phép'
        : decision === 'APPROVED_ONCE'
          ? 'cho phép 1 lần'
          : 'từ chối';

    // Update global whitelist / exam allowlist for approved web domains
    if (request.type === 'WEB_DOMAIN' && decision === 'APPROVED_ALWAYS') {
      const normalized = normalizeDomain(request.target);
      if (normalized) {
        const globalPatch: Record<string, unknown> = {
          whitelistDomainKeywords: arrayUnion(normalized),
        };
        if (isExamModeActive(device)) {
          globalPatch.examAllowedDomains = arrayUnion(normalized);
        }
        await setDoc(this.globalConfigRef, globalPatch, { merge: true });
      }
    }

    await this.updateDeviceWithBestEffortSummary(
      device.deviceId,
      { pendingApprovalRequests: updatedRequests },
      `${actedBy} đã ${decisionVerb} "${request.target}" lúc ${clock}`,
    );

    await this.sendCommand({
      deviceId: device.deviceId,
      type: 'RESOLVE_APPROVAL',
      requestId: request.requestId,
      decision,
      fileSha256: request.fileSha256 || undefined,
      target: request.target,
    });
  }

  async toggleBlockedService(serviceId: string, blocked: boolean): Promise<void> {
    const clean = serviceId.trim().toLowerCase();
    if (!clean) return;
    if (blocked) {
      await setDoc(
        this.globalConfigRef,
        {
          blockedServices: arrayUnion(clean),
          protectionPreset: 'custom',
          configRevision: increment(1),
        },
        { merge: true },
      );
    } else {
      await setDoc(
        this.globalConfigRef,
        {
          blockedServices: arrayRemove(clean),
          protectionPreset: 'custom',
          configRevision: increment(1),
        },
        { merge: true },
      );
    }
  }

  async updateGlobalProtectionFields(
    fields: Record<string, unknown>,
    markCustomPreset = true,
  ): Promise<void> {
    if (Object.keys(fields).length === 0) return;
    await setDoc(
      this.globalConfigRef,
      {
        ...fields,
        ...(markCustomPreset && !('protectionPreset' in fields)
          ? { protectionPreset: 'custom' }
          : {}),
        configRevision: increment(1),
      },
      { merge: true },
    );
  }

  async getDailyStatsRange(
    device: DeviceStatus,
    fromDate: string,
    toDate: string,
  ): Promise<Record<string, DurableDailyStatRecord>> {
    const merged: Record<string, DurableDailyStatRecord> = {};

    for (const [dateKey, entry] of Object.entries(device.weeklyHistory ?? {})) {
      if (dateKey.length === 10 && dateKey >= fromDate && dateKey <= toDate) {
        merged[dateKey] = {
          date: dateKey,
          deviceId: device.deviceId,
          schemaVersion: 1,
          timeZoneId: device.deviceTimezone ?? '',
          revision: 1,
          authoritativeSource: 'legacy_weekly',
          activeSeconds: Math.max(0, Math.round(entry.activeSeconds ?? 0)),
          entertainmentSeconds: Math.max(0, Math.round(entry.activeSeconds ?? 0)),
          bonusSeconds: 0,
          blockedCount: Math.max(0, Math.round(entry.blockedCount ?? 0)),
          securityAlertCount: 0,
          rewardMinutes: 0,
          appUsage: { ...(entry.appUsage ?? {}) },
          updatedAtUtc: null,
          deletedAtUtc: null,
          isFromLegacyWeeklyHistory: true,
        };
      }
    }

    try {
      const colRef = collection(
        this.db,
        firestorePathProvider.deviceDailyStatsCollectionPath(device.deviceId),
      );
      const q = query(
        colRef,
        where(documentId(), '>=', fromDate),
        where(documentId(), '<=', toDate),
      );
      const snap = await getDocs(q);
      for (const d of snap.docs) {
        const raw = d.data();
        const dateKey =
          typeof raw.date === 'string' && raw.date.trim().length === 10 ? raw.date.trim() : d.id;
        const deletedAt = readTimestamp(raw.deletedAtUtc);
        if (deletedAt) {
          delete merged[dateKey];
          continue;
        }
        const appUsage: Record<string, number> = {};
        if (raw.appUsage && typeof raw.appUsage === 'object') {
          for (const [k, v] of Object.entries(raw.appUsage as Record<string, unknown>)) {
            const clean = k.trim();
            const sec = Math.max(0, Math.round(readNum(v, 0)));
            if (clean && sec > 0) appUsage[clean] = sec;
          }
        }
        merged[dateKey] = {
          date: dateKey,
          deviceId: typeof raw.deviceId === 'string' ? raw.deviceId : device.deviceId,
          familyUid: typeof raw.familyUid === 'string' ? raw.familyUid : undefined,
          schemaVersion: Math.max(1, Math.round(readNum(raw.schemaVersion, 2))),
          timeZoneId: typeof raw.timeZoneId === 'string' ? raw.timeZoneId : '',
          revision: Math.max(1, Math.round(readNum(raw.revision, 1))),
          authoritativeSource:
            typeof raw.authoritativeSource === 'string' ? raw.authoritativeSource : 'pc',
          activeSeconds: Math.max(0, Math.round(readNum(raw.activeSeconds, 0))),
          entertainmentSeconds: Math.max(
            0,
            Math.round(readNum(raw.entertainmentSeconds, readNum(raw.activeSeconds, 0))),
          ),
          bonusSeconds: Math.max(0, Math.round(readNum(raw.bonusSeconds, 0))),
          blockedCount: Math.max(0, Math.round(readNum(raw.blockedCount, 0))),
          securityAlertCount: Math.max(0, Math.round(readNum(raw.securityAlertCount, 0))),
          rewardMinutes: Math.max(0, Math.round(readNum(raw.rewardMinutes, 0))),
          appUsage,
          updatedAtUtc: readTimestamp(raw.updatedAtUtc),
          deletedAtUtc: null,
          isFromLegacyWeeklyHistory: false,
        };
      }
    } catch {
      // Gracefully fall back to legacy weeklyHistory if rules/network unavailable
    }

    return merged;
  }

  async exportHistoryBackupJson(
    device: DeviceStatus,
    fromDate = '2020-01-01',
    toDate = '2099-12-31',
  ): Promise<Record<string, unknown>> {
    const map = await this.getDailyStatsRange(device, fromDate, toDate);
    const records = Object.keys(map)
      .sort()
      .map((k) => {
        const r = map[k];
        return {
          schemaVersion: r.schemaVersion,
          deviceId: r.deviceId,
          familyUid: r.familyUid ?? firestorePathProvider.familyUid ?? '',
          date: r.date,
          timeZoneId: r.timeZoneId,
          revision: r.revision,
          authoritativeSource: r.authoritativeSource,
          activeSeconds: r.activeSeconds,
          entertainmentSeconds: r.entertainmentSeconds,
          bonusSeconds: r.bonusSeconds,
          blockedCount: r.blockedCount,
          securityAlertCount: r.securityAlertCount,
          rewardMinutes: r.rewardMinutes,
          appUsage: r.appUsage,
          updatedAtUtc: r.updatedAtUtc ? r.updatedAtUtc.toISOString() : null,
        };
      });
    const checksum = await sha256Hex(
      JSON.stringify({
        familyUid: firestorePathProvider.familyUid ?? '',
        deviceId: device.deviceId,
        records,
      }),
    );
    return {
      backupType: 'kidguard_history_backup',
      schemaVersion: 2,
      exportedAtUtc: new Date().toISOString(),
      familyUid: firestorePathProvider.familyUid ?? '',
      deviceId: device.deviceId,
      deviceName: device.deviceName,
      recordCount: records.length,
      records,
      checksumSha256: checksum,
    };
  }

  async updateRequireOneTimeCodeOnPc(requireOneTimeCode: boolean): Promise<void> {
    await setDoc(
      this.globalConfigRef,
      { requireOneTimeCodeOnPc: requireOneTimeCode },
      { merge: true },
    );
  }

  async renameDevice(deviceId: string, newName: string): Promise<void> {
    const clean = newName.trim();
    if (!clean) throw new Error('Tên máy không được để trống.');
    await updateDoc(this.deviceRef(deviceId), { deviceName: clean });
  }

  private async _deleteRefsInBatches(
    refs: DocumentReference<DocumentData>[],
  ): Promise<void> {
    if (refs.length === 0) return;
    const chunkSize = 400;
    for (let i = 0; i < refs.length; i += chunkSize) {
      const batch = writeBatch(this.db);
      const end = Math.min(i + chunkSize, refs.length);
      for (let j = i; j < end; j += 1) {
        batch.delete(refs[j]);
      }
      await batch.commit();
    }
  }

  async deleteDevices(params: {
    targets: DeviceStatus[];
    now?: Date;
    deleteBlockedLogs?: boolean;
  }): Promise<void> {
    if (params.targets.length === 0) return;
    const checkTime = params.now ?? new Date();
    let sentUnlink = false;

    for (const device of params.targets) {
      if (!isEffectivelyOnline(device, checkTime)) continue;
      await this.sendCommand({ deviceId: device.deviceId, type: 'UNLINK' });
      sentUnlink = true;
    }

    if (sentUnlink) {
      await new Promise((resolve) => setTimeout(resolve, 1500));
    }

    const deletedIds = new Set(params.targets.map((d) => d.deviceId));
    const deletedNames = new Set(
      params.targets.map((d) => d.deviceName.trim()).filter(Boolean),
    );

    const refsToDelete: DocumentReference<DocumentData>[] = [];
    for (const device of params.targets) {
      const ref = this.deviceRef(device.deviceId);
      const cmdSnap = await getDocs(this.commandsCol(device.deviceId));
      for (const cmdDoc of cmdSnap.docs) {
        refsToDelete.push(cmdDoc.ref);
      }
      refsToDelete.push(ref);
    }

    if (params.deleteBlockedLogs) {
      const logsSnap = await getDocs(this.blockedLogsCol);
      for (const logDoc of logsSnap.docs) {
        const log = mapBlockedLog(logDoc.id, logDoc.data());
        const matchId = log.deviceId && deletedIds.has(log.deviceId);
        const matchLegacy = !log.deviceId && deletedNames.has(log.deviceName.trim());
        if (matchId || matchLegacy) {
          refsToDelete.push(logDoc.ref);
        }
      }
    }

    await this._deleteRefsInBatches(refsToDelete);
  }

  async findDisconnectedDeviceBlockedLogs(
    now: Date = new Date(),
  ): Promise<DisconnectedDeviceLogGroup[]> {
    const devicesSnap = await getDocs(this.devicesCol);
    const logsSnap = await getDocs(this.blockedLogsCol);

    const existingIds = new Set<string>();
    const existingNames = new Set<string>();
    const onlineIds = new Set<string>();
    const onlineNames = new Set<string>();

    for (const dDoc of devicesSnap.docs) {
      const device = mapDeviceStatus(dDoc.id, dDoc.data());
      if (device.deviceId) existingIds.add(device.deviceId);
      if (device.deviceName) existingNames.add(device.deviceName);
      if (isEffectivelyOnline(device, now)) {
        if (device.deviceId) onlineIds.add(device.deviceId);
        if (device.deviceName) onlineNames.add(device.deviceName);
      }
    }

    const grouped = new Map<
      string,
      { key: string; displayName: string; isDeletedFromDevices: boolean; ids: string[] }
    >();

    for (const logDoc of logsSnap.docs) {
      const log = mapBlockedLog(logDoc.id, logDoc.data());
      const isOnline =
        (log.deviceId && onlineIds.has(log.deviceId)) ||
        (!log.deviceId && onlineNames.has(log.deviceName));
      if (isOnline) continue;

      const isDeleted =
        (log.deviceId !== '' && !existingIds.has(log.deviceId)) ||
        (log.deviceId === '' && !existingNames.has(log.deviceName));

      const displayName = log.deviceName.trim() || log.deviceId || 'Máy không xác định';
      const key = log.deviceId ? `id:${log.deviceId}` : `name:${displayName}`;

      const existingGroup = grouped.get(key);
      if (existingGroup) {
        if (isDeleted) existingGroup.isDeletedFromDevices = true;
        existingGroup.ids.push(logDoc.id);
      } else {
        grouped.set(key, {
          key,
          displayName,
          isDeletedFromDevices: isDeleted,
          ids: [logDoc.id],
        });
      }
    }

    const groups: DisconnectedDeviceLogGroup[] = Array.from(grouped.values()).map((g) => ({
      ...g,
      logCount: g.ids.length,
    }));

    groups.sort((a, b) => {
      if (a.isDeletedFromDevices !== b.isDeletedFromDevices) {
        return a.isDeletedFromDevices ? -1 : 1;
      }
      return a.displayName.toLowerCase().localeCompare(b.displayName.toLowerCase());
    });
    return groups;
  }

  async deleteBlockedLogIds(ids: string[]): Promise<number> {
    const refs = ids.map((id) => doc(this.blockedLogsCol, id));
    await this._deleteRefsInBatches(refs);
    return refs.length;
  }

  async deleteOldBlockedLogs(days = 30): Promise<number> {
    const cutoff = Timestamp.fromDate(new Date(Date.now() - days * 24 * 60 * 60 * 1000));
    const q = query(this.blockedLogsCol, where('timestamp', '<', cutoff));
    const snap = await getDocs(q);
    await this._deleteRefsInBatches(snap.docs.map((d) => d.ref));
    return snap.docs.length;
  }

  async deleteFilteredBlockedLogs(params: {
    deviceName: string | null;
    category: BlockedCategoryFilter;
  }): Promise<number> {
    const snap = await getDocs(this.blockedLogsCol);
    const refs: DocumentReference<DocumentData>[] = [];
    for (const d of snap.docs) {
      const log = mapBlockedLog(d.id, d.data());
      if (!matchesBlockedFilter(log, params.category)) continue;
      if (params.deviceName && log.deviceName !== params.deviceName) continue;
      refs.push(d.ref);
    }
    await this._deleteRefsInBatches(refs);
    return refs.length;
  }

  async addRuleItem(
    field: RuleFieldKey,
    rawInput: string,
    options: { stripPath?: boolean } = {},
  ): Promise<string> {
    const normalized = options.stripPath
      ? normalizeDomain(rawInput)
      : normalizeKeywordInput(rawInput, { stripPath: false });
    if (!normalized) {
      throw new Error('Giá trị nhập không hợp lệ hoặc đang trống.');
    }
    await setDoc(
      this.globalConfigRef,
      { [field]: arrayUnion(normalized) },
      { merge: true },
    );
    return normalized;
  }

  async removeRuleItem(field: RuleFieldKey, value: string): Promise<void> {
    await updateDoc(this.globalConfigRef, { [field]: arrayRemove(value) });
  }

  async restoreDefaultRules(field: RuleFieldKey): Promise<void> {
    const defaultsMap: Record<RuleFieldKey, readonly string[]> = {
      blockedDomainKeywords: DEFAULT_BLOCKED_DOMAIN_KEYWORDS,
      blockedTitleKeywords: DEFAULT_BLOCKED_TITLE_KEYWORDS,
      whitelistDomainKeywords: DEFAULT_WHITELIST_DOMAIN_KEYWORDS,
      whitelistTitleKeywords: DEFAULT_WHITELIST_TITLE_KEYWORDS,
      educationalYoutubeKeywords: DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS,
      customBlockedDomains: [],
      monitoredGames: DEFAULT_MONITORED_GAMES,
      monitoredWebKeywords: DEFAULT_MONITORED_WEB_KEYWORDS,
      alwaysAllowedApps: DEFAULT_ALWAYS_ALLOWED_APPS,
      examAllowedDomains: DEFAULT_EXAM_ALLOWED_DOMAINS,
    };
    await setDoc(
      this.globalConfigRef,
      { [field]: [...defaultsMap[field]] },
      { merge: true },
    );
  }

  async updateGlobalLimits(params: {
    maxContinuousMinutes: number;
    resetBreakMinutes: number;
    weekdayDailyQuotaMinutes?: number;
    weekendDailyQuotaMinutes?: number;
  }): Promise<void> {
    const payload: Record<string, unknown> = {
      maxContinuousMinutes: Math.max(1, Math.min(1440, Math.round(params.maxContinuousMinutes))),
      resetBreakMinutes: Math.max(1, Math.min(1440, Math.round(params.resetBreakMinutes))),
    };
    if (params.weekdayDailyQuotaMinutes !== undefined) {
      const w = Math.max(0, Math.min(1440, Math.round(params.weekdayDailyQuotaMinutes)));
      payload.weekdayDailyQuotaMinutes = w;
      payload.weekdayDailyLimitMinutes = w;
    }
    if (params.weekendDailyQuotaMinutes !== undefined) {
      const we = Math.max(0, Math.min(1440, Math.round(params.weekendDailyQuotaMinutes)));
      payload.weekendDailyQuotaMinutes = we;
      payload.weekendDailyLimitMinutes = we;
    }
    await setDoc(this.globalConfigRef, payload, { merge: true });
  }

  async updateProtectionToggles(fields: Record<string, boolean>): Promise<void> {
    const payload: Record<string, boolean> = { ...fields };
    if ('blockVpnAndProxy' in payload) {
      payload.blockVpn = payload.blockVpnAndProxy;
    }
    await setDoc(this.globalConfigRef, payload, { merge: true });
  }

  async updateParentPin(newPin: string): Promise<void> {
    const trimmed = newPin.trim();
    const validationError = validateNewParentPin(trimmed);
    if (validationError) {
      throw new Error(validationError);
    }
    const hash = await sha256Hex(trimmed);
    await setDoc(this.globalConfigRef, { parentPinHash: hash }, { merge: true });
  }

  async restoreGlobalConfigBackup(rawJson: string): Promise<void> {
    const sanitized = parseAndValidateBackupJson(rawJson);
    await setDoc(this.globalConfigRef, sanitized, { merge: true });
  }

  async registerFcmToken(token: string): Promise<void> {
    const clean = token.trim();
    if (!clean) return;
    await setDoc(
      this.globalConfigRef,
      { parentFcmTokens: arrayUnion(clean) },
      { merge: true },
    );
  }

  async unregisterFcmToken(token: string): Promise<void> {
    const clean = token.trim();
    if (!clean) return;
    try {
      await updateDoc(this.globalConfigRef, {
        parentFcmTokens: arrayRemove(clean),
      });
    } catch {
      // Ignore if offline or unauthenticated during sign-out
    }
  }
}

export const firestoreService = new FirestoreService();
