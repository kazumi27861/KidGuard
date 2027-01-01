import { useEffect, useState, type ReactNode } from 'react';
import {
  AlertTriangle,
  Clock,
  Coins,
  MessageSquare,
  Pencil,
  Power,
  Send,
  Trash2,
  Wifi,
  WifiOff,
  X,
  XCircle,
} from 'lucide-react';

import { firestoreService } from '../services/firestoreService';
import { preferencesService } from '../services/preferencesService';
import { shutdownRegistry } from '../services/shutdownRegistry';
import type { DeviceStatus } from '../types/models';
import { isInternetPaused } from '../utils/defaults';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

function formatClockHHmm(date: Date = new Date()): string {
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`;
}

interface BottomSheetProps {
  title: string;
  subtitle?: string;
  icon: ReactNode;
  iconBgClass: string;
  busy?: boolean;
  onClose: () => void;
  children: ReactNode;
}

function BottomSheet({
  title,
  subtitle,
  icon,
  iconBgClass,
  busy = false,
  onClose,
  children,
}: BottomSheetProps) {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !busy) {
        onClose();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [busy, onClose]);

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label={title}
      className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
      onClick={() => {
        if (!busy) onClose();
      }}
    >
      <div
        className="max-h-[92vh] w-full max-w-lg overflow-y-auto rounded-t-3xl border border-kg-lightBorder bg-white shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface sm:rounded-3xl pb-safe"
        onClick={(e) => e.stopPropagation()}
      >
        {/* Mobile grab handle */}
        <div className="flex justify-center pt-2.5 sm:hidden">
          <div className="h-1.5 w-11 rounded-full bg-slate-200 dark:bg-slate-700" />
        </div>

        {/* Header */}
        <div className="flex items-start justify-between gap-3 border-b border-kg-lightBorder px-5 py-4 dark:border-kg-darkBorder">
          <div className="flex items-center gap-3 min-w-0">
            <div
              className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl ${iconBgClass}`}
            >
              {icon}
            </div>
            <div className="min-w-0">
              <h2 className="truncate text-base font-bold text-slate-900 dark:text-white">
                {title}
              </h2>
              {subtitle && (
                <p className="truncate text-xs text-slate-500 dark:text-slate-400">{subtitle}</p>
              )}
            </div>
          </div>

          <button
            type="button"
            onClick={onClose}
            disabled={busy}
            aria-label="Đóng hộp thoại"
            className="flex h-9 w-9 shrink-0 items-center justify-center rounded-xl text-slate-400 transition hover:bg-kg-lightSubtle hover:text-slate-700 disabled:opacity-40 dark:hover:bg-kg-darkSubtle dark:hover:text-slate-200"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <div className="px-5 py-4">{children}</div>
      </div>
    </div>
  );
}

/* -------------------------------------------------------------------------- */
/* 1. GrantTimeModal                                                          */
/* -------------------------------------------------------------------------- */

const GRANT_MINUTE_CHIPS = [5, 15, 30, 60] as const;

export function GrantTimeModal({
  device,
  onClose,
  onSuccess,
}: {
  device: DeviceStatus;
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [minutesInput, setMinutesInput] = useState('15');
  const [message, setMessage] = useState('');
  const [useRewardBank, setUseRewardBank] = useState(false);
  const [grantTarget, setGrantTarget] = useState<'use_now' | 'today_quota'>('use_now');
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const parsedMinutes = Number(minutesInput);
  const validMinutes =
    Number.isInteger(parsedMinutes) && parsedMinutes >= 1 && parsedMinutes <= 180
      ? parsedMinutes
      : null;

  const rewardBalance = Math.max(0, device.rewardBankMinutes);
  const canUseRewardBank = validMinutes !== null && rewardBalance >= validMinutes;
  const effectiveUseRewardBank = useRewardBank && canUseRewardBank;

  const handleSelectChip = (mins: number) => {
    setMinutesInput(String(mins));
    setError('');
    if (useRewardBank && rewardBalance < mins) {
      setUseRewardBank(false);
    }
  };

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    if (validMinutes === null) {
      setError('Vui lòng nhập số phút hợp lệ từ 1 đến 180.');
      return;
    }
    if (effectiveUseRewardBank && rewardBalance < validMinutes) {
      setError(`Ngân hàng phút thưởng chỉ còn ${rewardBalance} phút.`);
      return;
    }

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.grantTime({
        deviceId: device.deviceId,
        minutes: validMinutes,
        message: message.trim() || undefined,
        useRewardBank: effectiveUseRewardBank,
        grantTarget,
      });
      onSuccess(
        effectiveUseRewardBank
          ? `Đã đổi ${validMinutes} phút từ Phút thưởng cho ${device.deviceName}.`
          : grantTarget === 'today_quota'
            ? `Đã tăng hạn mức hôm nay +${validMinutes} phút cho ${device.deviceName}.`
            : `Đã cho thêm ${validMinutes} phút dùng ngay cho ${device.deviceName}.`,
      );
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể gửi lệnh cho thêm thời gian.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title="Cho thêm thời gian"
      subtitle={device.deviceName}
      icon={<Clock className="h-5 w-5" />}
      iconBgClass="bg-emerald-50 text-kg-emerald dark:bg-emerald-500/15"
      busy={submitting}
      onClose={onClose}
    >
      <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
        <div>
          <label className="mb-2 block text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
            Mục đích thêm giờ
          </label>
          <div className="grid grid-cols-2 gap-2">
            <button
              type="button"
              onClick={() => setGrantTarget('use_now')}
              className={`rounded-xl border px-3 py-2 text-xs font-bold transition ${
                grantTarget === 'use_now'
                  ? 'border-kg-emerald bg-kg-emerald text-white shadow-sm'
                  : 'border-kg-lightBorder bg-kg-lightBg text-slate-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
              }`}
            >
              Dùng ngay
            </button>
            <button
              type="button"
              onClick={() => setGrantTarget('today_quota')}
              className={`rounded-xl border px-3 py-2 text-xs font-bold transition ${
                grantTarget === 'today_quota'
                  ? 'border-kg-emerald bg-kg-emerald text-white shadow-sm'
                  : 'border-kg-lightBorder bg-kg-lightBg text-slate-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
              }`}
            >
              Tăng hạn mức hôm nay
            </button>
          </div>
          <p className="mt-1.5 text-[11px] text-slate-500 dark:text-slate-400">
            Đã dùng hôm nay: {Math.floor(device.dailyTotalActiveSeconds / 60)}p • Thưởng hiện tại: +
            {Math.floor(device.bonusSeconds / 60)}p → Sau khi lưu: +
            {Math.floor(device.bonusSeconds / 60) + (validMinutes ?? 0)}p. Không tự dời giờ ngủ.
          </p>
        </div>

        <div>
          <label className="mb-2 block text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
            Chọn nhanh số phút
          </label>
          <div className="flex flex-wrap gap-2 tabular-nums">
            {GRANT_MINUTE_CHIPS.map((mins) => {
              const selected = validMinutes === mins;
              return (
                <button
                  key={mins}
                  type="button"
                  onClick={() => handleSelectChip(mins)}
                  className={`rounded-xl border px-3.5 py-2 text-sm font-semibold transition ${
                    selected
                      ? 'border-kg-emerald bg-kg-emerald text-white shadow-sm'
                      : 'border-kg-lightBorder bg-kg-lightBg text-slate-700 hover:border-emerald-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
                  }`}
                >
                  +{mins}p
                </button>
              );
            })}
          </div>
        </div>

        <div>
          <label
            htmlFor="kg-grant-minutes"
            className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
          >
            Hoặc nhập số phút tùy chỉnh (1 – 180)
          </label>
          <input
            id="kg-grant-minutes"
            type="number"
            inputMode="numeric"
            min={1}
            max={180}
            value={minutesInput}
            onChange={(e) => {
              setMinutesInput(e.target.value);
              setError('');
              const num = Number(e.target.value);
              if (useRewardBank && (!Number.isFinite(num) || rewardBalance < num)) {
                setUseRewardBank(false);
              }
            }}
            placeholder="Ví dụ: 15"
            className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base font-semibold tabular-nums text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
          />
        </div>

        {/* Reward bank toggle */}
        <label
          className={`flex items-center justify-between gap-3 rounded-2xl border p-3.5 transition ${
            canUseRewardBank
              ? 'cursor-pointer border-amber-200 bg-amber-50/70 dark:border-amber-500/30 dark:bg-amber-500/10'
              : 'cursor-not-allowed border-kg-lightBorder bg-kg-lightSubtle/60 opacity-65 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/60'
          }`}
        >
          <div className="flex items-start gap-2.5 min-w-0">
            <Coins className="mt-0.5 h-5 w-5 shrink-0 text-kg-amber" />
            <div className="min-w-0">
              <p className="text-sm font-semibold text-slate-900 dark:text-white">
                Trừ vào Ngân hàng phút thưởng
              </p>
              <p className="text-xs text-slate-600 tabular-nums dark:text-slate-300">
                Hiện có: <span className="font-bold">{rewardBalance} phút</span>
                {!canUseRewardBank && validMinutes !== null
                  ? ` (không đủ để trừ ${validMinutes} phút)`
                  : ''}
              </p>
            </div>
          </div>

          <input
            type="checkbox"
            checked={effectiveUseRewardBank}
            disabled={!canUseRewardBank || submitting}
            onChange={(e) => setUseRewardBank(e.target.checked)}
            className="h-5 w-5 shrink-0 rounded accent-kg-amber text-base"
          />
        </label>

        <div>
          <label
            htmlFor="kg-grant-message"
            className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
          >
            Lời nhắn kèm theo (không bắt buộc)
          </label>
          <input
            id="kg-grant-message"
            type="text"
            value={message}
            onChange={(e) => setMessage(e.target.value)}
            placeholder="Ví dụ: Chơi hết giờ này thì nghỉ ngơi nhé con!"
            className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
          />
        </div>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}

        <div className="flex gap-2.5 pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
          >
            Hủy
          </button>
          <button
            type="submit"
            disabled={submitting || validMinutes === null}
            className="flex-[1.4] rounded-2xl bg-kg-emerald py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-emerald-600 disabled:opacity-50"
          >
            {submitting
              ? 'Đang gửi...'
              : validMinutes !== null
                ? `Cho thêm +${validMinutes} phút`
                : 'Xác nhận'}
          </button>
        </div>
      </form>
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 2. DenyTimeModal                                                           */
/* -------------------------------------------------------------------------- */

const DENY_PRESETS: ReadonlyArray<string> = [
  'Hôm nay con chơi đủ rồi, tắt máy nghỉ ngơi nhé!',
  'Con làm xong bài tập rồi bố/mẹ mới cho thêm nhé!',
  'Nghỉ mắt 15 phút đã rồi tính tiếp nha con!',
  'Đến giờ ăn cơm / sinh hoạt gia đình rồi con ơi!',
];

export function DenyTimeModal({
  device,
  onClose,
  onSuccess,
}: {
  device: DeviceStatus;
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [message, setMessage] = useState(DENY_PRESETS[0]);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const cleanMsg = message.trim() || DENY_PRESETS[0];
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'DENY',
        message: cleanMsg,
        lastActionSummary: `${actedBy} vừa từ chối xin thêm giờ lúc ${clock}`,
      });
      onSuccess(`Đã gửi thông báo từ chối tới ${device.deviceName}.`);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể gửi lệnh từ chối.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title="Từ chối xin thêm giờ"
      subtitle={device.deviceName}
      icon={<XCircle className="h-5 w-5" />}
      iconBgClass="bg-amber-50 text-kg-amber dark:bg-amber-500/15"
      busy={submitting}
      onClose={onClose}
    >
      <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
        <div>
          <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
            Câu nhắn nhanh
          </p>
          <div className="flex flex-col gap-2">
            {DENY_PRESETS.map((phrase) => {
              const selected = message.trim() === phrase;
              return (
                <button
                  key={phrase}
                  type="button"
                  onClick={() => setMessage(phrase)}
                  className={`rounded-2xl border px-3.5 py-2.5 text-left text-sm transition ${
                    selected
                      ? 'border-kg-amber bg-amber-50 font-semibold text-amber-900 dark:border-amber-500/60 dark:bg-amber-500/15 dark:text-amber-200'
                      : 'border-kg-lightBorder bg-kg-lightBg text-slate-700 hover:border-amber-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
                  }`}
                >
                  {phrase}
                </button>
              );
            })}
          </div>
        </div>

        <div>
          <label
            htmlFor="kg-deny-message"
            className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
          >
            Lời nhắn gửi hiển thị trên PC
          </label>
          <textarea
            id="kg-deny-message"
            rows={2}
            value={message}
            onChange={(e) => setMessage(e.target.value)}
            placeholder="Nhập lý do từ chối..."
            className="w-full resize-none rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
          />
        </div>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}

        <div className="flex gap-2.5 pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
          >
            Hủy
          </button>
          <button
            type="submit"
            disabled={submitting}
            className="flex-[1.4] rounded-2xl bg-kg-amber py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-amber-600 disabled:opacity-50"
          >
            {submitting ? 'Đang gửi...' : 'Gửi từ chối'}
          </button>
        </div>
      </form>
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 3. SendMessageModal                                                        */
/* -------------------------------------------------------------------------- */

const MESSAGE_PRESETS: ReadonlyArray<string> = [
  'Tắt máy đi ăn cơm nhé con!',
  'Đến giờ học bài rồi con ơi!',
  'Con nghỉ mắt 15 phút đi nhé!',
  'Tắt máy đi ngủ thôi con!',
];

export function SendMessageModal({
  device,
  onClose,
  onSuccess,
}: {
  device: DeviceStatus;
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [message, setMessage] = useState('');
  const [requireClose, setRequireClose] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const clean = message.trim();
    if (!clean) {
      setError('Vui lòng nhập nội dung lời nhắn hoặc chọn một mẫu có sẵn.');
      return;
    }

    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'SEND_MESSAGE',
        message: clean,
        requireClose,
        lastActionSummary: requireClose
          ? `${actedBy} gửi tin nhắn bắt buộc dừng lúc ${clock}`
          : `${actedBy} vừa gửi tin nhắn tới PC lúc ${clock}`,
      });
      onSuccess(`Đã gửi lời nhắn đến ${device.deviceName}.`);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể gửi tin nhắn tới máy tính.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title="Nhắn tin lên màn hình PC"
      subtitle={device.deviceName}
      icon={<MessageSquare className="h-5 w-5" />}
      iconBgClass="bg-indigo-50 text-kg-accent dark:bg-kg-accentDark/20 dark:text-kg-accentDark"
      busy={submitting}
      onClose={onClose}
    >
      <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
        <div>
          <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
            Mẫu lời nhắn 1 chạm
          </p>
          <div className="grid grid-cols-1 gap-2 sm:grid-cols-2">
            {MESSAGE_PRESETS.map((preset) => {
              const selected = message.trim() === preset;
              return (
                <button
                  key={preset}
                  type="button"
                  onClick={() => {
                    setMessage(preset);
                    setError('');
                  }}
                  className={`rounded-2xl border px-3.5 py-2.5 text-left text-sm transition ${
                    selected
                      ? 'border-kg-accent bg-indigo-50 font-semibold text-kg-accent dark:border-kg-accentDark dark:bg-kg-accentDark/20 dark:text-indigo-200'
                      : 'border-kg-lightBorder bg-kg-lightBg text-slate-700 hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200'
                  }`}
                >
                  {preset}
                </button>
              );
            })}
          </div>
        </div>

        <div>
          <label
            htmlFor="kg-send-message"
            className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
          >
            Nội dung lời nhắn <span className="text-kg-coral">*</span>
          </label>
          <textarea
            id="kg-send-message"
            rows={3}
            value={message}
            onChange={(e) => {
              setMessage(e.target.value);
              setError('');
            }}
            placeholder="Nhập tin nhắn hiển thị ngay trên màn hình của con..."
            className="w-full resize-none rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
          />
        </div>

        <label className="flex cursor-pointer items-center justify-between gap-3 rounded-2xl border border-kg-lightBorder bg-kg-lightBg p-3.5 transition hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/70">
          <div className="min-w-0">
            <p className="text-sm font-semibold text-slate-900 dark:text-white">
              Yêu cầu bắt buộc dừng/tắt ứng dụng
            </p>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              Hiển thị thông báo nổi bật và yêu cầu con dừng ứng dụng đang chơi
            </p>
          </div>
          <input
            type="checkbox"
            checked={requireClose}
            onChange={(e) => setRequireClose(e.target.checked)}
            disabled={submitting}
            className="h-5 w-5 shrink-0 rounded accent-kg-accent text-base"
          />
        </label>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}

        <div className="flex gap-2.5 pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
          >
            Hủy
          </button>
          <button
            type="submit"
            disabled={submitting || !message.trim()}
            className="inline-flex flex-[1.4] items-center justify-center gap-2 rounded-2xl bg-kg-accent py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
          >
            <Send className="h-4 w-4" />
            {submitting ? 'Đang gửi...' : 'Gửi lời nhắn'}
          </button>
        </div>
      </form>
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 4. ShutdownModal                                                           */
/* -------------------------------------------------------------------------- */

export function ShutdownModal({
  device,
  pendingDeadlineMs,
  onClose,
  onScheduled,
  onCancelled,
}: {
  device: DeviceStatus;
  pendingDeadlineMs?: number | null;
  onClose: () => void;
  onScheduled: (delaySeconds: number, msg: string) => void;
  onCancelled?: (msg: string) => void;
}) {
  const [step, setStep] = useState<1 | 2>(1);
  const [delaySeconds, setDelaySeconds] = useState<60 | 10>(60);
  const [message, setMessage] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [error, setError] = useState('');
  const [nowMs, setNowMs] = useState<number>(() => Date.now());

  const activeDeadlineMs = pendingDeadlineMs ?? shutdownRegistry.get(device.deviceId, nowMs);
  const remainingSec =
    activeDeadlineMs !== null && activeDeadlineMs > nowMs
      ? Math.max(0, Math.ceil((activeDeadlineMs - nowMs) / 1000))
      : 0;

  useEffect(() => {
    if (remainingSec <= 0) return;
    const timer = window.setInterval(() => setNowMs(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [remainingSec]);

  const handleCancelPendingShutdown = async () => {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    setCancelling(true);
    setError('');
    try {
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'CANCEL_SHUTDOWN',
        lastActionSummary: `${actedBy} vừa hủy lệnh tắt máy lúc ${clock}`,
      });
      shutdownRegistry.clear(device.deviceId);
      const msg = `Đã hủy hẹn tắt máy cho ${device.deviceName}.`;
      onCancelled?.(msg);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể hủy lệnh tắt máy.'));
    } finally {
      setCancelling(false);
    }
  };

  const handleConfirmShutdown = async () => {
    const actedBy = preferencesService.getParentRole();
    const clock = formatClockHHmm();
    const cleanMsg = message.trim();

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.sendCommand({
        deviceId: device.deviceId,
        type: 'SHUTDOWN',
        delaySeconds,
        message: cleanMsg || undefined,
        lastActionSummary: `${actedBy} đã hẹn tắt máy (${delaySeconds}s) lúc ${clock}`,
      });
      shutdownRegistry.set(device.deviceId, Date.now() + Math.max(1, delaySeconds) * 1000);
      onScheduled(
        delaySeconds,
        `Đã hẹn tắt ${device.deviceName} sau ${delaySeconds} giây.`,
      );
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể gửi lệnh tắt máy.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title={step === 1 ? 'Tắt máy tính từ xa' : 'Xác nhận tắt máy tính'}
      subtitle={device.deviceName}
      icon={<Power className="h-5 w-5" />}
      iconBgClass="bg-red-50 text-kg-coral dark:bg-red-500/15"
      busy={submitting || cancelling}
      onClose={onClose}
    >
      {remainingSec > 0 && (
        <div className="mb-4 rounded-2xl border border-rose-300 bg-rose-50 p-3.5 dark:border-rose-500/40 dark:bg-rose-500/15">
          <div className="flex items-center gap-2 text-sm font-bold text-rose-700 dark:text-rose-200">
            <Power className="h-4 w-4 shrink-0 animate-pulse text-rose-600 dark:text-rose-300" />
            <span className="tabular-nums">
              Đang hẹn tắt máy sau {remainingSec} giây
            </span>
          </div>
          <p className="mt-1 text-xs text-rose-600/90 dark:text-rose-300/90">
            Bấm nút bên dưới để hủy lệnh tắt máy ngay lập tức trên {device.deviceName}.
          </p>
          <button
            type="button"
            disabled={cancelling || submitting}
            onClick={() => void handleCancelPendingShutdown()}
            className="mt-3 w-full rounded-xl bg-rose-600 py-2.5 text-sm font-bold text-white shadow-sm transition hover:bg-rose-700 disabled:opacity-50"
          >
            {cancelling ? 'Đang gửi lệnh hủy...' : 'Hủy hẹn tắt máy'}
          </button>
        </div>
      )}

      {step === 1 ? (
        <div className="space-y-4">
          <div>
            <p className="mb-2 text-xs font-semibold uppercase tracking-wide text-slate-500 dark:text-slate-400">
              Chọn thời gian đếm ngược trước khi tắt
            </p>
            <div className="grid grid-cols-2 gap-2.5 tabular-nums">
              <button
                type="button"
                onClick={() => setDelaySeconds(60)}
                className={`rounded-2xl border p-3.5 text-left transition ${
                  delaySeconds === 60
                    ? 'border-kg-coral bg-red-50/80 dark:border-red-500/60 dark:bg-red-500/15'
                    : 'border-kg-lightBorder bg-kg-lightBg dark:border-kg-darkBorder dark:bg-kg-darkSubtle'
                }`}
              >
                <p className="text-base font-bold text-slate-900 dark:text-white">60 giây</p>
                <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                  Khuyên dùng – đủ thời gian lưu bài
                </p>
              </button>

              <button
                type="button"
                onClick={() => setDelaySeconds(10)}
                className={`rounded-2xl border p-3.5 text-left transition ${
                  delaySeconds === 10
                    ? 'border-kg-coral bg-red-50/80 dark:border-red-500/60 dark:bg-red-500/15'
                    : 'border-kg-lightBorder bg-kg-lightBg dark:border-kg-darkBorder dark:bg-kg-darkSubtle'
                }`}
              >
                <p className="text-base font-bold text-slate-900 dark:text-white">10 giây</p>
                <p className="mt-0.5 text-xs text-slate-500 dark:text-slate-400">
                  Tắt nhanh khẩn cấp
                </p>
              </button>
            </div>
          </div>

          <div>
            <label
              htmlFor="kg-shutdown-message"
              className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
            >
              Lời nhắn trước khi tắt máy (không bắt buộc)
            </label>
            <input
              id="kg-shutdown-message"
              type="text"
              value={message}
              onChange={(e) => setMessage(e.target.value)}
              placeholder="Ví dụ: Đã đến giờ đi ngủ, máy sẽ tắt ngay nhé con!"
              className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none transition focus:border-kg-coral focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
            />
          </div>

          {error && (
            <div
              role="alert"
              className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
            >
              {error}
            </div>
          )}

          <div className="flex gap-2.5 pt-1">
            <button
              type="button"
              onClick={onClose}
              className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
            >
              Hủy
            </button>
            <button
              type="button"
              onClick={() => setStep(2)}
              className="flex-[1.4] rounded-2xl bg-kg-coral py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-red-600"
            >
              Tiếp tục
            </button>
          </div>
        </div>
      ) : (
        <div className="space-y-4">
          <div className="rounded-2xl border border-red-200 bg-red-50/90 p-4 dark:border-red-500/30 dark:bg-red-500/10">
            <div className="flex items-start gap-3">
              <AlertTriangle className="mt-0.5 h-5 w-5 shrink-0 text-kg-coral" />
              <div className="space-y-1 text-sm text-slate-800 dark:text-slate-100">
                <p className="font-semibold">
                  Máy tính <span className="text-kg-coral">{device.deviceName}</span> sẽ tắt nguồn
                  sau <span className="tabular-nums font-bold">{delaySeconds} giây</span>.
                </p>
                <p className="text-xs text-slate-600 dark:text-slate-300">
                  Mọi tài liệu chưa lưu có thể bị mất. Sau khi gửi, bạn vẫn có thể bấm Hủy tắt máy
                  trong thời gian đếm ngược.
                </p>
                {message.trim() && (
                  <p className="mt-2 rounded-xl bg-white/80 px-3 py-2 text-xs italic text-slate-700 dark:bg-kg-darkBg/70 dark:text-slate-200">
                    &ldquo;{message.trim()}&rdquo;
                  </p>
                )}
              </div>
            </div>
          </div>

          {error && (
            <div
              role="alert"
              className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
            >
              {error}
            </div>
          )}

          {error && (
            <div
              role="alert"
              className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
            >
              {error}
            </div>
          )}

          <div className="flex gap-2.5 pt-1">
            <button
              type="button"
              onClick={() => setStep(1)}
              disabled={submitting}
              className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
            >
              Quay lại
            </button>
            <button
              type="button"
              onClick={() => void handleConfirmShutdown()}
              disabled={submitting}
              className="flex-[1.5] rounded-2xl bg-kg-coral py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-red-600 disabled:opacity-50"
            >
              {submitting ? 'Đang gửi lệnh...' : `Xác nhận tắt (${delaySeconds}s)`}
            </button>
          </div>
        </div>
      )}
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 5. RenameDeviceModal                                                       */
/* -------------------------------------------------------------------------- */

export function RenameDeviceModal({
  device,
  onClose,
  onSuccess,
}: {
  device: DeviceStatus;
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [name, setName] = useState(device.deviceName);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const clean = name.trim();
    if (!clean) {
      setError('Tên thiết bị không được để trống.');
      return;
    }

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.renameDevice(device.deviceId, clean);
      onSuccess(`Đã đổi tên máy thành "${clean}".`);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể đổi tên thiết bị.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title="Đổi tên thiết bị"
      subtitle={`ID: ${device.deviceId}`}
      icon={<Pencil className="h-5 w-5" />}
      iconBgClass="bg-indigo-50 text-kg-accent dark:bg-kg-accentDark/20 dark:text-kg-accentDark"
      busy={submitting}
      onClose={onClose}
    >
      <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
        <div>
          <label
            htmlFor="kg-rename-device"
            className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
          >
            Tên hiển thị mới
          </label>
          <input
            id="kg-rename-device"
            type="text"
            value={name}
            onChange={(e) => {
              setName(e.target.value);
              setError('');
            }}
            maxLength={60}
            autoFocus
            placeholder="Ví dụ: Máy tính học bài của Bin"
            className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
          />
        </div>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}

        <div className="flex gap-2.5 pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
          >
            Hủy
          </button>
          <button
            type="submit"
            disabled={submitting || !name.trim()}
            className="flex-[1.4] rounded-2xl bg-kg-accent py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark dark:hover:bg-indigo-500"
          >
            {submitting ? 'Đang lưu...' : 'Lưu tên mới'}
          </button>
        </div>
      </form>
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 6. DeleteDevicesModal                                                      */
/* -------------------------------------------------------------------------- */

export function DeleteDevicesModal({
  targets,
  onClose,
  onSuccess,
}: {
  targets: DeviceStatus[];
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [deleteBlockedLogs, setDeleteBlockedLogs] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const handleConfirmDelete = async () => {
    if (targets.length === 0) return;

    setSubmitting(true);
    setError('');
    try {
      await firestoreService.deleteDevices({
        targets,
        deleteBlockedLogs,
      });
      const label =
        targets.length === 1
          ? `Đã gỡ và xóa thiết bị "${targets[0].deviceName}".`
          : `Đã gỡ và xóa ${targets.length} thiết bị đã chọn.`;
      onSuccess(label);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể xóa thiết bị. Vui lòng thử lại.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title={targets.length === 1 ? 'Gỡ & Xóa thiết bị' : `Gỡ & Xóa ${targets.length} thiết bị`}
      subtitle="Hành động này không thể hoàn tác"
      icon={<Trash2 className="h-5 w-5" />}
      iconBgClass="bg-red-50 text-kg-coral dark:bg-red-500/15"
      busy={submitting}
      onClose={onClose}
    >
      <div className="space-y-4">
        <div className="rounded-2xl border border-red-200/80 bg-red-50/70 p-3.5 text-sm text-slate-800 dark:border-red-500/30 dark:bg-red-500/10 dark:text-slate-100">
          <p className="font-semibold text-kg-coral">
            Danh sách máy sẽ bị gỡ khỏi tài khoản gia đình:
          </p>
          <ul className="mt-2 max-h-40 space-y-1.5 overflow-y-auto">
            {targets.map((device) => (
              <li
                key={device.deviceId}
                className="flex items-center justify-between gap-2 rounded-xl bg-white/80 px-3 py-2 text-xs font-medium text-slate-800 dark:bg-kg-darkBg/70 dark:text-slate-200"
              >
                <span className="truncate font-semibold">{device.deviceName}</span>
                <span className="shrink-0 font-mono text-[11px] text-slate-400">
                  {device.deviceId}
                </span>
              </li>
            ))}
          </ul>
          <p className="mt-2.5 text-xs text-slate-600 dark:text-slate-300">
            Mặc định KidGuard giữ lại lịch sử sử dụng để bạn có thể nối lại máy tính này về sau.
            Nếu máy đang trực tuyến, KidGuard sẽ tự gửi lệnh ngắt liên kết (UNLINK).
          </p>
        </div>

        <label className="flex cursor-pointer items-center justify-between gap-3 rounded-2xl border border-kg-lightBorder bg-kg-lightBg p-3.5 dark:border-kg-darkBorder dark:bg-kg-darkSubtle/70">
          <span className="text-sm font-medium text-slate-800 dark:text-slate-100">
            Xóa thêm nhật ký chặn web của các máy này (không xóa thống kê ngày)
          </span>
          <input
            type="checkbox"
            checked={deleteBlockedLogs}
            onChange={(e) => setDeleteBlockedLogs(e.target.checked)}
            disabled={submitting}
            className="h-5 w-5 shrink-0 rounded accent-kg-coral text-base"
          />
        </label>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}

        <div className="flex gap-2.5 pt-1">
          <button
            type="button"
            onClick={onClose}
            disabled={submitting}
            className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
          >
            Hủy
          </button>
          <button
            type="button"
            onClick={() => void handleConfirmDelete()}
            disabled={submitting || targets.length === 0}
            className="flex-[1.5] rounded-2xl bg-kg-coral py-3 text-sm font-semibold text-white shadow-sm transition hover:bg-red-600 disabled:opacity-50"
          >
            {submitting ? 'Đang gỡ & xóa...' : 'Xác nhận xóa'}
          </button>
        </div>
      </div>
    </BottomSheet>
  );
}

/* -------------------------------------------------------------------------- */
/* 7. PauseInternetModal                                                      */
/* -------------------------------------------------------------------------- */

export function PauseInternetModal({
  device,
  onClose,
  onSuccess,
}: {
  device: DeviceStatus;
  onClose: () => void;
  onSuccess: (msg: string) => void;
}) {
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const paused = isInternetPaused(device);

  const handleApply = async (options: { paused: boolean; durationMinutes?: number | null }) => {
    setSubmitting(true);
    setError('');
    try {
      await firestoreService.setPauseInternet(device.deviceId, options);
      const msg = options.paused
        ? options.durationMinutes
          ? `Đã cắt mạng ${device.deviceName} trong ${options.durationMinutes} phút.`
          : `Đã cắt mạng ${device.deviceName} cho đến khi bạn mở lại.`
        : `Đã mở lại mạng Internet cho ${device.deviceName}.`;
      onSuccess(msg);
      onClose();
    } catch (err) {
      setError(formatFirebaseError(err, 'Không thể thay đổi trạng thái mạng.'));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <BottomSheet
      title={paused ? 'Quản lý Cắt mạng' : 'Cắt mạng tạm thời'}
      subtitle={device.deviceName}
      icon={paused ? <Wifi className="h-5 w-5" /> : <WifiOff className="h-5 w-5" />}
      iconBgClass={
        paused
          ? 'bg-emerald-50 text-emerald-600 dark:bg-emerald-500/15 dark:text-emerald-400'
          : 'bg-rose-50 text-kg-coral dark:bg-rose-500/15'
      }
      busy={submitting}
      onClose={onClose}
    >
      <div className="space-y-4">
        <p className="text-xs leading-relaxed text-slate-600 dark:text-slate-300">
          Chặn toàn bộ kết nối web/game trực tuyến trên PC nhưng vẫn giữ máy mở để bé làm việc
          offline (Word, PowerPoint, Paint...) và giữ kết nối điều khiển của phụ huynh.
        </p>

        {paused && (
          <button
            type="button"
            disabled={submitting}
            onClick={() => void handleApply({ paused: false, durationMinutes: null })}
            className="flex w-full items-center justify-center gap-2 rounded-2xl bg-emerald-600 py-3.5 text-sm font-bold text-white shadow-sm transition hover:bg-emerald-700 disabled:opacity-50"
          >
            <Wifi className="h-4 w-4" />
            <span>{submitting ? 'Đang xử lý...' : 'Mở lại mạng ngay'}</span>
          </button>
        )}

        <div className="grid grid-cols-2 gap-2.5">
          <button
            type="button"
            disabled={submitting}
            onClick={() => void handleApply({ paused: true, durationMinutes: 30 })}
            className="rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3.5 text-sm font-bold text-slate-800 transition hover:border-rose-300 hover:bg-rose-50 hover:text-rose-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-white dark:hover:border-rose-500/50 dark:hover:bg-rose-500/15"
          >
            Cắt mạng 30 phút
          </button>
          <button
            type="button"
            disabled={submitting}
            onClick={() => void handleApply({ paused: true, durationMinutes: 60 })}
            className="rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3.5 text-sm font-bold text-slate-800 transition hover:border-rose-300 hover:bg-rose-50 hover:text-rose-700 disabled:opacity-50 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-white dark:hover:border-rose-500/50 dark:hover:bg-rose-500/15"
          >
            Cắt mạng 60 phút
          </button>
        </div>

        <button
          type="button"
          disabled={submitting}
          onClick={() => void handleApply({ paused: true, durationMinutes: null })}
          className="flex w-full items-center justify-center gap-2 rounded-2xl border border-rose-300 bg-rose-50 py-3 text-sm font-bold text-rose-700 transition hover:bg-rose-100 disabled:opacity-50 dark:border-rose-500/40 dark:bg-rose-500/15 dark:text-rose-300"
        >
          <WifiOff className="h-4 w-4" />
          <span>Cắt mạng cho đến khi bật lại</span>
        </button>

        {error && (
          <div
            role="alert"
            className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
          >
            {error}
          </div>
        )}
      </div>
    </BottomSheet>
  );
}
