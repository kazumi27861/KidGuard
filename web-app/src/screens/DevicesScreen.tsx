import { useEffect, useMemo, useState } from 'react';
import {
  AlertTriangle,
  BookOpen,
  Check,
  Clock,
  FileWarning,
  Gamepad2,
  Globe,
  GraduationCap,
  KeyRound,
  Lock,
  MessageSquare,
  Monitor,
  MoreVertical,
  Pencil,
  PlayCircle,
  Power,
  Shield,
  ShieldCheck,
  Trash2,
  Unlock,
  UserCheck,
  Wifi,
  WifiOff,
  X,
} from 'lucide-react';

import {
  DeleteDevicesModal,
  DenyTimeModal,
  GrantTimeModal,
  PauseInternetModal,
  RenameDeviceModal,
  SendMessageModal,
  ShutdownModal,
} from '../components/DeviceCommandModals';
import { TotpCodeModal } from '../components/TotpCodeModal';
import { firestoreService } from '../services/firestoreService';
import { preferencesService } from '../services/preferencesService';
import { shutdownRegistry } from '../services/shutdownRegistry';
import type {
  ApprovalDecision,
  ApprovalRequest,
  BlockedLog,
  DeviceStatus,
  GlobalConfig,
} from '../types/models';
import {
  computeDeviceProgress,
  effectiveMaxContinuousMinutes,
  effectiveResetBreakMinutes,
  formatDuration,
  formatHoursMinutes,
  isEffectivelyOnline,
  isExamModeActive,
  isInFocusMode,
  isInParentMode,
  isInternetPaused,
  isSecurityAlertLog,
  limitSeconds,
  toLocalDateKey,
} from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface DevicesScreenProps {
  devices: DeviceStatus[];
  globalConfig: GlobalConfig;
  blockedLogs: BlockedLog[];
  onOpenDetail: (deviceId: string) => void;
  onShowToast: (msg: string) => void;
}

type AppCategory = 'video' | 'browser' | 'game' | 'other';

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

function formatHoursMinutesCompact(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const hours = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  return `${hours}g ${mins}p`;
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

function renderAppBadge(category: AppCategory) {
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

export function DevicesScreen({
  devices,
  globalConfig,
  blockedLogs,
  onOpenDetail,
  onShowToast,
}: DevicesScreenProps) {
  const [now, setNow] = useState<Date>(() => new Date());
  const [appMenuOpen, setAppMenuOpen] = useState(false);
  const [cardMenuDeviceId, setCardMenuDeviceId] = useState<string | null>(null);
  const [selectionMode, setSelectionMode] = useState(false);
  const [selectedIds, setSelectedIds] = useState<Set<string>>(() => new Set());
  const [pendingShutdowns, setPendingShutdowns] = useState<Record<string, number>>(() =>
    shutdownRegistry.listActive(),
  );
  const [busyDeviceIds, setBusyDeviceIds] = useState<Set<string>>(() => new Set());
  const [busyApprovalIds, setBusyApprovalIds] = useState<Set<string>>(() => new Set());

  // Modals
  const [grantDevice, setGrantDevice] = useState<DeviceStatus | null>(null);
  const [denyDevice, setDenyDevice] = useState<DeviceStatus | null>(null);
  const [messageDevice, setMessageDevice] = useState<DeviceStatus | null>(null);
  const [shutdownDevice, setShutdownDevice] = useState<DeviceStatus | null>(null);
  const [pauseNetDevice, setPauseNetDevice] = useState<DeviceStatus | null>(null);
  const [renameDevice, setRenameDevice] = useState<DeviceStatus | null>(null);
  const [deleteTargets, setDeleteTargets] = useState<DeviceStatus[] | null>(null);
  const [showTotpModal, setShowTotpModal] = useState(false);

  // Live 1-second ticker for online status & persisted shutdown countdowns
  useEffect(() => {
    const syncShutdowns = (nowMs: number) => {
      const active = shutdownRegistry.pruneExpired(nowMs);
      setPendingShutdowns((prev) => {
        const prevKeys = Object.keys(prev);
        const nextKeys = Object.keys(active);
        if (
          prevKeys.length === nextKeys.length &&
          prevKeys.every((k) => prev[k] === active[k])
        ) {
          return prev;
        }
        return active;
      });
    };

    const timer = window.setInterval(() => {
      const current = new Date();
      setNow(current);
      syncShutdowns(current.getTime());
    }, 1000);
    return () => window.clearInterval(timer);
  }, []);

  // Keep selectedIds pruned if devices list shrinks
  useEffect(() => {
    if (!selectionMode) return;
    const validIds = new Set(devices.map((d) => d.deviceId));
    setSelectedIds((prev) => {
      let changed = false;
      const next = new Set<string>();
      for (const id of prev) {
        if (validIds.has(id)) {
          next.add(id);
        } else {
          changed = true;
        }
      }
      return changed ? next : prev;
    });
  }, [devices, selectionMode]);

  const sortedDevices = useMemo(() => {
    return [...devices].sort((a, b) => {
      const aOnline = isEffectivelyOnline(a, now);
      const bOnline = isEffectivelyOnline(b, now);
      if (aOnline !== bOnline) return aOnline ? -1 : 1;
      const aTime = a.lastHeartbeat?.getTime() ?? 0;
      const bTime = b.lastHeartbeat?.getTime() ?? 0;
      if (aTime !== bTime) return bTime - aTime;
      return a.deviceName.localeCompare(b.deviceName, 'vi');
    });
  }, [devices, now]);

  const todayKey = useMemo(() => toLocalDateKey(now), [now]);

  const heroStats = useMemo(() => {
    let onlineCount = 0;
    let totalEntertainmentSeconds = 0;
    for (const d of devices) {
      const online = isEffectivelyOnline(d, now);
      if (online) onlineCount += 1;
      if (d.dailyDate === todayKey) {
        totalEntertainmentSeconds += Math.max(0, d.dailyTotalActiveSeconds);
      } else if (online) {
        totalEntertainmentSeconds += Math.max(0, d.activeSeconds);
      }
    }

    let blockedTodayCount = 0;
    for (const log of blockedLogs) {
      if (!log.timestamp) continue;
      if (isSecurityAlertLog(log)) continue;
      if (toLocalDateKey(log.timestamp) === todayKey) {
        blockedTodayCount += 1;
      }
    }

    return {
      onlineCount,
      totalCount: devices.length,
      blockedTodayCount,
      totalEntertainmentSeconds,
    };
  }, [devices, blockedLogs, now, todayKey]);

  const offlineDevices = useMemo(
    () => sortedDevices.filter((d) => !isEffectivelyOnline(d, now)),
    [sortedDevices, now],
  );

  const setDeviceBusy = (deviceId: string, busy: boolean) => {
    setBusyDeviceIds((prev) => {
      const next = new Set(prev);
      if (busy) next.add(deviceId);
      else next.delete(deviceId);
      return next;
    });
  };

  const handleOpenDeleteAllOffline = () => {
    setAppMenuOpen(false);
    if (offlineDevices.length === 0) {
      onShowToast('Không có máy cũ ngoại tuyến nào để xóa.');
      return;
    }
    setDeleteTargets(offlineDevices);
  };

  const handleEnterMultiSelect = () => {
    setAppMenuOpen(false);
    setCardMenuDeviceId(null);
    setSelectionMode(true);
    setSelectedIds(new Set(offlineDevices.map((d) => d.deviceId)));
  };

  const handleExitMultiSelect = () => {
    setSelectionMode(false);
    setSelectedIds(new Set());
  };

  const handleSelectOfflineInBatch = () => {
    if (offlineDevices.length === 0) {
      onShowToast('Hiện không có máy nào đang ngoại tuyến.');
      return;
    }
    setSelectedIds(new Set(offlineDevices.map((d) => d.deviceId)));
  };

  const toggleSelectDevice = (deviceId: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(deviceId)) next.delete(deviceId);
      else next.add(deviceId);
      return next;
    });
  };

  const handleBatchDeleteClick = () => {
    const targets = devices.filter((d) => selectedIds.has(d.deviceId));
    if (targets.length === 0) return;
    setDeleteTargets(targets);
  };

  const handleToggleLock = async (device: DeviceStatus) => {
    if (busyDeviceIds.has(device.deviceId)) return;
    setDeviceBusy(device.deviceId, true);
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
      onShowToast(
        nextLock
          ? `Đã gửi lệnh khóa máy tới ${device.deviceName}`
          : `Đã gửi lệnh mở khóa tới ${device.deviceName}`,
      );
    } catch (err) {
      onShowToast(
        err instanceof Error ? err.message : 'Không thể gửi lệnh khóa/mở khóa thiết bị.',
      );
    } finally {
      setDeviceBusy(device.deviceId, false);
    }
  };

  const handleCancelShutdown = async (device: DeviceStatus) => {
    if (busyDeviceIds.has(device.deviceId)) return;
    setDeviceBusy(device.deviceId, true);
    try {
      const actedBy = preferencesService.getParentRole();
      const clock = formatClockHHmm(new Date());
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'CANCEL_SHUTDOWN',
        lastActionSummary: `${actedBy} vừa hủy lệnh tắt máy lúc ${clock}`,
      });
      shutdownRegistry.clear(device.deviceId);
      setPendingShutdowns(shutdownRegistry.listActive());
      onShowToast(`Đã hủy lệnh tắt máy cho ${device.deviceName}`);
    } catch (err) {
      onShowToast(err instanceof Error ? err.message : 'Không thể hủy lệnh tắt máy.');
    } finally {
      setDeviceBusy(device.deviceId, false);
    }
  };

  const handleResolveApproval = async (
    device: DeviceStatus,
    request: ApprovalRequest,
    decision: ApprovalDecision,
  ) => {
    if (busyApprovalIds.has(request.requestId)) return;
    setBusyApprovalIds((prev) => {
      const next = new Set(prev);
      next.add(request.requestId);
      return next;
    });
    try {
      await firestoreService.resolveApprovalRequest({ device, request, decision });
      const label =
        decision === 'APPROVED_ALWAYS'
          ? request.type === 'WEB_DOMAIN'
            ? `Đã cho phép trang "${request.target}".`
            : `Đã luôn cho phép tệp "${request.target}".`
          : decision === 'APPROVED_ONCE'
            ? `Đã cho phép 1 lần "${request.target}".`
            : `Đã từ chối yêu cầu "${request.target}".`;
      onShowToast(label);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể xử lý yêu cầu xin phép.'));
    } finally {
      setBusyApprovalIds((prev) => {
        const next = new Set(prev);
        next.delete(request.requestId);
        return next;
      });
    }
  };

  return (
    <div
      className="min-h-screen bg-kg-lightBg pb-28 text-slate-900 dark:bg-kg-darkBg dark:text-slate-100"
      onClick={() => {
        if (appMenuOpen) setAppMenuOpen(false);
        if (cardMenuDeviceId) setCardMenuDeviceId(null);
      }}
    >
      {/* Top Sticky AppBar */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder/80 bg-white/85 pt-safe backdrop-blur-lg dark:border-kg-darkBorder/80 dark:bg-kg-darkSurface/85">
        {selectionMode ? (
          <div className="mx-auto flex h-16 max-w-2xl items-center justify-between gap-2 px-4">
            <div className="flex min-w-0 items-center gap-2.5">
              <button
                type="button"
                onClick={handleExitMultiSelect}
                aria-label="Thoát chế độ chọn"
                className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl text-slate-600 transition hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
              <span className="truncate text-base font-bold tabular-nums">
                Đã chọn {selectedIds.size} máy
              </span>
            </div>

            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={handleSelectOfflineInBatch}
                className="rounded-xl border border-kg-lightBorder bg-kg-lightSubtle px-3 py-2 text-xs font-semibold text-slate-700 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200 dark:hover:bg-slate-700"
              >
                Chọn máy ngoại tuyến
              </button>
              <button
                type="button"
                disabled={selectedIds.size === 0}
                onClick={handleBatchDeleteClick}
                aria-label="Xóa các thiết bị đã chọn"
                className="flex h-10 w-10 items-center justify-center rounded-xl bg-kg-coral text-white shadow-sm transition hover:bg-red-600 disabled:cursor-not-allowed disabled:opacity-40"
              >
                <Trash2 className="h-[18px] w-[18px]" />
              </button>
            </div>
          </div>
        ) : (
          <div className="mx-auto flex h-16 max-w-2xl items-center justify-between px-4">
            <div className="flex items-center gap-3">
              <div className="hero-gradient flex h-10 w-10 items-center justify-center rounded-2xl text-white shadow-md shadow-indigo-500/20">
                <Shield className="h-5 w-5" />
              </div>
              <div>
                <h1 className="text-lg font-bold tracking-tight text-slate-900 dark:text-white">
                  Tổng quan thiết bị
                </h1>
                <p className="text-[11px] font-medium text-slate-500 dark:text-slate-400">
                  KidGuard Shield • Giám sát thời gian thực
                </p>
              </div>
            </div>

            <div className="flex items-center gap-1" onClick={(e) => e.stopPropagation()}>
              <button
                type="button"
                onClick={() => {
                  setAppMenuOpen(false);
                  setCardMenuDeviceId(null);
                  setShowTotpModal(true);
                }}
                aria-label="Mã truy cập 1 lần"
                title="Mã truy cập 1 lần (chống nhìn trộm PIN)"
                className="flex h-10 w-10 items-center justify-center rounded-xl border border-indigo-200/80 bg-indigo-50/80 text-kg-accent transition hover:bg-indigo-100 dark:border-indigo-500/30 dark:bg-indigo-500/15 dark:text-indigo-300 dark:hover:bg-indigo-500/25"
              >
                <KeyRound className="h-5 w-5" />
              </button>

              <div className="relative">
                <button
                  type="button"
                  onClick={() => {
                    setCardMenuDeviceId(null);
                    setAppMenuOpen((v) => !v);
                  }}
                  aria-label="Tùy chọn quản lý thiết bị"
                  className="flex h-10 w-10 items-center justify-center rounded-xl text-slate-600 transition hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
                >
                  <MoreVertical className="h-5 w-5" />
                </button>

                {appMenuOpen && (
                  <div className="absolute right-0 mt-2 w-64 origin-top-right rounded-2xl border border-kg-lightBorder bg-white p-1.5 shadow-xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
                    <button
                      type="button"
                      onClick={handleOpenDeleteAllOffline}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-left text-sm font-medium text-rose-600 transition hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
                    >
                      <Trash2 className="h-4 w-4 shrink-0" />
                      <span>Xóa các máy cũ không còn kết nối</span>
                    </button>
                    <button
                      type="button"
                      onClick={handleEnterMultiSelect}
                      className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-left text-sm font-medium text-slate-700 transition hover:bg-kg-lightSubtle dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
                    >
                      <Check className="h-4 w-4 shrink-0" />
                      <span>Chọn nhiều máy để xóa</span>
                    </button>
                  </div>
                )}
              </div>
            </div>
          </div>
        )}
      </header>

      <main className="mx-auto max-w-2xl space-y-4 px-4 pt-4">
        {/* Hero Shield Banner */}
        <section className="hero-gradient relative overflow-hidden rounded-3xl p-5 text-white shadow-lg shadow-indigo-900/15">
          {/* Decorative translucent orbs */}
          <div className="pointer-events-none absolute -right-10 -top-10 h-40 w-40 rounded-full bg-white/15 blur-2xl" />
          <div className="pointer-events-none absolute -bottom-12 -left-8 h-36 w-36 rounded-full bg-sky-300/20 blur-2xl" />
          <div className="pointer-events-none absolute right-14 top-10 h-16 w-16 rounded-full bg-white/10" />

          <div className="relative z-10">
            <div className="flex items-start justify-between gap-3">
              <div>
                <div className="inline-flex items-center gap-1.5 rounded-full bg-white/15 px-2.5 py-1 text-[11px] font-semibold backdrop-blur-sm">
                  <ShieldCheck className="h-3.5 w-3.5 text-emerald-300" />
                  <span>Hệ thống đang hoạt động</span>
                </div>
                <h2 className="mt-2.5 text-xl font-bold tracking-tight">
                  Gia đình đang được bảo vệ
                </h2>
                <p className="mt-1 text-xs text-indigo-100/90">
                  {heroStats.onlineCount > 0
                    ? `Đang kết nối trực tiếp ${heroStats.onlineCount}/${heroStats.totalCount} máy tính của bé.`
                    : heroStats.totalCount > 0
                      ? 'Hiện chưa có máy tính nào trực tuyến.'
                      : 'Hãy liên kết máy tính PC bằng KidGuard Agent để bắt đầu.'}
                </p>
              </div>
              <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-2xl bg-white/15 backdrop-blur-md">
                <Shield className="h-6 w-6 text-white" />
              </div>
            </div>

            {/* 3 Bento Stat Tiles */}
            <div className="mt-4 grid grid-cols-3 gap-2.5">
              <div className="rounded-2xl border border-white/15 bg-white/15 px-3 py-2.5 backdrop-blur-md">
                <p className="text-[11px] font-medium text-indigo-100/85">Trực tuyến</p>
                <p className="mt-1 text-base font-bold tabular-nums">
                  {heroStats.onlineCount}/{heroStats.totalCount}{' '}
                  <span className="text-xs font-medium text-indigo-100/85">máy</span>
                </p>
              </div>
              <div className="rounded-2xl border border-white/15 bg-white/15 px-3 py-2.5 backdrop-blur-md">
                <p className="text-[11px] font-medium text-indigo-100/85">Chặn hôm nay</p>
                <p className="mt-1 text-base font-bold tabular-nums">
                  {heroStats.blockedTodayCount}{' '}
                  <span className="text-xs font-medium text-indigo-100/85">trang</span>
                </p>
              </div>
              <div className="rounded-2xl border border-white/15 bg-white/15 px-3 py-2.5 backdrop-blur-md">
                <p className="text-[11px] font-medium text-indigo-100/85">Tổng giải trí</p>
                <p className="mt-1 text-base font-bold tabular-nums">
                  {formatHoursMinutesCompact(heroStats.totalEntertainmentSeconds)}
                </p>
              </div>
            </div>
          </div>
        </section>

        {/* Empty State */}
        {sortedDevices.length === 0 ? (
          <div className="rounded-3xl border border-kg-lightBorder bg-white p-8 text-center shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <div className="mx-auto flex h-14 w-14 items-center justify-center rounded-2xl bg-indigo-50 text-kg-accent dark:bg-indigo-500/15 dark:text-kg-accentDark">
              <Monitor className="h-7 w-7" />
            </div>
            <h3 className="mt-4 text-base font-bold text-slate-900 dark:text-white">
              Chưa có thiết bị nào được kết nối
            </h3>
            <p className="mt-1.5 text-sm leading-relaxed text-slate-500 dark:text-slate-400">
              Cài đặt ứng dụng KidGuard trên máy tính Windows của bé và đăng nhập cùng tài
              khoản gia đình. Thiết bị sẽ tự động xuất hiện tại đây.
            </p>
          </div>
        ) : (
          <div className="space-y-3.5">
            {sortedDevices.map((device) => {
              const online = isEffectivelyOnline(device, now);
              const focusActive = isInFocusMode(device, now);
              const parentActive = isInParentMode(device, now);
              const internetPaused = isInternetPaused(device, now);
              const examActive = isExamModeActive(device, now);
              const pendingApprovals = device.pendingApprovalRequests.filter(
                (req) => req.status === 'PENDING',
              );
              const effMaxMin = effectiveMaxContinuousMinutes(
                device,
                globalConfig.maxContinuousMinutes,
              );
              const effBreakMin = effectiveResetBreakMinutes(
                device,
                globalConfig.resetBreakMinutes,
              );
              const totalLimitSec = limitSeconds(device, effMaxMin);
              const progress = computeDeviceProgress(device, effMaxMin);
              const progressPct = Math.round(progress * 100);
              const appCategory = classifyApp(device.currentApp, device.currentWindowTitle);
              const appBadge = renderAppBadge(appCategory);
              const AppIcon = appBadge.Icon;
              const isSelected = selectedIds.has(device.deviceId);
              const isBusy = busyDeviceIds.has(device.deviceId);

              const shutdownTargetMs = pendingShutdowns[device.deviceId];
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

              const todaySeconds =
                device.dailyDate === todayKey ? device.dailyTotalActiveSeconds : 0;

              return (
                <article
                  key={device.deviceId}
                  onClick={() => {
                    if (selectionMode) {
                      toggleSelectDevice(device.deviceId);
                    } else {
                      onOpenDetail(device.deviceId);
                    }
                  }}
                  className={[
                    'relative cursor-pointer rounded-3xl border bg-white p-4 shadow-sm transition-all active:scale-[0.995] dark:bg-kg-darkSurface',
                    isSelected
                      ? 'border-kg-accent ring-2 ring-kg-accent/25 dark:border-kg-accentDark dark:ring-kg-accentDark/25'
                      : 'border-kg-lightBorder hover:border-indigo-200 dark:border-kg-darkBorder dark:hover:border-indigo-500/40',
                    !online ? 'opacity-85' : '',
                  ].join(' ')}
                >
                  {/* Card Header */}
                  <div className="flex items-start justify-between gap-2.5">
                    <div className="flex min-w-0 items-start gap-3">
                      <div className="mt-1.5 shrink-0">
                        {online ? (
                          <span className="relative flex h-3 w-3">
                            <span className="absolute inline-flex h-full w-full animate-ping rounded-full bg-emerald-400 opacity-75" />
                            <span className="relative inline-flex h-3 w-3 rounded-full bg-emerald-500" />
                          </span>
                        ) : (
                          <span className="inline-flex h-3 w-3 rounded-full bg-slate-300 dark:bg-slate-600" />
                        )}
                      </div>
                      <div className="min-w-0">
                        <h3 className="truncate text-base font-bold text-slate-900 dark:text-white">
                          {device.deviceName}
                        </h3>
                        <p className="mt-0.5 text-xs text-slate-500 tabular-nums dark:text-slate-400">
                          Tín hiệu cuối: {formatTimeDate(device.lastHeartbeat)}
                        </p>
                      </div>
                    </div>

                    <div
                      className="flex shrink-0 items-center gap-1.5"
                      onClick={(e) => e.stopPropagation()}
                    >
                      <span
                        className={[
                          'inline-flex items-center rounded-full px-2.5 py-1 text-[11px] font-semibold',
                          online
                            ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300'
                            : 'bg-slate-100 text-slate-500 dark:bg-slate-800 dark:text-slate-400',
                        ].join(' ')}
                      >
                        {online ? 'Trực tuyến' : 'Ngoại tuyến'}
                      </span>

                      {selectionMode ? (
                        <button
                          type="button"
                          onClick={() => toggleSelectDevice(device.deviceId)}
                          aria-label={`Chọn ${device.deviceName}`}
                          className={[
                            'flex h-7 w-7 items-center justify-center rounded-lg border transition',
                            isSelected
                              ? 'border-kg-accent bg-kg-accent text-white dark:border-kg-accentDark dark:bg-kg-accentDark'
                              : 'border-slate-300 bg-white dark:border-slate-600 dark:bg-kg-darkSubtle',
                          ].join(' ')}
                        >
                          {isSelected && <Check className="h-4 w-4" />}
                        </button>
                      ) : (
                        <div className="relative">
                          <button
                            type="button"
                            onClick={() => {
                              setAppMenuOpen(false);
                              setCardMenuDeviceId((prev) =>
                                prev === device.deviceId ? null : device.deviceId,
                              );
                            }}
                            aria-label={`Tùy chọn cho ${device.deviceName}`}
                            className="flex h-8 w-8 items-center justify-center rounded-xl text-slate-400 transition hover:bg-kg-lightSubtle hover:text-slate-700 dark:hover:bg-kg-darkSubtle dark:hover:text-slate-200"
                          >
                            <MoreVertical className="h-[18px] w-[18px]" />
                          </button>

                          {cardMenuDeviceId === device.deviceId && (
                            <div className="absolute right-0 z-20 mt-1.5 w-48 origin-top-right rounded-2xl border border-kg-lightBorder bg-white p-1.5 shadow-xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
                              <button
                                type="button"
                                onClick={() => {
                                  setCardMenuDeviceId(null);
                                  setRenameDevice(device);
                                }}
                                className="flex w-full items-center gap-2 rounded-xl px-3 py-2 text-left text-sm font-medium text-slate-700 transition hover:bg-kg-lightSubtle dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
                              >
                                <Pencil className="h-4 w-4 text-slate-400" />
                                <span>Đổi tên máy</span>
                              </button>
                              <button
                                type="button"
                                onClick={() => {
                                  setCardMenuDeviceId(null);
                                  setDeleteTargets([device]);
                                }}
                                className="flex w-full items-center gap-2 rounded-xl px-3 py-2 text-left text-sm font-medium text-rose-600 transition hover:bg-rose-50 dark:text-rose-400 dark:hover:bg-rose-500/10"
                              >
                                <Trash2 className="h-4 w-4" />
                                <span>Xóa thiết bị này</span>
                              </button>
                            </div>
                          )}
                        </div>
                      )}
                    </div>
                  </div>

                  {/* Mode Badges & Last Action Summary */}
                  {(focusActive ||
                    parentActive ||
                    internetPaused ||
                    examActive ||
                    device.isLockedByParent ||
                    device.lastActionSummary) && (
                    <div className="mt-2.5 space-y-1.5">
                      {(focusActive ||
                        parentActive ||
                        internetPaused ||
                        examActive ||
                        device.isLockedByParent) && (
                        <div className="flex flex-wrap gap-1.5">
                          {internetPaused && (
                            <span className="inline-flex items-center gap-1 rounded-full bg-rose-100 px-2.5 py-0.5 text-[11px] font-bold text-rose-700 dark:bg-rose-500/20 dark:text-rose-300">
                              <WifiOff className="h-3 w-3" />
                              <span>
                                Đang cắt mạng — Mở máy offline
                                {device.pauseInternetUntilUtc &&
                                device.pauseInternetUntilUtc.getTime() > now.getTime()
                                  ? ` (đến ${formatClockHHmm(device.pauseInternetUntilUtc)})`
                                  : ''}
                              </span>
                            </span>
                          )}
                          {examActive && (
                            <span className="inline-flex items-center gap-1 rounded-full bg-teal-50 px-2.5 py-0.5 text-[11px] font-bold text-teal-700 dark:bg-teal-500/20 dark:text-teal-300">
                              <GraduationCap className="h-3 w-3" />
                              <span>
                                Chế độ Mùa thi
                                {device.examModeUntilUtc &&
                                device.examModeUntilUtc.getTime() > now.getTime()
                                  ? ` đến ${formatClockHHmm(device.examModeUntilUtc)}`
                                  : ''}
                              </span>
                            </span>
                          )}
                          {focusActive && (
                            <span className="inline-flex items-center gap-1 rounded-full bg-indigo-50 px-2.5 py-0.5 text-[11px] font-semibold text-indigo-700 dark:bg-indigo-500/20 dark:text-indigo-300">
                              <BookOpen className="h-3 w-3" />
                              <span>
                                Đang trong giờ học bài
                                {device.focusModeUntil &&
                                device.focusModeUntil.getTime() > now.getTime()
                                  ? ` đến ${formatClockHHmm(device.focusModeUntil)}`
                                  : ''}
                              </span>
                            </span>
                          )}
                          {parentActive && device.parentModeUntil && (
                            <span className="inline-flex items-center gap-1 rounded-full bg-violet-50 px-2.5 py-0.5 text-[11px] font-semibold text-violet-700 dark:bg-violet-500/20 dark:text-violet-300">
                              <UserCheck className="h-3 w-3" />
                              <span>
                                Chế độ Bố/mẹ đến {formatClockHHmm(device.parentModeUntil)}
                              </span>
                            </span>
                          )}
                          {device.isLockedByParent && (
                            <span className="inline-flex items-center gap-1 rounded-full bg-rose-50 px-2.5 py-0.5 text-[11px] font-semibold text-rose-700 dark:bg-rose-500/20 dark:text-rose-300">
                              <Lock className="h-3 w-3" />
                              <span>Đang khóa máy</span>
                            </span>
                          )}
                        </div>
                      )}
                      {device.lastActionSummary && (
                        <p className="text-xs italic text-slate-500 dark:text-slate-400">
                          {device.lastActionSummary}
                        </p>
                      )}
                    </div>
                  )}

                  {/* Context-Aware App Badge & Window Info */}
                  <div className="mt-3 flex items-center gap-2.5 rounded-2xl border border-kg-lightBorder/70 bg-kg-lightBg/75 px-3 py-2.5 dark:border-kg-darkBorder/70 dark:bg-kg-darkBg/60">
                    <span
                      className={`inline-flex shrink-0 items-center gap-1.5 rounded-xl border px-2.5 py-1 text-xs font-semibold ${appBadge.classes}`}
                    >
                      <AppIcon className="h-3.5 w-3.5" />
                      <span>{appBadge.label}</span>
                    </span>
                    <div className="min-w-0 flex-1">
                      <p className="truncate text-sm font-semibold text-slate-800 dark:text-slate-100">
                        {online
                          ? device.currentApp || 'Đang ở màn hình chờ'
                          : device.currentApp || 'Máy đang tắt / ngoại tuyến'}
                      </p>
                      {device.currentWindowTitle && (
                        <p className="truncate text-xs text-slate-500 dark:text-slate-400">
                          {device.currentWindowTitle}
                        </p>
                      )}
                    </div>
                  </div>

                  {/* Progress Bar (Online) OR Last Session Summary (Offline) */}
                  {online ? (
                    <div className="mt-3 space-y-1.5">
                      <div className="flex items-center justify-between text-xs">
                        <span className="font-medium text-slate-600 dark:text-slate-300">
                          Phiên hiện tại
                        </span>
                        <span className="font-semibold text-slate-800 tabular-nums dark:text-slate-100">
                          {formatDuration(device.activeSeconds)} /{' '}
                          {formatDuration(totalLimitSec)}
                          {device.bonusSeconds > 0 && (
                            <span className="ml-1.5 rounded-md bg-emerald-50 px-1.5 py-0.5 text-[10px] font-bold text-emerald-700 dark:bg-emerald-500/15 dark:text-emerald-300">
                              +{Math.round(device.bonusSeconds / 60)}p
                            </span>
                          )}
                        </span>
                      </div>
                      <div className="h-2.5 w-full overflow-hidden rounded-full bg-kg-lightSubtle dark:bg-kg-darkSubtle">
                        <div
                          className={`h-full rounded-full bg-gradient-to-r transition-all duration-500 ${progressGradient}`}
                          style={{ width: `${Math.max(progressPct, progress > 0 ? 4 : 0)}%` }}
                        />
                      </div>
                      <div className="flex flex-wrap items-center justify-between gap-2 text-[11px] text-slate-500 tabular-nums dark:text-slate-400">
                        <span>
                          Nghỉ giải lao: {formatDuration(device.breakSeconds)} / {effBreakMin}p
                        </span>
                        <span>Hôm nay: {formatHoursMinutes(todaySeconds)}</span>
                      </div>
                    </div>
                  ) : (
                    <div className="mt-3 flex items-center justify-between rounded-xl bg-kg-lightSubtle/70 px-3 py-2 text-xs text-slate-600 tabular-nums dark:bg-kg-darkSubtle/70 dark:text-slate-300">
                      <span>
                        Phiên cuối: {Math.round(device.activeSeconds / 60)} phút — Đã tắt lúc{' '}
                        {formatTimeDate(device.lastHeartbeat)}
                      </span>
                    </div>
                  )}

                  {/* Active Shutdown Countdown Banner */}
                  {shutdownRemainingSec > 0 && (
                    <div
                      onClick={(e) => e.stopPropagation()}
                      className="mt-3 flex items-center justify-between gap-3 rounded-2xl border border-rose-300 bg-rose-50 px-3.5 py-2.5 dark:border-rose-500/40 dark:bg-rose-500/15"
                    >
                      <div className="flex items-center gap-2 text-xs font-semibold text-rose-700 dark:text-rose-200">
                        <Power className="h-4 w-4 shrink-0 animate-pulse text-rose-600 dark:text-rose-300" />
                        <span className="tabular-nums">
                          Đang đếm ngược tắt máy: {shutdownRemainingSec}s
                        </span>
                      </div>
                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => void handleCancelShutdown(device)}
                        className="shrink-0 rounded-xl bg-rose-600 px-3 py-1.5 text-xs font-bold text-white shadow-sm transition hover:bg-rose-700 disabled:opacity-50"
                      >
                        Hủy tắt máy
                      </button>
                    </div>
                  )}

                  {/* Prominent 1-Tap Pending Approval Request Cards */}
                  {pendingApprovals.length > 0 && (
                    <div
                      onClick={(e) => e.stopPropagation()}
                      className="mt-3 space-y-2.5"
                    >
                      {pendingApprovals.map((req) => {
                        const reqBusy = busyApprovalIds.has(req.requestId);
                        const isFileExec = req.type === 'FILE_EXEC';
                        return (
                          <div
                            key={req.requestId}
                            className="rounded-2xl border border-indigo-300 bg-gradient-to-r from-indigo-50/90 via-white to-sky-50/80 p-3.5 shadow-sm dark:border-indigo-500/40 dark:from-indigo-950/40 dark:via-kg-darkSurface dark:to-sky-950/30"
                          >
                            <div className="flex items-start gap-2.5">
                              <div
                                className={`mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-xl ${
                                  isFileExec
                                    ? 'bg-amber-100 text-amber-700 dark:bg-amber-500/20 dark:text-amber-300'
                                    : 'bg-sky-100 text-sky-700 dark:bg-sky-500/20 dark:text-sky-300'
                                }`}
                              >
                                {isFileExec ? (
                                  <FileWarning className="h-4 w-4" />
                                ) : (
                                  <Globe className="h-4 w-4" />
                                )}
                              </div>
                              <div className="min-w-0 flex-1">
                                <div className="flex items-center justify-between gap-2">
                                  <p className="text-xs font-bold text-indigo-900 dark:text-indigo-200">
                                    {isFileExec
                                      ? 'Bé xin phép chạy tệp tải về'
                                      : 'Bé xin phép mở trang web'}
                                  </p>
                                  {req.createdAtUtc && (
                                    <span className="shrink-0 text-[10px] font-semibold text-slate-500 tabular-nums dark:text-slate-400">
                                      {formatClockHHmm(req.createdAtUtc)}
                                    </span>
                                  )}
                                </div>
                                <p className="mt-0.5 break-all font-mono text-xs font-bold text-slate-900 dark:text-white">
                                  {req.target}
                                </p>
                                {req.reason && (
                                  <p className="mt-0.5 text-[11px] text-slate-600 dark:text-slate-300">
                                    {req.reason}
                                  </p>
                                )}

                                {isFileExec ? (
                                  <div className="mt-2.5 grid grid-cols-1 gap-1.5 sm:grid-cols-3">
                                    <button
                                      type="button"
                                      disabled={reqBusy}
                                      onClick={() =>
                                        void handleResolveApproval(device, req, 'APPROVED_ONCE')
                                      }
                                      className="rounded-xl bg-emerald-600 px-2.5 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-emerald-700 disabled:opacity-50"
                                    >
                                      Cho phép 1 lần
                                    </button>
                                    <button
                                      type="button"
                                      disabled={reqBusy}
                                      onClick={() =>
                                        void handleResolveApproval(device, req, 'APPROVED_ALWAYS')
                                      }
                                      className="rounded-xl bg-kg-accent px-2.5 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
                                    >
                                      Luôn cho phép tệp này
                                    </button>
                                    <button
                                      type="button"
                                      disabled={reqBusy}
                                      onClick={() =>
                                        void handleResolveApproval(device, req, 'DENIED')
                                      }
                                      className="rounded-xl border border-rose-300 bg-white px-2.5 py-2 text-xs font-bold text-rose-600 transition hover:bg-rose-50 disabled:opacity-50 dark:border-rose-500/40 dark:bg-kg-darkSurface dark:text-rose-300 dark:hover:bg-rose-500/10"
                                    >
                                      Từ chối
                                    </button>
                                  </div>
                                ) : (
                                  <div className="mt-2.5 flex gap-2">
                                    <button
                                      type="button"
                                      disabled={reqBusy}
                                      onClick={() =>
                                        void handleResolveApproval(device, req, 'APPROVED_ALWAYS')
                                      }
                                      className="flex-1 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-emerald-700 disabled:opacity-50"
                                    >
                                      Cho phép trang này
                                    </button>
                                    <button
                                      type="button"
                                      disabled={reqBusy}
                                      onClick={() =>
                                        void handleResolveApproval(device, req, 'DENIED')
                                      }
                                      className="flex-1 rounded-xl border border-rose-300 bg-white px-3 py-2 text-xs font-bold text-rose-600 transition hover:bg-rose-50 disabled:opacity-50 dark:border-rose-500/40 dark:bg-kg-darkSurface dark:text-rose-300 dark:hover:bg-rose-500/10"
                                    >
                                      Từ chối
                                    </button>
                                  </div>
                                )}
                              </div>
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  )}

                  {/* Highlighted Extra-Time / Alert Box */}
                  {showExtraTimeAlert && (
                    <div
                      onClick={(e) => e.stopPropagation()}
                      className="mt-3 rounded-2xl border border-amber-300 bg-gradient-to-r from-amber-50 to-orange-50/80 p-3 dark:border-amber-500/40 dark:from-amber-500/15 dark:to-orange-500/10"
                    >
                      <div className="flex items-start gap-2.5">
                        <AlertTriangle className="mt-0.5 h-[18px] w-[18px] shrink-0 text-amber-600 dark:text-amber-400" />
                        <div className="min-w-0 flex-1">
                          <p className="text-xs font-bold text-amber-900 dark:text-amber-200">
                            {device.extraTimeRequestedAt
                              ? `Bé đang xin thêm giờ (${formatClockHHmm(device.extraTimeRequestedAt)})`
                              : 'Cảnh báo hết thời gian đang hiển thị trên máy bé'}
                          </p>
                          <div className="mt-2.5 flex gap-2">
                            <button
                              type="button"
                              onClick={() => setGrantDevice(device)}
                              className="flex-1 rounded-xl bg-emerald-600 px-3 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-emerald-700"
                            >
                              Cho thêm giờ
                            </button>
                            <button
                              type="button"
                              onClick={() => setDenyDevice(device)}
                              className="flex-1 rounded-xl border border-rose-300 bg-white px-3 py-2 text-xs font-bold text-rose-600 transition hover:bg-rose-50 dark:border-rose-500/40 dark:bg-kg-darkSurface dark:text-rose-300 dark:hover:bg-rose-500/10"
                            >
                              Từ chối
                            </button>
                          </div>
                        </div>
                      </div>
                    </div>
                  )}

                  {/* Unified 5-column Quick Action Dock */}
                  {!selectionMode && (
                    <div
                      onClick={(e) => e.stopPropagation()}
                      className="mt-3.5 grid grid-cols-5 gap-1 rounded-2xl border border-kg-lightBorder/80 bg-kg-lightSubtle/75 p-1.5 dark:border-kg-darkBorder/80 dark:bg-kg-darkSubtle/75"
                    >
                      <button
                        type="button"
                        onClick={() => setGrantDevice(device)}
                        className="flex flex-col items-center justify-center gap-1 rounded-xl py-2 text-slate-700 transition hover:bg-white hover:text-kg-accent hover:shadow-sm dark:text-slate-200 dark:hover:bg-kg-darkSurface dark:hover:text-kg-accentDark"
                      >
                        <Clock className="h-4 w-4 text-emerald-600 dark:text-emerald-400" />
                        <span className="text-[10px] font-semibold sm:text-[11px]">Thêm giờ</span>
                      </button>

                      <button
                        type="button"
                        onClick={() => setMessageDevice(device)}
                        className="flex flex-col items-center justify-center gap-1 rounded-xl py-2 text-slate-700 transition hover:bg-white hover:text-kg-accent hover:shadow-sm dark:text-slate-200 dark:hover:bg-kg-darkSurface dark:hover:text-kg-accentDark"
                      >
                        <MessageSquare className="h-4 w-4 text-indigo-600 dark:text-indigo-400" />
                        <span className="text-[10px] font-semibold sm:text-[11px]">Nhắn tin</span>
                      </button>

                      <button
                        type="button"
                        onClick={() => setPauseNetDevice(device)}
                        className={`flex flex-col items-center justify-center gap-1 rounded-xl py-2 transition hover:shadow-sm ${
                          internetPaused
                            ? 'bg-rose-100 text-rose-700 dark:bg-rose-500/20 dark:text-rose-300'
                            : 'text-slate-700 hover:bg-white hover:text-rose-600 dark:text-slate-200 dark:hover:bg-kg-darkSurface dark:hover:text-rose-400'
                        }`}
                      >
                        {internetPaused ? (
                          <>
                            <Wifi className="h-4 w-4 text-emerald-600 dark:text-emerald-400" />
                            <span className="text-[10px] font-semibold sm:text-[11px]">Mở mạng</span>
                          </>
                        ) : (
                          <>
                            <WifiOff className="h-4 w-4 text-rose-500 dark:text-rose-400" />
                            <span className="text-[10px] font-semibold sm:text-[11px]">Cắt mạng</span>
                          </>
                        )}
                      </button>

                      <button
                        type="button"
                        disabled={isBusy}
                        onClick={() => void handleToggleLock(device)}
                        className="flex flex-col items-center justify-center gap-1 rounded-xl py-2 text-slate-700 transition hover:bg-white hover:text-amber-600 hover:shadow-sm disabled:opacity-50 dark:text-slate-200 dark:hover:bg-kg-darkSurface dark:hover:text-amber-400"
                      >
                        {device.isLockedByParent ? (
                          <>
                            <Unlock className="h-4 w-4 text-emerald-600 dark:text-emerald-400" />
                            <span className="text-[10px] font-semibold sm:text-[11px]">Mở khóa</span>
                          </>
                        ) : (
                          <>
                            <Lock className="h-4 w-4 text-amber-600 dark:text-amber-400" />
                            <span className="text-[10px] font-semibold sm:text-[11px]">Khóa máy</span>
                          </>
                        )}
                      </button>

                      <button
                        type="button"
                        onClick={() => setShutdownDevice(device)}
                        className="flex flex-col items-center justify-center gap-1 rounded-xl py-2 text-slate-700 transition hover:bg-white hover:text-rose-600 hover:shadow-sm dark:text-slate-200 dark:hover:bg-kg-darkSurface dark:hover:text-rose-400"
                      >
                        <Power className="h-4 w-4 text-rose-500 dark:text-rose-400" />
                        <span className="text-[10px] font-semibold sm:text-[11px]">Tắt máy</span>
                      </button>
                    </div>
                  )}
                </article>
              );
            })}
          </div>
        )}
      </main>

      {/* Modals */}
      {grantDevice && (
        <GrantTimeModal
          device={grantDevice}
          onClose={() => setGrantDevice(null)}
          onSuccess={(msg) => {
            setGrantDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {denyDevice && (
        <DenyTimeModal
          device={denyDevice}
          onClose={() => setDenyDevice(null)}
          onSuccess={(msg) => {
            setDenyDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {messageDevice && (
        <SendMessageModal
          device={messageDevice}
          onClose={() => setMessageDevice(null)}
          onSuccess={(msg) => {
            setMessageDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {shutdownDevice && (
        <ShutdownModal
          device={shutdownDevice}
          pendingDeadlineMs={pendingShutdowns[shutdownDevice.deviceId] ?? null}
          onClose={() => setShutdownDevice(null)}
          onScheduled={(delaySeconds, msg) => {
            const targetId = shutdownDevice.deviceId;
            shutdownRegistry.set(targetId, Date.now() + Math.max(1, delaySeconds) * 1000);
            setPendingShutdowns(shutdownRegistry.listActive());
            setShutdownDevice(null);
            onShowToast(msg);
          }}
          onCancelled={(msg) => {
            setPendingShutdowns(shutdownRegistry.listActive());
            setShutdownDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {pauseNetDevice && (
        <PauseInternetModal
          device={pauseNetDevice}
          onClose={() => setPauseNetDevice(null)}
          onSuccess={(msg) => {
            setPauseNetDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {showTotpModal && (
        <TotpCodeModal
          secretFromConfig={globalConfig.parentTotpSecret}
          onClose={() => setShowTotpModal(false)}
          onShowToast={onShowToast}
        />
      )}

      {renameDevice && (
        <RenameDeviceModal
          device={renameDevice}
          onClose={() => setRenameDevice(null)}
          onSuccess={(msg) => {
            setRenameDevice(null);
            onShowToast(msg);
          }}
        />
      )}

      {deleteTargets && (
        <DeleteDevicesModal
          targets={deleteTargets}
          onClose={() => setDeleteTargets(null)}
          onSuccess={(msg) => {
            setDeleteTargets(null);
            if (selectionMode) {
              handleExitMultiSelect();
            }
            onShowToast(msg);
          }}
        />
      )}
    </div>
  );
}
