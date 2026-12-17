import type { SavedFirebaseConfig } from '../types/models';

const FORBIDDEN_FIELDS = [
  'private_key',
  'private_key_id',
  'client_email',
  'privateKey',
  'serviceAccount',
];

/**
 * Parses:
 *  1. Compact PC QR JSON (`{ kg_qr: 1, k, a, s, p }`)
 *  2. Full Android `google-services.json` (`project_info` + `com.kidguard.parent`)
 *  3. Firebase Web SDK config JSON (`{ apiKey, projectId, messagingSenderId, appId, authDomain?, storageBucket?, vapidKey? }`)
 * Strictly rejects service-account `firebase-admin.json` payloads containing private keys.
 */
export function parseFirebaseConfigInput(rawText: string): SavedFirebaseConfig {
  const trimmed = rawText.trim();
  if (!trimmed) {
    throw new Error('Vui lòng chọn tệp hoặc dán nội dung JSON cấu hình Firebase.');
  }

  let parsed: unknown;
  try {
    parsed = JSON.parse(trimmed);
  } catch {
    throw new Error('Nội dung không phải JSON hợp lệ.');
  }

  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
    throw new Error('Dữ liệu cấu hình phải là một đối tượng JSON.');
  }

  const obj = parsed as Record<string, unknown>;

  for (const forbidden of FORBIDDEN_FIELDS) {
    if (forbidden in obj) {
      throw new Error(
        'KHÔNG nạp hoặc quét tệp firebase-admin.json (chứa private_key) lên điện thoại! Chỉ dùng google-services.json, Web Config JSON hoặc mã QR từ PC.',
      );
    }
  }
  if (typeof obj.type === 'string' && obj.type.trim().toLowerCase() === 'service_account') {
    throw new Error(
      'KHÔNG nạp tệp service_account (firebase-admin.json) lên trình duyệt! Hãy dùng google-services.json hoặc mã QR.',
    );
  }

  // Format A: Compact QR from KidGuard PC (`kg_qr: 1`)
  if (obj.kg_qr === 1 || ('k' in obj && 'p' in obj && 's' in obj)) {
    const apiKey = String(obj.k || '').trim();
    const appId = String(obj.a || '').trim();
    const messagingSenderId = String(obj.s || '').trim();
    const projectId = String(obj.p || '').trim();
    if (!apiKey || !appId || !messagingSenderId || !projectId) {
      throw new Error('Mã QR thiếu trường Firebase bắt buộc (k, a, s, p).');
    }
    return {
      apiKey,
      appId,
      messagingSenderId,
      projectId,
      authDomain: `${projectId}.firebaseapp.com`,
      storageBucket: `${projectId}.firebasestorage.app`,
      connectionMode: 'self_hosted',
    };
  }

  // Format B: Android `google-services.json`
  if (obj.project_info && typeof obj.project_info === 'object' && Array.isArray(obj.client)) {
    const projectInfo = obj.project_info as Record<string, unknown>;
    const projectId = String(projectInfo.project_id || '').trim();
    const messagingSenderId = String(projectInfo.project_number || '').trim();
    const storageBucket = String(projectInfo.storage_bucket || '').trim();

    const clients = obj.client as Record<string, unknown>[];
    const pickedClient =
      clients.find((c) => {
        const clientInfo = c.client_info as Record<string, unknown> | undefined;
        const androidInfo = clientInfo?.android_client_info as Record<string, unknown> | undefined;
        return androidInfo?.package_name === 'com.kidguard.parent';
      }) ?? clients[0];

    if (!pickedClient) {
      throw new Error('Không tìm thấy cấu hình client nào trong tệp google-services.json.');
    }

    const clientInfo = (pickedClient.client_info as Record<string, unknown> | undefined) ?? {};
    const appId = String(clientInfo.mobilesdk_app_id || '').trim();
    const apiKeys = Array.isArray(pickedClient.api_key)
      ? (pickedClient.api_key as Record<string, unknown>[])
      : [];
    const apiKey = String(apiKeys[0]?.current_key || '').trim();

    if (!projectId || !messagingSenderId || !appId || !apiKey) {
      throw new Error('Tệp google-services.json thiếu apiKey, appId, project_id hoặc project_number.');
    }

    return {
      projectId,
      apiKey,
      appId,
      messagingSenderId,
      storageBucket: storageBucket || `${projectId}.firebasestorage.app`,
      authDomain: `${projectId}.firebaseapp.com`,
      connectionMode: 'self_hosted',
    };
  }

  // Format C: Flat Firebase Web / KidGuard config JSON
  const projectId = String(obj.projectId || '').trim();
  const apiKey = String(obj.apiKey || '').trim();
  const appId = String(obj.webAppId || obj.appId || '').trim();
  const messagingSenderId = String(obj.messagingSenderId || '').trim();
  const storageBucket = String(obj.storageBucket || '').trim();
  const authDomain = String(obj.authDomain || '').trim();
  const vapidKey = String(obj.vapidKey || '').trim();

  if (!projectId || !apiKey || !appId || !messagingSenderId) {
    throw new Error(
      'JSON cấu hình thiếu trường bắt buộc (projectId, apiKey, appId, messagingSenderId).',
    );
  }

  return {
    projectId,
    apiKey,
    appId,
    webAppId: String(obj.webAppId || '').trim() || undefined,
    messagingSenderId,
    storageBucket: storageBucket || `${projectId}.firebasestorage.app`,
    authDomain: authDomain || `${projectId}.firebaseapp.com`,
    vapidKey: vapidKey || undefined,
    connectionMode: 'self_hosted',
  };
}
