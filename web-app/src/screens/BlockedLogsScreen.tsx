import { useEffect, useMemo, useState } from 'react';
import {
  Check,
  CheckCircle2,
  Clock,
  Globe,
  Loader2,
  Monitor,
  MoreVertical,
  Shield,
  ShieldAlert,
  ShieldCheck,
  Trash2,
  X,
} from 'lucide-react';

import { firestoreService } from '../services/firestoreService';
import type {
  BlockedCategoryFilter,
  BlockedLog,
  DisconnectedDeviceLogGroup,
} from '../types/models';
import {
  formatCategoryLabelVi,
  isSecurityAlertLog,
  matchesBlockedFilter,
} from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface BlockedLogsScreenProps {
  logs: BlockedLog[];
  initialCategory?: BlockedCategoryFilter;
  initialDeviceName?: string | null;
  onShowToast: (msg: string) => void;
}

const CATEGORY_OPTIONS: ReadonlyArray<{
  key: BlockedCategoryFilter;
  label: string;
}> = [
  { key: 'all', label: 'Tất cả' },
  { key: 'adult', label: 'Người lớn' },
  { key: 'gambling', label: 'Cờ bạc' },
  { key: 'phishing', label: 'Lừa đảo' },
  { key: 'securityAlert', label: 'Cảnh báo bảo mật' },
];

function formatDateHeader(date: Date | null, now: Date): string {
  if (!date) return 'Không rõ thời gian';
  const startOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  const startOfTarget = new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
  const diffDays = Math.round((startOfToday - startOfTarget) / (24 * 60 * 60 * 1000));
  if (diffDays === 0) return 'Hôm nay';
  if (diffDays === 1) return 'Hôm qua';
  const dd = String(date.getDate()).padStart(2, '0');
  const mm = String(date.getMonth() + 1).padStart(2, '0');
  const yyyy = date.getFullYear();
  return `${dd}/${mm}/${yyyy}`;
}

function formatClockTime(date: Date | null): string {
  if (!date) return '--:--';
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

function getCategoryLabel(filter: BlockedCategoryFilter): string {
  return CATEGORY_OPTIONS.find((item) => item.key === filter)?.label ?? 'Tất cả';
}

export function BlockedLogsScreen({
  logs,
  initialCategory,
  initialDeviceName,
  onShowToast,
}: BlockedLogsScreenProps) {
  const [selectedCategory, setSelectedCategory] = useState<BlockedCategoryFilter>(
    initialCategory ?? 'all',
  );
  const [selectedDeviceName, setSelectedDeviceName] = useState<string | null>(
    initialDeviceName ?? null,
  );
  const [menuOpen, setMenuOpen] = useState(false);

  // Confirm modals state
  const [confirmAction, setConfirmAction] = useState<
    | { type: 'delete30Days' }
    | { type: 'deleteFiltered' }
    | { type: 'allowDomain'; domain: string }
    | null
  >(null);
  const [busyAction, setBusyAction] = useState(false);

  // Disconnected devices modal state
  const [disconnectedOpen, setDisconnectedOpen] = useState(false);
  const [loadingDisconnected, setLoadingDisconnected] = useState(false);
  const [disconnectedGroups, setDisconnectedGroups] = useState<DisconnectedDeviceLogGroup[]>([]);
  const [selectedGroupKeys, setSelectedGroupKeys] = useState<Set<string>>(new Set());

  useEffect(() => {
    if (initialCategory !== undefined) {
      setSelectedCategory(initialCategory);
    }
  }, [initialCategory]);

  useEffect(() => {
    if (initialDeviceName !== undefined) {
      setSelectedDeviceName(initialDeviceName);
    }
  }, [initialDeviceName]);

  const deviceNames = useMemo(() => {
    const unique = new Set<string>();
    for (const log of logs) {
      if (log.deviceName.trim()) {
        unique.add(log.deviceName.trim());
      }
    }
    if (selectedDeviceName && selectedDeviceName.trim()) {
      unique.add(selectedDeviceName.trim());
    }
    return Array.from(unique).sort((a, b) => a.toLowerCase().localeCompare(b.toLowerCase()));
  }, [logs, selectedDeviceName]);

  const filteredLogs = useMemo(() => {
    return logs.filter((log) => {
      if (!matchesBlockedFilter(log, selectedCategory)) return false;
      if (selectedDeviceName && log.deviceName.trim() !== selectedDeviceName) return false;
      return true;
    });
  }, [logs, selectedCategory, selectedDeviceName]);

  const securityAlertCount = useMemo(
    () => logs.filter((log) => isSecurityAlertLog(log)).length,
    [logs],
  );

  const groupedLogs = useMemo(() => {
    const now = new Date();
    const groups: Array<{ header: string; items: BlockedLog[] }> = [];
    const indexByHeader = new Map<string, number>();

    for (const log of filteredLogs) {
      const header = formatDateHeader(log.timestamp, now);
      const existingIdx = indexByHeader.get(header);
      if (existingIdx !== undefined) {
        groups[existingIdx].items.push(log);
      } else {
        indexByHeader.set(header, groups.length);
        groups.push({ header, items: [log] });
      }
    }
    return groups;
  }, [filteredLogs]);

  const openDisconnectedCleanup = async () => {
    setMenuOpen(false);
    setDisconnectedOpen(true);
    setLoadingDisconnected(true);
    setDisconnectedGroups([]);
    setSelectedGroupKeys(new Set());

    try {
      const groups = await firestoreService.findDisconnectedDeviceBlockedLogs();
      setDisconnectedGroups(groups);
      // Pre-select machines that have already been deleted from devices list
      const initialSelected = new Set(
        groups.filter((g) => g.isDeletedFromDevices).map((g) => g.key),
      );
      setSelectedGroupKeys(initialSelected);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể quét lịch sử máy cũ.'));
      setDisconnectedOpen(false);
    } finally {
      setLoadingDisconnected(false);
    }
  };

  const toggleGroupKey = (key: string) => {
    setSelectedGroupKeys((prev) => {
      const next = new Set(prev);
      if (next.has(key)) {
        next.delete(key);
      } else {
        next.add(key);
      }
      return next;
    });
  };

  const selectedDisconnectedLogIds = useMemo(() => {
    const ids: string[] = [];
    for (const group of disconnectedGroups) {
      if (selectedGroupKeys.has(group.key)) {
        ids.push(...group.ids);
      }
    }
    return ids;
  }, [disconnectedGroups, selectedGroupKeys]);

  const handleConfirmDeleteDisconnected = async () => {
    if (selectedDisconnectedLogIds.length === 0) return;
    setBusyAction(true);
    try {
      const count = await firestoreService.deleteBlockedLogIds(selectedDisconnectedLogIds);
      onShowToast(`Đã xóa ${count} mục lịch sử từ các máy không còn kết nối.`);
      setDisconnectedOpen(false);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể xóa lịch sử máy cũ.'));
    } finally {
      setBusyAction(false);
    }
  };

  const handleRunConfirmAction = async () => {
    if (!confirmAction) return;
    setBusyAction(true);
    try {
      if (confirmAction.type === 'delete30Days') {
        const deleted = await firestoreService.deleteOldBlockedLogs(30);
        onShowToast(
          deleted > 0
            ? `Đã xóa ${deleted} mục lịch sử cũ hơn 30 ngày.`
            : 'Không có lịch sử nào cũ hơn 30 ngày.',
        );
      } else if (confirmAction.type === 'deleteFiltered') {
        const deleted = await firestoreService.deleteFilteredBlockedLogs({
          deviceName: selectedDeviceName,
          category: selectedCategory,
        });
        onShowToast(
          deleted > 0
            ? `Đã xóa ${deleted} mục lịch sử theo bộ lọc hiện tại.`
            : 'Không có mục lịch sử nào khớp bộ lọc để xóa.',
        );
      } else if (confirmAction.type === 'allowDomain') {
        const added = await firestoreService.addRuleItem(
          'whitelistDomainKeywords',
          confirmAction.domain,
          { stripPath: true },
        );
        onShowToast(`Đã cho phép tên miền "${added}" vào danh sách ngoại lệ.`);
      }
      setConfirmAction(null);
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Thao tác thất bại. Vui lòng thử lại.'));
    } finally {
      setBusyAction(false);
    }
  };

  return (
    <div className="min-h-screen bg-kg-lightBg pb-28 text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Sticky Top AppBar */}
      <header className="sticky top-0 z-30 border-b border-kg-lightBorder bg-white/95 backdrop-blur-md pt-safe dark:border-kg-darkBorder dark:bg-kg-darkSurface/95">
        <div className="mx-auto flex max-w-2xl items-center justify-between gap-3 px-4 py-3">
          <div className="flex min-w-0 items-center gap-3">
            <div className="hero-gradient flex h-10 w-10 shrink-0 items-center justify-center rounded-xl text-white shadow-sm">
              <Shield className="h-5 w-5" />
            </div>
            <div className="min-w-0">
              <h1 className="truncate text-lg font-bold tracking-tight">Lịch sử chặn web</h1>
              <p className="text-xs text-slate-500 tabular-nums dark:text-slate-400">
                Đang hiển thị {filteredLogs.length} / {logs.length} sự kiện gần nhất
              </p>
            </div>
          </div>

          <div className="relative">
            <button
              type="button"
              onClick={() => setMenuOpen((prev) => !prev)}
              aria-label="Tùy chọn dọn dẹp lịch sử"
              className="flex h-10 w-10 items-center justify-center rounded-xl border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200 dark:hover:bg-slate-700/70"
            >
              <MoreVertical className="h-5 w-5" />
            </button>

            {menuOpen && (
              <>
                <div
                  className="fixed inset-0 z-40"
                  onClick={() => setMenuOpen(false)}
                  aria-hidden="true"
                />
                <div className="absolute right-0 z-50 mt-2 w-72 overflow-hidden rounded-2xl border border-kg-lightBorder bg-white p-1.5 shadow-xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
                  <button
                    type="button"
                    onClick={openDisconnectedCleanup}
                    className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-left text-sm font-medium text-slate-700 transition hover:bg-kg-lightSubtle dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
                  >
                    <Monitor className="h-4 w-4 shrink-0 text-kg-accent dark:text-kg-accentDark" />
                    <span>Xóa lịch sử máy cũ không còn kết nối</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setMenuOpen(false);
                      setConfirmAction({ type: 'delete30Days' });
                    }}
                    className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-left text-sm font-medium text-slate-700 transition hover:bg-kg-lightSubtle dark:text-slate-200 dark:hover:bg-kg-darkSubtle"
                  >
                    <Clock className="h-4 w-4 shrink-0 text-amber-500" />
                    <span>Xóa lịch sử cũ hơn 30 ngày</span>
                  </button>
                  <div className="my-1 border-t border-kg-lightBorder dark:border-kg-darkBorder" />
                  <button
                    type="button"
                    onClick={() => {
                      setMenuOpen(false);
                      setConfirmAction({ type: 'deleteFiltered' });
                    }}
                    className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2.5 text-left text-sm font-medium text-red-600 transition hover:bg-red-50 dark:text-red-400 dark:hover:bg-red-950/40"
                  >
                    <Trash2 className="h-4 w-4 shrink-0" />
                    <span>Xóa toàn bộ lịch sử đang lọc</span>
                  </button>
                </div>
              </>
            )}
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-2xl space-y-4 px-4 pt-4">
        {/* Category & Device Filter Card */}
        <section className="rounded-2xl border border-kg-lightBorder bg-white p-3.5 shadow-sm dark:border-kg-darkBorder dark:bg-kg-darkSurface">
          <div className="space-y-3">
            <div>
              <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
                Nhóm sự kiện
              </p>
              <div className="flex flex-wrap gap-2">
                {CATEGORY_OPTIONS.map((option) => {
                  const active = selectedCategory === option.key;
                  const isAlertChip = option.key === 'securityAlert';
                  return (
                    <button
                      key={option.key}
                      type="button"
                      onClick={() => setSelectedCategory(option.key)}
                      className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1.5 text-xs font-semibold transition ${
                        active
                          ? isAlertChip
                            ? 'bg-red-600 text-white shadow-sm'
                            : 'bg-kg-accent text-white shadow-sm dark:bg-kg-accentDark'
                          : isAlertChip && securityAlertCount > 0
                            ? 'border border-red-200 bg-red-50 text-red-700 hover:bg-red-100 dark:border-red-500/30 dark:bg-red-950/30 dark:text-red-300'
                            : 'border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300 dark:hover:bg-slate-700/70'
                      }`}
                    >
                      {isAlertChip && <ShieldAlert className="h-3.5 w-3.5" />}
                      <span>{option.label}</span>
                      {isAlertChip && securityAlertCount > 0 && (
                        <span
                          className={`rounded-full px-1.5 py-0.5 text-[10px] tabular-nums ${
                            active
                              ? 'bg-white/20 text-white'
                              : 'bg-red-600 text-white dark:bg-red-500'
                          }`}
                        >
                          {securityAlertCount}
                        </span>
                      )}
                    </button>
                  );
                })}
              </div>
            </div>

            {deviceNames.length > 0 && (
              <div className="border-t border-kg-lightBorder pt-3 dark:border-kg-darkBorder">
                <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
                  Máy tính
                </p>
                <div className="flex flex-wrap gap-2">
                  <button
                    type="button"
                    onClick={() => setSelectedDeviceName(null)}
                    className={`rounded-full px-3 py-1.5 text-xs font-semibold transition ${
                      selectedDeviceName === null
                        ? 'bg-slate-900 text-white dark:bg-slate-100 dark:text-slate-900'
                        : 'border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300 dark:hover:bg-slate-700/70'
                    }`}
                  >
                    Tất cả máy
                  </button>
                  {deviceNames.map((name) => {
                    const active = selectedDeviceName === name;
                    return (
                      <button
                        key={name}
                        type="button"
                        onClick={() => setSelectedDeviceName(name)}
                        className={`inline-flex items-center gap-1.5 rounded-full px-3 py-1.5 text-xs font-semibold transition ${
                          active
                            ? 'bg-slate-900 text-white dark:bg-slate-100 dark:text-slate-900'
                            : 'border border-kg-lightBorder bg-kg-lightSubtle text-slate-700 hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-300 dark:hover:bg-slate-700/70'
                        }`}
                      >
                        <Monitor className="h-3.5 w-3.5" />
                        <span>{name}</span>
                      </button>
                    );
                  })}
                </div>
              </div>
            )}
          </div>
        </section>

        {/* Log Feed Grouped by Date */}
        {groupedLogs.length === 0 ? (
          <div className="flex flex-col items-center justify-center rounded-2xl border border-dashed border-kg-lightBorder bg-white px-6 py-12 text-center dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <div className="mb-3 flex h-12 w-12 items-center justify-center rounded-2xl bg-emerald-50 text-emerald-600 dark:bg-emerald-950/40 dark:text-emerald-400">
              <ShieldCheck className="h-6 w-6" />
            </div>
            <h2 className="text-base font-bold">Không có sự kiện chặn nào</h2>
            <p className="mt-1 max-w-xs text-sm text-slate-500 dark:text-slate-400">
              {selectedCategory === 'all' && !selectedDeviceName
                ? 'Khi PC của con truy cập trang web độc hại hoặc có cảnh báo bảo mật, lịch sử sẽ hiển thị tại đây.'
                : 'Không tìm thấy mục lịch sử nào phù hợp với bộ lọc hiện tại.'}
            </p>
          </div>
        ) : (
          <div className="space-y-5">
            {groupedLogs.map((group) => (
              <section key={group.header} className="space-y-2.5">
                <div className="flex items-center justify-between px-1">
                  <h2 className="text-xs font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">
                    {group.header}
                  </h2>
                  <span className="text-xs font-medium text-slate-400 tabular-nums dark:text-slate-500">
                    {group.items.length} mục
                  </span>
                </div>

                <div className="space-y-2.5">
                  {group.items.map((log) => {
                    const isAlert = isSecurityAlertLog(log);
                    return (
                      <article
                        key={log.id}
                        className={`rounded-2xl border p-3.5 shadow-sm transition ${
                          isAlert
                            ? 'border-red-300 bg-red-50/90 dark:border-red-500/40 dark:bg-red-950/30'
                            : 'border-kg-lightBorder bg-white dark:border-kg-darkBorder dark:bg-kg-darkSurface'
                        }`}
                      >
                        <div className="flex items-start gap-3">
                          <div
                            className={`mt-0.5 flex h-10 w-10 shrink-0 items-center justify-center rounded-xl ${
                              isAlert
                                ? 'bg-red-100 text-red-600 dark:bg-red-900/50 dark:text-red-400'
                                : 'bg-indigo-50 text-kg-accent dark:bg-indigo-950/50 dark:text-kg-accentDark'
                            }`}
                          >
                            {isAlert ? (
                              <ShieldAlert className="h-5 w-5" />
                            ) : (
                              <Globe className="h-5 w-5" />
                            )}
                          </div>

                          <div className="min-w-0 flex-1">
                            <div className="flex items-start justify-between gap-2">
                              <p
                                className={`break-all text-sm font-bold leading-snug ${
                                  isAlert
                                    ? 'text-red-900 dark:text-red-200'
                                    : 'text-slate-900 dark:text-slate-100'
                                }`}
                              >
                                {log.domain || '(Không rõ tên miền)'}
                              </p>
                              <span className="shrink-0 text-xs font-medium text-slate-500 tabular-nums dark:text-slate-400">
                                {formatClockTime(log.timestamp)}
                              </span>
                            </div>

                            <div className="mt-1.5 flex flex-wrap items-center gap-2">
                              <span
                                className={`inline-flex items-center rounded-full px-2.5 py-0.5 text-[11px] font-semibold ${
                                  isAlert
                                    ? 'bg-red-600 text-white dark:bg-red-500'
                                    : 'bg-kg-lightSubtle text-slate-700 dark:bg-kg-darkSubtle dark:text-slate-300'
                                }`}
                              >
                                {formatCategoryLabelVi(log.category)}
                              </span>
                              <span className="inline-flex items-center gap-1 text-xs text-slate-500 dark:text-slate-400">
                                <Monitor className="h-3.5 w-3.5" />
                                <span>{log.deviceName}</span>
                              </span>
                            </div>

                            {!isAlert && log.domain.trim() && (
                              <div className="mt-3 flex justify-end">
                                <button
                                  type="button"
                                  onClick={() =>
                                    setConfirmAction({
                                      type: 'allowDomain',
                                      domain: log.domain.trim(),
                                    })
                                  }
                                  className="inline-flex items-center gap-1.5 rounded-xl border border-emerald-200 bg-emerald-50 px-3 py-1.5 text-xs font-semibold text-emerald-700 transition hover:bg-emerald-100 dark:border-emerald-500/30 dark:bg-emerald-950/30 dark:text-emerald-300 dark:hover:bg-emerald-900/40"
                                >
                                  <CheckCircle2 className="h-3.5 w-3.5" />
                                  <span>Cho phép trang này</span>
                                </button>
                              </div>
                            )}
                          </div>
                        </div>
                      </article>
                    );
                  })}
                </div>
              </section>
            ))}
          </div>
        )}
      </main>

      {/* Disconnected Devices Cleanup Modal */}
      {disconnectedOpen && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-md overflow-hidden rounded-3xl border border-kg-lightBorder bg-white shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <div className="flex items-center justify-between border-b border-kg-lightBorder px-5 py-4 dark:border-kg-darkBorder">
              <div>
                <h2 className="text-base font-bold">Xóa lịch sử máy cũ</h2>
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Chọn các máy đã gỡ hoặc đang ngoại tuyến để dọn lịch sử chặn
                </p>
              </div>
              <button
                type="button"
                onClick={() => !busyAction && setDisconnectedOpen(false)}
                className="rounded-xl p-1.5 text-slate-500 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
                aria-label="Đóng"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="max-h-80 overflow-y-auto px-5 py-4">
              {loadingDisconnected ? (
                <div className="flex flex-col items-center justify-center gap-2 py-8 text-sm text-slate-500 dark:text-slate-400">
                  <Loader2 className="h-6 w-6 animate-spin text-kg-accent dark:text-kg-accentDark" />
                  <span>Đang kiểm tra lịch sử các máy không còn kết nối...</span>
                </div>
              ) : disconnectedGroups.length === 0 ? (
                <div className="py-8 text-center text-sm text-slate-500 dark:text-slate-400">
                  Tất cả lịch sử hiện tại đều thuộc các máy đang trực tuyến. Không có máy cũ cần dọn.
                </div>
              ) : (
                <div className="space-y-2.5">
                  {disconnectedGroups.map((group) => {
                    const checked = selectedGroupKeys.has(group.key);
                    return (
                      <button
                        key={group.key}
                        type="button"
                        onClick={() => toggleGroupKey(group.key)}
                        className={`flex w-full items-center justify-between gap-3 rounded-2xl border p-3 text-left transition ${
                          checked
                            ? 'border-kg-accent bg-indigo-50/70 dark:border-kg-accentDark dark:bg-indigo-950/30'
                            : 'border-kg-lightBorder bg-kg-lightSubtle/60 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/60'
                        }`}
                      >
                        <div className="flex min-w-0 items-center gap-3">
                          <div
                            className={`flex h-5 w-5 shrink-0 items-center justify-center rounded-md border ${
                              checked
                                ? 'border-kg-accent bg-kg-accent text-white dark:border-kg-accentDark dark:bg-kg-accentDark'
                                : 'border-slate-300 bg-white dark:border-slate-600 dark:bg-kg-darkBg'
                            }`}
                          >
                            {checked && <Check className="h-3.5 w-3.5" />}
                          </div>
                          <div className="min-w-0">
                            <p className="truncate text-sm font-semibold">{group.displayName}</p>
                            <span
                              className={`mt-0.5 inline-block rounded-full px-2 py-0.5 text-[11px] font-medium ${
                                group.isDeletedFromDevices
                                  ? 'bg-red-100 text-red-700 dark:bg-red-950/60 dark:text-red-300'
                                  : 'bg-amber-100 text-amber-800 dark:bg-amber-950/60 dark:text-amber-300'
                              }`}
                            >
                              {group.isDeletedFromDevices
                                ? 'Đã xóa khỏi danh sách máy'
                                : 'Đang ngoại tuyến'}
                            </span>
                          </div>
                        </div>
                        <span className="shrink-0 rounded-xl bg-white px-2.5 py-1 text-xs font-bold text-slate-700 tabular-nums shadow-sm dark:bg-kg-darkBg dark:text-slate-200">
                          {group.logCount} mục
                        </span>
                      </button>
                    );
                  })}
                </div>
              )}
            </div>

            <div className="flex items-center justify-end gap-2 border-t border-kg-lightBorder px-5 py-3.5 dark:border-kg-darkBorder">
              <button
                type="button"
                disabled={busyAction}
                onClick={() => setDisconnectedOpen(false)}
                className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                Đóng
              </button>
              <button
                type="button"
                disabled={
                  busyAction || loadingDisconnected || selectedDisconnectedLogIds.length === 0
                }
                onClick={handleConfirmDeleteDisconnected}
                className="inline-flex items-center gap-2 rounded-xl bg-red-600 px-4 py-2 text-sm font-semibold text-white transition hover:bg-red-700 disabled:opacity-50"
              >
                {busyAction && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>
                  Xóa{' '}
                  {selectedDisconnectedLogIds.length > 0
                    ? `(${selectedDisconnectedLogIds.length})`
                    : ''}
                </span>
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Generic Confirm Dialog */}
      {confirmAction && (
        <div className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 p-4 backdrop-blur-sm sm:items-center">
          <div className="w-full max-w-sm rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface">
            <h2 className="text-base font-bold">
              {confirmAction.type === 'delete30Days' && 'Xóa lịch sử cũ hơn 30 ngày?'}
              {confirmAction.type === 'deleteFiltered' && 'Xóa lịch sử đang lọc?'}
              {confirmAction.type === 'allowDomain' && 'Cho phép truy cập trang này?'}
            </h2>
            <p className="mt-2 text-sm text-slate-600 dark:text-slate-300">
              {confirmAction.type === 'delete30Days' &&
                'Toàn bộ bản ghi lịch sử chặn web cũ hơn 30 ngày trên Firestore sẽ bị xóa vĩnh viễn.'}
              {confirmAction.type === 'deleteFiltered' &&
                `Thao tác này sẽ xóa toàn bộ lịch sử thuộc nhóm "${getCategoryLabel(selectedCategory)}"${
                  selectedDeviceName ? ` của máy "${selectedDeviceName}"` : ' trên tất cả máy'
                }.`}
              {confirmAction.type === 'allowDomain' &&
                `Tên miền "${confirmAction.domain}" sẽ được thêm vào mục Ngoại lệ tên miền (Whitelist) để PC không chặn nhầm nữa.`}
            </p>
            <div className="mt-5 flex items-center justify-end gap-2">
              <button
                type="button"
                disabled={busyAction}
                onClick={() => setConfirmAction(null)}
                className="rounded-xl px-4 py-2 text-sm font-semibold text-slate-600 hover:bg-kg-lightSubtle dark:text-slate-300 dark:hover:bg-kg-darkSubtle"
              >
                Hủy
              </button>
              <button
                type="button"
                disabled={busyAction}
                onClick={handleRunConfirmAction}
                className={`inline-flex items-center gap-2 rounded-xl px-4 py-2 text-sm font-semibold text-white transition disabled:opacity-50 ${
                  confirmAction.type === 'allowDomain'
                    ? 'bg-emerald-600 hover:bg-emerald-700'
                    : 'bg-red-600 hover:bg-red-700'
                }`}
              >
                {busyAction && <Loader2 className="h-4 w-4 animate-spin" />}
                <span>
                  {confirmAction.type === 'allowDomain' ? 'Cho phép ngay' : 'Xác nhận xóa'}
                </span>
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
