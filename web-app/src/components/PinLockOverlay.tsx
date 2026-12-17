import { useCallback, useEffect, useState } from 'react';
import { Delete, ShieldCheck } from 'lucide-react';

import { preferencesService } from '../services/preferencesService';

interface PinLockOverlayProps {
  onUnlocked: () => void;
}

const KEYPAD_ROWS: ReadonlyArray<ReadonlyArray<string>> = [
  ['1', '2', '3'],
  ['4', '5', '6'],
  ['7', '8', '9'],
  ['', '0', 'BACKSPACE'],
];

export function PinLockOverlay({ onUnlocked }: PinLockOverlayProps) {
  const [pin, setPin] = useState('');
  const [error, setError] = useState('');
  const [shaking, setShaking] = useState(false);
  const [verifying, setVerifying] = useState(false);

  const triggerErrorShake = useCallback((message: string) => {
    setError(message);
    setShaking(true);
    window.setTimeout(() => {
      setShaking(false);
      setPin('');
    }, 420);
  }, []);

  const handleDigit = useCallback(
    async (digit: string) => {
      if (verifying || shaking || pin.length >= 4) return;
      const next = `${pin}${digit}`;
      setPin(next);
      setError('');

      if (next.length === 4) {
        setVerifying(true);
        try {
          const valid = await preferencesService.verifyAppLockPin(next);
          if (valid) {
            onUnlocked();
          } else {
            triggerErrorShake('Mã PIN không đúng. Vui lòng thử lại.');
          }
        } catch {
          triggerErrorShake('Không thể kiểm tra mã PIN. Vui lòng thử lại.');
        } finally {
          setVerifying(false);
        }
      }
    },
    [onUnlocked, pin, shaking, triggerErrorShake, verifying],
  );

  const handleBackspace = useCallback(() => {
    if (verifying || shaking) return;
    setPin((prev) => prev.slice(0, -1));
    setError('');
  }, [shaking, verifying]);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (/^\d$/.test(event.key)) {
        event.preventDefault();
        void handleDigit(event.key);
      } else if (event.key === 'Backspace') {
        event.preventDefault();
        handleBackspace();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [handleBackspace, handleDigit]);

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Mở khóa KidGuard bằng mã PIN"
      className="fixed inset-0 z-50 flex flex-col items-center justify-center bg-kg-lightBg/90 px-6 py-8 backdrop-blur-xl dark:bg-kg-darkBg/92 pt-safe pb-safe"
    >
      <div className="flex w-full max-w-xs flex-col items-center">
        <div className="hero-gradient mb-4 flex h-16 w-16 items-center justify-center rounded-[22px] text-white shadow-lg shadow-indigo-500/25">
          <ShieldCheck className="h-8 w-8" />
        </div>

        <h1 className="text-xl font-bold tracking-tight text-slate-900 dark:text-white">
          Khóa Phụ huynh KidGuard
        </h1>
        <p className="mt-1.5 text-center text-sm text-slate-500 dark:text-slate-400">
          Nhập mã PIN 4 chữ số để tiếp tục quản lý thiết bị
        </p>

        {/* PIN dots indicator */}
        <div
          className={`mt-7 flex items-center justify-center gap-4 transition-transform duration-100 ${
            shaking ? 'animate-pulse -translate-x-2' : ''
          }`}
          style={
            shaking
              ? { animation: 'kg-pin-shake 0.36s cubic-bezier(.36,.07,.19,.97) both' }
              : undefined
          }
          aria-live="polite"
        >
          {[0, 1, 2, 3].map((idx) => {
            const filled = idx < pin.length;
            return (
              <div
                key={idx}
                className={`h-4 w-4 rounded-full border-2 transition-all duration-150 ${
                  error
                    ? 'border-kg-coral bg-kg-coral scale-110'
                    : filled
                      ? 'border-kg-accent bg-kg-accent scale-110 dark:border-kg-accentDark dark:bg-kg-accentDark'
                      : 'border-slate-300 bg-transparent dark:border-slate-600'
                }`}
              />
            );
          })}
        </div>

        <div className="mt-3 min-h-[22px] text-center">
          {error ? (
            <p className="text-xs font-medium text-kg-coral" role="alert">
              {error}
            </p>
          ) : (
            <span className="text-xs text-slate-400 dark:text-slate-500">
              {verifying ? 'Đang xác thực...' : 'Bảo vệ chống trẻ tự ý đổi cài đặt'}
            </span>
          )}
        </div>

        {/* Numeric keypad */}
        <div className="mt-6 grid w-full max-w-[268px] grid-cols-3 gap-3.5 tabular-nums">
          {KEYPAD_ROWS.flat().map((key, index) => {
            if (key === '') {
              return <div key={`empty-${index}`} className="h-16" aria-hidden="true" />;
            }

            if (key === 'BACKSPACE') {
              return (
                <button
                  key="backspace"
                  type="button"
                  onClick={handleBackspace}
                  disabled={verifying || pin.length === 0}
                  aria-label="Xóa chữ số vừa nhập"
                  className="flex h-16 items-center justify-center rounded-2xl border border-kg-lightBorder bg-white/80 text-slate-700 shadow-sm transition active:scale-95 disabled:opacity-40 dark:border-kg-darkBorder dark:bg-kg-darkSurface/90 dark:text-slate-200"
                >
                  <Delete className="h-6 w-6" />
                </button>
              );
            }

            return (
              <button
                key={key}
                type="button"
                onClick={() => void handleDigit(key)}
                disabled={verifying}
                className="flex h-16 items-center justify-center rounded-2xl border border-kg-lightBorder bg-white text-2xl font-semibold text-slate-900 shadow-sm transition hover:border-indigo-300 hover:bg-indigo-50/50 active:scale-95 active:bg-indigo-100/70 disabled:opacity-60 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:text-white dark:hover:border-kg-accentDark/60 dark:hover:bg-kg-darkSubtle"
              >
                {key}
              </button>
            );
          })}
        </div>
      </div>

      <style>{`
        @keyframes kg-pin-shake {
          10%, 90% { transform: translateX(-4px); }
          20%, 80% { transform: translateX(6px); }
          30%, 50%, 70% { transform: translateX(-8px); }
          40%, 60% { transform: translateX(8px); }
        }
      `}</style>
    </div>
  );
}
