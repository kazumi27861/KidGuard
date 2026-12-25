import type {
  BlockedCategoryFilter,
  BlockedLog,
  DeviceStatus,
  FocusScheduleItem,
  GlobalConfig,
  TodayOverride,
} from '../types/models';

export const DEFAULT_MONITORED_GAMES: readonly string[] = [
  'RobloxPlayerBeta',
  'Bloxstrap',
  'Minecraft.Windows',
  'javaw',
  'TLauncher',
  'Lunar Client',
  'League of Legends',
  'VALORANT-Win64-Shipping',
  'GenshinImpact',
  'FortniteClient-Win64-Shipping',
  'Among Us',
  'Stumble Guys',
  'GeometryDash',
  'PlantsVsZombies',
  'HD-Player',
  'dnplayer',
  'Nox',
  'MuMuPlayer',
];

export const DEFAULT_MONITORED_WEB_KEYWORDS: readonly string[] = [
  'YouTube',
  'Roblox',
  'Poki',
  'CrazyGames',
  'Y8',
  'Friv',
  'GameVui',
  'Game Vui',
  'Game24h',
  'Game 24h',
  'TroChoi',
  'Trò Chơi',
  'PlayHop',
  'Lagged',
  'KBH Games',
  'Now.gg',
  'itch.io',
  'Bloxd',
  'MineFun',
  'Krunker',
  'Slither.io',
  'Agar.io',
  '1v1.LOL',
  'Shell Shockers',
  'Smash Karts',
  'Subway Surfers',
  'Twitch',
];

export const DEFAULT_BLOCKED_DOMAIN_KEYWORDS: readonly string[] = [
  'xxx', 'porn', 'xvideos', 'xnxx', 'xhamster', 'redtube', 'youporn',
  'brazzers', 'onlyfans', 'hentai', 'hanime', 'nhentai', 'rule34',
  'stripchat', 'chaturbate', 'bongacams', 'spankbang', 'eporner',
  'erome', 'nsfw', 'fapello',
  'sex', 'javhd', 'javhot', 'javhay', 'javsub', 'javfull', 'javfree',
  'javporn', 'javmoi', 'javvietsub', 'javphim', 'javbus', 'javdb',
  'javgg', 'missav', 'jable', 'supjav', 'netflav', 'njav', 'thisav',
  'tktube',
  'vlxx', 'heovl', 'phimheo', 'phim18', 'clipnong', 'clip18', 'anhnong',
  'anh18', 'gaigoi', 'gaigu', 'checkerviet', 'lauxanh', 'thiendia',
  'rphang', 'buomtv', 'buomxinh', 'buomdem', 'buom69', 'buomhd',
  'cailon', 'ditnhau', 'chichnhau', 'quaylen', 'vungtrom', 'truyen18',
  'damdang', 'sieudam', 'khieudam', 'web18', 'xemphim18',
  'taixiu', 'tai-xiu', 'xocdia', 'xoc-dia', 'nohu', 'no-hu', 'quayhu',
  'bancadoithuong', 'bancah5', 'bancaonline', 'lode88', 'lodeonline',
  'soicau', 'soi-cau', 'nhacai', 'nha-cai', 'cadobongda', 'kubet',
  'go88', 'sunwin', 'hitclub', '789club', 'rikvip', 'b52club', 'iwin68',
  'twin68', 'fun88', 'w88', 'fb88', 'm88', '188bet', 'bk8', 'jun88',
  'hi88', 'new88', 'f8bet', 'shbet', 'mb66', 'qq88', 'okvip', 'ae888',
  'sv388', 'dagathomo', 'dagatructiep', 'bet88', '8xbet', '1xbet',
  'sin88', 'vn88', 'sodo66', 'mu88', 'qh88', 'tk88', 'casino',
  'baccarat', 'slotgame',
];

export const DEFAULT_BLOCKED_TITLE_KEYWORDS: readonly string[] = [
  'phim sex',
  'phim người lớn',
  'phim nguoi lon',
  'phim 18+',
  'phim heo',
  'clip nóng',
  'clip nong',
  'jav hd',
  'jav vietsub',
  'không che 18',
  'khong che 18',
  'vlxx',
  'heovl',
  'xvideos',
  'xnxx',
  'pornhub',
  'gái gọi',
  'gai goi',
  'lầu xanh',
  'lau xanh',
  'sex không che',
  'sex vietsub',
  'truyện sex',
  'truyen sex',
  'phim xxx',
  'web sex',
  'tài xỉu',
  'tai xiu',
  'nổ hũ',
  'no hu',
  'xóc đĩa',
  'xoc dia',
  'cá độ bóng đá',
  'nhà cái uy tín',
  'đá gà trực tiếp',
  'lô đề online',
];

export const DEFAULT_WHITELIST_DOMAIN_KEYWORDS: readonly string[] = [
  'unisex',
  'essex',
  'sussex',
  'middlesex',
  'wessex',
  'sexton',
  'sextant',
  'java',
  'javascript',
  'javadoc',
  'javafx',
  'microsoft',
  'google',
  'github',
  'wikipedia',
  'youtube',
  'roblox',
  'edu.vn',
  'gov.vn',
  'baochinhphu',
  'vnexpress',
  'tuoitre',
  'thanhnien',
  'dantri',
  'vietnamnet',
  'spellchecker',
  'factchecker',
];

export const DEFAULT_WHITELIST_TITLE_KEYWORDS: readonly string[] = [
  'olm.vn',
  'vio.edu.vn',
  'hocmai',
  'wikipedia',
  'khan academy',
  'google docs',
  'google classroom',
  'microsoft teams',
  'zoom',
];

export const DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS: readonly string[] = [
  'toán',
  'tiếng anh',
  'ngữ văn',
  'vật lý',
  'hóa học',
  'sinh học',
  'lịch sử',
  'địa lý',
  'bài giảng',
  'học tập',
  'luyện thi',
  'olm',
  'vioedu',
  'english',
  'math',
  'lesson',
  'tutorial',
  'lập trình',
  'scratch',
];

export const DEFAULT_ALWAYS_ALLOWED_APPS: readonly string[] = [
  'winword',
  'excel',
  'powerpnt',
  'onenote',
  'zoom',
  'teams',
  'code',
  'scratch',
  'mspaint',
  'calc',
  'notepad',
];

export const DEFAULT_EXAM_ALLOWED_DOMAINS: readonly string[] = [
  'olm.vn',
  'azota.vn',
  'ioe.vn',
  'violympic.vn',
  'meet.google.com',
  'classroom.google.com',
  'docs.google.com',
  'drive.google.com',
];

export interface BlockedServiceDefinition {
  id: string;
  label: string;
  subtitle: string;
}

export const BLOCKED_SERVICE_CATALOG: readonly BlockedServiceDefinition[] = [
  { id: 'tiktok', label: 'TikTok', subtitle: 'Video ngắn & livestream' },
  { id: 'roblox', label: 'Roblox', subtitle: 'Nền tảng game trực tuyến' },
  { id: 'discord', label: 'Discord', subtitle: 'Trò chuyện & thoại game' },
  { id: 'steam', label: 'Steam', subtitle: 'Kho trò chơi PC' },
  { id: 'twitch', label: 'Twitch', subtitle: 'Livestream game' },
  { id: 'facebook', label: 'Facebook', subtitle: 'Mạng xã hội & Messenger' },
  { id: 'ai_chat', label: 'AI / ChatGPT', subtitle: 'ChatGPT, Claude, Poe, Character.ai' },
];

export const DEFAULT_PIN_SHA256 =
  '03ac674216f3e15c761ee1a5e255f067953623c8b388b4459e13f978d7c846f4'; // Legacy SHA-256("1234") kept only for warning detection

const WEAK_PINS = new Set([
  '1234', '0000', '1111', '2222', '3333', '4444', '5555',
  '6666', '7777', '8888', '9999', '4321', '123456', '000000', '111111', '654321',
]);

export function isWeakPin(pin: string): boolean {
  const trimmed = pin.trim();
  return !trimmed || WEAK_PINS.has(trimmed);
}

export function validateNewParentPin(pin: string): string | null {
  const trimmed = pin.trim();
  if (!/^\d{4,6}$/.test(trimmed)) {
    return 'Mã PIN phụ huynh mới phải gồm từ 4 đến 6 chữ số.';
  }
  if (WEAK_PINS.has(trimmed)) {
    return 'Mã PIN này quá dễ đoán (không dùng 1234, 0000, 1111...). Vui lòng chọn mã PIN riêng khó đoán hơn.';
  }
  return null;
}

export function isLegacyWeakPinHash(hash: string): boolean {
  const normalized = hash.trim().toLowerCase();
  return normalized === DEFAULT_PIN_SHA256;
}

export function createDefaultGlobalConfig(): GlobalConfig {
  return {
    maxContinuousMinutes: 20,
    resetBreakMinutes: 20,
    parentPinHash: '',
    enforceSafeSearch: true,
    enforceYoutubeRestrictedMode: true,
    monitoredGames: [...DEFAULT_MONITORED_GAMES],
    monitoredWebKeywords: [...DEFAULT_MONITORED_WEB_KEYWORDS],
    customBlockedDomains: [],
    blockedDomainKeywords: [...DEFAULT_BLOCKED_DOMAIN_KEYWORDS],
    blockedTitleKeywords: [...DEFAULT_BLOCKED_TITLE_KEYWORDS],
    whitelistDomainKeywords: [...DEFAULT_WHITELIST_DOMAIN_KEYWORDS],
    whitelistTitleKeywords: [...DEFAULT_WHITELIST_TITLE_KEYWORDS],
    educationalYoutubeKeywords: [...DEFAULT_EDUCATIONAL_YOUTUBE_KEYWORDS],
    parentFcmTokens: [],
    parentTotpSecret: '',
    requireOneTimeCodeOnPc: false,
    alwaysAllowedApps: [...DEFAULT_ALWAYS_ALLOWED_APPS],
    blockedServices: [],
    examAllowedDomains: [...DEFAULT_EXAM_ALLOWED_DOMAINS],
    blockIncognito: true,
    blockVpn: true,
    blockVpnAndProxy: true,
    blockExtraBrowsers: true,
    blockUntrustedDownloadsExe: true,
    eyeCareEnabled: true,
    autoUpdatePc: true,
    dailyQuotaEnabled: true,
    weekdayDailyLimitMinutes: 60,
    weekendDailyLimitMinutes: 120,
    weekdayDailyQuotaMinutes: 60,
    weekendDailyQuotaMinutes: 120,
    experimentalAuditOnlyMode: false,
    experimentalAgreementMode: false,
  };
}

export function buildMissingGlobalConfigDefaults(
  existing: Record<string, unknown> | null | undefined,
): Record<string, unknown> {
  const defaults = createDefaultGlobalConfig();
  const fullDefaults: Record<string, unknown> = {
    maxContinuousMinutes: defaults.maxContinuousMinutes,
    resetBreakMinutes: defaults.resetBreakMinutes,
    parentPinHash: defaults.parentPinHash,
    enforceSafeSearch: defaults.enforceSafeSearch,
    enforceYoutubeRestrictedMode: defaults.enforceYoutubeRestrictedMode,
    monitoredGames: defaults.monitoredGames,
    monitoredWebKeywords: defaults.monitoredWebKeywords,
    customBlockedDomains: defaults.customBlockedDomains,
    blockedDomainKeywords: defaults.blockedDomainKeywords,
    blockedTitleKeywords: defaults.blockedTitleKeywords,
    whitelistDomainKeywords: defaults.whitelistDomainKeywords,
    whitelistTitleKeywords: defaults.whitelistTitleKeywords,
    educationalYoutubeKeywords: defaults.educationalYoutubeKeywords,
    parentFcmTokens: defaults.parentFcmTokens,
    requireOneTimeCodeOnPc: defaults.requireOneTimeCodeOnPc,
    alwaysAllowedApps: defaults.alwaysAllowedApps,
    blockedServices: defaults.blockedServices,
    examAllowedDomains: defaults.examAllowedDomains,
    blockIncognito: defaults.blockIncognito,
    blockVpn: defaults.blockVpn,
    blockVpnAndProxy: defaults.blockVpnAndProxy,
    blockExtraBrowsers: defaults.blockExtraBrowsers,
    blockUntrustedDownloadsExe: defaults.blockUntrustedDownloadsExe,
    eyeCareEnabled: defaults.eyeCareEnabled,
    autoUpdatePc: defaults.autoUpdatePc,
    dailyQuotaEnabled: defaults.dailyQuotaEnabled,
    weekdayDailyLimitMinutes: defaults.weekdayDailyLimitMinutes,
    weekendDailyLimitMinutes: defaults.weekendDailyLimitMinutes,
    weekdayDailyQuotaMinutes: defaults.weekdayDailyQuotaMinutes,
    weekendDailyQuotaMinutes: defaults.weekendDailyQuotaMinutes,
  };

  if (!existing || Object.keys(existing).length === 0) {
    return fullDefaults;
  }

  const missing: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(fullDefaults)) {
    if (!(key in existing) || existing[key] === null || existing[key] === undefined) {
      missing[key] = value;
    }
  }
  return missing;
}

export async function sha256Hex(input: string): Promise<string> {
  const encoded = new TextEncoder().encode(input);
  const digest = await crypto.subtle.digest('SHA-256', encoded);
  return Array.from(new Uint8Array(digest))
    .map((b) => b.toString(16).padStart(2, '0'))
    .join('');
}

export function normalizeDomain(input: string): string {
  return normalizeKeywordInput(input, { stripPath: true });
}

export function normalizeKeywordInput(
  input: string,
  options: { stripPath: boolean },
): string {
  let value = input.trim().toLowerCase();
  if (!value) return '';
  value = value.replace(/^https?:\/\//, '');
  if (value.startsWith('www.')) {
    value = value.slice(4);
  }
  if (options.stripPath) {
    const cutIdx = value.search(/[/?#:]/);
    if (cutIdx >= 0) value = value.slice(0, cutIdx);
  }
  while (value.endsWith('/')) value = value.slice(0, -1);
  while (value.endsWith('.')) value = value.slice(0, -1);
  return value.trim();
}

export function formatDuration(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const hours = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  const secs = safe % 60;
  if (hours > 0) return `${hours}g ${mins}p`;
  if (mins > 0) return `${mins}p ${secs}s`;
  return `${secs}s`;
}

export function formatHoursMinutes(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const hours = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  if (hours > 0) return `${hours} giờ ${mins} phút`;
  return `${mins} phút`;
}

export function isEffectivelyOnline(
  device: Pick<DeviceStatus, 'isOnline' | 'lastHeartbeat'>,
  now: Date = new Date(),
): boolean {
  if (!device.isOnline || !device.lastHeartbeat) return false;
  const diffMs = now.getTime() - device.lastHeartbeat.getTime();
  return diffMs >= -300_000 && diffMs <= 90_000;
}

export function effectiveMaxContinuousMinutes(
  device: Pick<DeviceStatus, 'customMaxContinuousMinutes'>,
  globalMaxMinutes: number,
): number {
  const raw = device.customMaxContinuousMinutes ?? globalMaxMinutes;
  return raw > 0 ? raw : 30;
}

export function effectiveResetBreakMinutes(
  device: Pick<DeviceStatus, 'customResetBreakMinutes'>,
  globalBreakMinutes: number,
): number {
  const raw = device.customResetBreakMinutes ?? globalBreakMinutes;
  return raw > 0 ? raw : 15;
}

export function limitSeconds(device: Pick<DeviceStatus, 'bonusSeconds'>, effectiveMaxMin: number): number {
  return effectiveMaxMin * 60 + Math.max(0, device.bonusSeconds);
}

export function computeDeviceProgress(
  device: Pick<DeviceStatus, 'activeSeconds' | 'bonusSeconds'>,
  effectiveMaxMin: number,
): number {
  const total = limitSeconds(device, effectiveMaxMin);
  if (total <= 0) return 0;
  return Math.max(0, Math.min(1, device.activeSeconds / total));
}

export function effectiveDailyLimitMinutes(
  device: Pick<
    DeviceStatus,
    | 'customWeekdayQuotaMinutes'
    | 'customWeekendQuotaMinutes'
    | 'weekdayDailyLimitMinutes'
    | 'weekendDailyLimitMinutes'
  >,
  config: Pick<GlobalConfig, 'weekdayDailyQuotaMinutes' | 'weekendDailyQuotaMinutes'>,
  localNow: Date = new Date(),
): number {
  const day = localNow.getDay(); // 0=Sun, 6=Sat
  const isWeekend = day === 0 || day === 6;
  if (isWeekend) {
    return Math.max(
      0,
      device.customWeekendQuotaMinutes ??
        device.weekendDailyLimitMinutes ??
        config.weekendDailyQuotaMinutes,
    );
  }
  return Math.max(
    0,
    device.customWeekdayQuotaMinutes ??
      device.weekdayDailyLimitMinutes ??
      config.weekdayDailyQuotaMinutes,
  );
}

function getIsoWeekday(date: Date): number {
  const jsDay = date.getDay(); // 0=Sun..6=Sat
  return jsDay === 0 ? 7 : jsDay; // 1=Mon..7=Sun
}

function parseTimeMinutes(raw: string): number | null {
  const parts = raw.trim().split(':');
  if (parts.length !== 2) return null;
  const hour = Number(parts[0]);
  const minute = Number(parts[1]);
  if (
    !Number.isInteger(hour) ||
    !Number.isInteger(minute) ||
    hour < 0 ||
    hour > 23 ||
    minute < 0 ||
    minute > 59
  ) {
    return null;
  }
  return hour * 60 + minute;
}

export function isFocusScheduleActiveAt(
  schedule: FocusScheduleItem,
  localNow: Date = new Date(),
): boolean {
  if (!schedule.enabled || schedule.daysOfWeek.length === 0) return false;
  const startMinutes = parseTimeMinutes(schedule.startTime);
  const endMinutes = parseTimeMinutes(schedule.endTime);
  if (startMinutes === null || endMinutes === null || startMinutes === endMinutes) {
    return false;
  }

  const nowMinutes = localNow.getHours() * 60 + localNow.getMinutes();
  const weekday = getIsoWeekday(localNow);

  if (startMinutes < endMinutes) {
    return (
      schedule.daysOfWeek.includes(weekday) &&
      nowMinutes >= startMinutes &&
      nowMinutes < endMinutes
    );
  }

  // Overnight window (e.g., 22:00 -> 06:00)
  if (nowMinutes >= startMinutes && schedule.daysOfWeek.includes(weekday)) {
    return true;
  }
  if (nowMinutes < endMinutes) {
    const prevWeekday = weekday === 1 ? 7 : weekday - 1;
    return schedule.daysOfWeek.includes(prevWeekday);
  }
  return false;
}

export function isAutoFocusScheduleActive(
  schedules: readonly FocusScheduleItem[],
  localNow: Date = new Date(),
): boolean {
  return schedules.some((s) => isFocusScheduleActiveAt(s, localNow));
}

export function isInFocusMode(
  device: Pick<DeviceStatus, 'focusModeUntil' | 'focusSchedules'>,
  now: Date = new Date(),
): boolean {
  const manual =
    device.focusModeUntil !== null && now.getTime() < device.focusModeUntil.getTime();
  return manual || isAutoFocusScheduleActive(device.focusSchedules, now);
}

export function isInParentMode(
  device: Pick<DeviceStatus, 'parentModeUntil'>,
  now: Date = new Date(),
): boolean {
  return device.parentModeUntil !== null && now.getTime() < device.parentModeUntil.getTime();
}

export function isInternetPaused(
  device: Pick<DeviceStatus, 'pauseInternet' | 'pauseInternetUntilUtc'>,
  now: Date = new Date(),
): boolean {
  if (!device.pauseInternet) return false;
  if (!device.pauseInternetUntilUtc) return true;
  return now.getTime() < device.pauseInternetUntilUtc.getTime();
}

export function isExamModeActive(
  device: Pick<DeviceStatus, 'examAllowlistMode' | 'examModeUntilUtc'>,
  now: Date = new Date(),
): boolean {
  if (!device.examAllowlistMode) return false;
  if (!device.examModeUntilUtc) return true;
  return now.getTime() < device.examModeUntilUtc.getTime();
}

export function isTodayOverrideActive(
  todayOverride: TodayOverride | null | undefined,
  now: Date = new Date(),
): boolean {
  if (!todayOverride || !todayOverride.date) return false;
  return todayOverride.date === toLocalDateKey(now);
}

export function normalizeAppProcessName(raw: string): string {
  const cleaned = raw.trim().toLowerCase();
  if (!cleaned) return '';
  return cleaned.endsWith('.exe') ? cleaned.slice(0, -4).trim() : cleaned;
}

export interface DayUsagePoint {
  dateKey: string;
  label: string;
  activeMinutes: number;
  blockedCount: number;
  isToday: boolean;
}

const WEEKDAY_SHORT_VI = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'] as const;

export function toLocalDateKey(date: Date): string {
  const y = date.getFullYear();
  const m = String(date.getMonth() + 1).padStart(2, '0');
  const d = String(date.getDate()).padStart(2, '0');
  return `${y}-${m}-${d}`;
}

export function buildLast7DaysSeries(
  device: Pick<DeviceStatus, 'weeklyHistory' | 'weeklyUsage' | 'dailyDate' | 'dailyTotalActiveSeconds'>,
  now: Date = new Date(),
): DayUsagePoint[] {
  const todayKey = toLocalDateKey(now);
  const points: DayUsagePoint[] = [];

  for (let offset = 6; offset >= 0; offset -= 1) {
    const d = new Date(now.getFullYear(), now.getMonth(), now.getDate() - offset);
    const key = toLocalDateKey(d);
    const historyEntry = device.weeklyHistory[key];
    let activeSeconds = historyEntry?.activeSeconds ?? device.weeklyUsage[key] ?? 0;
    if (key === todayKey && device.dailyDate === todayKey) {
      activeSeconds = Math.max(activeSeconds, device.dailyTotalActiveSeconds);
    }
    points.push({
      dateKey: key,
      label: offset === 0 ? 'Nay' : WEEKDAY_SHORT_VI[d.getDay()],
      activeMinutes: Math.round(Math.max(0, activeSeconds) / 60),
      blockedCount: historyEntry?.blockedCount ?? 0,
      isToday: offset === 0,
    });
  }

  return points;
}

export function matchesBlockedFilter(
  log: Pick<BlockedLog, 'category'>,
  filter: BlockedCategoryFilter,
): boolean {
  const cat = log.category.trim().toLowerCase();
  switch (filter) {
    case 'all':
      return true;
    case 'adult':
      return cat === 'porn' || cat === 'adult' || cat === 'nsfw' || cat.includes('người lớn');
    case 'gambling':
      return cat === 'gambling' || cat.includes('cờ bạc');
    case 'phishing':
      return (
        cat === 'phishing' ||
        cat === 'malware' ||
        cat === 'scam' ||
        cat.includes('lừa đảo') ||
        cat.includes('mã độc')
      );
    case 'securityAlert':
      return cat === 'cảnh báo bảo mật' || cat.includes('cảnh báo bảo mật');
  }
}

export function isSecurityAlertLog(log: Pick<BlockedLog, 'category'>): boolean {
  return matchesBlockedFilter(log, 'securityAlert');
}

export function formatCategoryLabelVi(category: string): string {
  switch (category.trim().toLowerCase()) {
    case 'porn':
    case 'adult':
    case 'nsfw':
      return 'Người lớn';
    case 'gambling':
      return 'Cờ bạc';
    case 'phishing':
    case 'scam':
      return 'Lừa đảo';
    case 'malware':
      return 'Mã độc';
    case 'custom':
      return 'Tự chặn';
    default:
      return category.trim() || 'Khác';
  }
}

export function buildBackupJson(config: GlobalConfig): Record<string, unknown> {
  return {
    maxContinuousMinutes: config.maxContinuousMinutes,
    resetBreakMinutes: config.resetBreakMinutes,
    enforceSafeSearch: config.enforceSafeSearch,
    enforceYoutubeRestrictedMode: config.enforceYoutubeRestrictedMode,
    monitoredGames: config.monitoredGames,
    monitoredWebKeywords: config.monitoredWebKeywords,
    customBlockedDomains: config.customBlockedDomains,
    blockedDomainKeywords: config.blockedDomainKeywords,
    blockedTitleKeywords: config.blockedTitleKeywords,
    whitelistDomainKeywords: config.whitelistDomainKeywords,
    whitelistTitleKeywords: config.whitelistTitleKeywords,
    educationalYoutubeKeywords: config.educationalYoutubeKeywords,
    alwaysAllowedApps: config.alwaysAllowedApps,
    blockedServices: config.blockedServices,
    examAllowedDomains: config.examAllowedDomains,
    blockIncognito: config.blockIncognito,
    blockVpn: config.blockVpnAndProxy,
    blockVpnAndProxy: config.blockVpnAndProxy,
    blockExtraBrowsers: config.blockExtraBrowsers,
    blockUntrustedDownloadsExe: config.blockUntrustedDownloadsExe,
    eyeCareEnabled: config.eyeCareEnabled,
    autoUpdatePc: config.autoUpdatePc,
    dailyQuotaEnabled: config.dailyQuotaEnabled,
    weekdayDailyLimitMinutes: config.weekdayDailyQuotaMinutes,
    weekendDailyLimitMinutes: config.weekendDailyQuotaMinutes,
    weekdayDailyQuotaMinutes: config.weekdayDailyQuotaMinutes,
    weekendDailyQuotaMinutes: config.weekendDailyQuotaMinutes,
  };
}

const BACKUP_LIST_KEYS = [
  'monitoredGames',
  'monitoredWebKeywords',
  'customBlockedDomains',
  'blockedDomainKeywords',
  'blockedTitleKeywords',
  'whitelistDomainKeywords',
  'whitelistTitleKeywords',
  'educationalYoutubeKeywords',
  'alwaysAllowedApps',
  'blockedServices',
  'examAllowedDomains',
] as const;

const BACKUP_BOOL_KEYS = [
  'enforceSafeSearch',
  'enforceYoutubeRestrictedMode',
  'blockIncognito',
  'blockVpn',
  'blockVpnAndProxy',
  'blockExtraBrowsers',
  'blockUntrustedDownloadsExe',
  'eyeCareEnabled',
  'autoUpdatePc',
  'dailyQuotaEnabled',
] as const;

export function parseAndValidateBackupJson(rawText: string): Record<string, unknown> {
  const trimmed = rawText.trim();
  if (!trimmed) {
    throw new Error('Nội dung JSON sao lưu đang trống.');
  }
  let parsed: unknown;
  try {
    parsed = JSON.parse(trimmed);
  } catch {
    throw new Error('Tệp hoặc nội dung JSON sao lưu không hợp lệ.');
  }
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new Error('Cấu hình sao lưu phải là một đối tượng JSON.');
  }

  const source = parsed as Record<string, unknown>;
  const sanitized: Record<string, unknown> = {};

  if (typeof source.maxContinuousMinutes === 'number' && Number.isFinite(source.maxContinuousMinutes)) {
    const val = Math.round(source.maxContinuousMinutes);
    if (val >= 1 && val <= 1440) sanitized.maxContinuousMinutes = val;
  }
  if (typeof source.resetBreakMinutes === 'number' && Number.isFinite(source.resetBreakMinutes)) {
    const val = Math.round(source.resetBreakMinutes);
    if (val >= 1 && val <= 1440) sanitized.resetBreakMinutes = val;
  }
  for (const key of [
    'weekdayDailyQuotaMinutes',
    'weekendDailyQuotaMinutes',
    'weekdayDailyLimitMinutes',
    'weekendDailyLimitMinutes',
  ] as const) {
    const rawVal = source[key];
    if (typeof rawVal === 'number' && Number.isFinite(rawVal)) {
      const val = Math.round(rawVal);
      if (val >= 0 && val <= 1440) sanitized[key] = val;
    }
  }
  for (const key of BACKUP_BOOL_KEYS) {
    if (typeof source[key] === 'boolean') {
      sanitized[key] = source[key];
    }
  }
  for (const key of BACKUP_LIST_KEYS) {
    if (Array.isArray(source[key])) {
      sanitized[key] = Array.from(
        new Set(
          (source[key] as unknown[])
            .filter((item): item is string => typeof item === 'string')
            .map((item) => item.trim())
            .filter(Boolean),
        ),
      );
    }
  }

  if (Object.keys(sanitized).length === 0) {
    throw new Error('Không tìm thấy trường cấu hình KidGuard hợp lệ nào trong tệp JSON.');
  }

  // Sync paired alias fields when restoring backups from older or alternate app schemas
  const syncAliasPair = (a: string, b: string) => {
    if (a in sanitized && !(b in sanitized)) sanitized[b] = sanitized[a];
    else if (b in sanitized && !(a in sanitized)) sanitized[a] = sanitized[b];
  };
  syncAliasPair('weekdayDailyQuotaMinutes', 'weekdayDailyLimitMinutes');
  syncAliasPair('weekendDailyQuotaMinutes', 'weekendDailyLimitMinutes');
  syncAliasPair('blockVpnAndProxy', 'blockVpn');

  // Strictly guarantee PIN hash, TOTP secret, and FCM tokens are NEVER overwritten on restore
  delete sanitized.parentPinHash;
  delete sanitized.parentTotpSecret;
  delete sanitized.parentFcmTokens;

  return sanitized;
}
