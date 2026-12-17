import { afterEach, beforeEach, describe, it, expect } from 'vitest';
import { CLOUD_DEFAULTS } from '../config/cloudDefaults';
import { firebaseClient } from '../services/firebaseClient';
import { FirestorePathProvider } from '../services/firestorePathProvider';
import {
  getEffectiveVapidKey,
  getSavedSelfHostedVapidKey,
  setCustomVapidKey,
} from '../services/webPushService';
import { parseFirebaseConfigInput } from '../utils/firebaseConfigParser';
import {
  buildBackupJson,
  buildLast7DaysSeries,
  createDefaultGlobalConfig,
  effectiveDailyLimitMinutes,
  isFocusScheduleActiveAt,
  normalizeDomain,
  parseAndValidateBackupJson,
} from '../utils/defaults';
import { parseRouteFromSearch } from '../utils/routeParser';
import type { FocusScheduleItem } from '../types/models';

describe('FirestorePathProvider', () => {
  it('routes all paths under families/{uid} in cloud_shared mode when UID is non-empty', () => {
    const provider = new FirestorePathProvider();
    provider.configure('cloud_shared', '  uid_family_42  ');

    expect(provider.connectionMode).toBe('cloud_shared');
    expect(provider.familyUid).toBe('uid_family_42');
    expect(provider.isCloudShared).toBe(true);
    expect(provider.globalConfigDocPath).toBe('families/uid_family_42/config/global');
    expect(provider.devicesCollectionPath).toBe('families/uid_family_42/devices');
    expect(provider.blockedLogsCollectionPath).toBe('families/uid_family_42/blocked_logs');
    expect(provider.deviceDocPath('pc-01')).toBe('families/uid_family_42/devices/pc-01');
    expect(provider.deviceCommandsCollectionPath('pc-01')).toBe(
      'families/uid_family_42/devices/pc-01/commands',
    );
  });

  it('routes to root paths in self_hosted mode even if UID is supplied', () => {
    const provider = new FirestorePathProvider();
    provider.configure('self_hosted', 'uid_ignored');

    expect(provider.connectionMode).toBe('self_hosted');
    expect(provider.isCloudShared).toBe(false);
    expect(provider.globalConfigDocPath).toBe('config/global');
    expect(provider.devicesCollectionPath).toBe('devices');
    expect(provider.blockedLogsCollectionPath).toBe('blocked_logs');
    expect(provider.deviceDocPath('pc-02')).toBe('devices/pc-02');
    expect(provider.deviceCommandsCollectionPath('pc-02')).toBe('devices/pc-02/commands');
  });

  it('falls back to root paths when cloud_shared has empty or null UID', () => {
    const provider = new FirestorePathProvider();

    provider.configure('cloud_shared', '   ');
    expect(provider.familyUid).toBeNull();
    expect(provider.isCloudShared).toBe(false);
    expect(provider.globalConfigDocPath).toBe('config/global');
    expect(provider.devicesCollectionPath).toBe('devices');
    expect(provider.blockedLogsCollectionPath).toBe('blocked_logs');

    provider.configure('cloud_shared', null);
    expect(provider.familyUid).toBeNull();
    expect(provider.isCloudShared).toBe(false);
    expect(provider.deviceDocPath('pc-03')).toBe('devices/pc-03');
  });
});

describe('parseFirebaseConfigInput', () => {
  it('parses compact PC QR JSON (kg_qr: 1)', () => {
    const qrPayload = JSON.stringify({
      kg_qr: 1,
      k: 'AIzaSyTestKey123',
      a: '1:123456:android:abcdef',
      s: '123456',
      p: 'kidguard-demo',
    });

    const parsed = parseFirebaseConfigInput(qrPayload);
    expect(parsed).toEqual({
      apiKey: 'AIzaSyTestKey123',
      appId: '1:123456:android:abcdef',
      messagingSenderId: '123456',
      projectId: 'kidguard-demo',
      authDomain: 'kidguard-demo.firebaseapp.com',
      storageBucket: 'kidguard-demo.firebasestorage.app',
      connectionMode: 'self_hosted',
    });
  });

  it('parses Android google-services.json and prioritizes com.kidguard.parent client', () => {
    const googleServices = JSON.stringify({
      project_info: {
        project_number: '99887766',
        project_id: 'kidguard-android-proj',
        storage_bucket: 'kidguard-android-proj.appspot.com',
      },
      client: [
        {
          client_info: {
            mobilesdk_app_id: '1:99887766:android:otherapp',
            android_client_info: { package_name: 'com.other.app' },
          },
          api_key: [{ current_key: 'AIzaOtherKey' }],
        },
        {
          client_info: {
            mobilesdk_app_id: '1:99887766:android:kidguardparent',
            android_client_info: { package_name: 'com.kidguard.parent' },
          },
          api_key: [{ current_key: 'AIzaKidGuardKey' }],
        },
      ],
    });

    const parsed = parseFirebaseConfigInput(googleServices);
    expect(parsed).toEqual({
      projectId: 'kidguard-android-proj',
      apiKey: 'AIzaKidGuardKey',
      appId: '1:99887766:android:kidguardparent',
      messagingSenderId: '99887766',
      storageBucket: 'kidguard-android-proj.appspot.com',
      authDomain: 'kidguard-android-proj.firebaseapp.com',
      connectionMode: 'self_hosted',
    });
  });

  it('parses Firebase Web SDK JSON including optional webAppId, authDomain, and vapidKey', () => {
    const webJson = JSON.stringify({
      projectId: 'kidguard-web',
      apiKey: 'AIzaWebKey',
      appId: '1:111:android:old',
      webAppId: '1:111:web:abc999',
      messagingSenderId: '111',
      storageBucket: 'kidguard-web.firebasestorage.app',
      authDomain: 'custom.kidguard.app',
      vapidKey: 'BElongVapidPublicKey',
    });

    const parsed = parseFirebaseConfigInput(webJson);
    expect(parsed).toEqual({
      projectId: 'kidguard-web',
      apiKey: 'AIzaWebKey',
      appId: '1:111:web:abc999',
      webAppId: '1:111:web:abc999',
      messagingSenderId: '111',
      storageBucket: 'kidguard-web.firebasestorage.app',
      authDomain: 'custom.kidguard.app',
      vapidKey: 'BElongVapidPublicKey',
      connectionMode: 'self_hosted',
    });
  });

  it('strictly rejects private_key and service_account payloads', () => {
    expect(() =>
      parseFirebaseConfigInput(
        JSON.stringify({
          project_id: 'proj',
          private_key: 'dummy-private-key-fixture',
          client_email: 'admin@proj.iam.gserviceaccount.com',
        }),
      ),
    ).toThrow(/private_key/i);

    expect(() =>
      parseFirebaseConfigInput(
        JSON.stringify({
          type: 'service_account',
          projectId: 'proj',
          apiKey: 'k',
          appId: 'a',
          messagingSenderId: 's',
        }),
      ),
    ).toThrow(/service_account/i);

    expect(() => parseFirebaseConfigInput('')).toThrow();
    expect(() => parseFirebaseConfigInput('{invalid-json')).toThrow();
  });
});

describe('buildBackupJson & parseAndValidateBackupJson', () => {
  it('excludes parentPinHash and parentFcmTokens on export and strips them on restore', () => {
    const config = createDefaultGlobalConfig();
    config.parentPinHash = 'deadbeef-pin-hash';
    config.parentFcmTokens = ['token-secret-1', 'token-secret-2'];
    config.maxContinuousMinutes = 45;
    config.resetBreakMinutes = 10;
    config.weekdayDailyQuotaMinutes = 90;
    config.weekendDailyQuotaMinutes = 150;

    const exported = buildBackupJson(config);
    expect('parentPinHash' in exported).toBe(false);
    expect('parentFcmTokens' in exported).toBe(false);
    expect(exported.maxContinuousMinutes).toBe(45);
    expect(exported.weekdayDailyQuotaMinutes).toBe(90);

    // Even if someone tampers with the backup JSON to inject PIN hash or FCM tokens, restore ignores them
    const tampered = JSON.stringify({
      ...exported,
      parentPinHash: 'attacker-hash',
      parentFcmTokens: ['attacker-token'],
    });
    const restored = parseAndValidateBackupJson(tampered);
    expect('parentPinHash' in restored).toBe(false);
    expect('parentFcmTokens' in restored).toBe(false);
    expect(restored.maxContinuousMinutes).toBe(45);
    expect(restored.resetBreakMinutes).toBe(10);
    expect(restored.weekdayDailyQuotaMinutes).toBe(90);
    expect(restored.weekendDailyQuotaMinutes).toBe(150);
  });

  it('validates numeric ranges and deduplicates list fields', () => {
    const raw = JSON.stringify({
      maxContinuousMinutes: 0, // invalid (< 1) -> omitted
      resetBreakMinutes: 2000, // invalid (> 1440) -> omitted
      weekdayDailyQuotaMinutes: -10, // invalid (< 0) -> omitted
      weekendDailyQuotaMinutes: 120.4, // valid -> rounded to 120
      enforceSafeSearch: true,
      customBlockedDomains: ['  example.com ', 'example.com', '', 123, 'bad.site'],
    });

    const restored = parseAndValidateBackupJson(raw);
    expect('maxContinuousMinutes' in restored).toBe(false);
    expect('resetBreakMinutes' in restored).toBe(false);
    expect('weekdayDailyQuotaMinutes' in restored).toBe(false);
    expect(restored.weekendDailyQuotaMinutes).toBe(120);
    expect(restored.enforceSafeSearch).toBe(true);
    expect(restored.customBlockedDomains).toEqual(['example.com', 'bad.site']);
  });

  it('rejects empty, malformed, non-object, or unrecognized JSON', () => {
    expect(() => parseAndValidateBackupJson('')).toThrow();
    expect(() => parseAndValidateBackupJson('{not valid json')).toThrow();
    expect(() => parseAndValidateBackupJson('["array"]')).toThrow();
    expect(() =>
      parseAndValidateBackupJson(
        JSON.stringify({ parentPinHash: 'only-secret', unknownField: 123 }),
      ),
    ).toThrow();
  });
});

describe('isFocusScheduleActiveAt', () => {
  it('evaluates same-day schedules with inclusive start and exclusive end', () => {
    const studySchedule: FocusScheduleItem = {
      id: 'study',
      name: 'Gio hoc bai',
      daysOfWeek: [1, 2, 3, 4, 5], // Mon..Fri
      startTime: '19:00',
      endTime: '21:00',
      enabled: true,
    };

    // Wednesday 2026-03-18 (ISO weekday = 3)
    expect(isFocusScheduleActiveAt(studySchedule, new Date(2026, 2, 18, 18, 59))).toBe(false);
    expect(isFocusScheduleActiveAt(studySchedule, new Date(2026, 2, 18, 19, 0))).toBe(true);
    expect(isFocusScheduleActiveAt(studySchedule, new Date(2026, 2, 18, 20, 59))).toBe(true);
    expect(isFocusScheduleActiveAt(studySchedule, new Date(2026, 2, 18, 21, 0))).toBe(false);

    // Saturday 2026-03-21 (ISO weekday = 6) -> not in Mon..Fri
    expect(isFocusScheduleActiveAt(studySchedule, new Date(2026, 2, 21, 20, 0))).toBe(false);
  });

  it('handles overnight wrap across midnight including Sunday -> Monday wrap', () => {
    const nightSchedule: FocusScheduleItem = {
      id: 'night',
      name: 'Ngu som',
      daysOfWeek: [5, 7], // Friday & Sunday
      startTime: '22:00',
      endTime: '06:00',
      enabled: true,
    };

    // Friday 2026-03-20 23:30 -> active (same-day tail)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 20, 23, 30))).toBe(true);
    // Saturday 2026-03-21 02:15 -> active (wrapped from Friday = 5)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 21, 2, 15))).toBe(true);
    // Saturday 2026-03-21 06:00 -> inactive (end boundary)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 21, 6, 0))).toBe(false);
    // Saturday 2026-03-21 23:00 -> inactive (Saturday not enabled)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 21, 23, 0))).toBe(false);

    // Sunday 2026-03-22 22:00 -> active (ISO weekday = 7)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 22, 22, 0))).toBe(true);
    // Monday 2026-03-23 03:30 -> active (Monday prevWeekday wraps to Sunday = 7)
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 23, 3, 30))).toBe(true);
    // Monday 2026-03-23 06:00 -> inactive
    expect(isFocusScheduleActiveAt(nightSchedule, new Date(2026, 2, 23, 6, 0))).toBe(false);
  });

  it('returns false for disabled, empty-days, or invalid schedules', () => {
    const disabled: FocusScheduleItem = {
      id: 'off',
      name: 'Disabled',
      daysOfWeek: [1, 2, 3, 4, 5, 6, 7],
      startTime: '08:00',
      endTime: '22:00',
      enabled: false,
    };
    expect(isFocusScheduleActiveAt(disabled, new Date(2026, 2, 18, 12, 0))).toBe(false);

    const equalTimes: FocusScheduleItem = {
      ...disabled,
      enabled: true,
      startTime: '10:00',
      endTime: '10:00',
    };
    expect(isFocusScheduleActiveAt(equalTimes, new Date(2026, 2, 18, 10, 0))).toBe(false);

    const emptyDays: FocusScheduleItem = {
      ...disabled,
      enabled: true,
      daysOfWeek: [],
    };
    expect(isFocusScheduleActiveAt(emptyDays, new Date(2026, 2, 18, 12, 0))).toBe(false);
  });
});

describe('buildLast7DaysSeries', () => {
  it('always returns 7 days even when weeklyHistory and weeklyUsage are empty', () => {
    const now = new Date(2026, 2, 18, 14, 0); // 2026-03-18
    const series = buildLast7DaysSeries(
      {
        weeklyHistory: {},
        weeklyUsage: {},
        dailyDate: '2026-03-18',
        dailyTotalActiveSeconds: 0,
      },
      now,
    );

    expect(series).toHaveLength(7);
    expect(series[0].dateKey).toBe('2026-03-12');
    expect(series[6].dateKey).toBe('2026-03-18');
    expect(series[6].isToday).toBe(true);
    expect(series[6].label).toBe('Nay');
    expect(series.slice(0, 6).every((p) => p.isToday === false)).toBe(true);
    expect(series.every((p) => p.activeMinutes === 0 && p.blockedCount === 0)).toBe(true);
  });

  it('merges weeklyHistory, weeklyUsage fallback, and today dailyTotalActiveSeconds', () => {
    const now = new Date(2026, 2, 18, 14, 0); // 2026-03-18
    const series = buildLast7DaysSeries(
      {
        weeklyHistory: {
          '2026-03-16': { activeSeconds: 3600, blockedCount: 4 },
          '2026-03-18': { activeSeconds: 1200, blockedCount: 2 },
        },
        weeklyUsage: {
          '2026-03-17': 1800,
        },
        dailyDate: '2026-03-18',
        dailyTotalActiveSeconds: 2700, // 45 mins > 20 mins in weeklyHistory
      },
      now,
    );

    const day16 = series.find((p) => p.dateKey === '2026-03-16');
    const day17 = series.find((p) => p.dateKey === '2026-03-17');
    const today = series.find((p) => p.dateKey === '2026-03-18');

    expect(day16?.activeMinutes).toBe(60);
    expect(day16?.blockedCount).toBe(4);
    expect(day17?.activeMinutes).toBe(30);
    expect(day17?.blockedCount).toBe(0);
    expect(today?.activeMinutes).toBe(45);
    expect(today?.blockedCount).toBe(2);
    expect(today?.isToday).toBe(true);
  });

  it('ignores stale dailyTotalActiveSeconds when dailyDate does not match today', () => {
    const now = new Date(2026, 2, 18, 9, 0);
    const series = buildLast7DaysSeries(
      {
        weeklyHistory: {},
        weeklyUsage: {},
        dailyDate: '2026-03-17',
        dailyTotalActiveSeconds: 5400,
      },
      now,
    );

    expect(series[6].dateKey).toBe('2026-03-18');
    expect(series[6].activeMinutes).toBe(0);
  });
});

describe('effectiveDailyLimitMinutes', () => {
  const globalCfg = {
    weekdayDailyQuotaMinutes: 60,
    weekendDailyQuotaMinutes: 120,
  };

  it('picks weekday vs weekend global quota when no per-device override exists', () => {
    const defaultDevice = {
      customWeekdayQuotaMinutes: null,
      customWeekendQuotaMinutes: null,
      weekdayDailyLimitMinutes: null,
      weekendDailyLimitMinutes: null,
    };

    const wednesday = new Date(2026, 2, 18, 10, 0);
    const saturday = new Date(2026, 2, 21, 10, 0);
    const sunday = new Date(2026, 2, 22, 10, 0);

    expect(effectiveDailyLimitMinutes(defaultDevice, globalCfg, wednesday)).toBe(60);
    expect(effectiveDailyLimitMinutes(defaultDevice, globalCfg, saturday)).toBe(120);
    expect(effectiveDailyLimitMinutes(defaultDevice, globalCfg, sunday)).toBe(120);
  });

  it('applies per-device overrides with custom quota taking precedence over legacy limit field', () => {
    const deviceWithLegacy = {
      customWeekdayQuotaMinutes: null,
      customWeekendQuotaMinutes: null,
      weekdayDailyLimitMinutes: 45,
      weekendDailyLimitMinutes: 90,
    };
    const deviceWithCustom = {
      customWeekdayQuotaMinutes: 30,
      customWeekendQuotaMinutes: 180,
      weekdayDailyLimitMinutes: 45,
      weekendDailyLimitMinutes: 90,
    };

    const monday = new Date(2026, 2, 16, 15, 0);
    const sunday = new Date(2026, 2, 22, 15, 0);

    expect(effectiveDailyLimitMinutes(deviceWithLegacy, globalCfg, monday)).toBe(45);
    expect(effectiveDailyLimitMinutes(deviceWithLegacy, globalCfg, sunday)).toBe(90);
    expect(effectiveDailyLimitMinutes(deviceWithCustom, globalCfg, monday)).toBe(30);
    expect(effectiveDailyLimitMinutes(deviceWithCustom, globalCfg, sunday)).toBe(180);
  });
});

describe('Web Push VAPID key isolation', () => {
  const originalLocalStorage = globalThis.localStorage;
  const originalConnectionModeDesc = Object.getOwnPropertyDescriptor(
    Object.getPrototypeOf(firebaseClient),
    'connectionMode',
  );
  const originalActiveConfigDesc = Object.getOwnPropertyDescriptor(
    Object.getPrototypeOf(firebaseClient),
    'activeConfig',
  );
  let store: Map<string, string>;

  beforeEach(() => {
    store = new Map<string, string>();
    Object.defineProperty(globalThis, 'localStorage', {
      configurable: true,
      value: {
        getItem: (key: string) => store.get(key) ?? null,
        setItem: (key: string, val: string) => {
          store.set(key, val);
        },
        removeItem: (key: string) => {
          store.delete(key);
        },
        clear: () => {
          store.clear();
        },
      },
    });
  });

  afterEach(() => {
    if (originalConnectionModeDesc) {
      Object.defineProperty(
        Object.getPrototypeOf(firebaseClient),
        'connectionMode',
        originalConnectionModeDesc,
      );
    }
    if (originalActiveConfigDesc) {
      Object.defineProperty(
        Object.getPrototypeOf(firebaseClient),
        'activeConfig',
        originalActiveConfigDesc,
      );
    }
    if (originalLocalStorage) {
      Object.defineProperty(globalThis, 'localStorage', {
        configurable: true,
        value: originalLocalStorage,
      });
    } else {
      delete (globalThis as { localStorage?: unknown }).localStorage;
    }
  });

  it('never leaks CLOUD_DEFAULTS.vapidKey into self_hosted mode when no custom VAPID key exists', () => {
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'connectionMode', {
      configurable: true,
      get: () => 'self_hosted',
    });
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'activeConfig', {
      configurable: true,
      get: () => ({
        projectId: 'my-own-firebase',
        apiKey: 'AIzaOwn',
        appId: '1:999:android:abc',
        messagingSenderId: '999',
        connectionMode: 'self_hosted',
      }),
    });

    expect(CLOUD_DEFAULTS.vapidKey.length).toBeGreaterThan(20);
    expect(getEffectiveVapidKey()).toBe('');
    expect(getSavedSelfHostedVapidKey()).toBe('');
  });

  it('uses custom self_hosted VAPID key independently from cloud_shared defaults', () => {
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'connectionMode', {
      configurable: true,
      get: () => 'self_hosted',
    });
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'activeConfig', {
      configurable: true,
      get: () => ({
        projectId: 'my-own-firebase',
        apiKey: 'AIzaOwn',
        appId: '1:999:android:abc',
        messagingSenderId: '999',
        connectionMode: 'self_hosted',
      }),
    });

    setCustomVapidKey('  B_SELF_HOSTED_VAPID_KEY  ');
    expect(getEffectiveVapidKey()).toBe('B_SELF_HOSTED_VAPID_KEY');
    expect(getSavedSelfHostedVapidKey()).toBe('B_SELF_HOSTED_VAPID_KEY');

    // Switching back to cloud_shared always reads Cloud Defaults, ignoring custom self-hosted key
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'connectionMode', {
      configurable: true,
      get: () => 'cloud_shared',
    });
    Object.defineProperty(Object.getPrototypeOf(firebaseClient), 'activeConfig', {
      configurable: true,
      get: () => null,
    });
    expect(getEffectiveVapidKey()).toBe(CLOUD_DEFAULTS.vapidKey);

    setCustomVapidKey('');
    expect(getSavedSelfHostedVapidKey()).toBe('');
  });
});

describe('normalizeDomain edge cases & backup alias sync', () => {
  it('strips query parameters, hash fragments, paths, and ports from domains', () => {
    expect(normalizeDomain('https://WWW.Example.com?ref=123#top')).toBe('example.com');
    expect(normalizeDomain('sub.site.vn#home')).toBe('sub.site.vn');
    expect(normalizeDomain('http://bad.example.com:8443/path?a=1')).toBe('bad.example.com');
  });

  it('syncs quota and VPN alias fields on backup restore when only one key is present', () => {
    const restored = parseAndValidateBackupJson(
      JSON.stringify({
        weekdayDailyQuotaMinutes: 90,
        weekendDailyLimitMinutes: 150,
        blockVpnAndProxy: false,
      }),
    );

    expect(restored.weekdayDailyQuotaMinutes).toBe(90);
    expect(restored.weekdayDailyLimitMinutes).toBe(90);
    expect(restored.weekendDailyQuotaMinutes).toBe(150);
    expect(restored.weekendDailyLimitMinutes).toBe(150);
    expect(restored.blockVpnAndProxy).toBe(false);
    expect(restored.blockVpn).toBe(false);
  });
});

describe('parseRouteFromSearch deep-linking', () => {
  it('extracts deviceId for devices notifications and filter/device for logs notifications', () => {
    expect(parseRouteFromSearch('?tab=devices&deviceId=pc-01')).toEqual({
      tab: 'devices',
      deviceId: 'pc-01',
      category: undefined,
      deviceName: undefined,
    });

    expect(parseRouteFromSearch('?tab=logs&filter=security&device=PC-Minh')).toEqual({
      tab: 'logs',
      deviceId: null,
      category: 'securityAlert',
      deviceName: 'PC-Minh',
    });
  });
});
