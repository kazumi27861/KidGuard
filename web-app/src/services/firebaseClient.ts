import { deleteApp, initializeApp, type FirebaseApp, type FirebaseOptions } from 'firebase/app';
import { getAuth, signOut, type Auth } from 'firebase/auth';
import {
  initializeFirestore,
  persistentLocalCache,
  persistentMultipleTabManager,
  type Firestore,
} from 'firebase/firestore';

import {
  CLOUD_DEFAULTS,
  getEffectiveWebAppId,
  isCloudDefaultsConfigured,
} from '../config/cloudDefaults';
import type { ConnectionMode, SavedFirebaseConfig } from '../types/models';
import { firestorePathProvider } from './firestorePathProvider';

const KEY_MODE = 'kidguard_web_connection_mode';
const KEY_SELF_HOSTED_CONFIG = 'kidguard_web_self_hosted_config';

class FirebaseClientManager {
  private _app: FirebaseApp | null = null;
  private _auth: Auth | null = null;
  private _db: Firestore | null = null;
  private _activeConfig: SavedFirebaseConfig | null = null;
  private _connectionMode: ConnectionMode = 'cloud_shared';

  get app(): FirebaseApp | null {
    return this._app;
  }

  get auth(): Auth | null {
    return this._auth;
  }

  get db(): Firestore | null {
    return this._db;
  }

  get connectionMode(): ConnectionMode {
    return this._connectionMode;
  }

  get activeConfig(): SavedFirebaseConfig | null {
    return this._activeConfig;
  }

  get isInitialized(): boolean {
    return this._app !== null && this._auth !== null && this._db !== null;
  }

  loadSavedSelfHostedConfig(): SavedFirebaseConfig | null {
    try {
      const raw = localStorage.getItem(KEY_SELF_HOSTED_CONFIG);
      if (!raw) return null;
      const parsed = JSON.parse(raw) as SavedFirebaseConfig;
      if (parsed.projectId && parsed.apiKey && parsed.appId && parsed.messagingSenderId) {
        return { ...parsed, connectionMode: 'self_hosted' };
      }
    } catch {
      // Ignore corrupt cache
    }
    return null;
  }

  getStoredConnectionMode(): ConnectionMode | null {
    try {
      const raw = localStorage.getItem(KEY_MODE);
      if (raw === 'cloud_shared' || raw === 'self_hosted') return raw;
    } catch {
      // Ignore
    }
    return null;
  }

  async initializeFromStorage(): Promise<boolean> {
    const storedMode = this.getStoredConnectionMode();
    const selfHosted = this.loadSavedSelfHostedConfig();

    if (storedMode === 'self_hosted' && selfHosted) {
      await this.activateSelfHostedConfig(selfHosted);
      return true;
    }

    if (isCloudDefaultsConfigured()) {
      await this.activateCloudMode();
      return true;
    }

    if (selfHosted) {
      await this.activateSelfHostedConfig(selfHosted);
      return true;
    }

    return false;
  }

  async activateCloudMode(): Promise<void> {
    if (!isCloudDefaultsConfigured()) {
      throw new Error(
        'CloudDefaults chưa được cấu hình. Hãy chạy apply-cloud-config.ps1 hoặc dùng Chế độ Tự chủ Firebase riêng.',
      );
    }

    const cloudConfig: SavedFirebaseConfig = {
      projectId: CLOUD_DEFAULTS.projectId,
      apiKey: CLOUD_DEFAULTS.apiKey,
      appId: getEffectiveWebAppId(CLOUD_DEFAULTS),
      webAppId: CLOUD_DEFAULTS.webAppId || undefined,
      messagingSenderId: CLOUD_DEFAULTS.messagingSenderId,
      storageBucket: CLOUD_DEFAULTS.storageBucket,
      authDomain: CLOUD_DEFAULTS.authDomain,
      vapidKey: CLOUD_DEFAULTS.vapidKey || undefined,
      connectionMode: 'cloud_shared',
    };

    localStorage.setItem(KEY_MODE, 'cloud_shared');
    await this._initFirebaseInstance(cloudConfig);
    firestorePathProvider.configure('cloud_shared', this._auth?.currentUser?.uid ?? null);
  }

  async activateSelfHostedConfig(config: SavedFirebaseConfig): Promise<void> {
    const normalized: SavedFirebaseConfig = {
      ...config,
      authDomain: config.authDomain || `${config.projectId}.firebaseapp.com`,
      storageBucket: config.storageBucket || `${config.projectId}.firebasestorage.app`,
      connectionMode: 'self_hosted',
    };

    // Public Firebase Web client config (not a server credential); required in localStorage for self-hosted PWA reload.
    // codeql[js/clear-text-storage-of-sensitive-data]
    localStorage.setItem(KEY_SELF_HOSTED_CONFIG, JSON.stringify(normalized));
    localStorage.setItem(KEY_MODE, 'self_hosted');
    await this._initFirebaseInstance(normalized);
    firestorePathProvider.configure('self_hosted', null);
  }

  async switchConnectionMode(
    nextMode: ConnectionMode,
    selfHostedOverride?: SavedFirebaseConfig,
  ): Promise<void> {
    if (this._auth?.currentUser) {
      try {
        await signOut(this._auth);
      } catch {
        // Ignore signOut failure on stale instance
      }
    }

    if (nextMode === 'cloud_shared') {
      await this.activateCloudMode();
      return;
    }

    const targetConfig = selfHostedOverride ?? this.loadSavedSelfHostedConfig();
    if (!targetConfig) {
      throw new Error('Chưa có cấu hình Firebase riêng. Hãy nạp JSON hoặc quét mã QR từ PC.');
    }
    await this.activateSelfHostedConfig(targetConfig);
  }

  syncAuthenticatedUid(uid: string | null): void {
    firestorePathProvider.configure(this._connectionMode, uid);
  }

  updateSelfHostedVapidKey(vapidKey: string): void {
    const clean = vapidKey.trim();
    if (this._connectionMode === 'self_hosted' && this._activeConfig) {
      this._activeConfig = {
        ...this._activeConfig,
        vapidKey: clean || undefined,
      };
    }

    const saved = this.loadSavedSelfHostedConfig();
    if (saved) {
      try {
        // Public Firebase Web client config + public Web Push VAPID key (not a private key).
        // codeql[js/clear-text-storage-of-sensitive-data]
        localStorage.setItem(
          KEY_SELF_HOSTED_CONFIG,
          JSON.stringify({
            ...saved,
            vapidKey: clean || undefined,
          }),
        );
      } catch {
        // Ignore storage write error
      }
    }
  }

  syncConfigToServiceWorker(): void {
    if (typeof navigator === 'undefined' || !('serviceWorker' in navigator)) return;
    if (!this._activeConfig) return;

    const swPayload = {
      apiKey: this._activeConfig.apiKey,
      authDomain:
        this._activeConfig.authDomain || `${this._activeConfig.projectId}.firebaseapp.com`,
      projectId: this._activeConfig.projectId,
      storageBucket:
        this._activeConfig.storageBucket || `${this._activeConfig.projectId}.firebasestorage.app`,
      messagingSenderId: this._activeConfig.messagingSenderId,
      appId: getEffectiveWebAppId(this._activeConfig),
    };

    navigator.serviceWorker.ready
      .then((reg) => {
        reg.active?.postMessage({
          type: 'KIDGUARD_SET_FIREBASE_CONFIG',
          config: swPayload,
        });
      })
      .catch(() => {
        // Ignore SW sync failures in unsupported browsers
      });
  }

  private async _initFirebaseInstance(config: SavedFirebaseConfig): Promise<void> {
    const newOptions: FirebaseOptions = {
      apiKey: config.apiKey,
      authDomain: config.authDomain || `${config.projectId}.firebaseapp.com`,
      projectId: config.projectId,
      storageBucket: config.storageBucket || `${config.projectId}.firebasestorage.app`,
      messagingSenderId: config.messagingSenderId,
      appId: getEffectiveWebAppId(config),
    };

    if (
      this._app &&
      this._activeConfig &&
      this._activeConfig.projectId === config.projectId &&
      this._activeConfig.apiKey === config.apiKey &&
      getEffectiveWebAppId(this._activeConfig) === getEffectiveWebAppId(config)
    ) {
      this._connectionMode = config.connectionMode;
      this._activeConfig = config;
      this.syncConfigToServiceWorker();
      return;
    }

    if (this._app) {
      try {
        await deleteApp(this._app);
      } catch {
        // Ignore cleanup failure
      }
      this._app = null;
      this._auth = null;
      this._db = null;
    }

    const appName = `kidguard-${config.projectId}-${Date.now()}`;
    const app = initializeApp(newOptions, appName);
    const auth = getAuth(app);
    let db: Firestore;
    try {
      db = initializeFirestore(app, {
        localCache: persistentLocalCache({
          tabManager: persistentMultipleTabManager(),
        }),
      });
    } catch {
      db = initializeFirestore(app, {});
    }

    this._app = app;
    this._auth = auth;
    this._db = db;
    this._activeConfig = config;
    this._connectionMode = config.connectionMode;
    this.syncConfigToServiceWorker();
  }
}

export const firebaseClient = new FirebaseClientManager();
