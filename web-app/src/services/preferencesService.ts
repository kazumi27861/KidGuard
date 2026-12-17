import { sha256Hex } from '../utils/defaults';

export type ThemePreference = 'system' | 'light' | 'dark';

const KEY_THEME = 'kidguard_web_theme';
const KEY_ROLE = 'kidguard_web_parent_role';
const KEY_APP_LOCK_ENABLED = 'kidguard_web_app_lock_enabled';
const KEY_APP_LOCK_PIN_HASH = 'kidguard_web_app_lock_pin_hash';
const KEY_IOS_BANNER_DISMISSED = 'kidguard_web_ios_banner_dismissed';

export const preferencesService = {
  getTheme(): ThemePreference {
    try {
      const raw = localStorage.getItem(KEY_THEME);
      if (raw === 'light' || raw === 'dark' || raw === 'system') return raw;
    } catch {
      // Ignore storage access errors
    }
    return 'system';
  },

  setTheme(pref: ThemePreference): void {
    try {
      localStorage.setItem(KEY_THEME, pref);
    } catch {
      // Ignore
    }
    this.applyThemeToDocument(pref);
  },

  applyThemeToDocument(pref?: ThemePreference): void {
    if (typeof document === 'undefined') return;
    const target = pref ?? preferencesService.getTheme();
    const prefersDark =
      typeof window !== 'undefined' &&
      window.matchMedia?.('(prefers-color-scheme: dark)').matches;
    const isDark = target === 'dark' || (target === 'system' && prefersDark);
    document.documentElement.classList.toggle('dark', isDark);
  },

  getParentRole(): string {
    try {
      const val = localStorage.getItem(KEY_ROLE)?.trim();
      if (val) return val;
    } catch {
      // Ignore
    }
    return 'Bố/Mẹ';
  },

  setParentRole(role: string): string {
    const clean = role.trim() || 'Bố/Mẹ';
    try {
      localStorage.setItem(KEY_ROLE, clean);
    } catch {
      // Ignore
    }
    return clean;
  },

  isAppLockEnabled(): boolean {
    try {
      return (
        localStorage.getItem(KEY_APP_LOCK_ENABLED) === '1' &&
        Boolean(localStorage.getItem(KEY_APP_LOCK_PIN_HASH))
      );
    } catch {
      return false;
    }
  },

  getAppLockPinHash(): string {
    try {
      return localStorage.getItem(KEY_APP_LOCK_PIN_HASH) || '';
    } catch {
      return '';
    }
  },

  async setAppLockPin(pin4Digits: string): Promise<void> {
    const trimmed = pin4Digits.trim();
    if (!/^\d{4}$/.test(trimmed)) {
      throw new Error('Mã PIN khóa Web App phải gồm đúng 4 chữ số.');
    }
    const hash = await sha256Hex(trimmed);
    localStorage.setItem(KEY_APP_LOCK_PIN_HASH, hash);
    localStorage.setItem(KEY_APP_LOCK_ENABLED, '1');
  },

  disableAppLock(): void {
    try {
      localStorage.setItem(KEY_APP_LOCK_ENABLED, '0');
    } catch {
      // Ignore
    }
  },

  enableAppLockIfConfigured(): boolean {
    if (!this.getAppLockPinHash()) return false;
    localStorage.setItem(KEY_APP_LOCK_ENABLED, '1');
    return true;
  },

  async verifyAppLockPin(pin: string): Promise<boolean> {
    const saved = this.getAppLockPinHash();
    if (!saved) return true;
    const hash = await sha256Hex(pin.trim());
    return hash === saved;
  },

  isIosBannerDismissed(): boolean {
    try {
      return localStorage.getItem(KEY_IOS_BANNER_DISMISSED) === '1';
    } catch {
      return false;
    }
  },

  dismissIosBanner(): void {
    try {
      localStorage.setItem(KEY_IOS_BANNER_DISMISSED, '1');
    } catch {
      // Ignore
    }
  },
};
