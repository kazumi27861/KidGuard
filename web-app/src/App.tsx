import { Suspense, lazy, useCallback, useEffect, useRef, useState } from 'react';
import { onAuthStateChanged, type User } from 'firebase/auth';
import { BellRing, Shield, X } from 'lucide-react';

import { BottomNav, type MainTab } from './components/BottomNav';
import { IosInstallPrompt } from './components/IosInstallPrompt';
import { PinLockOverlay } from './components/PinLockOverlay';
import { firebaseClient } from './services/firebaseClient';
import { firestoreService } from './services/firestoreService';
import { preferencesService } from './services/preferencesService';
import { webPushService } from './services/webPushService';
import type {
  BlockedCategoryFilter,
  BlockedLog,
  DeviceStatus,
  GlobalConfig,
} from './types/models';
import { createDefaultGlobalConfig } from './utils/defaults';
import { formatFirebaseError } from './utils/firebaseErrorFormatter';
import { parseRouteFromSearch } from './utils/routeParser';

const BlockedLogsScreen = lazy(() =>
  import('./screens/BlockedLogsScreen').then((m) => ({ default: m.BlockedLogsScreen })),
);
const DeviceDetailScreen = lazy(() =>
  import('./screens/DeviceDetailScreen').then((m) => ({ default: m.DeviceDetailScreen })),
);
const DevicesScreen = lazy(() =>
  import('./screens/DevicesScreen').then((m) => ({ default: m.DevicesScreen })),
);
const LoginScreen = lazy(() =>
  import('./screens/LoginScreen').then((m) => ({ default: m.LoginScreen })),
);
const RulesScreen = lazy(() =>
  import('./screens/RulesScreen').then((m) => ({ default: m.RulesScreen })),
);
const SettingsScreen = lazy(() =>
  import('./screens/SettingsScreen').then((m) => ({ default: m.SettingsScreen })),
);

function ScreenLoadingFallback() {
  return (
    <div className="mx-auto max-w-2xl space-y-3 px-4 pt-6">
      <div className="h-24 animate-pulse rounded-2xl bg-slate-200/80 dark:bg-slate-800/70" />
      <div className="h-36 animate-pulse rounded-2xl bg-slate-200/70 dark:bg-slate-800/60" />
      <div className="h-28 animate-pulse rounded-2xl bg-slate-200/60 dark:bg-slate-800/50" />
    </div>
  );
}

interface ForegroundPushBanner {
  id: number;
  title: string;
  body: string;
  data: Record<string, string>;
}

const PIN_LOCK_IDLE_MS = 60_000;

function parseInitialRouteFromUrl() {
  if (typeof window === 'undefined') {
    return parseRouteFromSearch('');
  }
  return parseRouteFromSearch(window.location.search);
}

export function App() {
  const initialRouteRef = useRef<ReturnType<typeof parseInitialRouteFromUrl> | null>(null);
  if (!initialRouteRef.current) {
    initialRouteRef.current = parseInitialRouteFromUrl();
  }
  const initialRoute = initialRouteRef.current;

  const [initReady, setInitReady] = useState(false);
  const [authReady, setAuthReady] = useState(false);
  const [connectionVersion, setConnectionVersion] = useState(0);
  const [syncVersion, setSyncVersion] = useState(0);
  const [currentUser, setCurrentUser] = useState<User | null>(null);
  const [devicesError, setDevicesError] = useState<string | null>(null);

  const [isPinLocked, setIsPinLocked] = useState<boolean>(() =>
    preferencesService.isAppLockEnabled(),
  );
  const hiddenAtRef = useRef<number | null>(null);

  const [activeTab, setActiveTab] = useState<MainTab>(initialRoute.tab);
  const [selectedDeviceId, setSelectedDeviceId] = useState<string | null>(initialRoute.deviceId);
  const [logsInitialCategory, setLogsInitialCategory] = useState<
    BlockedCategoryFilter | undefined
  >(initialRoute.category);
  const [logsInitialDeviceName, setLogsInitialDeviceName] = useState<string | null | undefined>(
    initialRoute.deviceName,
  );

  const [globalConfig, setGlobalConfig] = useState<GlobalConfig>(() =>
    createDefaultGlobalConfig(),
  );
  const [devices, setDevices] = useState<DeviceStatus[]>([]);
  const [blockedLogs, setBlockedLogs] = useState<BlockedLog[]>([]);

  const [toastMessage, setToastMessage] = useState<string | null>(null);
  const toastTimerRef = useRef<number | null>(null);

  const [pushBanner, setPushBanner] = useState<ForegroundPushBanner | null>(null);
  const pushBannerTimerRef = useRef<number | null>(null);

  const showToast = useCallback((msg: string) => {
    const clean = msg.trim();
    if (!clean) return;
    setToastMessage(clean);
    if (toastTimerRef.current !== null) {
      window.clearTimeout(toastTimerRef.current);
    }
    toastTimerRef.current = window.setTimeout(() => {
      setToastMessage(null);
      toastTimerRef.current = null;
    }, 3600);
  }, []);

  const routeFromNotificationData = useCallback((data: Record<string, string>) => {
    const type = (data.type || '').toUpperCase();
    const deviceId = (data.deviceId || '').trim();
    const deviceName = (data.deviceName || '').trim();

    if (type === 'TAMPER_ALERT') {
      setSelectedDeviceId(null);
      setActiveTab('logs');
      setLogsInitialCategory('securityAlert');
      setLogsInitialDeviceName(deviceName || null);
      return;
    }

    if (type === 'BLOCKED_WEB') {
      setSelectedDeviceId(null);
      setActiveTab('logs');
      setLogsInitialCategory('all');
      setLogsInitialDeviceName(deviceName || null);
      return;
    }

    if (type === 'APPROVAL_REQUEST') {
      setSelectedDeviceId(null);
      setActiveTab('devices');
      return;
    }

    if (type === 'TIME_LIMIT' || type === 'EXTRA_TIME_REQUEST') {
      setActiveTab('devices');
      setSelectedDeviceId(deviceId || null);
      return;
    }

    setSelectedDeviceId(null);
    setActiveTab('devices');
  }, []);

  // 1. Apply theme + subscribe to system prefers-color-scheme changes
  useEffect(() => {
    preferencesService.applyThemeToDocument();
    if (typeof window === 'undefined' || !window.matchMedia) return;
    const mq = window.matchMedia('(prefers-color-scheme: dark)');
    const handleMediaChange = () => {
      if (preferencesService.getTheme() === 'system') {
        preferencesService.applyThemeToDocument('system');
      }
    };
    mq.addEventListener('change', handleMediaChange);
    return () => mq.removeEventListener('change', handleMediaChange);
  }, []);

  // 2. PinLockOverlay on visibilitychange returning after >60s hidden
  useEffect(() => {
    const handleVisibilityChange = () => {
      if (document.hidden) {
        hiddenAtRef.current = Date.now();
        return;
      }
      const hiddenAt = hiddenAtRef.current;
      hiddenAtRef.current = null;
      if (
        hiddenAt !== null &&
        Date.now() - hiddenAt > PIN_LOCK_IDLE_MS &&
        preferencesService.isAppLockEnabled()
      ) {
        setIsPinLocked(true);
      }
    };

    document.addEventListener('visibilitychange', handleVisibilityChange);
    return () => document.removeEventListener('visibilitychange', handleVisibilityChange);
  }, []);

  // 3. Service Worker KIDGUARD_NOTIFICATION_CLICK message listener
  useEffect(() => {
    if (typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return;
    const handleSwMessage = (event: MessageEvent) => {
      const payload = event.data as
        | { type?: string; data?: Record<string, string> }
        | undefined;
      if (payload?.type === 'KIDGUARD_NOTIFICATION_CLICK') {
        routeFromNotificationData(payload.data ?? {});
      }
    };
    navigator.serviceWorker.addEventListener('message', handleSwMessage);
    return () => navigator.serviceWorker.removeEventListener('message', handleSwMessage);
  }, [routeFromNotificationData]);

  // 4. Initialize Firebase from storage & subscribe to auth state
  useEffect(() => {
    let active = true;
    let unsubscribeAuth: (() => void) | null = null;

    if (!firebaseClient.auth?.currentUser) {
      setAuthReady(false);
    }

    (async () => {
      try {
        if (!firebaseClient.isInitialized) {
          await firebaseClient.initializeFromStorage();
        }
      } catch (err) {
        if (active) {
          showToast(formatFirebaseError(err, 'Không thể khởi tạo kết nối Firebase.'));
        }
      } finally {
        if (!active) return;
        setInitReady(true);

        const auth = firebaseClient.auth;
        if (!auth) {
          setCurrentUser(null);
          setAuthReady(true);
          return;
        }

        unsubscribeAuth = onAuthStateChanged(auth, (user) => {
          if (!active) return;
          firebaseClient.syncAuthenticatedUid(user?.uid ?? null);
          setCurrentUser(user);
          setAuthReady(true);
        });
      }
    })();

    return () => {
      active = false;
      unsubscribeAuth?.();
    };
  }, [connectionVersion, showToast]);

  // 5. When signed in: ensure global config, subscribe to Firestore streams & foreground Web Push
  useEffect(() => {
    if (!currentUser || !firebaseClient.isInitialized) {
      setDevices([]);
      setDevicesError(null);
      setBlockedLogs([]);
      setGlobalConfig(createDefaultGlobalConfig());
      setSelectedDeviceId(null);
      return;
    }

    let cancelled = false;
    firebaseClient.syncAuthenticatedUid(currentUser.uid);

    void firestoreService.ensureGlobalConfigInitialized().catch((err) => {
      if (!cancelled) {
        showToast(formatFirebaseError(err, 'Không thể khởi tạo cấu hình gia đình.'));
      }
    });

    const unsubConfig = firestoreService.watchGlobalConfig(
      (cfg) => {
        if (!cancelled) setGlobalConfig(cfg);
      },
      (err) => {
        if (!cancelled) {
          showToast(formatFirebaseError(err, 'Lỗi đồng bộ cấu hình hệ thống.'));
        }
      },
    );

    const unsubDevices = firestoreService.watchDevices(
      (list) => {
        if (!cancelled) {
          setDevicesError(null);
          setDevices(list);
        }
      },
      (err) => {
        if (!cancelled) {
          const msg = formatFirebaseError(err, 'Lỗi đồng bộ danh sách máy tính.');
          setDevicesError(msg);
          showToast(msg);
        }
      },
    );

    const unsubLogs = firestoreService.watchBlockedLogs(
      100,
      (logs) => {
        if (!cancelled) setBlockedLogs(logs);
      },
      (err) => {
        if (!cancelled) {
          showToast(formatFirebaseError(err, 'Lỗi đồng bộ lịch sử chặn web.'));
        }
      },
    );

    void webPushService.attachForegroundListener((payload) => {
      if (cancelled) return;
      setPushBanner({
        id: Date.now(),
        title: payload.title,
        body: payload.body,
        data: payload.data,
      });
      if (pushBannerTimerRef.current !== null) {
        window.clearTimeout(pushBannerTimerRef.current);
      }
      pushBannerTimerRef.current = window.setTimeout(() => {
        setPushBanner(null);
        pushBannerTimerRef.current = null;
      }, 6500);
    });

    return () => {
      cancelled = true;
      unsubConfig();
      unsubDevices();
      unsubLogs();
    };
  }, [currentUser, connectionVersion, syncVersion, showToast]);

  // Cleanup timers on unmount
  useEffect(() => {
    return () => {
      if (toastTimerRef.current !== null) window.clearTimeout(toastTimerRef.current);
      if (pushBannerTimerRef.current !== null) window.clearTimeout(pushBannerTimerRef.current);
    };
  }, []);

  const handleSelectTab = (tab: MainTab) => {
    setSelectedDeviceId(null);
    setActiveTab(tab);
  };

  const handleConnectionModeChanged = () => {
    setSelectedDeviceId(null);
    setCurrentUser(null);
    setConnectionVersion((v) => v + 1);
  };

  const handleSignedOut = () => {
    setSelectedDeviceId(null);
    setCurrentUser(null);
    showToast('Đã đăng xuất khỏi KidGuard.');
  };

  const handleAuthSuccess = () => {
    const signedInUser = firebaseClient.auth?.currentUser ?? null;
    if (signedInUser) {
      firebaseClient.syncAuthenticatedUid(signedInUser.uid);
      setCurrentUser(signedInUser);
      setAuthReady(true);
    }
    setConnectionVersion((v) => v + 1);
  };

  const showBottomNav = Boolean(currentUser && !selectedDeviceId);

  return (
    <div className="min-h-screen bg-kg-lightBg text-slate-900 dark:bg-kg-darkBg dark:text-slate-100">
      {/* Top Foreground Push Notification Toast */}
      {pushBanner && (
        <div className="fixed inset-x-0 top-0 z-50 mx-auto max-w-md px-4 pt-3 pt-safe">
          <div className="flex items-start gap-3 rounded-2xl border border-indigo-200 bg-white/95 p-3.5 shadow-2xl backdrop-blur-md dark:border-indigo-500/40 dark:bg-kg-darkSurface/95">
            <div className="hero-gradient mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl text-white">
              <BellRing className="h-4 w-4" />
            </div>
            <button
              type="button"
              onClick={() => {
                routeFromNotificationData(pushBanner.data);
                setPushBanner(null);
              }}
              className="min-w-0 flex-1 text-left"
            >
              <p className="truncate text-sm font-bold text-slate-900 dark:text-slate-100">
                {pushBanner.title}
              </p>
              {pushBanner.body && (
                <p className="mt-0.5 line-clamp-2 text-xs text-slate-600 dark:text-slate-300">
                  {pushBanner.body}
                </p>
              )}
              <span className="mt-1 inline-block text-[11px] font-semibold text-kg-accent dark:text-kg-accentDark">
                Chạm để xem chi tiết →
              </span>
            </button>
            <button
              type="button"
              onClick={() => setPushBanner(null)}
              aria-label="Đóng thông báo"
              className="rounded-lg p-1 text-slate-400 hover:bg-kg-lightSubtle hover:text-slate-700 dark:hover:bg-kg-darkSubtle dark:hover:text-slate-200"
            >
              <X className="h-4 w-4" />
            </button>
          </div>
        </div>
      )}

      {/* Main Content */}
      {!initReady || !authReady ? (
        <div className="flex min-h-screen flex-col items-center justify-center gap-4 px-6">
          <div className="hero-gradient flex h-16 w-16 items-center justify-center rounded-3xl text-white shadow-lg">
            <Shield className="h-8 w-8 animate-pulse" />
          </div>
          <div className="text-center">
            <h1 className="text-lg font-bold tracking-tight">KidGuard Phụ Huynh</h1>
            <p className="mt-1 text-sm text-slate-500 dark:text-slate-400">
              Đang kết nối an toàn tới hệ thống...
            </p>
          </div>
        </div>
      ) : !currentUser ? (
        <>
          <IosInstallPrompt />
          <Suspense fallback={<ScreenLoadingFallback />}>
            <div className="kg-tab-enter">
              <LoginScreen onAuthSuccess={handleAuthSuccess} onShowToast={showToast} />
            </div>
          </Suspense>
        </>
      ) : (
        <>
          <IosInstallPrompt />

          <Suspense fallback={<ScreenLoadingFallback />}>
            {selectedDeviceId ? (
              <div key={`detail-${selectedDeviceId}`} className="kg-tab-enter">
                <DeviceDetailScreen
                  deviceId={selectedDeviceId}
                  globalConfig={globalConfig}
                  onBack={() => setSelectedDeviceId(null)}
                  onShowToast={showToast}
                />
              </div>
            ) : activeTab === 'devices' ? (
              <div key="tab-devices" className="kg-tab-enter">
                <DevicesScreen
                  devices={devices}
                  devicesError={devicesError}
                  onRetryDevices={() => {
                    setDevicesError(null);
                    setSyncVersion((v) => v + 1);
                  }}
                  globalConfig={globalConfig}
                  blockedLogs={blockedLogs}
                  onOpenDetail={(id) => setSelectedDeviceId(id)}
                  onShowToast={showToast}
                />
              </div>
            ) : activeTab === 'logs' ? (
              <div key="tab-logs" className="kg-tab-enter">
                <BlockedLogsScreen
                  logs={blockedLogs}
                  initialCategory={logsInitialCategory}
                  initialDeviceName={logsInitialDeviceName}
                  onShowToast={showToast}
                />
              </div>
            ) : activeTab === 'rules' ? (
              <div key="tab-rules" className="kg-tab-enter">
                <RulesScreen
                  globalConfig={globalConfig}
                  onOpenBlockedLogs={() => setActiveTab('logs')}
                  onShowToast={showToast}
                />
              </div>
            ) : (
              <div key="tab-settings" className="kg-tab-enter">
                <SettingsScreen
                  globalConfig={globalConfig}
                  devices={devices}
                  userEmail={currentUser.email || ''}
                  onConnectionModeChanged={handleConnectionModeChanged}
                  onSignedOut={handleSignedOut}
                  onShowToast={showToast}
                />
              </div>
            )}
          </Suspense>

          {showBottomNav && <BottomNav activeTab={activeTab} onSelectTab={handleSelectTab} />}
        </>
      )}

      {/* Sleek Floating Toast Bar */}
      {toastMessage && (
        <div
          role="status"
          aria-live="polite"
          className={`pointer-events-none fixed inset-x-0 z-50 flex justify-center px-4 ${
            showBottomNav ? 'bottom-24' : 'bottom-6 pb-safe'
          }`}
        >
          <div className="pointer-events-auto flex max-w-md items-center gap-2.5 rounded-2xl bg-slate-900/95 px-4 py-3 text-sm font-medium text-white shadow-xl backdrop-blur-md dark:border dark:border-kg-darkBorder dark:bg-kg-darkSurface/95">
            <span className="leading-snug">{toastMessage}</span>
            <button
              type="button"
              onClick={() => setToastMessage(null)}
              aria-label="Đóng thông báo"
              className="shrink-0 rounded-lg p-0.5 text-slate-400 hover:text-white"
            >
              <X className="h-4 w-4" />
            </button>
          </div>
        </div>
      )}

      {/* 4-Digit Web App PIN Lock Overlay */}
      {isPinLocked && <PinLockOverlay onUnlocked={() => setIsPinLocked(false)} />}
    </div>
  );
}

export default App;
