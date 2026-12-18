import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import { shutdownRegistry } from '../services/shutdownRegistry';
import {
  buildBackupJson,
  createDefaultGlobalConfig,
  DEFAULT_ALWAYS_ALLOWED_APPS,
  DEFAULT_EXAM_ALLOWED_DOMAINS,
  parseAndValidateBackupJson,
} from '../utils/defaults';
import {
  cacheTotpSecret,
  clearCachedTotpSecret,
  decodeBase32,
  encodeBase32,
  formatTotpCode,
  generateBase32Secret,
  generateTotpCode,
  getCachedTotpSecret,
  getTotpRemainingSeconds,
  TOTP_SECRET_STORAGE_KEY,
  TOTP_STEP_SECONDS,
  verifyTotpCode,
} from '../utils/totpGenerator';

const TEST_SECRET = 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP';

function installMemoryLocalStorage() {
  const store = new Map<string, string>();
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
  return store;
}

describe('v3.1.0 RFC 6238 TOTP Generator (Cross-Platform 15-min window)', () => {
  const originalLocalStorage = globalThis.localStorage;

  beforeEach(() => {
    installMemoryLocalStorage();
  });

  afterEach(() => {
    if (originalLocalStorage) {
      Object.defineProperty(globalThis, 'localStorage', {
        configurable: true,
        value: originalLocalStorage,
      });
    } else {
      delete (globalThis as { localStorage?: unknown }).localStorage;
    }
  });

  it('matches exact cross-platform RFC 6238 HMAC-SHA1 test vectors (step=900s)', () => {
    const t1 = new Date('2026-01-01T00:00:00Z');
    const t2 = new Date('2026-06-15T12:30:00Z');
    const t3 = new Date('2026-12-31T23:59:59Z');

    expect(generateTotpCode(TEST_SECRET, t1)).toBe('613849');
    expect(generateTotpCode(TEST_SECRET, t2)).toBe('156486');
    expect(generateTotpCode(TEST_SECRET, t3)).toBe('308820');

    // Case-insensitive & whitespace/hyphen-tolerant Base32 decoding
    expect(generateTotpCode('jbsw y3dp-ehpk3pxp jbswy3dpehpk3pxp====', t1)).toBe('613849');
    expect(formatTotpCode('613849')).toBe('613 849');
  });

  it('preserves leading-zero padding for 6-digit codes', () => {
    const leadingZeroDate = new Date('1970-01-01T18:30:00Z');
    const code = generateTotpCode(TEST_SECRET, leadingZeroDate);
    expect(code).toBe('002058');
    expect(code).toHaveLength(6);
    expect(code.startsWith('00')).toBe(true);
    expect(verifyTotpCode(TEST_SECRET, '002 058', leadingZeroDate)).toBe(true);
  });

  it('verifies ±1 step tolerance and rejects ±2 steps', () => {
    const baseTime = new Date('2026-06-15T12:30:00Z');
    const codeAtBase = generateTotpCode(TEST_SECRET, baseTime);

    const minus1Step = new Date(baseTime.getTime() - TOTP_STEP_SECONDS * 1000);
    const plus1Step = new Date(baseTime.getTime() + TOTP_STEP_SECONDS * 1000);
    const minus2Steps = new Date(baseTime.getTime() - 2 * TOTP_STEP_SECONDS * 1000);
    const plus2Steps = new Date(baseTime.getTime() + 2 * TOTP_STEP_SECONDS * 1000);

    expect(verifyTotpCode(TEST_SECRET, codeAtBase, baseTime, 1)).toBe(true);
    expect(verifyTotpCode(TEST_SECRET, codeAtBase, minus1Step, 1)).toBe(true);
    expect(verifyTotpCode(TEST_SECRET, codeAtBase, plus1Step, 1)).toBe(true);

    expect(verifyTotpCode(TEST_SECRET, codeAtBase, minus2Steps, 1)).toBe(false);
    expect(verifyTotpCode(TEST_SECRET, codeAtBase, plus2Steps, 1)).toBe(false);
    expect(verifyTotpCode(TEST_SECRET, '12345', baseTime, 1)).toBe(false);
    expect(verifyTotpCode(TEST_SECRET, 'abcdef', baseTime, 1)).toBe(false);
  });

  it('computes remaining seconds in 900s window and round-trips Base32 secrets', () => {
    expect(getTotpRemainingSeconds(new Date('2026-01-01T00:00:00Z'))).toBe(900);
    expect(getTotpRemainingSeconds(new Date('2026-01-01T00:14:59Z'))).toBe(1);
    expect(getTotpRemainingSeconds(new Date('2026-01-01T00:15:00Z'))).toBe(900);

    const generated = generateBase32Secret(20);
    expect(generated).toMatch(/^[A-Z2-7]{32}$/);
    expect(encodeBase32(decodeBase32(generated))).toBe(generated);
  });

  it('caches and restores parentTotpSecret in localStorage for offline use', () => {
    expect(getCachedTotpSecret()).toBe('');
    cacheTotpSecret(`  ${TEST_SECRET}  `);
    expect(globalThis.localStorage.getItem(TOTP_SECRET_STORAGE_KEY)).toBe(TEST_SECRET);
    expect(getCachedTotpSecret()).toBe(TEST_SECRET);

    clearCachedTotpSecret();
    expect(getCachedTotpSecret()).toBe('');
  });
});

describe('v3.1.0 Backup/Restore security & field preservation', () => {
  it('excludes parentTotpSecret, parentPinHash, parentFcmTokens and preserves v3.1.0 fields', () => {
    const config = createDefaultGlobalConfig();
    config.parentTotpSecret = TEST_SECRET;
    config.parentPinHash = 'secret-pin-hash';
    config.parentFcmTokens = ['fcm-token-1'];
    config.enforceSafeSearch = true;
    config.alwaysAllowedApps = ['winword', 'code', 'scratch'];
    config.blockedServices = ['tiktok', 'roblox', 'ai_chat'];
    config.examAllowedDomains = ['olm.vn', 'azota.vn', 'classroom.google.com'];

    const exported = buildBackupJson(config);
    expect('parentTotpSecret' in exported).toBe(false);
    expect('parentPinHash' in exported).toBe(false);
    expect('parentFcmTokens' in exported).toBe(false);

    expect(exported.enforceSafeSearch).toBe(true);
    expect(exported.alwaysAllowedApps).toEqual(['winword', 'code', 'scratch']);
    expect(exported.blockedServices).toEqual(['tiktok', 'roblox', 'ai_chat']);
    expect(exported.examAllowedDomains).toEqual(['olm.vn', 'azota.vn', 'classroom.google.com']);

    // Even if backup JSON is tampered with secrets, restore strictly strips them
    const tampered = JSON.stringify({
      ...exported,
      parentTotpSecret: 'EVILSECRET234567',
      parentPinHash: 'evil-pin-hash',
      parentFcmTokens: ['evil-token'],
    });
    const restored = parseAndValidateBackupJson(tampered);

    expect('parentTotpSecret' in restored).toBe(false);
    expect('parentPinHash' in restored).toBe(false);
    expect('parentFcmTokens' in restored).toBe(false);

    expect(restored.enforceSafeSearch).toBe(true);
    expect(restored.alwaysAllowedApps).toEqual(['winword', 'code', 'scratch']);
    expect(restored.blockedServices).toEqual(['tiktok', 'roblox', 'ai_chat']);
    expect(restored.examAllowedDomains).toEqual(['olm.vn', 'azota.vn', 'classroom.google.com']);
  });

  it('populates default v3.1.0 lists and keeps enforceSafeSearch true', () => {
    const defaults = createDefaultGlobalConfig();
    expect(defaults.enforceSafeSearch).toBe(true);
    expect(defaults.alwaysAllowedApps).toEqual([...DEFAULT_ALWAYS_ALLOWED_APPS]);
    expect(defaults.examAllowedDomains).toEqual([...DEFAULT_EXAM_ALLOWED_DOMAINS]);
    expect(defaults.blockedServices).toEqual([]);
    expect(defaults.requireOneTimeCodeOnPc).toBe(false);
  });
});

describe('shutdownRegistry (localStorage persistence, expiry, clear, multi-device)', () => {
  const originalLocalStorage = globalThis.localStorage;
  let store: Map<string, string>;

  beforeEach(() => {
    store = installMemoryLocalStorage();
  });

  afterEach(() => {
    if (originalLocalStorage) {
      Object.defineProperty(globalThis, 'localStorage', {
        configurable: true,
        value: originalLocalStorage,
      });
    } else {
      delete (globalThis as { localStorage?: unknown }).localStorage;
    }
  });

  it('persists, restores, expires, and clears per device independently', () => {
    const t0 = 1_700_000_000_000;
    shutdownRegistry.set('pc-1', t0 + 60_000, t0);
    shutdownRegistry.set('pc-2', t0 + 10_000, t0);
    shutdownRegistry.set('pc-3', t0 + 120_000, t0);

    expect(shutdownRegistry.get('pc-1', t0)).toBe(t0 + 60_000);
    expect(shutdownRegistry.get('pc-2', t0)).toBe(t0 + 10_000);
    expect(shutdownRegistry.get('pc-3', t0)).toBe(t0 + 120_000);
    expect(shutdownRegistry.listActive(t0)).toEqual({
      'pc-1': t0 + 60_000,
      'pc-2': t0 + 10_000,
      'pc-3': t0 + 120_000,
    });

    // After 15s, pc-2 expires automatically while pc-1 and pc-3 stay active
    const t15 = t0 + 15_000;
    expect(shutdownRegistry.get('pc-2', t15)).toBeNull();
    expect(shutdownRegistry.listActive(t15)).toEqual({
      'pc-1': t0 + 60_000,
      'pc-3': t0 + 120_000,
    });

    // Clearing pc-1 does not disturb pc-3
    shutdownRegistry.clear('pc-1');
    expect(shutdownRegistry.get('pc-1', t15)).toBeNull();
    expect(shutdownRegistry.get('pc-3', t15)).toBe(t0 + 120_000);

    // After pc-3 expires, storage key is pruned cleanly
    const t200 = t0 + 200_000;
    expect(shutdownRegistry.pruneExpired(t200)).toEqual({});
    expect(store.has(shutdownRegistry.storageKey)).toBe(false);
  });

  it('handles corrupted JSON and throwing localStorage defensively', () => {
    store.set(shutdownRegistry.storageKey, '{broken-json');
    expect(shutdownRegistry.listActive()).toEqual({});
    expect(shutdownRegistry.get('pc-1')).toBeNull();

    Object.defineProperty(globalThis, 'localStorage', {
      configurable: true,
      get() {
        throw new Error('SecurityError: storage disabled');
      },
    });
    expect(() => shutdownRegistry.set('pc-1', Date.now() + 60_000)).not.toThrow();
    expect(shutdownRegistry.get('pc-1')).toBeNull();
    expect(() => shutdownRegistry.clear('pc-1')).not.toThrow();
    expect(shutdownRegistry.listActive()).toEqual({});
  });
});
