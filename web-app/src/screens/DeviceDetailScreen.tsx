import { useEffect, useMemo, useRef, useState } from 'react';
import {
  AlertTriangle,
  ArrowLeft,
  Award,
  BarChart3,
  BookOpen,
  CalendarClock,
  Clock,
  Gamepad2,
  Globe,
  GraduationCap,
  Hourglass,
  Lock,
  MessageSquare,
  Monitor,
  Moon,
  Pencil,
  PlayCircle,
  Plus,
  Power,
  RotateCcw,
  Save,
  ShieldAlert,
  ShieldOff,
  Sparkles,
  SunMedium,
  Trash2,
  TrendingDown,
  TrendingUp,
  Unlock,
  UserCheck,
  X,
  Youtube,
} from 'lucide-react';
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';

import {
  DenyTimeModal,
  GrantTimeModal,
  RenameDeviceModal,
  SendMessageModal,
  ShutdownModal,
} from '../components/DeviceCommandModals';
import { firestoreService } from '../services/firestoreService';
import { preferencesService } from '../services/preferencesService';
import { shutdownRegistry } from '../services/shutdownRegistry';
import type {
  DeviceStatus,
  DurableDailyStatRecord,
  FocusScheduleItem,
  GlobalConfig,
  TodayOverride,
} from '../types/models';
import {
  buildLast7DaysSeries,
  computeDeviceProgress,
  effectiveDailyLimitMinutes,
  effectiveMaxContinuousMinutes,
  effectiveResetBreakMinutes,
  formatDuration,
  formatHoursMinutes,
  isEffectivelyOnline,
  isExamModeActive,
  isFocusScheduleActiveAt,
  isInFocusMode,
  isInParentMode,
  isTodayOverrideActive,
  limitSeconds,
  normalizeAppProcessName,
  toLocalDateKey,
  type DayUsagePoint,
} from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface DeviceDetailScreenProps {
  deviceId: string;
  globalConfig: GlobalConfig;
  onBack: () => void;
  onShowToast: (msg: string) => void;
}

type DetailTab = 'stats' | 'schedule';
type HistoryRangePreset = '7d' | '30d' | 'prev_month' | 'custom';
type AppCategory = 'video' | 'browser' | 'game' | 'other';

const DONUT_COLORS = ['#4338CA', '#0EA5E9', '#10B981', '#F59E0B', '#8B5CF6', '#94A3B8'] as const;

const ISO_DAYS: ReadonlyArray<{ day: number; label: string }> = [
  { day: 1, label: 'T2' },
  { day: 2, label: 'T3' },
  { day: 3, label: 'T4' },
  { day: 4, label: 'T5' },
  { day: 5, label: 'T6' },
  { day: 6, label: 'T7' },
  { day: 7, label: 'CN' },
];

function formatClockHHmm(date: Date): string {
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

function formatTimeDate(date: Date | null): string {
  if (!date) return 'Chưa có tín hiệu';
  const hh = String(date.getHours()).padStart(2, '0');
  const mm = String(date.getMinutes()).padStart(2, '0');
  const dd = String(date.getDate()).padStart(2, '0');
  const mo = String(date.getMonth() + 1).padStart(2, '0');
  return `${hh}:${mm} ${dd}/${mo}`;
}

function formatIsoDays(days: number[]): string {
  if (days.length === 7) return 'Hàng ngày';
  const sorted = [...days].sort((a, b) => a - b);
  if (sorted.length === 5 && sorted.join(',') === '1,2,3,4,5') return 'Thứ 2 – Thứ 6';
  if (sorted.length === 2 && sorted.join(',') === '6,7') return 'Cuối tuần (T7, CN)';
  return sorted
    .map((d) => ISO_DAYS.find((item) => item.day === d)?.label ?? `T${d + 1}`)
    .join(', ');
}

function classifyApp(appName: string, windowTitle: string): AppCategory {
  const combined = `${appName} ${windowTitle}`.toLowerCase();
  if (
    combined.includes('youtube') ||
    combined.includes('netflix') ||
    combined.includes('tiktok') ||
    combined.includes('twitch') ||
    combined.includes('vlc') ||
    combined.includes('bilibili') ||
    combined.includes('video')
  ) {
    return 'video';
  }
  if (
    combined.includes('roblox') ||
    combined.includes('minecraft') ||
    combined.includes('javaw') ||
    combined.includes('tlauncher') ||
    combined.includes('lunar') ||
    combined.includes('league') ||
    combined.includes('valorant') ||
    combined.includes('genshin') ||
    combined.includes('fortnite') ||
    combined.includes('steam') ||
    combined.includes('bloxstrap') ||
    combined.includes('among us') ||
    combined.includes('stumble') ||
    combined.includes('geometrydash') ||
    combined.includes('plantsvszombies') ||
    combined.includes('hd-player') ||
    combined.includes('dnplayer') ||
    combined.includes('mumu') ||
    combined.includes('game')
  ) {
    return 'game';
  }
  if (
    combined.includes('chrome') ||
    combined.includes('msedge') ||
    combined.includes('edge') ||
    combined.includes('firefox') ||
    combined.includes('brave') ||
    combined.includes('opera') ||
    combined.includes('coccoc') ||
    combined.includes('safari')
  ) {
    return 'browser';
  }
  return 'other';
}

function getAppBadge(category: AppCategory) {
  switch (category) {
    case 'video':
      return {
        label: 'Video',
        classes:
          'bg-rose-50 text-rose-600 border-rose-200/70 dark:bg-rose-500/15 dark:text-rose-300 dark:border-rose-500/30',
        Icon: PlayCircle,
      };
    case 'browser':
      return {
        label: 'Trình duyệt',
        classes:
          'bg-sky-50 text-sky-600 border-sky-200/70 dark:bg-sky-500/15 dark:text-sky-300 dark:border-sky-500/30',
        Icon: Globe,
      };
    case 'game':
      return {
        label: 'Trò chơi',
        classes:
          'bg-violet-50 text-violet-600 border-violet-200/70 dark:bg-violet-500/15 dark:text-violet-300 dark:border-violet-500/30',
        Icon: Gamepad2,
      };
    case 'other':
      return {
        label: 'Ứng dụng',
        classes:
          'bg-slate-100 text-slate-600 border-slate-200/80 dark:bg-slate-700/50 dark:text-slate-300 dark:border-slate-600/50',
        Icon: Monitor,
      };
  }
}

interface CustomTooltipPayloadItem {
  payload?: DayUsagePoint | { name: string; minutes: number; seconds: number };
}

function SevenDayBarTooltip({
  active,
  payload,
}: {
  active?: boolean;
  payload?: CustomTooltipPayloadItem[];
}) {
  if (!active || !payload || payload.length === 0) return null;
  const item = payload[0]?.payload as DayUsagePoint | undefined;
  if (!item) return null;
  return (
    <div className="rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-xs shadow-lg dark:border-kg-darkBorder dark:bg-kg-darkSurface">
      <p className="font-bold text-slate-900 dark:text-white">
        {item.isToday ? 'Hôm nay' : item.label} ({item.dateKey})
      </p>
      <p className="mt-0.5 text-indigo-600 tabular-nums dark:text-indigo-300">
        Giải trí: <span className="font-bold">{item.activeMinutes} phút</span>
      </p>
      {item.blockedCount > 0 && (
        <p className="text-rose-600 tabular-nums dark:text-rose-400">
          Đã chặn: <span className="font-bold">{item.blockedCount} lượt</span>
        </p>
      )}
    </div>
  );
}

function DonutTooltip({
  active,
  payload,
}: {
  active?: boolean;
  payload?: CustomTooltipPayloadItem[];
}) {
  if (!active || !payload || payload.length === 0) return null;
  const item = payload[0]?.payload as { name: string; minutes: number; seconds: number } | undefined;
  if (!item) return null;
  return (
    <div className="rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-xs shadow-lg dark:border-kg-darkBorder dark:bg-kg-darkSurface">
      <p className="font-bold text-slate-900 dark:text-white">{item.name}</p>
      <p className="mt-0.5 text-slate-600 tabular-nums dark:text-slate-300">
        {formatDuration(item.seconds)}
      </p>
    </div>
  );
}

export function DeviceDetailScreen({
  deviceId,
  globalConfig,
  onBack,
  onShowToast,
}: DeviceDetailScreenProps) {
  const [device, setDevice] = useState<DeviceStatus | null>(null);
  const [loading, setLoading] = useState(true);
  const [activeTab, setActiveTab] = useState<DetailTab>('stats');
  const [historyRangePreset, setHistoryRangePreset] = useState<HistoryRangePreset>('7d');
  const [customHistoryDate, setCustomHistoryDate] = useState<string>(() => toLocalDateKey(new Date()));
  const [durableHistoryMap, setDurableHistoryMap] = useState<Record<string, DurableDailyStatRecord>>({});
  const [loadingDurableHistory, setLoadingDurableHistory] = useState(false);
  const [showAllRangeApps, setShowAllRangeApps] = useState(false);
  const [now, setNow] = useState<Date>(() => new Date());
  const [shutdownTargetMs, setShutdownTargetMs] = useState<number | null>(() =>
    shutdownRegistry.get(deviceId),
  );
  const [busyAction, setBusyAction] = useState(false);

  // Command modals
  const [showGrantModal, setShowGrantModal] = useState(false);
  const [showDenyModal, setShowDenyModal] = useState(false);
  const [showMessageModal, setShowMessageModal] = useState(false);
  const [showShutdownModal, setShowShutdownModal] = useState(false);
  const [showRenameModal, setShowRenameModal] = useState(false);
  const [showResetConfirm, setShowResetConfirm] = useState(false);

  // v3.1.0 Exam Mode & Per-App Limit drafts
  const [examDomainDraft, setExamDomainDraft] = useState('');
  const [busyExamDomain, setBusyExamDomain] = useState(false);
  const [perAppNameDraft, setPerAppNameDraft] = useState('');
  const [perAppLimitMinutesDraft, setPerAppLimitMinutesDraft] = useState('45');
  const [savingPerApp, setSavingPerApp] = useState(false);

  // Quick pickers & Reward modal
  const [showFocusPicker, setShowFocusPicker] = useState(false);
  const [showParentPicker, setShowParentPicker] = useState(false);
  const [showRewardModal, setShowRewardModal] = useState(false);
  const [rewardMode, setRewardMode] = useState<'add' | 'subtract'>('add');
  const [rewardAmount, setRewardAmount] = useState('15');
  const [rewardReason, setRewardReason] = useState('');

  // Add focus schedule modal
  const [showAddScheduleModal, setShowAddScheduleModal] = useState(false);
  const [schedName, setSchedName] = useState('Giờ học bài tối');
  const [schedDays, setSchedDays] = useState<number[]>([1, 2, 3, 4, 5]);
  const [schedStart, setSchedStart] = useState('19:30');
  const [schedEnd, setSchedEnd] = useState('21:00');
  const [savingSchedule, setSavingSchedule] = useState(false);

  // Per-device settings draft (protected from live heartbeat clobbering via dirty flag)
  const settingsDirtyRef = useRef(false);
  const [settingsDirty, setSettingsDirty] = useState(false);
  const [savingSettings, setSavingSettings] = useState(false);
  const [useCustomSession, setUseCustomSession] = useState(false);
  const [customMaxStr, setCustomMaxStr] = useState('30');
  const [customBreakStr, setCustomBreakStr] = useState('15');
  const [dailyQuotaOn, setDailyQuotaOn] = useState(true);
  const [weekdayQuotaStr, setWeekdayQuotaStr] = useState('');
  const [weekendQuotaStr, setWeekendQuotaStr] = useState('');
  const [curfewOn, setCurfewOn] = useState(false);
  const [curfewStart, setCurfewStart] = useState('22:00');
  const [curfewEnd, setCurfewEnd] = useState('06:00');
  const [useWeekendCurfew, setUseWeekendCurfew] = useState(false);
  const [weekendCurfewStart, setWeekendCurfewStart] = useState('22:30');
  const [weekendCurfewEnd, setWeekendCurfewEnd] = useState('07:00');
  const [curfewAction, setCurfewAction] = useState<'LOCK_SCREEN' | 'SHUTDOWN'>('LOCK_SCREEN');
  const [selectedHistoryDateKey, setSelectedHistoryDateKey] = useState<string | null>(null);

  const markSettingsDirty = () => {
    settingsDirtyRef.current = true;
    setSettingsDirty(true);
  };

  // Subscribe to single device document
  useEffect(() => {
    setLoading(true);
    settingsDirtyRef.current = false;
    setSettingsDirty(false);
    setShutdownTargetMs(shutdownRegistry.get(deviceId));

    const unsubscribe = firestoreService.watchDevice(
      deviceId,
      (nextDevice) => {
        setDevice(nextDevice);
        setLoading(false);
      },
      (err) => {
        setLoading(false);
        onShowToast(
          err instanceof Error ? err.message : 'Không thể tải thông tin thiết bị.',
        );
      },
    );
    return unsubscribe;
  }, [deviceId, onShowToast]);

  // Fetch durable multi-range history from devices/{deviceId}/dailyStats (with legacy weeklyHistory fallback)
  useEffect(() => {
    if (!device) return;
    let cancelled = false;
    const today = new Date();
    let fromDate = toLocalDateKey(today);
    let toDate = toLocalDateKey(today);

    if (historyRangePreset === 'custom') {
      fromDate = customHistoryDate;
      toDate = customHistoryDate;
    } else if (historyRangePreset === 'prev_month') {
      const firstThisMonth = new Date(today.getFullYear(), today.getMonth(), 1);
      const lastPrev = new Date(firstThisMonth.getTime() - 24 * 60 * 60 * 1000);
      const firstPrev = new Date(lastPrev.getFullYear(), lastPrev.getMonth(), 1);
      fromDate = toLocalDateKey(firstPrev);
      toDate = toLocalDateKey(lastPrev);
    } else {
      const days = historyRangePreset === '30d' ? 30 : 7;
      const start = new Date(today.getFullYear(), today.getMonth(), today.getDate() - (days - 1));
      fromDate = toLocalDateKey(start);
      toDate = toLocalDateKey(today);
    }

    setLoadingDurableHistory(true);
    void firestoreService
      .getDailyStatsRange(device, fromDate, toDate)
      .then((res) => {
        if (!cancelled) {
          setDurableHistoryMap(res);
          setLoadingDurableHistory(false);
        }
      })
      .catch(() => {
        if (!cancelled) setLoadingDurableHistory(false);
      });

    return () => {
      cancelled = true;
    };
  }, [device, historyRangePreset, customHistoryDate]);

  // Sync per-device settings form when device loads or when not dirty
  useEffect(() => {
    if (!device || settingsDirtyRef.current) return;
    const hasCustomSession =
      device.customMaxContinuousMinutes !== null || device.customResetBreakMinutes !== null;
    setUseCustomSession(hasCustomSession);
    setCustomMaxStr(
      String(device.customMaxContinuousMinutes ?? globalConfig.maxContinuousMinutes),
    );
    setCustomBreakStr(
      String(device.customResetBreakMinutes ?? globalConfig.resetBreakMinutes),
    );
    setDailyQuotaOn(device.dailyQuotaEnabled ?? globalConfig.dailyQuotaEnabled);
    const wdQuota = device.customWeekdayQuotaMinutes ?? device.weekdayDailyLimitMinutes;
    const weQuota = device.customWeekendQuotaMinutes ?? device.weekendDailyLimitMinutes;
    setWeekdayQuotaStr(wdQuota !== null ? String(wdQuota) : '');
    setWeekendQuotaStr(weQuota !== null ? String(weQuota) : '');
    setCurfewOn(device.curfewEnabled);
    setCurfewStart(device.curfewStart || '22:00');
    setCurfewEnd(device.curfewEnd || '06:00');
    const hasWeekendCurfew = Boolean(device.weekendCurfewStart && device.weekendCurfewEnd);
    setUseWeekendCurfew(hasWeekendCurfew);
    setWeekendCurfewStart(device.weekendCurfewStart || '22:30');
    setWeekendCurfewEnd(device.weekendCurfewEnd || '07:00');
    setCurfewAction(device.curfewAction);
  }, [device, globalConfig]);

  // 1-second ticker for online accuracy & persisted shutdown countdowns
  useEffect(() => {
    const timer = window.setInterval(() => {
      const current = new Date();
      setNow(current);
      const nextDeadline = shutdownRegistry.get(deviceId, current.getTime());
      setShutdownTargetMs((prev) => (prev === nextDeadline ? prev : nextDeadline));
    }, 1000);
    return () => window.clearInterval(timer);
  }, [deviceId]);

  const sevenDaySeries = useMemo(
    () => (device ? buildLast7DaysSeries(device, now) : []),
    [device, now],
  );

  const todayStats = useMemo(() => {
    if (!device) {
      return {
        todayActiveSeconds: 0,
        topApps: [] as Array<{ name: string; seconds: number; pct: number; color: string }>,
        donutData: [] as Array<{ name: string; minutes: number; seconds: number; color: string }>,
      };
    }
    const todayKey = toLocalDateKey(now);
    const entries = Object.entries(device.dailyAppUsage)
      .filter(([, sec]) => sec > 0)
      .sort((a, b) => b[1] - a[1]);

    const appSumSeconds = entries.reduce((sum, [, sec]) => sum + sec, 0);
    const baseTodaySeconds =
      device.dailyDate === todayKey ? device.dailyTotalActiveSeconds : 0;
    const todayActiveSeconds = Math.max(baseTodaySeconds, appSumSeconds);
    const denom = appSumSeconds > 0 ? appSumSeconds : 1;

    const top5 = entries.slice(0, 5).map(([name, seconds], idx) => ({
      name,
      seconds,
      pct: Math.round((seconds / denom) * 100),
      color: DONUT_COLORS[idx % DONUT_COLORS.length],
    }));

    const donutData = top5.map((item) => ({
      name: item.name,
      minutes: Math.max(1, Math.round(item.seconds / 60)),
      seconds: item.seconds,
      color: item.color,
    }));

    if (entries.length > 5) {
      const othersSec = entries.slice(5).reduce((sum, [, sec]) => sum + sec, 0);
      if (othersSec > 0) {
        donutData.push({
          name: 'Ứng dụng khác',
          minutes: Math.max(1, Math.round(othersSec / 60)),
          seconds: othersSec,
          color: DONUT_COLORS[5],
        });
      }
    }

    return { todayActiveSeconds, topApps: top5, donutData };
  }, [device, now]);

  const sevenDaySummary = useMemo(() => {
    const totalMinutes = sevenDaySeries.reduce((acc, p) => acc + p.activeMinutes, 0);
    const avgMinutes = Math.round(totalMinutes / 7);
    const maxMinutes = sevenDaySeries.reduce((m, p) => Math.max(m, p.activeMinutes), 0);
    return { totalMinutes, avgMinutes, yDomainMax: Math.max(30, Math.ceil(maxMinutes / 15) * 15) };
  }, [sevenDaySeries]);

  if (loading) {
    return (
      <div className="min-h-screen bg-kg-lightBg pb-10 dark:bg-kg-darkBg">
        <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/85 pt-safe backdrop-blur-lg dark:border-kg-darkBorder dark:bg-kg-darkSurface/85">
          <div className="mx-auto flex h-16 max-w-2xl items-center gap-3 px-4">
            <button
              type="button"
              onClick={onBack}
              aria-label="Quay lại"
              className="flex h-10 w-10 items-center justify-center rounded-xl text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
            >
              <ArrowLeft className="h-5 w-5" />
            </button>
            <div className="h-5 w-40 animate-pulse rounded-lg bg-slate-200 dark:bg-slate-700" />
          </div>
        </header>
        <div className="mx-auto max-w-2xl space-y-4 px-4 pt-6">
          <div className="h-44 animate-pulse rounded-3xl bg-white dark:bg-kg-darkSurface" />
          <div className="grid grid-cols-2 gap-3">
            <div className="h-24 animate-pulse rounded-2xl bg-white dark:bg-kg-darkSurface" />
            <div className="h-24 animate-pulse rounded-2xl bg-white dark:bg-kg-darkSurface" />
          </div>
        </div>
      </div>
    );
  }

  if (!device) {
    return (
      <div className="min-h-screen bg-kg-lightBg pb-10 dark:bg-kg-darkBg">
        <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/85 pt-safe backdrop-blur-lg dark:border-kg-darkBorder dark:bg-kg-darkSurface/85">
          <div className="mx-auto flex h-16 max-w-2xl items-center gap-3 px-4">
            <button
              type="button"
              onClick={onBack}
              aria-label="Quay lại"
              className="flex h-10 w-10 items-center justify-center rounded-xl text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
            >
              <ArrowLeft className="h-5 w-5" />
            </button>
            <h1 className="text-base font-bold text-slate-900 dark:text-white">
              Không tìm thấy thiết bị
            </h1>
          </div>
        </header>
        <main className="mx-auto max-w-2xl px-4 pt-8">
          <div className="rounded-3xl border border-kg-lightBorder bg-white p-8 text-center dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <p className="text-sm text-slate-600 dark:text-slate-300">
              Thiết bị này không còn tồn tại hoặc đã bị gỡ khỏi hệ thống.
            </p>
            <button
              type="button"
              onClick={onBack}
              className="mt-4 rounded-xl bg-kg-accent px-5 py-2.5 text-sm font-semibold text-white hover:bg-indigo-700"
            >
              Quay lại danh sách
            </button>
          </div>
        </main>
      </div>
    );
  }

  const online = isEffectivelyOnline(device, now);
  const focusActive = isInFocusMode(device, now);
  const parentActive = isInParentMode(device, now);
  const examActive = isExamModeActive(device, now);
  const todayOverrideActive = isTodayOverrideActive(device.todayOverride, now);
  const activeOverride = todayOverrideActive ? device.todayOverride : null;
  const effMaxMin = effectiveMaxContinuousMinutes(device, globalConfig.maxContinuousMinutes);
  const effBreakMin = effectiveResetBreakMinutes(device, globalConfig.resetBreakMinutes);
  const totalLimitSec = limitSeconds(device, effMaxMin);
  const progress = computeDeviceProgress(device, effMaxMin);
  const progressPct = Math.round(progress * 100);
  const dailyQuotaActive = device.dailyQuotaEnabled ?? globalConfig.dailyQuotaEnabled;
  const effDailyMin = effectiveDailyLimitMinutes(device, globalConfig, now);
  const appBadge = getAppBadge(classifyApp(device.currentApp, device.currentWindowTitle));
  const AppIcon = appBadge.Icon;
  const shutdownRemainingSec = shutdownTargetMs
    ? Math.max(0, Math.ceil((shutdownTargetMs - now.getTime()) / 1000))
    : 0;
  const showExtraTimeAlert =
    online && (device.extraTimeRequestedAt !== null || device.isAlertShowing);

  const progressGradient =
    progress >= 0.9
      ? 'from-rose-500 to-red-500'
      : progress >= 0.7
        ? 'from-amber-400 to-orange-500'
        : 'from-indigo-600 via-blue-500 to-emerald-500';

  const handleToggleLock = async () => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      const actedBy = preferencesService.getParentRole();
      const clock = formatClockHHmm(new Date());
      const nextLock = !device.isLockedByParent;
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: nextLock ? 'LOCK_NOW' : 'UNLOCK_NOW',
        lastActionSummary: nextLock
          ? `${actedBy} vừa khóa màn hình lúc ${clock}`
          : `${actedBy} vừa mở khóa màn hình lúc ${clock}`,
      });
      onShowToast(nextLock ? 'Đã gửi lệnh khóa máy.' : 'Đã gửi lệnh mở khóa máy.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể gửi lệnh khóa/mở khóa.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleResetTimer = async () => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      const actedBy = preferencesService.getParentRole();
      const clock = formatClockHHmm(new Date());
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'RESET_TIMER',
        lastActionSummary: `${actedBy} vừa đặt lại bộ đếm phiên lúc ${clock}`,
      });
      setShowResetConfirm(false);
      onShowToast('Đã gửi lệnh đặt lại bộ đếm phiên.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể đặt lại bộ đếm.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleCancelShutdown = async () => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      const actedBy = preferencesService.getParentRole();
      const clock = formatClockHHmm(new Date());
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'CANCEL_SHUTDOWN',
        lastActionSummary: `${actedBy} vừa hủy lệnh tắt máy lúc ${clock}`,
      });
      shutdownRegistry.clear(device.deviceId);
      setShutdownTargetMs(null);
      onShowToast('Đã hủy lệnh tắt máy.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể hủy lệnh tắt máy.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleSetExamMode = async (enabled: boolean, durationMinutes: number | null) => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      await firestoreService.setExamAllowlistMode(device.deviceId, {
        enabled,
        durationMinutes,
      });
      onShowToast(
        enabled
          ? durationMinutes
            ? `Đã bật Chế độ Mùa thi (${durationMinutes} phút).`
            : 'Đã bật Chế độ Mùa thi (không giới hạn thời gian).'
          : 'Đã tắt Chế độ Mùa thi.',
      );
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật Chế độ Mùa thi.'));
    } finally {
      setBusyAction(false);
    }
  };

  const handleAddExamDomain = async (e: React.FormEvent) => {
    e.preventDefault();
    const raw = examDomainDraft.trim();
    if (!raw) return;
    setBusyExamDomain(true);
    try {
      const added = await firestoreService.addRuleItem('examAllowedDomains', raw, {
        stripPath: true,
      });
      setExamDomainDraft('');
      onShowToast(`Đã thêm "${added}" vào danh sách Mùa thi.`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể thêm trang học tập.'));
    } finally {
      setBusyExamDomain(false);
    }
  };

  const handleRemoveExamDomain = async (domain: string) => {
    setBusyExamDomain(true);
    try {
      await firestoreService.removeRuleItem('examAllowedDomains', domain);
      onShowToast(`Đã xóa "${domain}" khỏi danh sách Mùa thi.`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể xóa trang học tập.'));
    } finally {
      setBusyExamDomain(false);
    }
  };

  const handleApplyTodayOverride = async (
    updater: (base: TodayOverride) => TodayOverride | null,
    successMessage: string,
  ) => {
    if (busyAction) return;
    const todayKey = toLocalDateKey(new Date());
    const base: TodayOverride = activeOverride
      ? { ...activeOverride, date: todayKey }
      : {
          date: todayKey,
          extraQuotaMinutes: 0,
          bedtimeExtensionMinutes: 0,
          disableBedtimeToday: false,
          updatedBy: preferencesService.getParentRole(),
        };
    const nextOverride = updater(base);
    setBusyAction(true);
    try {
      await firestoreService.setTodayOverride(device.deviceId, nextOverride);
      onShowToast(successMessage);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể cập nhật ngoại lệ hôm nay.'));
    } finally {
      setBusyAction(false);
    }
  };

  const handleSavePerAppLimit = async (e: React.FormEvent) => {
    e.preventDefault();
    const normalizedApp = normalizeAppProcessName(perAppNameDraft);
    const parsedMins = Number.parseInt(perAppLimitMinutesDraft, 10);
    if (!normalizedApp) {
      onShowToast('Vui lòng chọn hoặc nhập tên ứng dụng (VD: robloxplayerbeta, chrome).');
      return;
    }
    if (!Number.isFinite(parsedMins) || parsedMins < 1 || parsedMins > 1440) {
      onShowToast('Hạn mức mỗi ngày phải từ 1 đến 1440 phút.');
      return;
    }
    setSavingPerApp(true);
    try {
      const nextLimits: Record<string, number> = {
        ...device.perAppLimits,
        [normalizedApp]: parsedMins,
      };
      await firestoreService.setPerAppLimits(device.deviceId, nextLimits);
      setPerAppNameDraft('');
      setPerAppLimitMinutesDraft('45');
      onShowToast(`Đã đặt hạn mức ${parsedMins} phút/ngày cho "${normalizedApp}".`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể lưu hạn mức ứng dụng.'));
    } finally {
      setSavingPerApp(false);
    }
  };

  const handleRemovePerAppLimit = async (appKey: string) => {
    setSavingPerApp(true);
    try {
      const nextLimits = { ...device.perAppLimits };
      delete nextLimits[appKey];
      await firestoreService.setPerAppLimits(device.deviceId, nextLimits);
      onShowToast(`Đã gỡ hạn mức riêng cho "${appKey}".`);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể gỡ hạn mức ứng dụng.'));
    } finally {
      setSavingPerApp(false);
    }
  };

  const handleSelectFocusDuration = async (minutes: number | null) => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      await firestoreService.setFocusMode(device.deviceId, minutes);
      setShowFocusPicker(false);
      onShowToast(
        minutes
          ? `Đã bật Giờ học bài ${minutes} phút.`
          : 'Đã kết thúc Giờ học bài thủ công.',
      );
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể cập nhật Giờ học bài.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleSelectParentDuration = async (minutes: number | null) => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      await firestoreService.setParentMode(device.deviceId, minutes);
      setShowParentPicker(false);
      onShowToast(
        minutes
          ? `Đã bật Chế độ Bố/mẹ trong ${minutes} phút.`
          : 'Đã tắt Chế độ Bố/mẹ.',
      );
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể cập nhật Chế độ Bố/mẹ.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleQuickReward = async (deltaMinutes: number, reason: string) => {
    if (busyAction) return;
    setBusyAction(true);
    try {
      const nextBalance = await firestoreService.adjustRewardBank({
        deviceId: device.deviceId,
        deltaMinutes,
        reason,
      });
      onShowToast(`Đã thưởng +${deltaMinutes} phút (${reason}). Số dư: ${nextBalance} phút.`);
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể cập nhật phút thưởng.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleSubmitCustomReward = async (e: React.FormEvent) => {
    e.preventDefault();
    const parsed = Number.parseInt(rewardAmount, 10);
    if (!Number.isFinite(parsed) || parsed < 1 || parsed > 600) {
      onShowToast('Vui lòng nhập số phút hợp lệ từ 1 đến 600.');
      return;
    }
    const delta = rewardMode === 'add' ? parsed : -parsed;
    setBusyAction(true);
    try {
      const nextBalance = await firestoreService.adjustRewardBank({
        deviceId: device.deviceId,
        deltaMinutes: delta,
        reason:
          rewardReason.trim() ||
          (rewardMode === 'add' ? 'Thưởng hành vi tốt' : 'Trừ phút thưởng'),
      });
      setShowRewardModal(false);
      setRewardReason('');
      setRewardAmount('15');
      onShowToast(
        `${rewardMode === 'add' ? 'Đã cộng' : 'Đã trừ'} ${parsed} phút. Số dư hiện tại: ${nextBalance} phút.`,
      );
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể điều chỉnh phút thưởng.');
    } finally {
      setBusyAction(false);
    }
  };

  const handleToggleEducationalYoutube = async () => {
    if (savingSchedule) return;
    setSavingSchedule(true);
    try {
      const next = !device.allowEducationalYoutubeInFocus;
      await firestoreService.setAllowEducationalYoutubeInFocus(device.deviceId, next);
      onShowToast(
        next
          ? 'Đã cho phép YouTube học tập trong Giờ học bài.'
          : 'Đã tắt YouTube học tập trong Giờ học bài.',
      );
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể cập nhật tùy chọn.');
    } finally {
      setSavingSchedule(false);
    }
  };

  const handleToggleScheduleItem = async (targetId: string) => {
    if (savingSchedule) return;
    setSavingSchedule(true);
    try {
      const nextList = device.focusSchedules.map((item) =>
        item.id === targetId ? { ...item, enabled: !item.enabled } : item,
      );
      await firestoreService.saveFocusSchedules(device.deviceId, nextList);
      onShowToast('Đã cập nhật trạng thái lịch học.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể cập nhật lịch học.');
    } finally {
      setSavingSchedule(false);
    }
  };

  const handleDeleteScheduleItem = async (targetId: string) => {
    if (savingSchedule) return;
    setSavingSchedule(true);
    try {
      const nextList = device.focusSchedules.filter((item) => item.id !== targetId);
      await firestoreService.saveFocusSchedules(device.deviceId, nextList);
      onShowToast('Đã xóa lịch Giờ học bài.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể xóa lịch học.');
    } finally {
      setSavingSchedule(false);
    }
  };

  const handleAddFocusSchedule = async (e: React.FormEvent) => {
    e.preventDefault();
    if (schedDays.length === 0) {
      onShowToast('Vui lòng chọn ít nhất 1 ngày trong tuần.');
      return;
    }
    if (!schedStart || !schedEnd || schedStart === schedEnd) {
      onShowToast('Giờ bắt đầu và giờ kết thúc phải khác nhau.');
      return;
    }
    setSavingSchedule(true);
    try {
      const newItem: FocusScheduleItem = {
        id: `focus_${Date.now()}`,
        name: schedName.trim() || 'Giờ học bài',
        daysOfWeek: [...schedDays].sort((a, b) => a - b),
        startTime: schedStart,
        endTime: schedEnd,
        enabled: true,
      };
      await firestoreService.saveFocusSchedules(device.deviceId, [
        ...device.focusSchedules,
        newItem,
      ]);
      setShowAddScheduleModal(false);
      setSchedName('Giờ học bài tối');
      setSchedDays([1, 2, 3, 4, 5]);
      setSchedStart('19:30');
      setSchedEnd('21:00');
      onShowToast('Đã thêm lịch Giờ học bài mới.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể lưu lịch học.');
    } finally {
      setSavingSchedule(false);
    }
  };

  const handleSaveDeviceSettings = async (e: React.FormEvent) => {
    e.preventDefault();
    let nextCustomMax: number | null = null;
    let nextCustomBreak: number | null = null;

    if (useCustomSession) {
      const maxVal = Number.parseInt(customMaxStr, 10);
      const breakVal = Number.parseInt(customBreakStr, 10);
      if (!Number.isFinite(maxVal) || maxVal < 1 || maxVal > 1440) {
        onShowToast('Thời gian chơi liên tục phải từ 1 đến 1440 phút.');
        return;
      }
      if (!Number.isFinite(breakVal) || breakVal < 1 || breakVal > 1440) {
        onShowToast('Thời gian nghỉ để đặt lại phải từ 1 đến 1440 phút.');
        return;
      }
      nextCustomMax = maxVal;
      nextCustomBreak = breakVal;
    }

    let nextWeekdayQuota: number | null = null;
    let nextWeekendQuota: number | null = null;

    if (weekdayQuotaStr.trim() !== '') {
      const val = Number.parseInt(weekdayQuotaStr, 10);
      if (!Number.isFinite(val) || val < 0 || val > 1440) {
        onShowToast('Hạn mức ngày thường (T2–T6) phải từ 0 đến 1440 phút.');
        return;
      }
      nextWeekdayQuota = val;
    }
    if (weekendQuotaStr.trim() !== '') {
      const val = Number.parseInt(weekendQuotaStr, 10);
      if (!Number.isFinite(val) || val < 0 || val > 1440) {
        onShowToast('Hạn mức cuối tuần (T7–CN) phải từ 0 đến 1440 phút.');
        return;
      }
      nextWeekendQuota = val;
    }

    if (curfewOn && curfewStart === curfewEnd) {
      onShowToast('Giờ bắt đầu và kết thúc giới nghiêm ngày thường phải khác nhau.');
      return;
    }
    if (curfewOn && useWeekendCurfew && weekendCurfewStart === weekendCurfewEnd) {
      onShowToast('Giờ bắt đầu và kết thúc giới nghiêm cuối tuần phải khác nhau.');
      return;
    }

    setSavingSettings(true);
    try {
      await firestoreService.updateDeviceSettings(device.deviceId, {
        customMaxContinuousMinutes: nextCustomMax,
        customResetBreakMinutes: nextCustomBreak,
        dailyQuotaEnabled: dailyQuotaOn,
        customWeekdayQuotaMinutes: nextWeekdayQuota,
        customWeekendQuotaMinutes: nextWeekendQuota,
        weekdayDailyLimitMinutes: nextWeekdayQuota,
        weekendDailyLimitMinutes: nextWeekendQuota,
        curfewEnabled: curfewOn,
        curfewStart,
        curfewEnd,
        weekendCurfewStart: useWeekendCurfew ? weekendCurfewStart : null,
        weekendCurfewEnd: useWeekendCurfew ? weekendCurfewEnd : null,
        curfewAction,
      });
      settingsDirtyRef.current = false;
      setSettingsDirty(false);
      onShowToast('Đã lưu cấu hình riêng cho thiết bị.');
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể lưu cấu hình thiết bị.');
    } finally {
      setSavingSettings(false);
    }
  };

  return (
    <div className="min-h-screen bg-kg-lightBg pb-12 pb-safe text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Top Sticky AppBar + Pinned 3-Tab Segmented Switcher */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder/80 bg-white/90 pt-safe backdrop-blur-lg dark:border-kg-darkBorder/80 dark:bg-kg-darkSurface/90">
        <div className="mx-auto max-w-2xl px-4">
          <div className="flex min-h-[3.75rem] items-center justify-between gap-2 py-2.5">
            <div className="flex min-w-0 items-center gap-2.5">
              <button
                type="button"
                onClick={onBack}
                aria-label="Quay lại tổng quan"
                className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl text-slate-600 transition hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                <ArrowLeft className="h-5 w-5" />
              </button>
              <div className="min-w-0">
                <div className="flex items-center gap-2">
                  <h1 className="truncate text-base font-bold text-slate-900 dark:text-white">
                    {device.deviceName}
                  </h1>
                  {online ? (
                    <span className="relative flex h-2.5 w-2.5 shrink-0">
                      <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-emerald-400 opacity-75" />
                      <span className="relative inline-flex h-2.5 w-2.5 rounded-full bg-emerald-500" />
                    </span>
                  ) : (
                    <span className="inline-flex h-2.5 w-2.5 shrink-0 rounded-full bg-slate-300 dark:bg-slate-600" />
                  )}
                </div>
                <p className="text-[11px] font-medium text-slate-500 tabular-nums dark:text-slate-400">
                  {online
                    ? 'Đang trực tuyến'
                    : `Ngoại tuyến • ${formatTimeDate(device.lastHeartbeat)}`}
                </p>
              </div>
            </div>

            <button
              type="button"
              onClick={() => setShowRenameModal(true)}
              aria-label="Đổi tên thiết bị"
              className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl border border-kg-lightBorder bg-kg-lightBg text-slate-600 transition hover:border-indigo-300 hover:text-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300 dark:hover:text-kg-accentDark"
            >
              <Pencil className="h-4 w-4" />
            </button>
          </div>

          {/* Plan B 2-Tab Segmented Switcher (Thống kê mặc định, Lịch trình) */}
          <div className="pb-3">
            <div className="grid grid-cols-2 gap-1 rounded-2xl bg-kg-lightSubtle p-1 dark:bg-kg-darkSubtle">
              {(
                [
                  { id: 'stats', label: 'Thống kê', Icon: BarChart3 },
                  { id: 'schedule', label: 'Lịch trình', Icon: CalendarClock },
                ] as const
              ).map(({ id, label, Icon }) => {
                const isActive = activeTab === id;
                return (
                  <button
                    key={id}
                    type="button"
                    onClick={() => setActiveTab(id)}
                    className={[
                      'flex items-center justify-center gap-1.5 rounded-xl px-2 py-2 text-xs font-bold transition-all',
                      isActive
                        ? 'bg-white text-kg-accent shadow-sm dark:bg-kg-darkSurface dark:text-kg-accentDark'
                        : 'text-slate-600 hover:text-slate-900 dark:text-slate-400 dark:hover:text-slate-200',
                    ].join(' ')}
                  >
                    <Icon className="h-3.5 w-3.5 shrink-0" />
                    <span className="truncate">{label}</span>
                  </button>
                );
              })}
            </div>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-2xl space-y-4 px-4 pt-4">
        {/* Legacy controls block removed from default tabs per Plan B */}
        {activeTab === ('__legacy_controls__' as DetailTab) && device && (
          <>
            {/* Live Status Card */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-center justify-between gap-2">
                <span
                  className={[
                    'inline-flex items-center gap-1.5 rounded-full px-3 py-1 text-xs font-semibold',
                    online
                      ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300'
                      : 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-400',
                  ].join(' ')}
                >
                  <span
                    className={`h-2 w-2 rounded-full ${online ? 'bg-emerald-500' : 'bg-slate-400'}`}
                  />
                  {online ? 'Máy đang trực tuyến' : 'Máy đang ngoại tuyến'}
                </span>
                <span className="text-xs text-slate-500 tabular-nums dark:text-slate-400">
                  Cập nhật: {formatTimeDate(device.lastHeartbeat)}
                </span>
              </div>

              {/* Active Mode Badges */}
              {(focusActive ||
                parentActive ||
                examActive ||
                device.isLockedByParent) && (
                <div className="mt-3 flex flex-wrap gap-1.5">
                  {examActive && (
                    <span className="inline-flex items-center gap-1 rounded-full bg-teal-50 px-2.5 py-1 text-xs font-bold text-teal-700 dark:bg-teal-500/20 dark:text-teal-300">
                      <GraduationCap className="h-3.5 w-3.5" />
                      <span>
                        Chế độ Mùa thi
                        {device.examModeUntilUtc &&
                        device.examModeUntilUtc.getTime() > now.getTime()
                          ? ` đến ${formatClockHHmm(device.examModeUntilUtc)}`
                          : ' (không giới hạn)'}
                      </span>
                    </span>
                  )}
                  {focusActive && (
                    <span className="inline-flex items-center gap-1 rounded-full bg-indigo-50 px-2.5 py-1 text-xs font-semibold text-indigo-700 dark:bg-indigo-500/20 dark:text-indigo-300">
                      <BookOpen className="h-3.5 w-3.5" />
                      <span>
                        Đang trong giờ học bài
                        {device.focusModeUntil &&
                        device.focusModeUntil.getTime() > now.getTime()
                          ? ` đến ${formatClockHHmm(device.focusModeUntil)}`
                          : ' (theo lịch)'}
                      </span>
                    </span>
                  )}
                  {parentActive && device.parentModeUntil && (
                    <span className="inline-flex items-center gap-1 rounded-full bg-violet-50 px-2.5 py-1 text-xs font-semibold text-violet-700 dark:bg-violet-500/20 dark:text-violet-300">
                      <UserCheck className="h-3.5 w-3.5" />
                      <span>Chế độ Bố/mẹ đến {formatClockHHmm(device.parentModeUntil)}</span>
                    </span>
                  )}
                  {device.isLockedByParent && (
                    <span className="inline-flex items-center gap-1 rounded-full bg-rose-50 px-2.5 py-1 text-xs font-semibold text-rose-700 dark:bg-rose-500/20 dark:text-rose-300">
                      <Lock className="h-3.5 w-3.5" />
                      <span>Đang khóa màn hình</span>
                    </span>
                  )}
                </div>
              )}

              {/* App Badge + Window Title */}
              <div className="mt-3 flex items-center gap-3 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightBg/80 px-3.5 py-3 dark:border-kg-darkBorder/80 dark:bg-kg-darkBg/60">
                <span
                  className={`inline-flex shrink-0 items-center gap-1.5 rounded-xl border px-2.5 py-1 text-xs font-semibold ${appBadge.classes}`}
                >
                  <AppIcon className="h-3.5 w-3.5" />
                  <span>{appBadge.label}</span>
                </span>
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-bold text-slate-800 dark:text-slate-100">
                    {online
                      ? device.currentApp || 'Đang ở màn hình chờ'
                      : device.currentApp || 'Chưa có hoạt động gần đây'}
                  </p>
                  {device.currentWindowTitle && (
                    <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                      {device.currentWindowTitle}
                    </p>
                  )}
                </div>
              </div>

              {/* Session Progress Bar & Break Time */}
              <div className="mt-4 space-y-2">
                <div className="flex items-center justify-between text-xs">
                  <span className="font-semibold text-slate-600 dark:text-slate-300">
                    Thời gian phiên hiện tại
                  </span>
                  <span className="font-bold text-slate-900 tabular-nums dark:text-white">
                    {formatDuration(device.activeSeconds)} / {formatDuration(totalLimitSec)}
                    {device.bonusSeconds > 0 && (
                      <span className="ml-1.5 rounded-md bg-emerald-50 px-1.5 py-0.5 text-[10px] font-bold text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300">
                        +{Math.round(device.bonusSeconds / 60)}p thưởng
                      </span>
                    )}
                  </span>
                </div>
                <div className="h-3 w-full overflow-hidden rounded-full bg-kg-lightSubtle dark:bg-kg-darkSubtle">
                  <div
                    className={`h-full rounded-full bg-gradient-to-r transition-all duration-500 ${progressGradient}`}
                    style={{ width: `${Math.max(progressPct, progress > 0 ? 4 : 0)}%` }}
                  />
                </div>
                <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-slate-500 tabular-nums dark:text-slate-400">
                  <span>
                    Nghỉ giải lao: {formatDuration(device.breakSeconds)} / {effBreakMin}p
                  </span>
                  <span>
                    Hôm nay: {formatHoursMinutes(todayStats.todayActiveSeconds)}
                    {dailyQuotaActive && effDailyMin > 0 ? ` / ${effDailyMin}p` : ''}
                  </span>
                </div>
              </div>

              {device.lastActionSummary && (
                <p className="mt-3 border-t border-kg-lightBorder/70 pt-2.5 text-xs italic text-slate-500 dark:border-kg-darkBorder/70 dark:text-slate-400">
                  {device.lastActionSummary}
                </p>
              )}

              {/* Extra-time / Alert Banner */}
              {showExtraTimeAlert && (
                <div className="mt-3.5 rounded-2xl border border-amber-300 bg-gradient-to-r from-amber-50 to-orange-50 p-3.5 dark:border-amber-500/40 dark:from-amber-500/15 dark:to-orange-500/10">
                  <div className="flex items-start gap-2.5">
                    <AlertTriangle className="mt-0.5 h-5 w-5 shrink-0 text-amber-600 dark:text-amber-400" />
                    <div className="min-w-0 flex-1">
                      <p className="text-xs font-bold text-amber-900 dark:text-amber-200">
                        {device.extraTimeRequestedAt
                          ? `Bé đang xin thêm giờ lúc ${formatClockHHmm(device.extraTimeRequestedAt)}`
                          : 'Cảnh báo hết giờ đang hiển thị trên máy bé'}
                      </p>
                      <div className="mt-2.5 flex gap-2">
                        <button
                          type="button"
                          onClick={() => setShowGrantModal(true)}
                          className="flex-1 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-emerald-700"
                        >
                          Cho thêm giờ
                        </button>
                        <button
                          type="button"
                          onClick={() => setShowDenyModal(true)}
                          className="flex-1 rounded-xl border border-rose-300 bg-white px-3 py-2 text-xs font-bold text-rose-600 transition hover:bg-rose-50 dark:border-rose-500/40 dark:bg-kg-darkSurface dark:text-rose-300 dark:hover:bg-rose-500/10"
                        >
                          Từ chối
                        </button>
                      </div>
                    </div>
                  </div>
                </div>
              )}

              {/* Shutdown Countdown Banner */}
              {shutdownRemainingSec > 0 && (
                <div className="mt-3.5 flex items-center justify-between gap-3 rounded-2xl border border-rose-300 bg-rose-50 px-3.5 py-2.5 dark:border-rose-500/40 dark:bg-rose-500/15">
                  <div className="flex items-center gap-2 text-xs font-bold text-rose-700 dark:text-rose-200">
                    <Power className="h-4 w-4 shrink-0 animate-pulse text-rose-600 dark:text-rose-300" />
                    <span className="tabular-nums">
                      Đang đếm ngược tắt máy: {shutdownRemainingSec}s
                    </span>
                  </div>
                  <button
                    type="button"
                    disabled={busyAction}
                    onClick={() => void handleCancelShutdown()}
                    className="shrink-0 rounded-xl bg-rose-600 px-3 py-1.5 text-xs font-bold text-white shadow-sm hover:bg-rose-700 disabled:opacity-50"
                  >
                    Hủy tắt máy
                  </button>
                </div>
              )}
            </section>

            {/* Quick Controls Bento Grid (2 cols) */}
            <section className="space-y-2.5">
              <h2 className="px-1 text-xs font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                Điều khiển nhanh
              </h2>
              <div className="grid grid-cols-2 gap-3">
                <button
                  type="button"
                  onClick={() => setShowGrantModal(true)}
                  className="flex items-center gap-3 rounded-2xl border border-kg-lightBorder bg-white p-3.5 text-left shadow-sm transition hover:border-emerald-300 active:scale-[0.98] dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-emerald-500/40"
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-400">
                    <Clock className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">Thêm giờ</p>
                    <p className="text-[11px] text-slate-500 dark:text-slate-400">
                      Cộng thêm phút chơi
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  onClick={() => setShowMessageModal(true)}
                  className="flex items-center gap-3 rounded-2xl border border-kg-lightBorder bg-white p-3.5 text-left shadow-sm transition hover:border-indigo-300 active:scale-[0.98] dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-indigo-500/40"
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-indigo-50 text-kg-accent dark:bg-indigo-500/15 dark:text-kg-accentDark">
                    <MessageSquare className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">Nhắn tin</p>
                    <p className="text-[11px] text-slate-500 dark:text-slate-400">
                      Gửi thông báo lên PC
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  onClick={() => setShowFocusPicker(true)}
                  className={[
                    'flex items-center gap-3 rounded-2xl border p-3.5 text-left shadow-sm transition active:scale-[0.98]',
                    focusActive
                      ? 'border-indigo-400 bg-indigo-50/70 dark:border-indigo-500/60 dark:bg-indigo-500/15'
                      : 'border-kg-lightBorder bg-white hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-indigo-500/40',
                  ].join(' ')}
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-blue-50 text-blue-600 dark:bg-blue-500/15 dark:text-blue-400">
                    <BookOpen className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">
                      Giờ học bài
                    </p>
                    <p className="truncate text-[11px] text-slate-500 dark:text-slate-400">
                      {focusActive ? 'Đang bật • Chạm để đổi' : 'Chặn game & web giải trí'}
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  onClick={() => setShowParentPicker(true)}
                  className={[
                    'flex items-center gap-3 rounded-2xl border p-3.5 text-left shadow-sm transition active:scale-[0.98]',
                    parentActive
                      ? 'border-violet-400 bg-violet-50/70 dark:border-violet-500/60 dark:bg-violet-500/15'
                      : 'border-kg-lightBorder bg-white hover:border-violet-300 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-violet-500/40',
                  ].join(' ')}
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-400">
                    <UserCheck className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">
                      Bố/mẹ dùng máy
                    </p>
                    <p className="truncate text-[11px] text-slate-500 dark:text-slate-400">
                      {parentActive && device.parentModeUntil
                        ? `Đến ${formatClockHHmm(device.parentModeUntil)}`
                        : 'Tạm dừng bộ đếm'}
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() => void handleToggleLock()}
                  className="flex items-center gap-3 rounded-2xl border border-kg-lightBorder bg-white p-3.5 text-left shadow-sm transition hover:border-amber-300 active:scale-[0.98] disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-amber-500/40"
                >
                  <div
                    className={[
                      'flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl',
                      device.isLockedByParent
                        ? 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-400'
                        : 'bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-400',
                    ].join(' ')}
                  >
                    {device.isLockedByParent ? (
                      <Unlock className="h-5 w-5" />
                    ) : (
                      <Lock className="h-5 w-5" />
                    )}
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">
                      {device.isLockedByParent ? 'Mở khóa' : 'Khóa máy'}
                    </p>
                    <p className="text-[11px] text-slate-500 dark:text-slate-400">
                      {device.isLockedByParent ? 'Cho phép bé dùng lại' : 'Khóa màn hình ngay'}
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() => setShowResetConfirm(true)}
                  className="flex items-center gap-3 rounded-2xl border border-kg-lightBorder bg-white p-3.5 text-left shadow-sm transition hover:border-sky-300 active:scale-[0.98] disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:hover:border-sky-500/40"
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-sky-50 text-sky-600 dark:bg-sky-500/15 dark:text-sky-400">
                    <RotateCcw className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-slate-900 dark:text-white">
                      Đặt lại bộ đếm
                    </p>
                    <p className="text-[11px] text-slate-500 dark:text-slate-400">
                      Về 0 phút phiên này
                    </p>
                  </div>
                </button>

                <button
                  type="button"
                  onClick={() => setShowShutdownModal(true)}
                  className="col-span-2 flex items-center gap-3 rounded-2xl border border-rose-200 bg-rose-50/80 p-3.5 text-left shadow-sm transition hover:border-rose-300 hover:bg-rose-50 active:scale-[0.98] dark:border-rose-500/35 dark:bg-rose-500/15 dark:hover:bg-rose-500/20"
                >
                  <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-2xl bg-rose-500 text-white shadow-sm">
                    <Power className="h-5 w-5" />
                  </div>
                  <div className="min-w-0">
                    <p className="text-sm font-bold text-rose-700 dark:text-rose-200">
                      Tắt máy từ xa
                    </p>
                    <p className="truncate text-[11px] text-rose-600/85 dark:text-rose-300/80">
                      Hẹn 60s hoặc 10s
                    </p>
                  </div>
                </button>
              </div>
            </section>

            {/* Mùa thi — Chỉ cho phép (Exam Allowlist Mode) Card */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-start justify-between gap-3">
                <div className="flex items-start gap-3">
                  <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-teal-50 text-teal-600 dark:bg-teal-500/15 dark:text-teal-300">
                    <GraduationCap className="h-5 w-5" />
                  </div>
                  <div>
                    <h2 className="text-base font-bold text-slate-900 dark:text-white">
                      Mùa thi — Chỉ cho phép
                    </h2>
                    <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                      Chặn toàn bộ Internet ngoại trừ các trang học tập/thi cử bên dưới
                    </p>
                  </div>
                </div>
                <span
                  className={`shrink-0 rounded-full px-2.5 py-1 text-[11px] font-bold ${
                    examActive
                      ? 'bg-teal-100 text-teal-700 dark:bg-teal-500/20 dark:text-teal-200'
                      : 'bg-slate-100 text-slate-500 dark:bg-slate-800 dark:text-slate-400'
                  }`}
                >
                  {examActive ? 'Đang bật' : 'Đang tắt'}
                </span>
              </div>

              <div className="mt-3.5 grid grid-cols-2 gap-2 sm:grid-cols-4">
                {[30, 60, 90].map((mins) => (
                  <button
                    key={mins}
                    type="button"
                    disabled={busyAction}
                    onClick={() => void handleSetExamMode(true, mins)}
                    className="rounded-xl border border-kg-lightBorder bg-kg-lightBg py-2.5 text-xs font-bold text-slate-800 tabular-nums transition hover:border-teal-400 hover:bg-teal-50 hover:text-teal-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100 dark:hover:border-teal-500/50 dark:hover:bg-teal-500/15"
                  >
                    {mins} phút
                  </button>
                ))}
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() => void handleSetExamMode(true, null)}
                  className="rounded-xl border border-teal-300 bg-teal-50 py-2.5 text-xs font-bold text-teal-700 transition hover:bg-teal-100 disabled:opacity-50 dark:border-teal-500/40 dark:bg-teal-500/15 dark:text-teal-200"
                >
                  Không giới hạn
                </button>
              </div>

              {examActive && (
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() => void handleSetExamMode(false, null)}
                  className="mt-2.5 w-full rounded-xl border border-rose-300 bg-rose-50 py-2.5 text-xs font-bold text-rose-600 transition hover:bg-rose-100 disabled:opacity-50 dark:border-rose-500/40 dark:bg-rose-500/15 dark:text-rose-300"
                >
                  Tắt Chế độ Mùa thi
                </button>
              )}

              {/* Quick add/remove examAllowedDomains */}
              <div className="mt-4 border-t border-kg-lightBorder pt-3.5 dark:border-kg-darkBorder">
                <p className="text-xs font-bold text-slate-700 dark:text-slate-200">
                  Trang học tập được phép trong Mùa thi ({globalConfig.examAllowedDomains.length})
                </p>
                <form
                  onSubmit={(e) => void handleAddExamDomain(e)}
                  className="mt-2 flex items-center gap-2"
                >
                  <input
                    type="text"
                    value={examDomainDraft}
                    onChange={(e) => setExamDomainDraft(e.target.value)}
                    placeholder="Thêm nhanh tên miền (VD: olm.vn, azota.vn)..."
                    className="min-w-0 flex-1 rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-teal-500 focus:outline-none dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                  />
                  <button
                    type="submit"
                    disabled={busyExamDomain || !examDomainDraft.trim()}
                    className="inline-flex shrink-0 items-center gap-1 rounded-xl bg-teal-600 px-3.5 py-2.5 text-xs font-bold text-white shadow-sm transition hover:bg-teal-700 disabled:opacity-50"
                  >
                    <Plus className="h-3.5 w-3.5" />
                    <span>Thêm</span>
                  </button>
                </form>

                <div className="mt-2.5 flex max-h-36 flex-wrap gap-1.5 overflow-y-auto">
                  {globalConfig.examAllowedDomains.map((domain) => (
                    <span
                      key={domain}
                      className="inline-flex items-center gap-1 rounded-full border border-teal-200 bg-teal-50/90 px-2.5 py-1 text-xs font-medium text-teal-800 dark:border-teal-500/30 dark:bg-teal-950/30 dark:text-teal-200"
                    >
                      <span>{domain}</span>
                      <button
                        type="button"
                        disabled={busyExamDomain}
                        onClick={() => void handleRemoveExamDomain(domain)}
                        aria-label={`Xóa ${domain}`}
                        className="rounded-full p-0.5 opacity-70 hover:bg-black/10 hover:opacity-100 dark:hover:bg-white/15"
                      >
                        <X className="h-3 w-3" />
                      </button>
                    </span>
                  ))}
                </div>
              </div>
            </section>

            {/* "Chỉ hôm nay thôi" (Today Only Override) Card */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-start justify-between gap-2">
                <div className="flex items-start gap-3">
                  <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-amber-50 text-amber-600 dark:bg-amber-500/15 dark:text-amber-300">
                    <SunMedium className="h-5 w-5" />
                  </div>
                  <div>
                    <h2 className="text-base font-bold text-slate-900 dark:text-white">
                      Chỉ hôm nay thôi
                    </h2>
                    <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                      Nới nhanh thời gian hoặc giờ ngủ cho riêng hôm nay • tự hết hạn sau 00:00
                    </p>
                  </div>
                </div>
                {activeOverride && (
                  <span className="shrink-0 rounded-full bg-amber-100 px-2.5 py-1 text-[11px] font-bold text-amber-800 dark:bg-amber-500/20 dark:text-amber-200">
                    Đang áp dụng
                  </span>
                )}
              </div>

              {activeOverride && (
                <div className="mt-3 flex flex-wrap gap-1.5 rounded-2xl border border-amber-200 bg-amber-50/70 px-3 py-2.5 text-xs font-semibold text-amber-900 dark:border-amber-500/30 dark:bg-amber-500/10 dark:text-amber-200">
                  {activeOverride.extraQuotaMinutes > 0 && (
                    <span className="rounded-lg bg-white/80 px-2 py-0.5 tabular-nums dark:bg-kg-darkBg/60">
                      +{activeOverride.extraQuotaMinutes}p hạn mức ngày
                    </span>
                  )}
                  {activeOverride.bedtimeExtensionMinutes > 0 && (
                    <span className="rounded-lg bg-white/80 px-2 py-0.5 tabular-nums dark:bg-kg-darkBg/60">
                      Nới giờ ngủ +{activeOverride.bedtimeExtensionMinutes}p
                    </span>
                  )}
                  {activeOverride.disableBedtimeToday && (
                    <span className="rounded-lg bg-white/80 px-2 py-0.5 dark:bg-kg-darkBg/60">
                      Miễn giờ ngủ tối nay
                    </span>
                  )}
                </div>
              )}

              <div className="mt-3.5 grid grid-cols-2 gap-2">
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() =>
                    void handleApplyTodayOverride(
                      (base) => ({
                        ...base,
                        extraQuotaMinutes: Math.min(720, base.extraQuotaMinutes + 30),
                      }),
                      'Đã cộng +30 phút hạn mức cho riêng hôm nay.',
                    )
                  }
                  className="rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-xs font-bold text-slate-800 transition hover:border-amber-400 hover:bg-amber-50 hover:text-amber-800 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  +30p hôm nay
                </button>
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() =>
                    void handleApplyTodayOverride(
                      (base) => ({
                        ...base,
                        extraQuotaMinutes: Math.min(720, base.extraQuotaMinutes + 60),
                      }),
                      'Đã cộng +60 phút hạn mức cho riêng hôm nay.',
                    )
                  }
                  className="rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-xs font-bold text-slate-800 transition hover:border-amber-400 hover:bg-amber-50 hover:text-amber-800 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  +60p hôm nay
                </button>
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() =>
                    void handleApplyTodayOverride(
                      (base) => ({
                        ...base,
                        bedtimeExtensionMinutes: Math.min(240, base.bedtimeExtensionMinutes + 30),
                      }),
                      'Đã nới giờ đi ngủ thêm +30 phút tối nay.',
                    )
                  }
                  className="rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-xs font-bold text-slate-800 transition hover:border-indigo-400 hover:bg-indigo-50 hover:text-indigo-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  Nới giờ ngủ +30p
                </button>
                <button
                  type="button"
                  disabled={busyAction}
                  onClick={() =>
                    void handleApplyTodayOverride(
                      (base) => ({
                        ...base,
                        disableBedtimeToday: true,
                      }),
                      'Đã miễn giờ giới nghiêm đi ngủ tối nay.',
                    )
                  }
                  className="rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-xs font-bold text-slate-800 transition hover:border-indigo-400 hover:bg-indigo-50 hover:text-indigo-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  Miễn giờ ngủ tối nay
                </button>
              </div>

              <button
                type="button"
                disabled={busyAction || !activeOverride}
                onClick={() =>
                  void handleApplyTodayOverride(
                    () => null,
                    'Đã đặt lại ngoại lệ hôm nay về lịch gốc.',
                  )
                }
                className="mt-2.5 w-full rounded-xl border border-kg-lightBorder bg-kg-lightSubtle py-2.5 text-xs font-bold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-45 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
              >
                Đặt lại về lịch gốc
              </button>
            </section>

            {/* Amber Gradient Reward Bank Card */}
            <section className="relative overflow-hidden rounded-3xl bg-gradient-to-br from-amber-500 via-amber-500 to-orange-500 p-5 text-white shadow-lg shadow-amber-500/20">
              <div className="pointer-events-none absolute -right-10 -top-10 h-36 w-36 rounded-full bg-white/15 blur-2xl" />
              <div className="pointer-events-none absolute -bottom-10 -left-8 h-32 w-32 rounded-full bg-yellow-200/20 blur-2xl" />

              <div className="relative z-10">
                <div className="flex items-start justify-between gap-3">
                  <div>
                    <div className="inline-flex items-center gap-1.5 rounded-full bg-white/20 px-2.5 py-1 text-[11px] font-semibold backdrop-blur-sm">
                      <Award className="h-3.5 w-3.5" />
                      <span>Ngân hàng phút thưởng</span>
                    </div>
                    <div className="mt-2.5 flex items-baseline gap-2">
                      <span className="text-4xl font-extrabold tracking-tight tabular-nums">
                        {device.rewardBankMinutes}
                      </span>
                      <span className="text-sm font-semibold text-amber-100">phút tích lũy</span>
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => {
                      setRewardMode('add');
                      setRewardAmount('15');
                      setRewardReason('');
                      setShowRewardModal(true);
                    }}
                    className="rounded-xl border border-white/30 bg-white/20 px-3 py-2 text-xs font-bold text-white backdrop-blur-md transition hover:bg-white/30"
                  >
                    +/- Tùy chỉnh
                  </button>
                </div>

                <p className="mt-1.5 text-xs text-amber-50/90">
                  Thưởng nhanh cho bé khi hoàn thành nhiệm vụ tốt. Bé có thể dùng để đổi thêm
                  giờ chơi.
                </p>

                <div className="mt-4 flex flex-wrap gap-2">
                  {[
                    { delta: 15, label: '+15p Xong bài tập', reason: 'Xong bài tập' },
                    { delta: 15, label: '+15p Đọc sách', reason: 'Đọc sách' },
                    { delta: 10, label: '+10p Việc nhà', reason: 'Việc nhà' },
                  ].map((chip) => (
                    <button
                      key={chip.label}
                      type="button"
                      disabled={busyAction}
                      onClick={() => void handleQuickReward(chip.delta, chip.reason)}
                      className="rounded-xl bg-white/20 px-3 py-2 text-xs font-bold text-white backdrop-blur-sm transition hover:bg-white/30 active:scale-95 disabled:opacity-50"
                    >
                      {chip.label}
                    </button>
                  ))}
                </div>
              </div>
            </section>
          </>
        )}

        {/* ==================== TAB 1: THỐNG KÊ ==================== */}
        {activeTab === 'stats' && (
          <>
            {/* Durable Multi-Range History Card (7d / 30d / Tháng trước / Chọn ngày) */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-center justify-between gap-2">
                <h2 className="text-sm font-bold text-slate-900 dark:text-white">
                  Lịch sử sử dụng bền vững
                </h2>
                {loadingDurableHistory && (
                  <span className="text-xs text-slate-400">Đang tải...</span>
                )}
              </div>
              <div className="mt-2.5 flex flex-wrap items-center gap-1.5">
                {(
                  [
                    { id: '7d', label: '7 ngày' },
                    { id: '30d', label: '30 ngày' },
                    { id: 'prev_month', label: 'Tháng trước' },
                    { id: 'custom', label: 'Chọn ngày' },
                  ] as const
                ).map((item) => (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => {
                      setHistoryRangePreset(item.id);
                      setShowAllRangeApps(false);
                    }}
                    className={`rounded-full px-3 py-1 text-xs font-semibold transition ${
                      historyRangePreset === item.id
                        ? 'bg-kg-accent text-white dark:bg-kg-accentDark'
                        : 'border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
                    }`}
                  >
                    {item.label}
                  </button>
                ))}
                {historyRangePreset === 'custom' && (
                  <input
                    type="date"
                    value={customHistoryDate}
                    max={toLocalDateKey(now)}
                    onChange={(e) => {
                      if (e.target.value) setCustomHistoryDate(e.target.value);
                    }}
                    className="rounded-xl border border-kg-lightBorder bg-white px-2.5 py-1 text-xs dark:border-kg-darkBorder dark:bg-kg-darkBg"
                  />
                )}
              </div>
              {(() => {
                const entries = Object.values(durableHistoryMap);
                const totalSec = entries.reduce((s, r) => s + r.activeSeconds, 0);
                const totalMin = Math.round(totalSec / 60);
                const totalBlocked = entries.reduce((s, r) => s + r.blockedCount, 0);
                const hasLegacyOnly = entries.some((r) => r.isFromLegacyWeeklyHistory);
                const appTotals: Record<string, number> = {};
                for (const rec of entries) {
                  for (const [k, v] of Object.entries(rec.appUsage ?? {})) {
                    if (v > 0) appTotals[k] = (appTotals[k] ?? 0) + v;
                  }
                }
                const sortedApps = Object.entries(appTotals).sort((a, b) => b[1] - a[1]);
                const visibleApps = showAllRangeApps ? sortedApps : sortedApps.slice(0, 5);

                let statusSummary = `${entries.length} ngày có dữ liệu • Tổng ${totalMin}p • ${totalBlocked} lượt chặn`;
                if (historyRangePreset === 'custom') {
                  const rec = durableHistoryMap[customHistoryDate];
                  if (rec) {
                    statusSummary =
                      rec.activeSeconds === 0
                        ? '0 phút (đã xác nhận)'
                        : `${Math.round(rec.activeSeconds / 60)} phút • ${rec.blockedCount} lượt chặn`;
                  } else {
                    statusSummary = !online ? 'Chưa đồng bộ' : 'Không có dữ liệu';
                  }
                } else if (entries.length === 0) {
                  statusSummary = !online ? 'Chưa đồng bộ' : 'Không có dữ liệu';
                }

                return (
                  <div className="mt-3 space-y-2">
                    <p className="text-xs font-semibold text-slate-800 dark:text-slate-100">
                      {statusSummary}
                    </p>
                    {hasLegacyOnly && (
                      <p className="text-[11px] text-slate-500 dark:text-slate-400">
                        Lưu ý: Dữ liệu từ PC phiên bản cũ chỉ lưu tối đa 12 ứng dụng/ngày.
                      </p>
                    )}
                    {visibleApps.length > 0 && (
                      <div className="space-y-1 pt-1">
                        {visibleApps.map(([app, sec]) => (
                          <div
                            key={app}
                            className="flex items-center justify-between text-xs text-slate-700 dark:text-slate-300"
                          >
                            <span className="truncate pr-2">{app}</span>
                            <span className="shrink-0 tabular-nums text-slate-500 dark:text-slate-400">
                              {Math.round(sec / 60)}p ({totalSec > 0 ? Math.round((sec * 100) / totalSec) : 0}% / {totalMin}p)
                            </span>
                          </div>
                        ))}
                        {sortedApps.length > 5 && (
                          <button
                            type="button"
                            onClick={() => setShowAllRangeApps((v) => !v)}
                            className="pt-1 text-xs font-semibold text-kg-accent dark:text-kg-accentDark"
                          >
                            {showAllRangeApps ? 'Thu gọn' : `Xem thêm (${sortedApps.length - 5} ứng dụng)`}
                          </button>
                        )}
                      </div>
                    )}
                  </div>
                );
              })()}
            </section>

            {/* Weekly Digest Bento Card */}
            {device.latestWeeklyDigest && (
              <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <div className="inline-flex items-center gap-1.5 text-xs font-bold text-kg-accent dark:text-kg-accentDark">
                      <Sparkles className="h-3.5 w-3.5" />
                      <span>Tổng kết tuần</span>
                    </div>
                    <h2 className="mt-1 text-base font-bold text-slate-900 dark:text-white">
                      {device.latestWeeklyDigest.weekLabel || 'Tuần gần nhất'}
                    </h2>
                  </div>

                  <span
                    className={[
                      'inline-flex items-center gap-1 rounded-full px-2.5 py-1 text-xs font-bold tabular-nums',
                      device.latestWeeklyDigest.diffPercent > 0
                        ? 'bg-amber-50 text-amber-700 dark:bg-amber-500/15 dark:text-amber-300'
                        : device.latestWeeklyDigest.diffPercent < 0
                          ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300'
                          : 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300',
                    ].join(' ')}
                  >
                    {device.latestWeeklyDigest.diffPercent > 0 ? (
                      <TrendingUp className="h-3.5 w-3.5" />
                    ) : device.latestWeeklyDigest.diffPercent < 0 ? (
                      <TrendingDown className="h-3.5 w-3.5" />
                    ) : null}
                    {device.latestWeeklyDigest.diffPercent > 0
                      ? `+${device.latestWeeklyDigest.diffPercent}%`
                      : `${device.latestWeeklyDigest.diffPercent}%`}{' '}
                    so với tuần trước
                  </span>
                </div>

                <div className="mt-4 grid grid-cols-2 gap-2.5">
                  <div className="rounded-2xl bg-kg-lightBg p-3 dark:bg-kg-darkSubtle/70">
                    <p className="text-[11px] font-medium text-slate-500 dark:text-slate-400">
                      Tổng giải trí tuần
                    </p>
                    <p className="mt-1 text-base font-bold text-slate-900 tabular-nums dark:text-white">
                      {formatHoursMinutes(device.latestWeeklyDigest.totalActiveMinutes * 60)}
                    </p>
                  </div>
                  <div className="rounded-2xl bg-amber-50/80 p-3 dark:bg-amber-500/10">
                    <p className="text-[11px] font-medium text-amber-700 dark:text-amber-300">
                      Phút thưởng tích lũy
                    </p>
                    <p className="mt-1 text-base font-bold text-amber-800 tabular-nums dark:text-amber-200">
                      {device.latestWeeklyDigest.rewardBankMinutes} phút
                    </p>
                  </div>
                  <div className="rounded-2xl bg-sky-50/80 p-3 dark:bg-sky-500/10">
                    <div className="flex items-center gap-1 text-[11px] font-medium text-sky-700 dark:text-sky-300">
                      <ShieldOff className="h-3.5 w-3.5" />
                      <span>Trang web đã chặn</span>
                    </div>
                    <p className="mt-1 text-base font-bold text-sky-900 tabular-nums dark:text-sky-200">
                      {device.latestWeeklyDigest.blockedCount} lượt
                    </p>
                  </div>
                  <div className="rounded-2xl bg-rose-50/80 p-3 dark:bg-rose-500/10">
                    <div className="flex items-center gap-1 text-[11px] font-medium text-rose-700 dark:text-rose-300">
                      <ShieldAlert className="h-3.5 w-3.5" />
                      <span>Cảnh báo bảo mật</span>
                    </div>
                    <p className="mt-1 text-base font-bold text-rose-800 tabular-nums dark:text-rose-200">
                      {device.latestWeeklyDigest.securityAlertCount} cảnh báo
                    </p>
                  </div>
                </div>
              </section>
            )}

            {/* Today's Stats Card (Donut + Top 5 App List) */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-baseline justify-between gap-2">
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Thống kê hôm nay
                  </h2>
                  <p className="text-xs text-slate-500 dark:text-slate-400">
                    Phân bổ theo ứng dụng & trình duyệt
                  </p>
                </div>
                <span className="text-base font-extrabold text-kg-accent tabular-nums dark:text-kg-accentDark">
                  {formatHoursMinutes(todayStats.todayActiveSeconds)}
                </span>
              </div>

              {todayStats.donutData.length === 0 ? (
                <div className="mt-5 rounded-2xl border border-dashed border-kg-lightBorder bg-kg-lightBg/60 px-4 py-8 text-center dark:border-kg-darkBorder dark:bg-kg-darkBg/40">
                  <p className="text-sm font-semibold text-slate-600 dark:text-slate-300">
                    Chưa có dữ liệu sử dụng ứng dụng hôm nay
                  </p>
                  <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                    Dữ liệu sẽ tự động cập nhật khi bé sử dụng máy tính.
                  </p>
                </div>
              ) : (
                <>
                  <div className="relative mt-4 h-52 w-full">
                    <ResponsiveContainer width="100%" height="100%">
                      <PieChart>
                        <Pie
                          data={todayStats.donutData}
                          dataKey="minutes"
                          nameKey="name"
                          cx="50%"
                          cy="50%"
                          innerRadius={56}
                          outerRadius={84}
                          paddingAngle={3}
                          stroke="none"
                        >
                          {todayStats.donutData.map((entry) => (
                            <Cell key={entry.name} fill={entry.color} />
                          ))}
                        </Pie>
                        <Tooltip content={<DonutTooltip />} />
                      </PieChart>
                    </ResponsiveContainer>
                    <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center">
                      <span className="text-[11px] font-medium text-slate-500 dark:text-slate-400">
                        Tổng hôm nay
                      </span>
                      <span className="text-lg font-extrabold text-slate-900 tabular-nums dark:text-white">
                        {Math.round(todayStats.todayActiveSeconds / 60)}p
                      </span>
                    </div>
                  </div>

                  {/* Top 5 Apps List with Percentage Bars */}
                  <div className="mt-4 space-y-3">
                    {todayStats.topApps.map((app) => (
                      <div key={app.name} className="space-y-1">
                        <div className="flex items-center justify-between gap-2 text-xs">
                          <div className="flex min-w-0 items-center gap-2">
                            <span
                              className="h-2.5 w-2.5 shrink-0 rounded-full"
                              style={{ backgroundColor: app.color }}
                            />
                            <span className="truncate font-semibold text-slate-800 dark:text-slate-100">
                              {app.name}
                            </span>
                          </div>
                          <span className="shrink-0 font-semibold text-slate-600 tabular-nums dark:text-slate-300">
                            {formatDuration(app.seconds)} ({app.pct}%)
                          </span>
                        </div>
                        <div className="h-2 w-full overflow-hidden rounded-full bg-kg-lightSubtle dark:bg-kg-darkSubtle">
                          <div
                            className="h-full rounded-full transition-all duration-500"
                            style={{
                              width: `${Math.max(app.pct, 3)}%`,
                              backgroundColor: app.color,
                            }}
                          />
                        </div>
                      </div>
                    ))}
                  </div>
                </>
              )}
            </section>

            {/* 7-Day Trend BarChart */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Xu hướng 7 ngày gần nhất
                  </h2>
                  <p className="text-xs text-slate-500 dark:text-slate-400">
                    Số phút giải trí mỗi ngày — chạm vào ngày để xem chi tiết ứng dụng giải trí
                  </p>
                </div>
                <div className="text-right">
                  <p className="text-xs font-bold text-slate-800 tabular-nums dark:text-slate-100">
                    TB {sevenDaySummary.avgMinutes}p/ngày
                  </p>
                  <p className="text-[11px] text-slate-500 tabular-nums dark:text-slate-400">
                    Tổng {sevenDaySummary.totalMinutes}p
                  </p>
                </div>
              </div>

              <div className="mt-4 h-56 w-full">
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart
                    data={sevenDaySeries}
                    margin={{ top: 8, right: 8, left: -16, bottom: 0 }}
                  >
                    <CartesianGrid
                      strokeDasharray="3 3"
                      vertical={false}
                      stroke="rgba(148, 163, 184, 0.25)"
                    />
                    <XAxis
                      dataKey="label"
                      axisLine={false}
                      tickLine={false}
                      tick={{ fontSize: 12, fill: '#64748B' }}
                    />
                    <YAxis
                      axisLine={false}
                      tickLine={false}
                      allowDecimals={false}
                      domain={[0, sevenDaySummary.yDomainMax]}
                      tick={{ fontSize: 11, fill: '#64748B' }}
                      unit="p"
                    />
                    <Tooltip
                      content={<SevenDayBarTooltip />}
                      cursor={{ fill: 'rgba(99, 102, 241, 0.08)' }}
                    />
                    <Bar
                      dataKey="activeMinutes"
                      radius={[8, 8, 0, 0]}
                      maxBarSize={34}
                      onClick={(barData) => {
                        const key = (barData as { dateKey?: string } | undefined)?.dateKey;
                        if (key) {
                          setSelectedHistoryDateKey((prev) => (prev === key ? null : key));
                        }
                      }}
                    >
                      {sevenDaySeries.map((entry) => (
                        <Cell
                          key={entry.dateKey}
                          cursor="pointer"
                          fill={
                            selectedHistoryDateKey === entry.dateKey
                              ? '#10B981'
                              : entry.isToday
                                ? '#4338CA'
                                : '#818CF8'
                          }
                        />
                      ))}
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>

              <div className="mt-3 flex flex-wrap gap-1.5">
                {sevenDaySeries.map((entry) => {
                  const isSelected = selectedHistoryDateKey === entry.dateKey;
                  return (
                    <button
                      key={entry.dateKey}
                      type="button"
                      onClick={() =>
                        setSelectedHistoryDateKey((prev) =>
                          prev === entry.dateKey ? null : entry.dateKey,
                        )
                      }
                      className={`rounded-full px-2.5 py-1 text-xs font-medium tabular-nums transition ${
                        isSelected
                          ? 'bg-emerald-600 text-white'
                          : entry.isToday
                            ? 'bg-indigo-100 text-indigo-800 dark:bg-indigo-950/70 dark:text-indigo-200'
                            : 'bg-slate-100 text-slate-700 hover:bg-slate-200 dark:bg-slate-800 dark:text-slate-300'
                      }`}
                    >
                      {entry.label} ({entry.activeMinutes}p)
                    </button>
                  );
                })}
              </div>

              {selectedHistoryDateKey && (() => {
                const point = sevenDaySeries.find((p) => p.dateKey === selectedHistoryDateKey);
                if (!point) return null;
                const hist = device.weeklyHistory[point.dateKey];
                const rawUsage: Record<string, number> =
                  hist?.appUsage && Object.keys(hist.appUsage).length > 0
                    ? hist.appUsage
                    : point.isToday
                      ? device.dailyAppUsage
                      : {};
                const rows = Object.entries(rawUsage)
                  .filter(([, secs]) => secs > 0)
                  .sort((a, b) => b[1] - a[1]);
                const totalSecs = rows.reduce((sum, [, s]) => sum + s, 0);

                return (
                  <div className="mt-3 rounded-2xl border border-slate-200 bg-slate-50/80 p-3.5 dark:border-slate-700/70 dark:bg-slate-900/50">
                    <div className="flex items-center justify-between gap-2">
                      <div>
                        <p className="text-xs font-bold text-slate-900 dark:text-white">
                          Chi tiết giải trí ngày {point.dateKey} ({point.activeMinutes}p)
                        </p>
                        <p className="text-[11px] text-slate-500 dark:text-slate-400">
                          Chỉ ghi nhận game &amp; web giải trí • Tỷ lệ % tính trong nhóm ứng dụng hiển thị (tối đa 12 app nhiều nhất)
                        </p>
                      </div>
                      <button
                        type="button"
                        onClick={() => setSelectedHistoryDateKey(null)}
                        className="text-xs font-medium text-slate-500 hover:text-slate-800 dark:text-slate-400"
                      >
                        Đóng
                      </button>
                    </div>
                    {rows.length === 0 ? (
                      <p className="mt-2 text-xs text-slate-500 dark:text-slate-400">
                        {point.activeMinutes <= 0
                          ? 'Không ghi nhận ứng dụng giải trí nào trong ngày này.'
                          : 'Chưa có chi tiết từng ứng dụng cho ngày này (tự lưu chi tiết theo từng ngày từ bản PC v3.2.6).'}
                      </p>
                    ) : (
                      <div className="mt-2.5 space-y-2">
                        {rows.map(([appName, secs]) => {
                          const mins = Math.floor(secs / 60);
                          const rem = secs % 60;
                          const label =
                            mins >= 60
                              ? `${Math.floor(mins / 60)}g ${mins % 60}p`
                              : mins > 0
                                ? `${mins}p ${rem}s`
                                : `${rem}s`;
                          const pct = totalSecs > 0 ? Math.round((secs / totalSecs) * 100) : 0;
                          return (
                            <div key={appName} className="space-y-1">
                              <div className="flex items-center justify-between gap-2 text-xs">
                                <span className="truncate font-semibold text-slate-800 dark:text-slate-100">
                                  {appName}
                                </span>
                                <span className="shrink-0 font-bold text-indigo-600 tabular-nums dark:text-indigo-400">
                                  {label} ({pct}%)
                                </span>
                              </div>
                              <div className="h-1.5 w-full overflow-hidden rounded-full bg-slate-200 dark:bg-slate-700">
                                <div
                                  className="h-full rounded-full bg-indigo-500"
                                  style={{ width: `${Math.min(100, pct)}%` }}
                                />
                              </div>
                            </div>
                          );
                        })}
                      </div>
                    )}
                  </div>
                );
              })()}
            </section>
          </>
        )}

        {/* ==================== TAB 2: LỊCH TRÌNH ==================== */}
        {activeTab === 'schedule' && (
          <>
            <section className="rounded-2xl border border-kg-lightBorder bg-white p-4 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <p className="text-sm font-bold text-slate-900 dark:text-white">
                {device.customMaxContinuousMinutes !== null ||
                device.customResetBreakMinutes !== null ||
                device.curfewEnabled ||
                device.focusSchedules.length > 0 ||
                Object.keys(device.perAppLimits).length > 0
                  ? 'Đang dùng cấu hình riêng cho máy này'
                  : 'Kế thừa quy định chung của gia đình'}
              </p>
              <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                Chỉnh quy định chung ở tab Bảo vệ sẽ không tự ghi đè cấu hình riêng của máy này.
              </p>
            </section>
            {/* Focus Schedules Card */}
            <section className="rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-start justify-between gap-3">
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Lịch &ldquo;Giờ học bài&rdquo; lặp theo tuần
                  </h2>
                  <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                    Tự động chặn trò chơi và web giải trí theo khung giờ cố định
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() => setShowAddScheduleModal(true)}
                  className="inline-flex shrink-0 items-center gap-1 rounded-xl bg-kg-accent px-3 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-indigo-700 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
                >
                  <Plus className="h-3.5 w-3.5" />
                  <span>Thêm lịch</span>
                </button>
              </div>

              {/* Educational YouTube Toggle */}
              <div className="mt-4 flex items-center justify-between gap-3 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightBg/80 px-3.5 py-3 dark:border-kg-darkBorder/80 dark:bg-kg-darkBg/60">
                <div className="flex items-center gap-2.5">
                  <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-rose-50 text-rose-600 dark:bg-rose-500/15 dark:text-rose-400">
                    <Youtube className="h-[18px] w-[18px]" />
                  </div>
                  <div>
                    <p className="text-xs font-bold text-slate-800 dark:text-slate-100">
                      Cho phép YouTube học tập trong Giờ học bài
                    </p>
                    <p className="text-[11px] text-slate-500 dark:text-slate-400">
                      Chỉ mở các video khớp từ khóa học tập
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  role="switch"
                  aria-checked={device.allowEducationalYoutubeInFocus}
                  disabled={savingSchedule}
                  onClick={() => void handleToggleEducationalYoutube()}
                  className={[
                    'relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition-colors disabled:opacity-50',
                    device.allowEducationalYoutubeInFocus
                      ? 'bg-kg-accent dark:bg-kg-accentDark'
                      : 'bg-slate-300 dark:bg-slate-600',
                  ].join(' ')}
                >
                  <span
                    className={[
                      'inline-block h-5 w-5 transform rounded-full bg-white shadow transition-transform',
                      device.allowEducationalYoutubeInFocus
                        ? 'translate-x-6'
                        : 'translate-x-1',
                    ].join(' ')}
                  />
                </button>
              </div>

              {/* Existing Schedules List */}
              {device.focusSchedules.length === 0 ? (
                <div className="mt-4 rounded-2xl border border-dashed border-kg-lightBorder px-4 py-6 text-center dark:border-kg-darkBorder">
                  <p className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                    Chưa có lịch Giờ học bài tự động nào
                  </p>
                  <p className="mt-1 text-[11px] text-slate-500 dark:text-slate-400">
                    Nhấn &ldquo;+ Thêm lịch&rdquo; để đặt lịch học buổi tối hoặc cuối tuần cho bé.
                  </p>
                </div>
              ) : (
                <div className="mt-4 space-y-2.5">
                  {device.focusSchedules.map((sched, index) => {
                    const isRunningNow = isFocusScheduleActiveAt(sched, now);
                    const keyId = sched.id || `sched_${index}`;
                    return (
                      <div
                        key={keyId}
                        className={[
                          'flex items-center justify-between gap-3 rounded-2xl border p-3.5 transition',
                          isRunningNow
                            ? 'border-indigo-300 bg-indigo-50/50 dark:border-indigo-500/50 dark:bg-indigo-500/10'
                            : 'border-kg-lightBorder bg-white dark:border-kg-darkBorder dark:bg-kg-darkSubtle/40',
                        ].join(' ')}
                      >
                        <div className="min-w-0 flex-1">
                          <div className="flex items-center gap-2">
                            <p className="truncate text-sm font-bold text-slate-900 dark:text-white">
                              {sched.name}
                            </p>
                            {isRunningNow && (
                              <span className="shrink-0 rounded-full bg-indigo-100 px-2 py-0.5 text-[10px] font-bold text-indigo-700 dark:bg-indigo-500/25 dark:text-indigo-200">
                                Đang áp dụng
                              </span>
                            )}
                          </div>
                          <p className="mt-0.5 text-xs font-semibold text-kg-accent tabular-nums dark:text-kg-accentDark">
                            {sched.startTime} – {sched.endTime}
                          </p>
                          <p className="mt-0.5 text-[11px] text-slate-500 dark:text-slate-400">
                            {formatIsoDays(sched.daysOfWeek)}
                          </p>
                        </div>

                        <div className="flex shrink-0 items-center gap-2">
                          <button
                            type="button"
                            role="switch"
                            aria-checked={sched.enabled}
                            disabled={savingSchedule}
                            onClick={() => void handleToggleScheduleItem(sched.id)}
                            className={[
                              'relative inline-flex h-6 w-11 items-center rounded-full transition-colors disabled:opacity-50',
                              sched.enabled
                                ? 'bg-emerald-500'
                                : 'bg-slate-300 dark:bg-slate-600',
                            ].join(' ')}
                          >
                            <span
                              className={[
                                'inline-block h-[18px] w-[18px] transform rounded-full bg-white shadow transition-transform',
                                sched.enabled ? 'translate-x-[22px]' : 'translate-x-1',
                              ].join(' ')}
                            />
                          </button>

                          <button
                            type="button"
                            disabled={savingSchedule}
                            onClick={() => void handleDeleteScheduleItem(sched.id)}
                            aria-label={`Xóa lịch ${sched.name}`}
                            className="flex h-8 w-8 items-center justify-center rounded-xl text-slate-400 transition hover:bg-rose-50 hover:text-rose-600 dark:hover:bg-rose-500/15 dark:hover:text-rose-400"
                          >
                            <Trash2 className="h-4 w-4" />
                          </button>
                        </div>
                      </div>
                    );
                  })}
                </div>
              )}
            </section>

            {/* Per-Device Custom Settings Card */}
            <form
              onSubmit={(e) => void handleSaveDeviceSettings(e)}
              className="space-y-5 rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface"
            >
              <div className="flex items-center justify-between gap-2">
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Cấu hình riêng cho máy này
                  </h2>
                  <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                    Ghi đè giới hạn mặc định của gia đình dành riêng cho {device.deviceName}
                  </p>
                </div>
                {settingsDirty && (
                  <span className="rounded-full bg-amber-50 px-2.5 py-1 text-[11px] font-bold text-amber-700 dark:bg-amber-500/15 dark:text-amber-300">
                    Chưa lưu
                  </span>
                )}
              </div>

              {/* 1. Custom Continuous & Break Session Limits */}
              <div className="space-y-3 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightBg/60 p-4 dark:border-kg-darkBorder/80 dark:bg-kg-darkBg/50">
                <div className="flex items-center justify-between gap-3">
                  <div>
                    <p className="text-sm font-bold text-slate-800 dark:text-slate-100">
                      Giới hạn phiên chơi riêng
                    </p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">
                      Mặc định gia đình: {globalConfig.maxContinuousMinutes}p chơi /{' '}
                      {globalConfig.resetBreakMinutes}p nghỉ
                    </p>
                  </div>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={useCustomSession}
                    onClick={() => {
                      markSettingsDirty();
                      setUseCustomSession((v) => !v);
                    }}
                    className={[
                      'relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition-colors',
                      useCustomSession
                        ? 'bg-kg-accent dark:bg-kg-accentDark'
                        : 'bg-slate-300 dark:bg-slate-600',
                    ].join(' ')}
                  >
                    <span
                      className={[
                        'inline-block h-5 w-5 transform rounded-full bg-white shadow transition-transform',
                        useCustomSession ? 'translate-x-6' : 'translate-x-1',
                      ].join(' ')}
                    />
                  </button>
                </div>

                {useCustomSession && (
                  <div className="grid grid-cols-2 gap-3 pt-1">
                    <div>
                      <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                        Chơi liên tục (phút)
                      </label>
                      <input
                        type="number"
                        min={1}
                        max={1440}
                        value={customMaxStr}
                        onChange={(e) => {
                          markSettingsDirty();
                          setCustomMaxStr(e.target.value);
                        }}
                        className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                      />
                    </div>
                    <div>
                      <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                        Nghỉ để đặt lại (phút)
                      </label>
                      <input
                        type="number"
                        min={1}
                        max={1440}
                        value={customBreakStr}
                        onChange={(e) => {
                          markSettingsDirty();
                          setCustomBreakStr(e.target.value);
                        }}
                        className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                      />
                    </div>
                  </div>
                )}
              </div>

              {/* 2. Daily Quota */}
              <div className="space-y-3 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightBg/60 p-4 dark:border-kg-darkBorder/80 dark:bg-kg-darkBg/50">
                <div className="flex items-center justify-between gap-3">
                  <div>
                    <p className="text-sm font-bold text-slate-800 dark:text-slate-100">
                      Giới hạn tổng thời gian trong ngày
                    </p>
                    <p className="text-xs text-slate-500 dark:text-slate-400">
                      Để trống nếu muốn dùng hạn mức chung (T2–T6:{' '}
                      {globalConfig.weekdayDailyQuotaMinutes}p, T7–CN:{' '}
                      {globalConfig.weekendDailyQuotaMinutes}p)
                    </p>
                  </div>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={dailyQuotaOn}
                    onClick={() => {
                      markSettingsDirty();
                      setDailyQuotaOn((v) => !v);
                    }}
                    className={[
                      'relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition-colors',
                      dailyQuotaOn
                        ? 'bg-kg-accent dark:bg-kg-accentDark'
                        : 'bg-slate-300 dark:bg-slate-600',
                    ].join(' ')}
                  >
                    <span
                      className={[
                        'inline-block h-5 w-5 transform rounded-full bg-white shadow transition-transform',
                        dailyQuotaOn ? 'translate-x-6' : 'translate-x-1',
                      ].join(' ')}
                    />
                  </button>
                </div>

                {dailyQuotaOn && (
                  <div className="grid grid-cols-2 gap-3 pt-1">
                    <div>
                      <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                        Ngày thường T2–T6 (phút)
                      </label>
                      <input
                        type="number"
                        min={0}
                        max={1440}
                        placeholder={`Mặc định ${globalConfig.weekdayDailyQuotaMinutes}`}
                        value={weekdayQuotaStr}
                        onChange={(e) => {
                          markSettingsDirty();
                          setWeekdayQuotaStr(e.target.value);
                        }}
                        className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                      />
                    </div>
                    <div>
                      <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                        Cuối tuần T7–CN (phút)
                      </label>
                      <input
                        type="number"
                        min={0}
                        max={1440}
                        placeholder={`Mặc định ${globalConfig.weekendDailyQuotaMinutes}`}
                        value={weekendQuotaStr}
                        onChange={(e) => {
                          markSettingsDirty();
                          setWeekendQuotaStr(e.target.value);
                        }}
                        className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                      />
                    </div>
                  </div>
                )}
              </div>

              {/* 3. Curfew Settings */}
              <div className="space-y-3 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightBg/60 p-4 dark:border-kg-darkBorder/80 dark:bg-kg-darkBg/50">
                <div className="flex items-center justify-between gap-3">
                  <div className="flex items-center gap-2.5">
                    <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl bg-indigo-50 text-kg-accent dark:bg-indigo-500/15 dark:text-kg-accentDark">
                      <Moon className="h-[18px] w-[18px]" />
                    </div>
                    <div>
                      <p className="text-sm font-bold text-slate-800 dark:text-slate-100">
                        Giờ giới nghiêm đi ngủ (Curfew)
                      </p>
                      <p className="text-xs text-slate-500 dark:text-slate-400">
                        Tự động khóa hoặc tắt máy vào ban đêm
                      </p>
                    </div>
                  </div>
                  <button
                    type="button"
                    role="switch"
                    aria-checked={curfewOn}
                    onClick={() => {
                      markSettingsDirty();
                      setCurfewOn((v) => !v);
                    }}
                    className={[
                      'relative inline-flex h-7 w-12 shrink-0 items-center rounded-full transition-colors',
                      curfewOn
                        ? 'bg-kg-accent dark:bg-kg-accentDark'
                        : 'bg-slate-300 dark:bg-slate-600',
                    ].join(' ')}
                  >
                    <span
                      className={[
                        'inline-block h-5 w-5 transform rounded-full bg-white shadow transition-transform',
                        curfewOn ? 'translate-x-6' : 'translate-x-1',
                      ].join(' ')}
                    />
                  </button>
                </div>

                {curfewOn && (
                  <div className="space-y-3.5 pt-1">
                    <div>
                      <p className="text-xs font-bold text-slate-700 dark:text-slate-200">
                        Ngày thường (T2 – T6)
                      </p>
                      <div className="mt-1.5 grid grid-cols-2 gap-3">
                        <div>
                          <label className="block text-[11px] font-medium text-slate-500 dark:text-slate-400">
                            Từ giờ
                          </label>
                          <input
                            type="time"
                            value={curfewStart}
                            onChange={(e) => {
                              markSettingsDirty();
                              setCurfewStart(e.target.value);
                            }}
                            className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                          />
                        </div>
                        <div>
                          <label className="block text-[11px] font-medium text-slate-500 dark:text-slate-400">
                            Đến sáng
                          </label>
                          <input
                            type="time"
                            value={curfewEnd}
                            onChange={(e) => {
                              markSettingsDirty();
                              setCurfewEnd(e.target.value);
                            }}
                            className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                          />
                        </div>
                      </div>
                    </div>

                    {/* Optional Separate Weekend Curfew */}
                    <div className="border-t border-kg-lightBorder/80 pt-3 dark:border-kg-darkBorder/80">
                      <label className="flex cursor-pointer items-center gap-2.5 text-xs font-semibold text-slate-700 dark:text-slate-200">
                        <input
                          type="checkbox"
                          checked={useWeekendCurfew}
                          onChange={(e) => {
                            markSettingsDirty();
                            setUseWeekendCurfew(e.target.checked);
                          }}
                          className="h-[18px] w-[18px] rounded border-slate-300 text-base text-kg-accent focus:ring-kg-accent"
                        />
                        <span>Đặt khung giờ giới nghiêm riêng cho cuối tuần (T7 – CN)</span>
                      </label>

                      {useWeekendCurfew && (
                        <div className="mt-2.5 grid grid-cols-2 gap-3">
                          <div>
                            <label className="block text-[11px] font-medium text-slate-500 dark:text-slate-400">
                              Từ giờ (T7–CN)
                            </label>
                            <input
                              type="time"
                              value={weekendCurfewStart}
                              onChange={(e) => {
                                markSettingsDirty();
                                setWeekendCurfewStart(e.target.value);
                              }}
                              className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                            />
                          </div>
                          <div>
                            <label className="block text-[11px] font-medium text-slate-500 dark:text-slate-400">
                              Đến sáng (T7–CN)
                            </label>
                            <input
                              type="time"
                              value={weekendCurfewEnd}
                              onChange={(e) => {
                                markSettingsDirty();
                                setWeekendCurfewEnd(e.target.value);
                              }}
                              className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-white px-3 py-2 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white"
                            />
                          </div>
                        </div>
                      )}
                    </div>

                    {/* Action Selector */}
                    <div className="border-t border-kg-lightBorder/80 pt-3 dark:border-kg-darkBorder/80">
                      <p className="text-xs font-bold text-slate-700 dark:text-slate-200">
                        Hành động khi đến giờ giới nghiêm
                      </p>
                      <div className="mt-2 grid grid-cols-2 gap-2.5">
                        <button
                          type="button"
                          onClick={() => {
                            markSettingsDirty();
                            setCurfewAction('LOCK_SCREEN');
                          }}
                          className={[
                            'flex items-center justify-center gap-2 rounded-xl border px-3 py-2.5 text-xs font-bold transition',
                            curfewAction === 'LOCK_SCREEN'
                              ? 'border-kg-accent bg-indigo-50 text-kg-accent dark:border-kg-accentDark dark:bg-indigo-500/20 dark:text-indigo-200'
                              : 'border-kg-lightBorder bg-white text-slate-600 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-slate-300',
                          ].join(' ')}
                        >
                          <Lock className="h-4 w-4" />
                          <span>Khóa màn hình</span>
                        </button>
                        <button
                          type="button"
                          onClick={() => {
                            markSettingsDirty();
                            setCurfewAction('SHUTDOWN');
                          }}
                          className={[
                            'flex items-center justify-center gap-2 rounded-xl border px-3 py-2.5 text-xs font-bold transition',
                            curfewAction === 'SHUTDOWN'
                              ? 'border-rose-500 bg-rose-50 text-rose-600 dark:border-rose-400 dark:bg-rose-500/20 dark:text-rose-200'
                              : 'border-kg-lightBorder bg-white text-slate-600 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-slate-300',
                          ].join(' ')}
                        >
                          <Power className="h-4 w-4" />
                          <span>Tắt máy tính</span>
                        </button>
                      </div>
                    </div>
                  </div>
                )}
              </div>

              <button
                type="submit"
                disabled={savingSettings}
                className="flex w-full items-center justify-center gap-2 rounded-2xl bg-kg-accent py-3.5 text-sm font-bold text-white shadow-md shadow-indigo-500/20 transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
              >
                <Save className="h-[18px] w-[18px]" />
                <span>{savingSettings ? 'Đang lưu...' : 'Lưu cấu hình riêng'}</span>
              </button>
            </form>

            {/* Per-App Daily Limits Card */}
            <section className="space-y-4 rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
              <div className="flex items-start gap-3">
                <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-violet-50 text-violet-600 dark:bg-violet-500/15 dark:text-violet-300">
                  <Hourglass className="h-5 w-5" />
                </div>
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Hạn mức riêng từng ứng dụng
                  </h2>
                  <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                    Giới hạn số phút chơi mỗi ngày riêng cho từng game/ứng dụng (VD: robloxplayerbeta: 30p)
                  </p>
                </div>
              </div>

              {/* Configured Per-App Limits List */}
              {Object.keys(device.perAppLimits).length === 0 ? (
                <div className="rounded-2xl border border-dashed border-kg-lightBorder bg-kg-lightBg/60 px-4 py-5 text-center text-xs text-slate-500 dark:border-kg-darkBorder dark:bg-kg-darkBg/40 dark:text-slate-400">
                  Chưa có hạn mức riêng cho ứng dụng nào. Chọn nhanh ứng dụng bé dùng hôm nay hoặc
                  nhập tên tiến trình bên dưới.
                </div>
              ) : (
                <div className="space-y-2.5">
                  {Object.entries(device.perAppLimits)
                    .sort(([a], [b]) => a.localeCompare(b))
                    .map(([appKey, limitMinutes]) => {
                      // Sum matching dailyAppUsage entries (case-insensitive, stripping .exe)
                      let usedSeconds = 0;
                      for (const [usageKey, sec] of Object.entries(device.dailyAppUsage)) {
                        if (normalizeAppProcessName(usageKey) === appKey) {
                          usedSeconds += sec;
                        }
                      }
                      const limitSec = Math.max(60, limitMinutes * 60);
                      const pct = Math.min(100, Math.round((usedSeconds / limitSec) * 100));
                      const exceeded = usedSeconds >= limitSec;
                      return (
                        <div
                          key={appKey}
                          className="rounded-2xl border border-kg-lightBorder bg-kg-lightBg/60 p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/40"
                        >
                          <div className="flex items-center justify-between gap-2">
                            <div className="min-w-0">
                              <p className="truncate font-mono text-sm font-bold text-slate-900 dark:text-white">
                                {appKey}
                              </p>
                              <p className="text-xs text-slate-500 tabular-nums dark:text-slate-400">
                                Đã dùng hôm nay: {formatDuration(usedSeconds)} / {limitMinutes} phút
                              </p>
                            </div>
                            <button
                              type="button"
                              disabled={savingPerApp}
                              onClick={() => void handleRemovePerAppLimit(appKey)}
                              aria-label={`Xóa hạn mức ${appKey}`}
                              className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl text-slate-400 transition hover:bg-rose-50 hover:text-rose-600 disabled:opacity-50 dark:hover:bg-rose-500/15 dark:hover:text-rose-400"
                            >
                              <Trash2 className="h-4 w-4" />
                            </button>
                          </div>
                          <div className="mt-2 h-2 w-full overflow-hidden rounded-full bg-slate-200 dark:bg-slate-700">
                            <div
                              className={`h-full rounded-full transition-all duration-500 ${
                                exceeded
                                  ? 'bg-rose-500'
                                  : pct >= 80
                                    ? 'bg-amber-500'
                                    : 'bg-violet-600 dark:bg-violet-400'
                              }`}
                              style={{ width: `${Math.max(pct, usedSeconds > 0 ? 4 : 0)}%` }}
                            />
                          </div>
                        </div>
                      );
                    })}
                </div>
              )}

              {/* Quick pick from today's apps */}
              {Object.keys(device.dailyAppUsage).length > 0 && (
                <div>
                  <p className="mb-1.5 text-xs font-semibold text-slate-600 dark:text-slate-300">
                    Chọn nhanh ứng dụng bé dùng hôm nay:
                  </p>
                  <div className="flex flex-wrap gap-1.5">
                    {Object.entries(device.dailyAppUsage)
                      .sort((a, b) => b[1] - a[1])
                      .slice(0, 8)
                      .map(([appName]) => {
                        const norm = normalizeAppProcessName(appName);
                        if (!norm) return null;
                        return (
                          <button
                            key={appName}
                            type="button"
                            onClick={() => setPerAppNameDraft(norm)}
                            className="rounded-full border border-kg-lightBorder bg-kg-lightSubtle px-2.5 py-1 text-xs font-semibold text-slate-700 transition hover:border-violet-400 hover:bg-violet-50 hover:text-violet-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
                          >
                            {appName}
                          </button>
                        );
                      })}
                  </div>
                </div>
              )}

              {/* Add / Update Per-App Limit Form */}
              <form
                onSubmit={(e) => void handleSavePerAppLimit(e)}
                className="space-y-2.5 border-t border-kg-lightBorder pt-3.5 dark:border-kg-darkBorder"
              >
                <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-[1.5fr_1fr]">
                  <div>
                    <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                      Tên ứng dụng / tiến trình
                    </label>
                    <input
                      type="text"
                      value={perAppNameDraft}
                      onChange={(e) => setPerAppNameDraft(e.target.value)}
                      placeholder="VD: robloxplayerbeta, chrome"
                      className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2 text-base text-slate-900 placeholder:text-slate-400 focus:border-violet-500 focus:outline-none dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                    />
                  </div>
                  <div>
                    <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                      Giới hạn (phút/ngày)
                    </label>
                    <input
                      type="number"
                      inputMode="numeric"
                      min={1}
                      max={1440}
                      value={perAppLimitMinutesDraft}
                      onChange={(e) => setPerAppLimitMinutesDraft(e.target.value)}
                      className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2 text-base font-semibold tabular-nums text-slate-900 focus:border-violet-500 focus:outline-none dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                    />
                  </div>
                </div>
                <button
                  type="submit"
                  disabled={savingPerApp || !perAppNameDraft.trim()}
                  className="flex w-full items-center justify-center gap-1.5 rounded-xl bg-violet-600 py-2.5 text-sm font-bold text-white shadow-sm transition hover:bg-violet-700 disabled:opacity-50"
                >
                  <Plus className="h-4 w-4" />
                  <span>{savingPerApp ? 'Đang lưu...' : 'Lưu hạn mức ứng dụng'}</span>
                </button>
              </form>
            </section>
          </>
        )}
      </main>

      {/* ==================== SHARED COMMAND MODALS ==================== */}
      {showGrantModal && (
        <GrantTimeModal
          device={device}
          onClose={() => setShowGrantModal(false)}
          onSuccess={(msg) => {
            setShowGrantModal(false);
            onShowToast(msg);
          }}
        />
      )}

      {showDenyModal && (
        <DenyTimeModal
          device={device}
          onClose={() => setShowDenyModal(false)}
          onSuccess={(msg) => {
            setShowDenyModal(false);
            onShowToast(msg);
          }}
        />
      )}

      {showMessageModal && (
        <SendMessageModal
          device={device}
          onClose={() => setShowMessageModal(false)}
          onSuccess={(msg) => {
            setShowMessageModal(false);
            onShowToast(msg);
          }}
        />
      )}

      {showShutdownModal && (
        <ShutdownModal
          device={device}
          pendingDeadlineMs={shutdownTargetMs}
          onClose={() => setShowShutdownModal(false)}
          onScheduled={(delaySeconds, msg) => {
            const deadline = Date.now() + Math.max(1, delaySeconds) * 1000;
            shutdownRegistry.set(device.deviceId, deadline);
            setShutdownTargetMs(deadline);
            setShowShutdownModal(false);
            onShowToast(msg);
          }}
          onCancelled={(msg) => {
            setShutdownTargetMs(null);
            setShowShutdownModal(false);
            onShowToast(msg);
          }}
        />
      )}

      {showRenameModal && (
        <RenameDeviceModal
          device={device}
          onClose={() => setShowRenameModal(false)}
          onSuccess={(msg) => {
            setShowRenameModal(false);
            onShowToast(msg);
          }}
        />
      )}

      {/* ==================== RESET TIMER CONFIRM SHEET ==================== */}
      {showResetConfirm && (
        <div
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => setShowResetConfirm(false)}
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-t-3xl bg-white p-5 pb-safe shadow-2xl sm:rounded-3xl dark:bg-kg-darkSurface"
          >
            <div className="flex items-center justify-between">
              <h3 className="text-base font-bold text-slate-900 dark:text-white">
                Đặt lại bộ đếm phiên?
              </h3>
              <button
                type="button"
                onClick={() => setShowResetConfirm(false)}
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mt-2 text-sm text-slate-600 dark:text-slate-300">
              Bộ đếm thời gian phiên hiện tại trên <strong>{device.deviceName}</strong> sẽ
              được đưa về 0 phút (không xóa thống kê tổng trong ngày).
            </p>
            <div className="mt-5 flex gap-2.5">
              <button
                type="button"
                onClick={() => setShowResetConfirm(false)}
                className="flex-1 rounded-2xl border border-kg-lightBorder py-3 text-sm font-bold text-slate-700 hover:bg-kg-lightSubtle dark:border-kg-darkBorder dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={busyAction}
                onClick={() => void handleResetTimer()}
                className="flex-1 rounded-2xl bg-kg-accent py-3 text-sm font-bold text-white hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
              >
                {busyAction ? 'Đang gửi...' : 'Đặt lại ngay'}
              </button>
            </div>
          </div>
        </div>
      )}

      {/* ==================== FOCUS MODE PICKER SHEET ==================== */}
      {showFocusPicker && (
        <div
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => setShowFocusPicker(false)}
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-t-3xl bg-white p-5 pb-safe shadow-2xl sm:rounded-3xl dark:bg-kg-darkSurface"
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2">
                <BookOpen className="h-5 w-5 text-kg-accent dark:text-kg-accentDark" />
                <h3 className="text-base font-bold text-slate-900 dark:text-white">
                  Bật Giờ học bài
                </h3>
              </div>
              <button
                type="button"
                onClick={() => setShowFocusPicker(false)}
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mt-1.5 text-xs text-slate-500 dark:text-slate-400">
              Chọn thời lượng chặn trò chơi và web giải trí ngay lập tức trên máy bé.
            </p>
            <div className="mt-4 grid grid-cols-2 gap-2.5">
              {[30, 45, 60, 90].map((mins) => (
                <button
                  key={mins}
                  type="button"
                  disabled={busyAction}
                  onClick={() => void handleSelectFocusDuration(mins)}
                  className="rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3.5 text-sm font-bold text-slate-800 tabular-nums transition hover:border-kg-accent hover:bg-indigo-50 hover:text-kg-accent disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-white dark:hover:border-kg-accentDark dark:hover:bg-indigo-500/20"
                >
                  {mins} phút
                </button>
              ))}
            </div>
            {focusActive && (
              <button
                type="button"
                disabled={busyAction}
                onClick={() => void handleSelectFocusDuration(null)}
                className="mt-3 w-full rounded-2xl border border-rose-300 bg-rose-50 py-3 text-sm font-bold text-rose-600 transition hover:bg-rose-100 disabled:opacity-50 dark:border-rose-500/40 dark:bg-rose-500/15 dark:text-rose-300"
              >
                Kết thúc ngay
              </button>
            )}
          </div>
        </div>
      )}

      {/* ==================== PARENT MODE PICKER SHEET ==================== */}
      {showParentPicker && (
        <div
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => setShowParentPicker(false)}
        >
          <div
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md rounded-t-3xl bg-white p-5 pb-safe shadow-2xl sm:rounded-3xl dark:bg-kg-darkSurface"
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2">
                <UserCheck className="h-5 w-5 text-violet-600 dark:text-violet-400" />
                <h3 className="text-base font-bold text-slate-900 dark:text-white">
                  Chế độ Bố/mẹ dùng máy
                </h3>
              </div>
              <button
                type="button"
                onClick={() => setShowParentPicker(false)}
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>
            <p className="mt-1.5 text-xs text-slate-500 dark:text-slate-400">
              Tạm dừng đếm thời gian và cảnh báo khi phụ huynh cần mượn máy làm việc.
            </p>
            <div className="mt-4 grid grid-cols-3 gap-2.5">
              {[30, 60, 120].map((mins) => (
                <button
                  key={mins}
                  type="button"
                  disabled={busyAction}
                  onClick={() => void handleSelectParentDuration(mins)}
                  className="rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3.5 text-sm font-bold text-slate-800 tabular-nums transition hover:border-violet-400 hover:bg-violet-50 hover:text-violet-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-white dark:hover:border-violet-400 dark:hover:bg-violet-500/20"
                >
                  {mins} phút
                </button>
              ))}
            </div>
            {parentActive && (
              <button
                type="button"
                disabled={busyAction}
                onClick={() => void handleSelectParentDuration(null)}
                className="mt-3 w-full rounded-2xl border border-rose-300 bg-rose-50 py-3 text-sm font-bold text-rose-600 transition hover:bg-rose-100 disabled:opacity-50 dark:border-rose-500/40 dark:bg-rose-500/15 dark:text-rose-300"
              >
                Tắt ngay
              </button>
            )}
          </div>
        </div>
      )}

      {/* ==================== REWARD BANK CUSTOM ADJUST MODAL ==================== */}
      {showRewardModal && (
        <div
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => setShowRewardModal(false)}
        >
          <form
            onSubmit={(e) => void handleSubmitCustomReward(e)}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md space-y-4 rounded-t-3xl bg-white p-5 pb-safe shadow-2xl sm:rounded-3xl dark:bg-kg-darkSurface"
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Award className="h-5 w-5 text-amber-500" />
                <h3 className="text-base font-bold text-slate-900 dark:text-white">
                  Điều chỉnh Ngân hàng phút thưởng
                </h3>
              </div>
              <button
                type="button"
                onClick={() => setShowRewardModal(false)}
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="grid grid-cols-2 gap-2 rounded-2xl bg-kg-lightSubtle p-1 dark:bg-kg-darkSubtle">
              <button
                type="button"
                onClick={() => setRewardMode('add')}
                className={[
                  'rounded-xl py-2.5 text-xs font-bold transition',
                  rewardMode === 'add'
                    ? 'bg-emerald-500 text-white shadow-sm'
                    : 'text-slate-600 dark:text-slate-300',
                ].join(' ')}
              >
                + Cộng thưởng
              </button>
              <button
                type="button"
                onClick={() => setRewardMode('subtract')}
                className={[
                  'rounded-xl py-2.5 text-xs font-bold transition',
                  rewardMode === 'subtract'
                    ? 'bg-rose-500 text-white shadow-sm'
                    : 'text-slate-600 dark:text-slate-300',
                ].join(' ')}
              >
                - Trừ bớt
              </button>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                Số phút (Số dư hiện tại: {device.rewardBankMinutes}p)
              </label>
              <input
                type="number"
                min={1}
                max={600}
                required
                value={rewardAmount}
                onChange={(e) => setRewardAmount(e.target.value)}
                className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-base font-bold text-slate-900 tabular-nums outline-none focus:border-amber-500 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
              />
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                Lý do (tùy chọn)
              </label>
              <input
                type="text"
                placeholder={
                  rewardMode === 'add'
                    ? 'VD: Đạt điểm 10 bài kiểm tra'
                    : 'VD: Chưa dọn phòng đúng giờ'
                }
                value={rewardReason}
                onChange={(e) => setRewardReason(e.target.value)}
                className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-base text-slate-900 outline-none focus:border-amber-500 dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
              />
            </div>

            <button
              type="submit"
              disabled={busyAction}
              className={[
                'w-full rounded-2xl py-3.5 text-sm font-bold text-white shadow-md transition disabled:opacity-50',
                rewardMode === 'add'
                  ? 'bg-amber-500 hover:bg-amber-600'
                  : 'bg-rose-500 hover:bg-rose-600',
              ].join(' ')}
            >
              {busyAction
                ? 'Đang cập nhật...'
                : rewardMode === 'add'
                  ? 'Xác nhận thưởng phút'
                  : 'Xác nhận trừ phút'}
            </button>
          </form>
        </div>
      )}

      {/* ==================== ADD FOCUS SCHEDULE MODAL ==================== */}
      {showAddScheduleModal && (
        <div
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => setShowAddScheduleModal(false)}
        >
          <form
            onSubmit={(e) => void handleAddFocusSchedule(e)}
            onClick={(e) => e.stopPropagation()}
            className="w-full max-w-md space-y-4 rounded-t-3xl bg-white p-5 pb-safe shadow-2xl sm:rounded-3xl dark:bg-kg-darkSurface"
          >
            <div className="flex items-center justify-between">
              <h3 className="text-base font-bold text-slate-900 dark:text-white">
                Thêm lịch Giờ học bài
              </h3>
              <button
                type="button"
                onClick={() => setShowAddScheduleModal(false)}
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div>
              <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                Tên lịch học
              </label>
              <input
                type="text"
                required
                value={schedName}
                onChange={(e) => setSchedName(e.target.value)}
                placeholder="VD: Giờ học bài buổi tối"
                className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-base text-slate-900 outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
              />
            </div>

            <div>
              <div className="flex items-center justify-between">
                <label className="text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Các ngày lặp lại
                </label>
                <div className="flex gap-1.5 text-[11px] font-semibold">
                  <button
                    type="button"
                    onClick={() => setSchedDays([1, 2, 3, 4, 5])}
                    className="text-kg-accent hover:underline dark:text-kg-accentDark"
                  >
                    T2–T6
                  </button>
                  <span className="text-slate-300 dark:text-slate-600">|</span>
                  <button
                    type="button"
                    onClick={() => setSchedDays([1, 2, 3, 4, 5, 6, 7])}
                    className="text-kg-accent hover:underline dark:text-kg-accentDark"
                  >
                    Cả tuần
                  </button>
                </div>
              </div>
              <div className="mt-2 grid grid-cols-7 gap-1.5">
                {ISO_DAYS.map(({ day, label }) => {
                  const selected = schedDays.includes(day);
                  return (
                    <button
                      key={day}
                      type="button"
                      onClick={() =>
                        setSchedDays((prev) =>
                          prev.includes(day)
                            ? prev.filter((d) => d !== day)
                            : [...prev, day].sort((a, b) => a - b),
                        )
                      }
                      className={[
                        'rounded-xl py-2.5 text-xs font-bold transition',
                        selected
                          ? 'bg-kg-accent text-white shadow-sm dark:bg-kg-accentDark'
                          : 'border border-kg-lightBorder bg-kg-lightBg text-slate-600 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300',
                      ].join(' ')}
                    >
                      {label}
                    </button>
                  );
                })}
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Bắt đầu
                </label>
                <input
                  type="time"
                  required
                  value={schedStart}
                  onChange={(e) => setSchedStart(e.target.value)}
                  className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                />
              </div>
              <div>
                <label className="block text-xs font-semibold text-slate-600 dark:text-slate-300">
                  Kết thúc
                </label>
                <input
                  type="time"
                  required
                  value={schedEnd}
                  onChange={(e) => setSchedEnd(e.target.value)}
                  className="mt-1 w-full rounded-xl border border-kg-lightBorder bg-kg-lightBg px-3 py-2.5 text-base font-semibold text-slate-900 tabular-nums outline-none focus:border-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                />
              </div>
            </div>

            <button
              type="submit"
              disabled={savingSchedule}
              className="w-full rounded-2xl bg-kg-accent py-3.5 text-sm font-bold text-white shadow-md transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
            >
              {savingSchedule ? 'Đang lưu...' : 'Lưu lịch học'}
            </button>
          </form>
        </div>
      )}
    </div>
  );
}
