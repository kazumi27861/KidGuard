import { useState } from 'react';
import { PlusSquare, Share, X } from 'lucide-react';

import { preferencesService } from '../services/preferencesService';
import {
  isIosDevice,
  isSafariBrowser,
  isStandalonePwa,
} from '../services/webPushService';

export function IosInstallPrompt() {
  const [visible, setVisible] = useState<boolean>(() => {
    return (
      isIosDevice() &&
      isSafariBrowser() &&
      !isStandalonePwa() &&
      !preferencesService.isIosBannerDismissed()
    );
  });

  if (!visible) return null;

  const handleDismiss = () => {
    preferencesService.dismissIosBanner();
    setVisible(false);
  };

  return (
    <div
      role="region"
      aria-label="Hướng dẫn cài đặt ứng dụng trên iOS"
      className="mx-auto mb-3 w-full max-w-2xl rounded-2xl border border-indigo-200/80 bg-white/95 p-3.5 shadow-sm backdrop-blur-md dark:border-kg-darkBorder dark:bg-kg-darkSurface/95"
    >
      <div className="flex items-start gap-3">
        <div className="hero-gradient flex h-9 w-9 shrink-0 items-center justify-center rounded-xl text-white shadow-sm">
          <Share className="h-4 w-4" aria-hidden="true" />
        </div>

        <div className="min-w-0 flex-1">
          <p className="text-xs font-semibold uppercase tracking-wide text-kg-accent dark:text-kg-accentDark">
            Cài đặt KidGuard trên iPhone / iPad
          </p>
          <p className="mt-1 text-sm leading-relaxed text-slate-700 dark:text-slate-200">
            Bấm biểu tượng{' '}
            <span className="inline-flex items-center gap-1 font-semibold text-kg-accent dark:text-kg-accentDark">
              <Share className="inline h-3.5 w-3.5" aria-hidden="true" />
              Chia sẻ (Share)
            </span>{' '}
            ở đáy màn hình → Chọn{' '}
            <span className="inline-flex items-center gap-1 font-semibold text-slate-900 dark:text-white">
              <PlusSquare className="inline h-3.5 w-3.5" aria-hidden="true" />
              &apos;Thêm vào Màn hình chính&apos;
            </span>{' '}
            để dùng toàn màn hình và nhận thông báo đẩy
          </p>
        </div>

        <button
          type="button"
          onClick={handleDismiss}
          aria-label="Đóng hướng dẫn cài đặt iOS"
          className="flex h-8 w-8 shrink-0 items-center justify-center rounded-xl text-slate-400 transition-colors hover:bg-kg-lightSubtle hover:text-slate-700 dark:text-slate-400 dark:hover:bg-kg-darkSubtle dark:hover:text-slate-100"
        >
          <X className="h-4 w-4" />
        </button>
      </div>
    </div>
  );
}
