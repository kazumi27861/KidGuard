import { useEffect, useId, useRef, useState } from 'react';
import { Html5Qrcode } from 'html5-qrcode';
import { AlertTriangle, Camera, RefreshCw, X } from 'lucide-react';

interface QrScannerModalProps {
  isOpen: boolean;
  onClose: () => void;
  onScanSuccess: (rawText: string) => void;
}

function formatCameraErrorVi(err: unknown): string {
  const raw =
    typeof err === 'string'
      ? err
      : err && typeof err === 'object' && 'message' in err
        ? String((err as { message?: unknown }).message || '')
        : '';
  const lower = raw.toLowerCase();

  if (
    lower.includes('notallowederror') ||
    lower.includes('permission denied') ||
    lower.includes('permission')
  ) {
    return 'Trình duyệt chưa được cấp quyền Camera. Hãy bấm biểu tượng ổ khóa trên thanh địa chỉ để cho phép truy cập Camera rồi thử lại.';
  }
  if (lower.includes('notfounderror') || lower.includes('no camera') || lower.includes('requested device not found')) {
    return 'Không tìm thấy camera sau trên thiết bị này. Bạn có thể chọn tệp JSON hoặc dán cấu hình thủ công.';
  }
  if (lower.includes('notreadableerror') || lower.includes('track start')) {
    return 'Camera đang được sử dụng bởi ứng dụng khác. Hãy đóng ứng dụng kia và thử lại.';
  }
  if (lower.includes('secure') || lower.includes('https')) {
    return 'Quét mã QR bằng Camera yêu cầu kết nối HTTPS an toàn (hoặc localhost).';
  }
  return raw
    ? `Không thể khởi động Camera (${raw}). Hãy kiểm tra quyền Camera hoặc dùng cách nhập JSON.`
    : 'Không thể khởi động Camera. Hãy kiểm tra quyền truy cập Camera hoặc chọn tệp JSON.';
}

export function QrScannerModal({ isOpen, onClose, onScanSuccess }: QrScannerModalProps) {
  const uniqueId = useId().replace(/:/g, '');
  const readerElementId = `kg-qr-reader-${uniqueId}`;

  const scannerRef = useRef<Html5Qrcode | null>(null);
  const handledRef = useRef(false);
  const onScanSuccessRef = useRef(onScanSuccess);
  const onCloseRef = useRef(onClose);

  const [status, setStatus] = useState<'starting' | 'scanning' | 'error'>('starting');
  const [errorMessage, setErrorMessage] = useState('');
  const [retryTick, setRetryTick] = useState(0);

  onScanSuccessRef.current = onScanSuccess;
  onCloseRef.current = onClose;

  useEffect(() => {
    if (!isOpen) return;

    let cancelled = false;
    handledRef.current = false;
    setStatus('starting');
    setErrorMessage('');

    const stopAndClear = async (instance: Html5Qrcode | null) => {
      if (!instance) return;
      try {
        if (instance.isScanning) {
          await instance.stop();
        }
      } catch {
        // Ignore stop race conditions
      }
      try {
        instance.clear();
      } catch {
        // Ignore DOM clear errors on unmount
      }
    };

    const startScanner = async () => {
      if (typeof window === 'undefined') return;

      if (!window.isSecureContext) {
        if (!cancelled) {
          setStatus('error');
          setErrorMessage(
            'Camera chỉ hoạt động trên trang HTTPS (hoặc localhost). Hãy mở Web App qua HTTPS hoặc nạp tệp google-services.json thay thế.',
          );
        }
        return;
      }

      if (!navigator.mediaDevices || typeof navigator.mediaDevices.getUserMedia !== 'function') {
        if (!cancelled) {
          setStatus('error');
          setErrorMessage(
            'Trình duyệt hiện tại không hỗ trợ truy cập Camera trực tiếp. Hãy chọn tệp JSON hoặc dán cấu hình thủ công.',
          );
        }
        return;
      }

      // Wait one animation frame to guarantee target container is mounted
      await new Promise((resolve) => window.requestAnimationFrame(() => resolve(undefined)));
      if (cancelled) return;

      const element = document.getElementById(readerElementId);
      if (!element) {
        setStatus('error');
        setErrorMessage('Không khởi tạo được khung camera. Vui lòng đóng và mở lại.');
        return;
      }

      const scanner = new Html5Qrcode(readerElementId, false);
      scannerRef.current = scanner;

      try {
        await scanner.start(
          { facingMode: 'environment' },
          {
            fps: 10,
            qrbox: { width: 230, height: 230 },
            aspectRatio: 1,
          },
          (decodedText) => {
            if (cancelled || handledRef.current) return;
            const trimmed = decodedText.trim();
            if (!trimmed) return;
            handledRef.current = true;
            void stopAndClear(scanner).finally(() => {
              if (scannerRef.current === scanner) {
                scannerRef.current = null;
              }
              onScanSuccessRef.current(trimmed);
            });
          },
          () => {
            // Frame without QR code: ignore quietly
          },
        );

        if (cancelled) {
          await stopAndClear(scanner);
          return;
        }
        setStatus('scanning');
      } catch (err) {
        await stopAndClear(scanner);
        if (scannerRef.current === scanner) {
          scannerRef.current = null;
        }
        if (!cancelled) {
          setStatus('error');
          setErrorMessage(formatCameraErrorVi(err));
        }
      }
    };

    void startScanner();

    return () => {
      cancelled = true;
      const active = scannerRef.current;
      scannerRef.current = null;
      void stopAndClear(active);
    };
  }, [isOpen, readerElementId, retryTick]);

  useEffect(() => {
    if (!isOpen) return;
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        onCloseRef.current();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [isOpen]);

  if (!isOpen) return null;

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Quét mã QR cấu hình từ KidGuard PC"
      className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/75 p-0 backdrop-blur-sm sm:items-center sm:p-4"
      onClick={onClose}
    >
      <div
        className="w-full max-w-md overflow-hidden rounded-t-3xl border border-kg-lightBorder bg-white shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface sm:rounded-3xl pb-safe"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="flex items-center justify-between border-b border-kg-lightBorder px-5 py-4 dark:border-kg-darkBorder">
          <div className="flex items-center gap-2.5">
            <div className="flex h-9 w-9 items-center justify-center rounded-xl bg-indigo-50 text-kg-accent dark:bg-kg-accentDark/20 dark:text-kg-accentDark">
              <Camera className="h-5 w-5" />
            </div>
            <div>
              <h2 className="text-base font-bold text-slate-900 dark:text-white">
                Quét mã QR từ PC
              </h2>
              <p className="text-xs text-slate-500 dark:text-slate-400">
                Hướng camera sau vào mã QR trên ứng dụng KidGuard PC
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onClose}
            aria-label="Đóng trình quét QR"
            className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-500 transition hover:bg-kg-lightSubtle hover:text-slate-800 dark:text-slate-400 dark:hover:bg-kg-darkSubtle dark:hover:text-white"
          >
            <X className="h-5 w-5" />
          </button>
        </div>

        <div className="p-5">
          <div className="relative overflow-hidden rounded-2xl border border-kg-lightBorder bg-slate-950 dark:border-kg-darkBorder">
            <div
              id={readerElementId}
              className="min-h-[280px] w-full [&_video]:h-full [&_video]:w-full [&_video]:object-cover"
            />

            {status === 'starting' && (
              <div className="absolute inset-0 flex flex-col items-center justify-center gap-2 bg-slate-950/80 text-white">
                <div className="h-8 w-8 animate-spin rounded-full border-2 border-indigo-400 border-t-transparent" />
                <p className="text-sm font-medium text-slate-200">Đang mở camera sau...</p>
              </div>
            )}

            {status === 'error' && (
              <div className="absolute inset-0 flex flex-col items-center justify-center gap-3 bg-slate-950/92 p-6 text-center">
                <div className="flex h-12 w-12 items-center justify-center rounded-2xl bg-kg-coral/20 text-kg-coral">
                  <AlertTriangle className="h-6 w-6" />
                </div>
                <p className="text-sm leading-relaxed text-slate-100">{errorMessage}</p>
                <button
                  type="button"
                  onClick={() => setRetryTick((t) => t + 1)}
                  className="inline-flex items-center gap-2 rounded-xl bg-kg-accent px-4 py-2.5 text-sm font-semibold text-white transition hover:bg-indigo-700"
                >
                  <RefreshCw className="h-4 w-4" />
                  Thử mở lại Camera
                </button>
              </div>
            )}
          </div>

          <p className="mt-3 text-center text-xs text-slate-500 dark:text-slate-400">
            Mẹo: Mở KidGuard PC → Cài đặt → Hiển thị mã QR kết nối điện thoại. Không quét tệp chứa{' '}
            <span className="font-semibold text-kg-coral">private_key</span>.
          </p>

          <button
            type="button"
            onClick={onClose}
            className="mt-4 w-full rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 transition hover:bg-slate-200/70 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200 dark:hover:bg-slate-700/70"
          >
            Đóng
          </button>
        </div>
      </div>
    </div>
  );
}
