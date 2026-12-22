import { useRef, useState } from 'react';
import {
  createUserWithEmailAndPassword,
  sendPasswordResetEmail,
  signInWithEmailAndPassword,
} from 'firebase/auth';
import {
  Cloud,
  Eye,
  EyeOff,
  FileJson,
  KeyRound,
  Lock,
  Mail,
  QrCode,
  Server,
  ShieldCheck,
  SlidersHorizontal,
  Upload,
  X,
} from 'lucide-react';

import { QrScannerModal } from '../components/QrScannerModal';
import { isCloudDefaultsConfigured } from '../config/cloudDefaults';
import { firebaseClient } from '../services/firebaseClient';
import { firestoreService } from '../services/firestoreService';
import { getSavedSelfHostedVapidKey, setCustomVapidKey } from '../services/webPushService';
import type { ConnectionMode } from '../types/models';
import { parseFirebaseConfigInput } from '../utils/firebaseConfigParser';
import { formatFirebaseError } from '../utils/firebaseErrorFormatter';

interface LoginScreenProps {
  onAuthSuccess: () => void;
  onShowToast: (msg: string) => void;
}

type AuthTab = 'login' | 'signup';

const AUTH_TIMEOUT_MS = 25_000;

function withAuthTimeout<T>(promise: Promise<T>): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = window.setTimeout(() => {
      const timeoutErr = new Error('Kết nối tới máy chủ quá thời gian chờ. Vui lòng kiểm tra mạng và thử lại.');
      timeoutErr.name = 'TimeoutError';
      reject(timeoutErr);
    }, AUTH_TIMEOUT_MS);
    promise.then(
      (val) => {
        window.clearTimeout(timer);
        resolve(val);
      },
      (err) => {
        window.clearTimeout(timer);
        reject(err);
      },
    );
  });
}

export function LoginScreen({ onAuthSuccess, onShowToast }: LoginScreenProps) {
  const [authTab, setAuthTab] = useState<AuthTab>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  // Connection mode display state synced with firebaseClient
  const [connectionMode, setConnectionMode] = useState<ConnectionMode>(
    () => firebaseClient.connectionMode,
  );
  const [activeProjectId, setActiveProjectId] = useState<string>(
    () => firebaseClient.activeConfig?.projectId || '',
  );

  // Forgot password modal
  const [forgotOpen, setForgotOpen] = useState(false);
  const [resetEmail, setResetEmail] = useState('');
  const [resetSending, setResetSending] = useState(false);
  const [resetError, setResetError] = useState('');

  // Self-hosted setup modal
  const [setupOpen, setSetupOpen] = useState(false);
  const [qrOpen, setQrOpen] = useState(false);
  const [jsonInput, setJsonInput] = useState('');
  const [vapidInput, setVapidInput] = useState(() => getSavedSelfHostedVapidKey());
  const [setupBusy, setSetupBusy] = useState(false);
  const [setupError, setSetupError] = useState('');

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const cloudAvailable = isCloudDefaultsConfigured();

  const refreshModeSnapshot = () => {
    setConnectionMode(firebaseClient.connectionMode);
    setActiveProjectId(firebaseClient.activeConfig?.projectId || '');
  };

  const handleAuthSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    const cleanEmail = email.trim();
    if (!cleanEmail) {
      setError('Vui lòng nhập địa chỉ email.');
      return;
    }
    if (password.length < 6) {
      setError('Mật khẩu cần ít nhất 6 ký tự.');
      return;
    }
    if (authTab === 'signup' && password !== confirmPassword) {
      setError('Mật khẩu xác nhận không khớp.');
      return;
    }

    const auth = firebaseClient.auth;
    if (!auth) {
      setError(
        'Chưa cấu hình kết nối Firebase. Hãy mở "Chế độ nâng cao: Dùng Firebase riêng" để nạp cấu hình.',
      );
      setSetupOpen(true);
      return;
    }

    setSubmitting(true);
    setError('');
    try {
      const credential =
        authTab === 'login'
          ? await withAuthTimeout(signInWithEmailAndPassword(auth, cleanEmail, password))
          : await withAuthTimeout(createUserWithEmailAndPassword(auth, cleanEmail, password));

      firebaseClient.syncAuthenticatedUid(credential.user.uid);
      await firestoreService.ensureGlobalConfigInitialized();

      onShowToast(
        authTab === 'login'
          ? 'Đăng nhập KidGuard thành công!'
          : 'Tạo tài khoản gia đình thành công!',
      );
      onAuthSuccess();
    } catch (err) {
      setError(formatFirebaseError(err));
    } finally {
      setSubmitting(false);
    }
  };

  const handleSendPasswordReset = async (event: React.FormEvent) => {
    event.preventDefault();
    const targetEmail = resetEmail.trim();
    if (!targetEmail) {
      setResetError('Vui lòng nhập email tài khoản cần đặt lại mật khẩu.');
      return;
    }
    const auth = firebaseClient.auth;
    if (!auth) {
      setResetError('Firebase chưa sẵn sàng. Vui lòng kiểm tra kết nối.');
      return;
    }

    setResetSending(true);
    setResetError('');
    try {
      await withAuthTimeout(sendPasswordResetEmail(auth, targetEmail));
      setForgotOpen(false);
      onShowToast(`Đã gửi liên kết đặt lại mật khẩu tới ${targetEmail}.`);
    } catch (err) {
      setResetError(formatFirebaseError(err, 'Không thể gửi email đặt lại mật khẩu.'));
    } finally {
      setResetSending(false);
    }
  };

  const applySelfHostedPayload = async (rawText: string) => {
    setSetupBusy(true);
    setSetupError('');
    try {
      const parsed = parseFirebaseConfigInput(rawText);
      const cleanVapid = vapidInput.trim();
      const finalVapid = cleanVapid || parsed.vapidKey || '';
      const finalConfig = {
        ...parsed,
        vapidKey: finalVapid || undefined,
      };
      await firebaseClient.activateSelfHostedConfig(finalConfig);
      setCustomVapidKey(finalVapid);
      refreshModeSnapshot();
      setSetupOpen(false);
      setJsonInput('');
      setError('');
      onShowToast(`Đã kết nối Firebase riêng (${finalConfig.projectId}).`);
    } catch (err) {
      setSetupError(
        err instanceof Error
          ? err.message
          : formatFirebaseError(err, 'Cấu hình Firebase không hợp lệ.'),
      );
    } finally {
      setSetupBusy(false);
    }
  };

  const handleFileChange = async (event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (!file) return;

    try {
      const text = await file.text();
      setJsonInput(text);
      setSetupError('');
      await applySelfHostedPayload(text);
    } catch {
      setSetupError('Không thể đọc tệp đã chọn. Vui lòng thử lại.');
    }
  };

  const handleQrScanned = (rawText: string) => {
    setQrOpen(false);
    setJsonInput(rawText);
    void applySelfHostedPayload(rawText);
  };

  const handleSwitchToCloud = async () => {
    setSetupBusy(true);
    setSetupError('');
    try {
      await firebaseClient.switchConnectionMode('cloud_shared');
      refreshModeSnapshot();
      setSetupOpen(false);
      setError('');
      onShowToast('Đã chuyển về chế độ Cloud gia đình (0 file JSON).');
    } catch (err) {
      setSetupError(formatFirebaseError(err, 'Không thể chuyển sang chế độ Cloud gia đình.'));
    } finally {
      setSetupBusy(false);
    }
  };

  return (
    <div className="relative min-h-screen overflow-hidden bg-kg-lightBg text-slate-900 dark:bg-kg-darkBg dark:text-white pt-safe pb-safe">
      {/* Ambient top gradient wash */}
      <div
        aria-hidden="true"
        className="pointer-events-none absolute inset-x-0 top-0 h-72 bg-gradient-to-b from-indigo-500/15 via-sky-400/10 to-transparent dark:from-indigo-500/20 dark:via-sky-500/10"
      />
      <div
        aria-hidden="true"
        className="pointer-events-none absolute -top-24 left-1/2 h-64 w-64 -translate-x-1/2 rounded-full bg-indigo-500/20 blur-3xl dark:bg-indigo-500/25"
      />

      <main className="relative mx-auto flex min-h-screen w-full max-w-md flex-col justify-center px-5 py-8">
        {/* Brand header */}
        <div className="flex flex-col items-center text-center">
          <div className="hero-gradient flex h-16 w-16 items-center justify-center rounded-[22px] text-white shadow-xl shadow-indigo-500/25">
            <ShieldCheck className="h-8 w-8" />
          </div>

          <h1 className="mt-4 text-2xl font-bold tracking-tight text-slate-900 dark:text-white">
            KidGuard Phụ huynh
          </h1>
          <p className="mt-1 text-sm text-slate-500 dark:text-slate-400">
            Đồng hành an toàn cùng con trên máy tính Windows
          </p>

          {/* Connection mode pill */}
          <button
            type="button"
            onClick={() => {
              setSetupError('');
              setVapidInput(getSavedSelfHostedVapidKey());
              setSetupOpen(true);
            }}
            className="mt-3.5 inline-flex items-center gap-2 rounded-full border border-indigo-200/80 bg-white/90 px-3.5 py-1.5 text-xs font-semibold text-kg-accent shadow-sm backdrop-blur transition hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSurface/90 dark:text-kg-accentDark"
          >
            {connectionMode === 'cloud_shared' ? (
              <>
                <Cloud className="h-3.5 w-3.5 text-kg-emerald" />
                <span>Cloud gia đình (0 file JSON)</span>
              </>
            ) : (
              <>
                <Server className="h-3.5 w-3.5 text-kg-amber" />
                <span>
                  Tự chủ Firebase riêng{activeProjectId ? ` · ${activeProjectId}` : ''}
                </span>
              </>
            )}
          </button>
        </div>

        {/* Auth Card */}
        <div className="mt-6 rounded-3xl border border-kg-lightBorder bg-white p-5 shadow-xl shadow-slate-900/5 dark:border-kg-darkBorder dark:bg-kg-darkSurface dark:shadow-black/30">
          {/* Segmented toggle */}
          <div
            role="tablist"
            aria-label="Chế độ xác thực"
            className="grid grid-cols-2 gap-1 rounded-2xl bg-kg-lightSubtle p-1 dark:bg-kg-darkBg"
          >
            <button
              type="button"
              role="tab"
              aria-selected={authTab === 'login'}
              onClick={() => {
                setAuthTab('login');
                setError('');
              }}
              className={`rounded-xl py-2.5 text-sm font-semibold transition ${
                authTab === 'login'
                  ? 'bg-white text-kg-accent shadow-sm dark:bg-kg-darkSurface dark:text-white'
                  : 'text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              Đăng nhập
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={authTab === 'signup'}
              onClick={() => {
                setAuthTab('signup');
                setError('');
              }}
              className={`rounded-xl py-2.5 text-sm font-semibold transition ${
                authTab === 'signup'
                  ? 'bg-white text-kg-accent shadow-sm dark:bg-kg-darkSurface dark:text-white'
                  : 'text-slate-500 hover:text-slate-800 dark:text-slate-400 dark:hover:text-slate-200'
              }`}
            >
              Tạo tài khoản mới
            </button>
          </div>

          <form onSubmit={(e) => void handleAuthSubmit(e)} className="mt-5 space-y-4">
            <div>
              <label
                htmlFor="kg-login-email"
                className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
              >
                Email gia đình
              </label>
              <div className="relative">
                <Mail className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
                <input
                  id="kg-login-email"
                  type="email"
                  autoComplete="email"
                  required
                  value={email}
                  onChange={(e) => {
                    setEmail(e.target.value);
                    setError('');
                  }}
                  placeholder="bo.me@gmail.com"
                  className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3 pl-10 pr-4 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
                />
              </div>
            </div>

            <div>
              <div className="mb-1.5 flex items-center justify-between">
                <label
                  htmlFor="kg-login-password"
                  className="text-sm font-medium text-slate-700 dark:text-slate-200"
                >
                  Mật khẩu
                </label>
                {authTab === 'login' && (
                  <button
                    type="button"
                    onClick={() => {
                      setResetEmail(email.trim());
                      setResetError('');
                      setForgotOpen(true);
                    }}
                    className="text-xs font-semibold text-kg-accent hover:underline dark:text-kg-accentDark"
                  >
                    Quên mật khẩu?
                  </button>
                )}
              </div>
              <div className="relative">
                <Lock className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
                <input
                  id="kg-login-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete={authTab === 'login' ? 'current-password' : 'new-password'}
                  required
                  minLength={6}
                  value={password}
                  onChange={(e) => {
                    setPassword(e.target.value);
                    setError('');
                  }}
                  placeholder="Tối thiểu 6 ký tự"
                  className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3 pl-10 pr-11 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
                />
                <button
                  type="button"
                  onClick={() => setShowPassword((prev) => !prev)}
                  aria-label={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                  className="absolute right-2.5 top-1/2 flex h-8 w-8 -translate-y-1/2 items-center justify-center rounded-xl text-slate-400 hover:text-slate-700 dark:hover:text-slate-200"
                >
                  {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
                </button>
              </div>
            </div>

            {authTab === 'signup' && (
              <div>
                <label
                  htmlFor="kg-login-confirm-password"
                  className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
                >
                  Xác nhận mật khẩu
                </label>
                <div className="relative">
                  <Lock className="pointer-events-none absolute left-3.5 top-1/2 h-4 w-4 -translate-y-1/2 text-slate-400" />
                  <input
                    id="kg-login-confirm-password"
                    type={showPassword ? 'text' : 'password'}
                    autoComplete="new-password"
                    required
                    minLength={6}
                    value={confirmPassword}
                    onChange={(e) => {
                      setConfirmPassword(e.target.value);
                      setError('');
                    }}
                    placeholder="Nhập lại mật khẩu"
                    className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg py-3 pl-10 pr-4 text-base text-slate-900 outline-none transition focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white dark:focus:border-kg-accentDark"
                  />
                </div>
              </div>
            )}

            {error && (
              <div
                role="alert"
                className="rounded-2xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
              >
                {error}
              </div>
            )}

            <button
              type="submit"
              disabled={submitting}
              className="hero-gradient w-full rounded-2xl py-3.5 text-sm font-semibold text-white shadow-md shadow-indigo-500/25 transition hover:opacity-95 active:scale-[0.99] disabled:opacity-60"
            >
              {submitting
                ? authTab === 'login'
                  ? 'Đang đăng nhập...'
                  : 'Đang tạo tài khoản...'
                : authTab === 'login'
                  ? 'Đăng nhập'
                  : 'Tạo tài khoản mới'}
            </button>
          </form>
        </div>

        {/* Advanced Self-Hosted Firebase Button */}
        <button
          type="button"
          onClick={() => {
            setSetupError('');
            setVapidInput(getSavedSelfHostedVapidKey());
            setSetupOpen(true);
          }}
          className="mt-4 flex w-full items-center justify-center gap-2 rounded-2xl border border-kg-lightBorder bg-white/80 px-4 py-3 text-xs font-semibold text-slate-600 shadow-sm transition hover:border-indigo-300 hover:text-kg-accent dark:border-kg-darkBorder dark:bg-kg-darkSurface/80 dark:text-slate-300 dark:hover:border-kg-accentDark dark:hover:text-white"
        >
          <SlidersHorizontal className="h-4 w-4 shrink-0" />
          <span>Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)</span>
        </button>

        <p className="mt-4 text-center text-xs text-slate-400 dark:text-slate-500">
          Dùng cùng một email trên KidGuard PC và điện thoại để đồng bộ tự động.
        </p>
      </main>

      {/* Forgot Password Modal */}
      {forgotOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label="Đặt lại mật khẩu"
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => {
            if (!resetSending) setForgotOpen(false);
          }}
        >
          <div
            className="w-full max-w-md rounded-t-3xl border border-kg-lightBorder bg-white p-5 shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface sm:rounded-3xl pb-safe"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2.5">
                <div className="flex h-9 w-9 items-center justify-center rounded-xl bg-indigo-50 text-kg-accent dark:bg-kg-accentDark/20 dark:text-kg-accentDark">
                  <KeyRound className="h-5 w-5" />
                </div>
                <h2 className="text-base font-bold text-slate-900 dark:text-white">
                  Quên mật khẩu?
                </h2>
              </div>
              <button
                type="button"
                onClick={() => setForgotOpen(false)}
                disabled={resetSending}
                aria-label="Đóng"
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <p className="mt-2 text-sm text-slate-500 dark:text-slate-400">
              Nhập email tài khoản KidGuard của bạn. Chúng tôi sẽ gửi liên kết đặt lại mật khẩu vào
              hộp thư.
            </p>

            <form onSubmit={(e) => void handleSendPasswordReset(e)} className="mt-4 space-y-3.5">
              <input
                type="email"
                required
                value={resetEmail}
                onChange={(e) => {
                  setResetEmail(e.target.value);
                  setResetError('');
                }}
                placeholder="bo.me@gmail.com"
                className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-base text-slate-900 outline-none focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
              />

              {resetError && (
                <div
                  role="alert"
                  className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
                >
                  {resetError}
                </div>
              )}

              <div className="flex gap-2.5">
                <button
                  type="button"
                  onClick={() => setForgotOpen(false)}
                  disabled={resetSending}
                  className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
                >
                  Hủy
                </button>
                <button
                  type="submit"
                  disabled={resetSending}
                  className="flex-[1.4] rounded-2xl bg-kg-accent py-3 text-sm font-semibold text-white hover:bg-indigo-700 disabled:opacity-60 dark:bg-kg-accentDark"
                >
                  {resetSending ? 'Đang gửi...' : 'Gửi email đặt lại'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Self-Hosted Firebase Setup Modal */}
      {setupOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label="Cấu hình Firebase riêng"
          className="fixed inset-0 z-50 flex items-end justify-center bg-slate-950/60 backdrop-blur-sm sm:items-center sm:p-4"
          onClick={() => {
            if (!setupBusy) setSetupOpen(false);
          }}
        >
          <div
            className="max-h-[92vh] w-full max-w-lg overflow-y-auto rounded-t-3xl border border-kg-lightBorder bg-white shadow-2xl dark:border-kg-darkBorder dark:bg-kg-darkSurface sm:rounded-3xl pb-safe"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="flex items-center justify-between border-b border-kg-lightBorder px-5 py-4 dark:border-kg-darkBorder">
              <div className="flex items-center gap-2.5">
                <div className="flex h-9 w-9 items-center justify-center rounded-xl bg-amber-50 text-kg-amber dark:bg-amber-500/15">
                  <Server className="h-5 w-5" />
                </div>
                <div>
                  <h2 className="text-base font-bold text-slate-900 dark:text-white">
                    Chế độ Tự chủ Firebase riêng
                  </h2>
                  <p className="text-xs text-slate-500 dark:text-slate-400">
                    Kết nối trực tiếp với dự án Firebase cá nhân của gia đình
                  </p>
                </div>
              </div>

              <button
                type="button"
                onClick={() => setSetupOpen(false)}
                disabled={setupBusy}
                aria-label="Đóng cài đặt Firebase"
                className="flex h-9 w-9 items-center justify-center rounded-xl text-slate-400 hover:bg-kg-lightSubtle dark:hover:bg-kg-darkSubtle"
              >
                <X className="h-5 w-5" />
              </button>
            </div>

            <div className="space-y-4 p-5">
              {/* Switch back to Cloud mode option */}
              {cloudAvailable && connectionMode === 'self_hosted' && (
                <div className="flex items-center justify-between gap-3 rounded-2xl border border-emerald-200 bg-emerald-50/70 p-3.5 dark:border-emerald-500/30 dark:bg-emerald-500/10">
                  <div className="min-w-0">
                    <p className="text-sm font-semibold text-emerald-900 dark:text-emerald-200">
                      Quay về Cloud gia đình (0 file JSON)
                    </p>
                    <p className="text-xs text-emerald-700 dark:text-emerald-300/80">
                      Dùng máy chủ Cloud mặc định không cần cấu hình thủ công
                    </p>
                  </div>
                  <button
                    type="button"
                    onClick={() => void handleSwitchToCloud()}
                    disabled={setupBusy}
                    className="shrink-0 rounded-xl bg-kg-emerald px-3.5 py-2 text-xs font-semibold text-white transition hover:bg-emerald-600 disabled:opacity-50"
                  >
                    Chuyển Cloud
                  </button>
                </div>
              )}

              {/* Option A & B quick buttons */}
              <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
                <button
                  type="button"
                  onClick={() => setQrOpen(true)}
                  disabled={setupBusy}
                  className="flex items-center justify-center gap-2 rounded-2xl border border-indigo-200 bg-indigo-50/70 px-4 py-3 text-sm font-semibold text-kg-accent transition hover:bg-indigo-100/70 disabled:opacity-50 dark:border-kg-accentDark/40 dark:bg-kg-accentDark/15 dark:text-indigo-200"
                >
                  <QrCode className="h-4 w-4 shrink-0" />
                  <span>Quét mã QR từ PC</span>
                </button>

                <button
                  type="button"
                  onClick={() => fileInputRef.current?.click()}
                  disabled={setupBusy}
                  className="flex items-center justify-center gap-2 rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-4 py-3 text-sm font-semibold text-slate-700 transition hover:border-indigo-300 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-100"
                >
                  <Upload className="h-4 w-4 shrink-0" />
                  <span>Chọn tệp JSON</span>
                </button>

                <input
                  ref={fileInputRef}
                  type="file"
                  accept=".json,application/json"
                  onChange={(e) => void handleFileChange(e)}
                  className="hidden text-base"
                />
              </div>

              {/* Option C: Paste JSON */}
              <div>
                <label
                  htmlFor="kg-firebase-json"
                  className="mb-1.5 flex items-center gap-1.5 text-sm font-medium text-slate-700 dark:text-slate-200"
                >
                  <FileJson className="h-4 w-4 text-slate-400" />
                  <span>Dán google-services.json hoặc Firebase Web JSON</span>
                </label>
                <textarea
                  id="kg-firebase-json"
                  rows={5}
                  value={jsonInput}
                  onChange={(e) => {
                    setJsonInput(e.target.value);
                    setSetupError('');
                  }}
                  placeholder='{"apiKey": "...", "projectId": "...", "messagingSenderId": "...", "appId": "..."}'
                  className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 font-mono text-base text-slate-900 outline-none focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                />
                <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                  Tuyệt đối không nạp tệp <span className="font-semibold text-kg-coral">firebase-admin.json</span> chứa khóa bí mật.
                </p>
              </div>

              {/* Optional VAPID Key */}
              <div>
                <label
                  htmlFor="kg-vapid-key"
                  className="mb-1.5 block text-sm font-medium text-slate-700 dark:text-slate-200"
                >
                  Web Push VAPID Key (tùy chọn)
                </label>
                <input
                  id="kg-vapid-key"
                  type="text"
                  value={vapidInput}
                  onChange={(e) => setVapidInput(e.target.value)}
                  placeholder="Dán Key pair từ Firebase Cloud Messaging (nếu dùng thông báo đẩy)"
                  className="w-full rounded-2xl border border-kg-lightBorder bg-kg-lightBg px-3.5 py-2.5 text-base text-slate-900 outline-none focus:border-kg-accent focus:bg-white dark:border-kg-darkBorder dark:bg-kg-darkBg dark:text-white"
                />
                <p className="mt-1 text-xs text-slate-500 dark:text-slate-400">
                  Mã QR / google-services.json của Android chưa gồm VAPID Key. Nếu muốn nhận chuông đẩy Web Push trên iPhone ở chế độ Tự chủ, hãy tạo Web App và Web Push certificate trong Firebase Console riêng rồi dán vào đây.
                </p>
              </div>

              {setupError && (
                <div
                  role="alert"
                  className="rounded-2xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-kg-coral dark:border-red-500/30 dark:bg-red-500/10"
                >
                  {setupError}
                </div>
              )}

              <div className="flex gap-2.5 pt-1">
                <button
                  type="button"
                  onClick={() => setSetupOpen(false)}
                  disabled={setupBusy}
                  className="flex-1 rounded-2xl border border-kg-lightBorder bg-kg-lightSubtle py-3 text-sm font-semibold text-slate-700 dark:border-kg-darkBorder dark:bg-kg-darkSubtle dark:text-slate-200"
                >
                  Đóng
                </button>
                <button
                  type="button"
                  onClick={() => void applySelfHostedPayload(jsonInput)}
                  disabled={setupBusy || !jsonInput.trim()}
                  className="flex-[1.5] rounded-2xl bg-kg-accent py-3 text-sm font-semibold text-white shadow-sm hover:bg-indigo-700 disabled:opacity-50 dark:bg-kg-accentDark"
                >
                  {setupBusy ? 'Đang kết nối...' : 'Lưu & Kết nối Firebase'}
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* QR Scanner Modal */}
      <QrScannerModal
        isOpen={qrOpen}
        onClose={() => setQrOpen(false)}
        onScanSuccess={handleQrScanned}
      />
    </div>
  );
}
