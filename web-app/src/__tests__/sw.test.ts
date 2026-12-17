import { describe, it, expect, vi } from 'vitest';
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';

interface HarnessOptions {
  savedConfig?: Record<string, string> | null;
  openWindowClients?: Array<{
    url: string;
    focus: ReturnType<typeof vi.fn>;
    postMessage: ReturnType<typeof vi.fn>;
  }>;
}

function loadServiceWorkerHarness(options: HarnessOptions = {}) {
  const listeners = new Map<string, (event: Record<string, unknown>) => unknown>();
  const showNotification = vi.fn(async () => undefined);
  const openWindow = vi.fn(async () => null);
  const matchAll = vi.fn(async () => options.openWindowClients ?? []);
  const claim = vi.fn(async () => undefined);
  const skipWaiting = vi.fn();

  const savedConfig =
    options.savedConfig === undefined
      ? {
          apiKey: 'AIzaTest',
          projectId: 'kidguard-cloud-31680',
          messagingSenderId: '618904477836',
          appId: '1:618904477836:web:test',
        }
      : options.savedConfig;

  const indexedDBStub = {
    open: () => {
      const req: Record<string, unknown> = {
        result: {
          objectStoreNames: { contains: () => true },
          createObjectStore: () => undefined,
          transaction: () => ({
            objectStore: () => ({
              get: () => {
                const getReq: Record<string, unknown> = { result: savedConfig };
                queueMicrotask(() => {
                  if (typeof getReq.onsuccess === 'function') getReq.onsuccess();
                });
                return getReq;
              },
              put: () => undefined,
            }),
            set oncomplete(fn: (() => void) | undefined) {
              if (fn) queueMicrotask(fn);
            },
          }),
          close: () => undefined,
        },
      };
      queueMicrotask(() => {
        if (typeof req.onsuccess === 'function') req.onsuccess();
      });
      return req;
    },
  };

  const firebaseStub = {
    apps: [] as unknown[],
    initializeApp: vi.fn((cfg: unknown) => {
      firebaseStub.apps.push(cfg);
    }),
    messaging: vi.fn(() => ({
      onBackgroundMessage: vi.fn(),
    })),
  };

  const selfObj = {
    location: { origin: 'https://kidguard.pages.dev' },
    registration: { showNotification },
    clients: { matchAll, openWindow, claim },
    skipWaiting,
    addEventListener: (type: string, handler: (event: Record<string, unknown>) => unknown) => {
      listeners.set(type, handler);
    },
  };

  const swPath = path.resolve(process.cwd(), 'public/firebase-messaging-sw.js');
  const swSource = fs.readFileSync(swPath, 'utf8');

  const sandbox = {
    self: selfObj,
    importScripts: vi.fn(),
    firebase: firebaseStub,
    indexedDB: indexedDBStub,
    URL,
    URLSearchParams,
    Promise,
    console,
  };

  vm.runInNewContext(swSource, sandbox);

  return {
    showNotification,
    openWindow,
    matchAll,
    dispatchPush: async (payload: unknown) => {
      const handler = listeners.get('push');
      expect(handler).toBeTypeOf('function');
      let pending: Promise<unknown> = Promise.resolve();
      handler!({
        data: payload === null ? null : { json: () => payload },
        waitUntil: (p: Promise<unknown>) => {
          pending = Promise.resolve(p);
        },
      });
      await pending;
    },
    dispatchNotificationClick: async (notificationData: unknown) => {
      const handler = listeners.get('notificationclick');
      expect(handler).toBeTypeOf('function');
      let pending: Promise<unknown> = Promise.resolve();
      const close = vi.fn();
      handler!({
        notification: { data: notificationData, close },
        waitUntil: (p: Promise<unknown>) => {
          pending = Promise.resolve(p);
        },
      });
      await pending;
      return { close };
    },
  };
}

describe('firebase-messaging-sw.js (iOS 16.4+ Web Push)', () => {
  it('always displays notification on cold-start push even when saved Firebase config exists', async () => {
    const sw = loadServiceWorkerHarness();

    await sw.dispatchPush({
      notification: {
        title: 'Xin thêm giờ',
        body: 'Bé Minh xin +15 phút',
      },
      data: {
        type: 'EXTRA_TIME_REQUEST',
        deviceId: 'pc-01',
      },
    });

    expect(sw.showNotification).toHaveBeenCalledTimes(1);
    expect(sw.showNotification).toHaveBeenCalledWith(
      'Xin thêm giờ',
      expect.objectContaining({
        body: 'Bé Minh xin +15 phút',
        data: expect.objectContaining({
          type: 'EXTRA_TIME_REQUEST',
          deviceId: 'pc-01',
        }),
      }),
    );
  });

  it('unwraps FCM_MSG.data and opens deep-link URL for TAMPER_ALERT when app window is closed', async () => {
    const sw = loadServiceWorkerHarness({ openWindowClients: [] });

    const { close } = await sw.dispatchNotificationClick({
      FCM_MSG: {
        data: {
          type: 'TAMPER_ALERT',
          deviceName: 'PC-Minh',
        },
      },
    });

    expect(close).toHaveBeenCalledTimes(1);
    expect(sw.openWindow).toHaveBeenCalledWith(
      'https://kidguard.pages.dev/?tab=logs&filter=security&device=PC-Minh',
    );
  });

  it('unwraps FCM_MSG.data and forwards flat data to open PWA window on notificationclick', async () => {
    const focus = vi.fn();
    const postMessage = vi.fn();
    const sw = loadServiceWorkerHarness({
      openWindowClients: [{ url: 'https://kidguard.pages.dev/', focus, postMessage }],
    });

    await sw.dispatchNotificationClick({
      FCM_MSG: {
        data: {
          type: 'EXTRA_TIME_REQUEST',
          deviceId: 'pc-01',
        },
      },
    });

    expect(focus).toHaveBeenCalledTimes(1);
    expect(postMessage).toHaveBeenCalledWith({
      type: 'KIDGUARD_NOTIFICATION_CLICK',
      data: {
        type: 'EXTRA_TIME_REQUEST',
        deviceId: 'pc-01',
      },
    });
  });
});
