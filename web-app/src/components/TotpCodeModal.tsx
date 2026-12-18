import { useEffect, useState } from 'react';
import { Copy, KeyRound, Loader2, RefreshCw, ShieldCheck, X } from 'lucide-react';

import { firestoreService } from '../services/firestoreService';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';
import {
  formatTotpCode,
  generateTotpCode,
  getCachedTotpSecret,
  getTotpRemainingSeconds,
  TOTP_STEP_SECONDS,
} from '../utils/totpGenerator';

function formatCountdownMMSS(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const mins = Math.floor(safe / 60);
  const secs = safe % 60;
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
}

interface TotpCodeDisplayProps {
  secretFromConfig: string;
  onShowToast: (msg: string) => void;
  compact?: boolean;
}

export function TotpCodeDisplay({
  secretFromConfig,
  onShowToast,
  compact = false,
}: TotpCodeDisplayProps) {
  const [now, setNow] = useState<Date>(() => new Date());
  const [localSecret, setLocalSecret] = useState<string>(() =>
    (secretFromConfig || getCachedTotpSecret()).trim(),
  );
  const [initializing, setInitializing] = useState(false);

  useEffect(() => {
    const resolved = (secretFromConfig || getCachedTotpSecret()).trim();
    if (resolved) {
      setLocalSecret(resolved);
    }
  }, [secretFromConfig]);

  useEffect(() => {
    const timer = window.setInterval(() => setNow(new Date()), 1000);
    return () => window.clearInterval(timer);
  }, []);

  const effectiveSecret = (secretFromConfig || localSecret || getCachedTotpSecret()).trim();
  const isOfflineCache = !secretFromConfig.trim() && Boolean(effectiveSecret);

  let code = '';
  let codeError = false;
  if (effectiveSecret) {
    try {
      code = generateTotpCode(effectiveSecret, now, TOTP_STEP_SECONDS);
    } catch {
      codeError = true;
    }
  }

  const remainingSeconds = getTotpRemainingSeconds(now, TOTP_STEP_SECONDS);
  const progressPct = Math.max(
    0,
    Math.min(100, Math.round((remainingSeconds / TOTP_STEP_SECONDS) * 100)),
  );

  const handleCopy = async () => {
    if (!code) return;
    try {
      await navigator.clipboard.writeText(code);
      onShowToast(`Đã sao chép mã 1 lần: ${formatTotpCode(code)}`);
    } catch {
      onShowToast('Không thể sao chép tự động. Hãy nhập trực tiếp 6 số trên PC.');
    }
  };

  const handleInitSecret = async () => {
    setInitializing(true);
    try {
      const secret = await firestoreService.ensureTotpSecretIfMissing(effectiveSecret);
      setLocalSecret(secret);
      onShowToast('Đã khởi tạo mã truy cập 1 lần cho gia đình.');
    } catch (err) {
      onShowToast(formatFirebaseError(err, 'Không thể khởi tạo mã truy cập 1 lần.'));
    } finally {
      setInitializing(false);
    }
  };

  if (!effectiveSecret || codeError) {
    return (
      <div className="rounded-2xl border border-dashed border-kg-lightBorder bg-kg-lightBg/80 p-4 text-center dark:border-kg-darkBorder dark:bg-kg-darkBg/60">
        <p className="text-sm font-semibold text-slate-700 dark:text-slate-200">
          Chưa đồng bộ khóa bí mật mã 1 lần
        </p>
        <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
          Khởi tạo một lần để PC và điện thoại cùng sinh chung mã 6 số đổi mỗi 15 phút (dùng được
          cả khi ngoại tuyến).
        </p>
        <button
          type="button"
          disabled={initializing}
          onClick={() => void handleInitSecret()}
          className="mt-3 inline-flex items-center gap-2 rounded-xl bg-kg-accent px-4 py-2 text-xs font-bold text-white shadow-sm transition hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
        >
          {initializing ? (
            <Loader2 className="h-3.5 w-3.5 animate-spin" />
          ) : (
            <RefreshCw className="h-3.5 w-3.5" />
          )}
          <span>Khởi tạo mã truy cập 1 lần</span>
        </button>
      </div>
    );
  }

  return (
    <div
      className={`rounded-2xl border border-indigo-200/80 bg-gradient-to-br from-indigo-50/90 via-white to-sky-50/80 dark:border-indigo-500/30 dark:from-indigo-950/50 dark:via-kg-darkSurface dark:to-sky-950/30 ${
        compact ? 'p-4' : 'p-5'
      }`}
    >
      <div className="flex items-center justify-between gap-2">
        <span className="inline-flex items-center gap-1.5 rounded-full bg-indigo-100/90 px-2.5 py-0.5 text-[11px] font-bold text-indigo-700 dark:bg-indigo-500/20 dark:text-indigo-200">
          <ShieldCheck className="h-3.5 w-3.5" />
          <span>{isOfflineCache ? 'Chế độ ngoại tuyến' : 'Chống nhìn trộm PIN'}</span>
        </span>
        <span className="text-xs font-semibold text-slate-600 tabular-nums dark:text-slate-300">
          Đổi sau {formatCountdownMMSS(remainingSeconds)}
        </span>
      </div>

      <div className="mt-3 flex items-center justify-between gap-3">
        <p className="font-mono text-4xl font-extrabold tracking-[0.18em] text-kg-accent tabular-nums dark:text-indigo-300 sm:text-[2.5rem]">
          {formatTotpCode(code)}
        </p>
        <button
          type="button"
          onClick={() => void handleCopy()}
          aria-label="Sao chép mã truy cập 1 lần"
          className="inline-flex shrink-0 items-center gap-1.5 rounded-xl border border-indigo-200 bg-white px-3 py-2 text-xs font-bold text-kg-accent shadow-sm transition hover:bg-indigo-50 dark:border-indigo-500/40 dark:bg-kg-darkBg dark:text-indigo-300 dark:hover:bg-indigo-500/15"
        >
          <Copy className="h-3.5 w-3.5" />
          <span>Sao chép</span>
        </button>
      </div>

      {/* Live 15-minute progress bar */}
      <div className="mt-3.5 h-2 w-full overflow-hidden rounded-full bg-indigo-100 dark:bg-indigo-950/80">
        <div
          className={`h-full rounded-full transition-all duration-1000 ${
            remainingSeconds <= 60
              ? 'bg-amber-500'
              : 'bg-gradient-to-r from-indigo-600 to-sky-500'
          }`}
          style={{ width: `${Math.max(2, progressPct)}%` }}
        />
      </div>

      <p className="mt-2.5 text-[11px] leading-relaxed text-slate-500 dark:text-slate-400">
        Nhập 6 chữ số này trên máy tính của bé thay cho PIN cố định. Mã tự đổi mỗi 15 phút và hoạt
        động 100% không cần mạng nhờ bộ nhớ đệm cục bộ.
      </p>
    </div>
  );
}

export function TotpCodeModal({
  secretFromConfig,
  onClose,
  onShowToast,
}: {
  secretFromConfig: string;
  onClose: () => void;
  onShowToast: (msg: string) => void;
}) {
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [onClose]);

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Mã truy cập 1 lần"
      className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
      onClick={onClose}
    >
      <div
        className="w-full max-w-md rounded-t-3xl border border-kg-lightBorder bg-white p-5 pb-safe shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface sm:rounded-3xl"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="mb-4 flex items-center justify-between gap-3">
          <div className="flex items-center gap-2.5">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center rounded-2xl bg-indigo-50 text-kg-accent dark:bg-indigo-500/15 dark:text-kg-accentDark">
              <KeyRound className="h-5 w-5" />
            </div>
            <div>
              <h2 className="text-base font-bold text-slate-900 dark:text-white">
                Mã truy cập 1 lần
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Mở khóa PC an toàn, không lộ mã PIN
              </p>
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="Đóng"
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle hover:text-slate-700 dark:hover:bg-kg-darkSubtle dark:hover:text-slate-200"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <TotpCodeDisplay secretFromConfig={secretFromConfig} onShowToast={onShowToast} />

        <button
          type="button"
          onClick={onClose}
          className="mt-4 w-full rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
        >
          Đóng
        </button>
      </div>
    </div>
  );
}
