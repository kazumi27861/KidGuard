import type { MainTab } from '../components/BottomNav';
import type { BlockedCategoryFilter } from '../types/models';

export interface ParsedAppRoute {
  tab: MainTab;
  deviceId: string | null;
  category?: BlockedCategoryFilter;
  deviceName?: string | null;
}

export function parseRouteFromSearch(search: string): ParsedAppRoute {
  const params = new URLSearchParams(search || '');
  const rawTab = (params.get('tab') || '').trim().toLowerCase();
  const rawFilter = (params.get('filter') || '').trim().toLowerCase();
  const rawDevice = (params.get('device') || '').trim();
  const rawDeviceId = (params.get('deviceId') || '').trim();

  let tab: MainTab = 'devices';
  if (rawTab === 'logs' || rawTab === 'rules' || rawTab === 'settings' || rawTab === 'devices') {
    tab = rawTab;
  }

  let category: BlockedCategoryFilter | undefined;
  if (rawFilter === 'security' || rawFilter === 'securityalert') {
    category = 'securityAlert';
  } else if (
    rawFilter === 'adult' ||
    rawFilter === 'gambling' ||
    rawFilter === 'phishing' ||
    rawFilter === 'all'
  ) {
    category = rawFilter;
  }

  return {
    tab,
    deviceId: rawDeviceId || null,
    category,
    deviceName: rawDevice || undefined,
  };
}
