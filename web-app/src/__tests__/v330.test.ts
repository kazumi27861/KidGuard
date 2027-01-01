import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import { FirestorePathProvider } from '../services/firestorePathProvider';
import { parseRouteFromSearch } from '../utils/routeParser';

describe('KidGuard v3.3.0 Web PWA parity, responsive layout, SW safety, and durable history paths', () => {
  it('resolves durable dailyStats paths for self_hosted and cloud_shared modes', () => {
    const provider = new FirestorePathProvider();
    provider.configure('self_hosted', null);
    expect(provider.deviceDailyStatsCollectionPath('pc_1')).toBe('devices/pc_1/dailyStats');
    expect(provider.deviceDailyStatDocPath('pc_1', '2026-12-30')).toBe(
      'devices/pc_1/dailyStats/2026-12-30',
    );

    provider.configure('cloud_shared', 'fam_xyz');
    expect(provider.deviceDailyStatsCollectionPath('pc_1')).toBe(
      'families/fam_xyz/devices/pc_1/dailyStats',
    );
    expect(provider.deviceDailyStatDocPath('pc_1', '2026-12-30')).toBe(
      'families/fam_xyz/devices/pc_1/dailyStats/2026-12-30',
    );
  });

  it('preserves legacy Web routes (?tab=logs, ?tab=rules, ?deviceId=...)', () => {
    const logsRoute = parseRouteFromSearch('?tab=logs&filter=security&device=PC-CON');
    expect(logsRoute.tab).toBe('logs');
    expect(logsRoute.category).toBe('securityAlert');
    expect(logsRoute.deviceName).toBe('PC-CON');

    const rulesRoute = parseRouteFromSearch('?tab=rules');
    expect(rulesRoute.tab).toBe('rules');

    const detailRoute = parseRouteFromSearch('?tab=devices&deviceId=pc_123');
    expect(detailRoute.tab).toBe('devices');
    expect(detailRoute.deviceId).toBe('pc_123');
  });

  it('KG-330-26: Service Worker update preserves Firebase Auth/IndexedDB and avoids unconditional skipWaiting', () => {
    const sw = readFileSync(resolve(process.cwd(), 'public/firebase-messaging-sw.js'), 'utf8');
    // Must NOT unconditionally call self.skipWaiting() inside install listener (prevents reload loops & form loss)
    const installMatch = sw.match(/addEventListener\('install'[\s\S]*?\}\);/);
    expect(installMatch).not.toBeNull();
    expect(installMatch![0]).not.toContain('self.skipWaiting()');
    // Must support explicit user-confirmed skipWaiting AND sign-out cleanup
    expect(sw).toContain('KIDGUARD_SW_SKIP_WAITING');
    expect(sw).toContain('KIDGUARD_CLEAR_SW_SENSITIVE_STATE');
    // Must only delete stale kidguard-static-* caches, never firebaseLocalStorageDb or IndexedDB
    expect(sw).toContain("k.startsWith('kidguard-static-') && k !== 'kidguard-static-v3.3.0'");
  });

  it('KG-330-27: RulesScreen uses compact One UI rows without bulky 7-tile grid or Rev # header', () => {
    const rulesSrc = readFileSync(resolve(process.cwd(), 'src/screens/RulesScreen.tsx'), 'utf8');
    expect(rulesSrc).not.toContain('grid-cols-2');
    expect(rulesSrc).not.toContain('Chặn nhanh theo Dịch vụ (1 chạm)');
    expect(rulesSrc).not.toContain('Rev #');
    expect(rulesSrc).toContain('Chế độ bảo vệ');
    expect(rulesSrc).toContain('Nội dung độc hại');
    expect(rulesSrc).toContain('Mạng xã hội');
    expect(rulesSrc).toContain('Trợ lý AI');
  });

  it('UI-01..UI-10: SettingsScreen uses fixed 4-tab bar (Tài khoản, Bảo mật, Dữ liệu, Hệ thống) and Bố/Mẹ/Ông/Bà role picker', () => {
    const settingsSrc = readFileSync(resolve(process.cwd(), 'src/screens/SettingsScreen.tsx'), 'utf8');
    const compactSrc = readFileSync(resolve(process.cwd(), 'src/components/CompactSettings.tsx'), 'utf8');
    expect(settingsSrc).toContain('AdaptiveFourTabBar');
    expect(settingsSrc).toContain("label: 'Dữ liệu'");
    expect(settingsSrc).not.toContain("label: 'Hạn mức & Sao lưu'");
    expect(settingsSrc).toContain("value: 'Ông'");
    expect(settingsSrc).toContain("value: 'Bà'");
    expect(compactSrc).toContain('grid-cols-[repeat(auto-fit,minmax(min(100%,4.6rem),1fr))]');
  });

  it('KG-330-31: FirestorePathProvider isolates families cleanly on account switch without cross-tenant leakage', () => {
    const provider = new FirestorePathProvider();
    provider.configure('cloud_shared', 'family_A');
    expect(provider.globalConfigDocPath).toBe('families/family_A/config/global');
    provider.configure('cloud_shared', 'family_B');
    expect(provider.globalConfigDocPath).toBe('families/family_B/config/global');
    expect(provider.deviceDailyStatDocPath('pc_1', '2026-12-30')).toBe(
      'families/family_B/devices/pc_1/dailyStats/2026-12-30',
    );
  });
});
