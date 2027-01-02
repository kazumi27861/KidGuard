import { CLOUD_DEFAULTS } from '../config/cloudDefaults';
import { firebaseClient } from './firebaseClient';
import { firestoreService } from './firestoreService';

// Lazy-load firebase/messaging so initial auth/home load does not eagerly pull messaging & installations SDKs.
let messagingModulePromise: Promise<typeof import('firebase/messaging')> | null = null;
function loadFirebaseMessaging() {
  if (!messagingModulePromise) {
    messagingModulePromise = import('firebase/messaging');
  }
  return messagingModulePromise;
}

const KEY_WEB_FCM_TOKEN = 'kidguard_web_fcm_token';
const KEY_CUSTOM_VAPID_KEY = 'kidguard_web_custom_vapid_key';

export function isIosDevice(): boolean {
  if (typeof navigator === 'undefined') return false;
  const ua = navigator.userAgent || '';
  const platform = navigator.platform || '';
  const isAppleTouchMac = platform === 'MacIntel' && (navigator.maxTouchPoints ?? 0) > 1;
  return /iPad|iPhone|iPod/i.test(ua) || isAppleTouchMac;
}

export function isSafariBrowser(): boolean {
  if (typeof navigator === 'undefined') return false;
  const ua = navigator.userAgent || '';
  return /Safari/i.test(ua) && !/CriOS|FxiOS|EdgiOS|OPiOS|Chrome|Android/i.test(ua);
}

export function isStandalonePwa(): boolean {
  if (typeof window === 'undefined') return false;
  const navStandalone = Boolean((window.navigator as Navigator & { standalone?: boolean }).standalone);
  const mediaStandalone = window.matchMedia?.('(display-mode: standalone)').matches ?? false;
  return navStandalone || mediaStandalone;
}

export function getStoredWebFcmToken(): string {
  try {
    return localStorage.getItem(KEY_WEB_FCM_TOKEN) || '';
  } catch {
    return '';
  }
}

export function getEffectiveVapidKey(): string {
  if (firebaseClient.connectionMode === 'cloud_shared') {
    return (
      firebaseClient.activeConfig?.vapidKey?.trim() ||
      CLOUD_DEFAULTS.vapidKey.trim() ||
      ''
    );
  }

  let customKey = '';
  try {
    customKey = localStorage.getItem(KEY_CUSTOM_VAPID_KEY)?.trim() || '';
  } catch {
    customKey = '';
  }
  return customKey || firebaseClient.activeConfig?.vapidKey?.trim() || '';
}

export function getSavedSelfHostedVapidKey(): string {
  const fromSavedConfig = firebaseClient.loadSavedSelfHostedConfig()?.vapidKey?.trim() || '';
  if (fromSavedConfig) return fromSavedConfig;

  try {
    return localStorage.getItem(KEY_CUSTOM_VAPID_KEY)?.trim() || '';
  } catch {
    return '';
  }
}

export function setCustomVapidKey(vapidKey: string): void {
  const clean = vapidKey.trim();
  try {
    if (clean) {
      // Web Push VAPID applicationServerKey is a public key safe for client-side storage.
      // codeql[js/clear-text-storage-of-sensitive-data]
      localStorage.setItem(KEY_CUSTOM_VAPID_KEY, clean);
    } else {
      localStorage.removeItem(KEY_CUSTOM_VAPID_KEY);
    }
  } catch {
    // Ignore
  }
  firebaseClient.updateSelfHostedVapidKey(clean);
}

export interface WebPushEnableResult {
  ok: boolean;
  token?: string;
  reason?: string;
}

class WebPushService {
  private _unsubscribeOnMessage: (() => void) | null = null;

  async attachForegroundListener(
    onNotification: (payload: { title: string; body: string; data: Record<string, string> }) => void,
  ): Promise<void> {
    if (!firebaseClient.app) return;
    try {
      const { getMessaging, isSupported, onMessage } = await loadFirebaseMessaging();
      const supported = await isSupported();
      if (!supported) return;

      this._unsubscribeOnMessage?.();
      const messaging = getMessaging(firebaseClient.app);
      this._unsubscribeOnMessage = onMessage(messaging, (payload) => {
        const title = payload.notification?.title || payload.data?.title || 'Cảnh báo KidGuard';
        const body = payload.notification?.body || payload.data?.body || '';
        const data: Record<string, string> = {};
        if (payload.data) {
          for (const [k, v] of Object.entries(payload.data)) {
            if (typeof v === 'string') data[k] = v;
          }
        }
        onNotification({ title, body, data });
      });
    } catch {
      // Messaging unsupported on non-standalone iOS Safari
    }
  }

  async enableAndSyncPush(): Promise<WebPushEnableResult> {
    if (typeof window === 'undefined' || !('Notification' in window)) {
      if (isIosDevice() && !isStandalonePwa()) {
        return {
          ok: false,
          reason:
            'Trên iPhone/iPad, bạn cần bấm Chia sẻ (Share) → "Thêm vào Màn hình chính" rồi mở ứng dụng từ màn hình chính để bật thông báo đẩy.',
        };
      }
      return {
        ok: false,
        reason: 'Trình duyệt hiện tại chưa hỗ trợ Web Push Notifications.',
      };
    }

    if (!('serviceWorker' in navigator)) {
      return {
        ok: false,
        reason: 'Trình duyệt không hỗ trợ Service Worker (cần kết nối HTTPS).',
      };
    }

    const vapidKey = getEffectiveVapidKey();
    if (!vapidKey) {
      return {
        ok: false,
        reason:
          'Chưa cấu hình VAPID Key (Web Push certificate) cho dự án Firebase. Hãy thêm vapidKey trong phần Cài đặt bên dưới hoặc qua apply-cloud-config.ps1.',
      };
    }

    if (!firebaseClient.app) {
      return { ok: false, reason: 'Firebase chưa được khởi tạo.' };
    }

    const { getMessaging, getToken, isSupported } = await loadFirebaseMessaging();
    const supported = await isSupported();
    if (!supported) {
      return {
        ok: false,
        reason:
          isIosDevice() && !isStandalonePwa()
            ? 'Hãy mở KidGuard từ biểu tượng đã thêm vào Màn hình chính trên iOS 16.4+.'
            : 'Trình duyệt này không hỗ trợ Firebase Web Messaging.',
      };
    }

    const permission = await Notification.requestPermission();
    if (permission !== 'granted') {
      return {
        ok: false,
        reason:
          'Bạn đã từ chối quyền Thông báo. Hãy bật lại trong Cài đặt trình duyệt / Cài đặt iPhone.',
      };
    }

    const registration = await navigator.serviceWorker.register('/firebase-messaging-sw.js', {
      scope: '/',
    });
    firebaseClient.syncConfigToServiceWorker();

    const messaging = getMessaging(firebaseClient.app);
    const token = await getToken(messaging, {
      vapidKey,
      serviceWorkerRegistration: registration,
    });

    if (!token) {
      return {
        ok: false,
        reason: 'Không thể lấy Web Push token từ Firebase Cloud Messaging.',
      };
    }

    localStorage.setItem(KEY_WEB_FCM_TOKEN, token);
    await firestoreService.registerFcmToken(token);
    return { ok: true, token };
  }

  async cleanupTokenOnSignOut(): Promise<void> {
    const token = getStoredWebFcmToken();
    if (token) {
      await firestoreService.unregisterFcmToken(token);
    }
    try {
      localStorage.removeItem(KEY_WEB_FCM_TOKEN);
    } catch {
      // Ignore
    }
  }
}

export const webPushService = new WebPushService();
