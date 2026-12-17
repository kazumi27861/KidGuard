export interface CloudDefaultsConfig {
  projectId: string;
  apiKey: string;
  appId: string;
  webAppId: string;
  messagingSenderId: string;
  storageBucket: string;
  authDomain: string;
  pushRelayUrl: string;
  vapidKey: string;
}

/**
 * Generated/updated by `apply-cloud-config.ps1` from `cloud-config.json`.
 * Contains strictly PUBLIC Firebase Web client identifiers (never any service-account private_key).
 */
export const CLOUD_DEFAULTS: CloudDefaultsConfig = {
  projectId: 'kidguard-cloud-31680',
  apiKey: 'AIzaSyDUU7CmNW2dYeF43jRasjyRfKMhcUoq_9Q',
  appId: '1:618904477836:android:0e81b40dbfb89981a25ba9',
  webAppId: '1:618904477836:web:b2176a182b7e7e42a25ba9',
  messagingSenderId: '618904477836',
  storageBucket: 'kidguard-cloud-31680.firebasestorage.app',
  authDomain: 'kidguard-cloud-31680.firebaseapp.com',
  pushRelayUrl: 'https://kidguard-fcm-relay.kidguard-fcm-relay.workers.dev',
  vapidKey: 'BKOCA_AePUzbMyfL_Toe58i6fW3eAYNlF2UFAGeGb_Agcr1UXJK155hRSS-85Sj0mzSdVQv3OAciC-pZ1EVQkL0',
};

export function hasRequiredCloudFields(cfg: {
  projectId: string;
  apiKey: string;
  appId: string;
  webAppId?: string;
  messagingSenderId: string;
}): boolean {
  const effectiveAppId = (cfg.webAppId || cfg.appId || '').trim();
  return (
    cfg.projectId.trim().length > 0 &&
    cfg.apiKey.trim().length > 0 &&
    effectiveAppId.length > 0 &&
    cfg.messagingSenderId.trim().length > 0
  );
}

export function isCloudDefaultsConfigured(): boolean {
  return hasRequiredCloudFields(CLOUD_DEFAULTS);
}

export function getEffectiveWebAppId(cfg: {
  webAppId?: string;
  appId: string;
}): string {
  return (cfg.webAppId || '').trim() || cfg.appId.trim();
}
