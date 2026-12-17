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

function buildTargetUrl(data) {
  const type = String(data?.type || '').toUpperCase();
  if (type === 'BLOCKED_WEB' || type === 'TAMPER_ALERT') {
    const extra = type === 'TAMPER_ALERT' ? '&filter=security' : '';
    return `/?tab=logs${extra}`;
  }
  if (type === 'TIME_LIMIT' || type === 'EXTRA_TIME_REQUEST') {
    return '/?tab=devices';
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
  self.skipWaiting();
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    (async () => {
      const cfg = await loadSwConfig();
      if (cfg) initFirebaseMessagingIfNeeded(cfg);
      await self.clients.claim();
    })()
  );
});

self.addEventListener('message', (event) => {
  const msg = event.data;
  if (msg && msg.type === 'KIDGUARD_SET_FIREBASE_CONFIG' && msg.config) {
    event.waitUntil(
      (async () => {
        await saveSwConfig(msg.config);
        initFirebaseMessagingIfNeeded(msg.config);
      })()
    );
  }
});

// Fallback handler if a Web Push message wakes the SW before Firebase compat finishes init
self.addEventListener('push', (event) => {
  if (messagingInitialized) {
    return;
  }
  event.waitUntil(
    (async () => {
      const cfg = await loadSwConfig();
      if (cfg && initFirebaseMessagingIfNeeded(cfg)) {
        return;
      }
      let payload = {};
      try {
        payload = event.data ? event.data.json() : {};
      } catch {
        payload = {};
      }
      const title = payload?.notification?.title || payload?.data?.title || 'Cảnh báo KidGuard';
      const body = payload?.notification?.body || payload?.data?.body || 'Có thông báo mới từ KidGuard.';
      await self.registration.showNotification(title, {
        body,
        icon: '/icons/icon-192.png',
        badge: '/icons/icon-192.png',
        data: payload?.data || {},
      });
    })()
  );
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const targetPath = buildTargetUrl(event.notification.data);
  const fullTargetUrl = new URL(targetPath, self.location.origin).href;

  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then((windowClients) => {
      for (const client of windowClients) {
        if (client.url.startsWith(self.location.origin)) {
          client.focus();
          client.postMessage({
            type: 'KIDGUARD_NOTIFICATION_CLICK',
            data: event.notification.data || {},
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
