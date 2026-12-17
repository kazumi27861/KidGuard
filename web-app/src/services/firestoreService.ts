import {
  addDoc,
  arrayRemove,
  arrayUnion,
  collection,
  doc,
  getDoc,
  getDocs,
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
  BlockedCategoryFilter,
  BlockedLog,
  CommandType,
  DailyHistoryEntry,
  DeviceStatus,
  DisconnectedDeviceLogGroup,
  FocusScheduleItem,
  GlobalConfig,
  RuleFieldKey,
  WeeklyDigest,
} from '../types/models';
import {
  buildMissingGlobalConfigDefaults,
  createDefaultGlobalConfig,
  DEFAULT_BLOCKED_DOMAIN_KEYWORDS,
  DEFAULT_BLOCKED_TITLE_KEYWORDS,
  DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS,
  DEFAULT_MONITORED_GAMES,
  DEFAULT_MONITORED_WEB_KEYWORDS,
  DEFAULT_WHITELIST_DOMAIN_KEYWORDS,
  DEFAULT_WHITELIST_TITLE_KEYWORDS,
  isEffectivelyOnline,
  matchesBlockedFilter,
  normalizeDomain,
  normalizeKeywordInput,
  parseAndValidateBackupJson,
  sha256Hex,
} from '../utils/defaults';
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
        weeklyHistory[k] = {
          activeSeconds: Math.max(0, Math.round(readNum(entry.activeSeconds, 0))),
          blockedCount: Math.max(0, Math.round(readNum(entry.blockedCount, 0))),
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
    const missing = buildMissingGlobalConfigDefaults(snap.exists() ? snap.data() : null);
    if (Object.keys(missing).length > 0) {
      await setDoc(this.globalConfigRef, missing, { merge: true });
    }
  }

  watchGlobalConfig(
    onData: (config: GlobalConfig) => void,
    onError?: (err: unknown) => void,
  ): () => void {
    return onSnapshot(
      this.globalConfigRef,
      (snap) => onData(mapGlobalConfig(snap.data())),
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

  async sendCommand(params: {
    deviceId: string;
    type: CommandType;
    minutes?: number;
    message?: string;
    requireClose?: boolean;
    delaySeconds?: number;
    useRewardBank?: boolean;
    lastActionSummary?: string;
  }): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const payload: Record<string, unknown> = {
      type: params.type,
      status: 'PENDING',
      createdAt: serverTimestamp(),
      actedBy,
    };

    if (params.minutes !== undefined) payload.minutes = params.minutes;
    if (params.message !== undefined && params.message.trim()) {
      payload.message = params.message.trim();
    }
    if (params.requireClose !== undefined) payload.requireClose = params.requireClose;
    if (params.delaySeconds !== undefined) payload.delaySeconds = params.delaySeconds;
    if (params.useRewardBank !== undefined) payload.useRewardBank = params.useRewardBank;

    await addDoc(this.commandsCol(params.deviceId), payload);

    if (params.lastActionSummary?.trim()) {
      try {
        await updateDoc(this.deviceRef(params.deviceId), {
          lastActionSummary: params.lastActionSummary.trim(),
        });
      } catch {
        // Non-fatal if device doc was concurrently deleted
      }
    }
  }

  async grantTime(params: {
    deviceId: string;
    minutes: number;
    message?: string;
    useRewardBank?: boolean;
  }): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const cleanMinutes = Math.max(1, Math.min(180, Math.round(params.minutes)));

    const commandPayload: Record<string, unknown> = {
      type: 'GRANT_TIME',
      status: 'PENDING',
      createdAt: serverTimestamp(),
      minutes: cleanMinutes,
      actedBy,
      useRewardBank: Boolean(params.useRewardBank),
      ...(params.message?.trim() ? { message: params.message.trim() } : {}),
    };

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
        lastActionSummary: `${actedBy} vừa cho thêm ${cleanMinutes} phút lúc ${clock}`,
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

    await updateDoc(this.deviceRef(deviceId), {
      focusModeUntil: until,
      lastActionSummary: summary,
    });
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async saveFocusSchedules(deviceId: string, schedules: FocusScheduleItem[]): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    await updateDoc(this.deviceRef(deviceId), {
      focusSchedules: schedules.map((s) => ({
        id: s.id,
        name: s.name,
        daysOfWeek: s.daysOfWeek,
        startTime: s.startTime,
        endTime: s.endTime,
        enabled: s.enabled,
      })),
      lastActionSummary: `${actedBy} vừa cập nhật lịch Giờ học bài lúc ${clock}`,
    });
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setAllowEducationalYoutubeInFocus(deviceId: string, allow: boolean): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    await updateDoc(this.deviceRef(deviceId), {
      allowEducationalYoutubeInFocus: allow,
      lastActionSummary: `${actedBy} đã ${allow ? 'bật' : 'tắt'} YouTube học tập lúc ${clock}`,
    });
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
  }

  async setParentMode(deviceId: string, durationMinutes: number | null): Promise<void> {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const mins = durationMinutes && durationMinutes > 0 ? durationMinutes : 0;
    const until =
      mins > 0 ? Timestamp.fromDate(new Date(Date.now() + mins * 60_000)) : null;

    await updateDoc(this.deviceRef(deviceId), {
      parentModeUntil: until,
      lastActionSummary:
        mins > 0
          ? `${actedBy} vừa bật Chế độ Bố/mẹ (${mins} phút) lúc ${clock}`
          : `${actedBy} vừa tắt Chế độ Bố/mẹ lúc ${clock}`,
    });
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
    await updateDoc(this.deviceRef(deviceId), {
      ...fields,
      lastActionSummary: `${actedBy} vừa cập nhật giới hạn máy lúc ${clock}`,
    });
    await this.sendCommand({ deviceId, type: 'REFRESH_CONFIG' });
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
    if (!trimmed || trimmed.length < 4) {
      throw new Error('Mã PIN phụ huynh PC phải có ít nhất 4 ký tự.');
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
