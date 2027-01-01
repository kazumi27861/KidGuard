/* eslint-disable no-undef */
importScripts('https://www.gstatic.com/firebasejs/10.14.1/firebase-app-compat.js');
importScripts('https://www.gstatic.com/firebasejs/10.14.1/firebase-messaging-compat.js');

const DB_NAME = 'kidguard_sw_db';
const STORE_NAME = 'config';
const CONFIG_KEY = 'firebase_config';

let messagingInitialized = false;
let activeProjectKey = '';

function openConfigDb() {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, 1);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(STORE_NAME)) {
        db.createObjectStore(STORE_NAME);
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

async function saveSwConfig(config) {
  if (!config || typeof config !== 'object') return;
  try {
    const db = await openConfigDb();
    await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).put(config, CONFIG_KEY);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error);
    });
    db.close();
  } catch {
    // Ignore storage errors in restricted environments
  }
}

async function loadSwConfig() {
  try {
    const db = await openConfigDb();
    const result = await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readonly');
      const req = tx.objectStore(STORE_NAME).get(CONFIG_KEY);
      req.onsuccess = () => resolve(req.result || null);
      req.onerror = () => reject(req.error);
    });
    db.close();
    return result;
  } catch {
    return null;
  }
}

function extractNotificationData(raw) {
  if (!raw || typeof raw !== 'object') return {};
  const nested =
    raw.FCM_MSG && typeof raw.FCM_MSG === 'object' && raw.FCM_MSG.data && typeof raw.FCM_MSG.data === 'object'
      ? raw.FCM_MSG.data
      : raw.data && typeof raw.data === 'object'
        ? raw.data
        : raw;

  const clean = {};
  for (const [k, v] of Object.entries(nested)) {
    if (k === 'FCM_MSG') continue;
    if (typeof v === 'string') {
      clean[k] = v;
    } else if (typeof v === 'number' || typeof v === 'boolean') {
      clean[k] = String(v);
    }
  }
  return clean;
}

function buildTargetUrl(rawData) {
  const data = extractNotificationData(rawData);
  const type = String(data.type || '').toUpperCase();
  const deviceName = String(data.deviceName || '').trim();
  const deviceId = String(data.deviceId || '').trim();

  if (type === 'BLOCKED_WEB' || type === 'TAMPER_ALERT') {
    const params = new URLSearchParams({ tab: 'logs' });
    if (type === 'TAMPER_ALERT') {
      params.set('filter', 'security');
    }
    if (deviceName) {
      params.set('device', deviceName);
    }
    return `/?${params.toString()}`;
  }
  if (type === 'TIME_LIMIT' || type === 'EXTRA_TIME_REQUEST' || type === 'WEEKLY_DIGEST') {
    const params = new URLSearchParams({ tab: 'devices' });
    if (deviceId) {
      params.set('deviceId', deviceId);
    }
    return `/?${params.toString()}`;
  }
  return '/';
}

function initFirebaseMessagingIfNeeded(config) {
  if (!config || !config.apiKey || !config.projectId || !config.messagingSenderId || !config.appId) {
    return false;
  }
  const key = `${config.projectId}|${config.appId}`;
  if (messagingInitialized && activeProjectKey === key) {
    return true;
  }

  try {
    if (!firebase.apps.length) {
      firebase.initializeApp({
        apiKey: config.apiKey,
        authDomain: config.authDomain || `${config.projectId}.firebaseapp.com`,
        projectId: config.projectId,
        storageBucket: config.storageBucket || `${config.projectId}.firebasestorage.app`,
        messagingSenderId: config.messagingSenderId,
        appId: config.appId,
      });
    }
    const messaging = firebase.messaging();
    messaging.onBackgroundMessage((payload) => {
      const title =
        payload?.notification?.title ||
        payload?.data?.title ||
        'Cảnh báo KidGuard';
      const body =
        payload?.notification?.body ||
        payload?.data?.body ||
        'Có cập nhật mới từ máy tính của con.';
      const data = payload?.data || {};
      return self.registration.showNotification(title, {
        body,
        icon: '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        data,
        tag: `kg-${data.type || 'alert'}-${data.deviceId || 'all'}`,
      });
    });
    messagingInitialized = true;
    activeProjectKey = key;
    return true;
  } catch {
    return false;
  }
}

self.addEventListener('install', () => {
  // Never force-evict active parent sessions or clear IndexedDB/Firebase Auth persistence on SW install.
  // Wait cleanly for natural navigation or an explicit KIDGUARD_SW_SKIP_WAITING message to avoid reload loops
  // and preserve in-progress form edits.
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    (async () => {
      // Preserve Firebase Auth IndexedDB, kidguard_sw_db, and offline state;
      // only prune stale KidGuard static asset caches.
      if (typeof caches !== 'undefined') {
        const keys = await caches.keys();
        await Promise.all(
          keys
            .filter((k) => k.startsWith('kidguard-static-') && k !== 'kidguard-static-v3.3.0')
            .map((k) => caches.delete(k))
        );
      }
      const cfg = await loadSwConfig();
      if (cfg) initFirebaseMessagingIfNeeded(cfg);
      await self.clients.claim();
    })()
  );
});

async function clearSwConfigOnSignOut() {
  try {
    const db = await openConfigDb();
    await new Promise((resolve, reject) => {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).delete(CONFIG_KEY);
      tx.oncomplete = () => resolve();
      tx.onerror = () => reject(tx.error);
    });
    db.close();
    messagingInitialized = false;
    activeProjectKey = '';
  } catch {
    // Ignore storage cleanup errors
  }
}

self.addEventListener('message', (event) => {
  const msg = event.data;
  if (msg && msg.type === 'KIDGUARD_SW_SKIP_WAITING') {
    self.skipWaiting();
    return;
  }
  if (msg && msg.type === 'KIDGUARD_CLEAR_SW_SENSITIVE_STATE') {
    event.waitUntil(clearSwConfigOnSignOut());
    return;
  }
  if (msg && msg.type === 'KIDGUARD_SET_FIREBASE_CONFIG' && msg.config) {
    event.waitUntil(
      (async () => {
        await saveSwConfig(msg.config);
        initFirebaseMessagingIfNeeded(msg.config);
      })()
    );
  }
});

// Always display push notification when SW wakes from cold start before Firebase compat hooks onBackgroundMessage
self.addEventListener('push', (event) => {
  if (messagingInitialized) {
    return;
  }
  event.waitUntil(
    (async () => {
      let payload = {};
      try {
        payload = event.data ? event.data.json() : {};
      } catch {
        payload = {};
      }
      const data = extractNotificationData(payload);
      const title = payload?.notification?.title || data.title || 'Cảnh báo KidGuard';
      const body = payload?.notification?.body || data.body || 'Có thông báo mới từ KidGuard.';
      await self.registration.showNotification(title, {
        body,
        icon: '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        data,
        tag: `kg-${data.type || 'alert'}-${data.deviceId || 'all'}`,
      });

      const cfg = await loadSwConfig();
      if (cfg) {
        initFirebaseMessagingIfNeeded(cfg);
      }
    })()
  );
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const cleanData = extractNotificationData(event.notification.data);
  const targetPath = buildTargetUrl(cleanData);
  const fullTargetUrl = new URL(targetPath, self.location.origin).href;

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windowClients) => {
      for (const client of windowClients) {
        if (client.url.startsWith(self.location.origin)) {
          client.focus();
          client.postMessage({
            type: 'KIDGUARD_NOTIFICATION_CLICK',
            data: cleanData,
          });
          return client;
        }
      }
      if (self.clients.openWindow) {
        return self.clients.openWindow(fullTargetUrl);
      }
      return null;
    })
  );
});
