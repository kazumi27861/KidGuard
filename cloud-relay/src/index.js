import {
  getGoogleAccessToken,
  parseServiceAccountJson,
} from './crypto_utils.js';

export const SERVICE_NAME = 'kidguard-fcm-relay';
export const SERVICE_VERSION = '3.1.1';

export const MAX_TITLE_LENGTH = 160;
export const MAX_BODY_LENGTH = 500;
export const MAX_DATA_ENTRIES = 12;
export const MAX_DATA_KEY_LENGTH = 100;
export const MAX_DATA_VALUE_LENGTH = 300;
export const MAX_REQUEST_BYTES = 32 * 1024;
export const MAX_PARENT_FCM_TOKENS = 50;

export const RATE_LIMIT_MAX_REQUESTS = 60;
export const RATE_LIMIT_WINDOW_MS = 10 * 60 * 1000;
export const AGREEMENT_COOLDOWN_MS = 15 * 60 * 1000;
export const FCM_ANDROID_CHANNEL_ID = 'kidguard_alerts';
const FCM_SEND_CONCURRENCY = 6;

const BASE_SECURITY_HEADERS = {
  'Content-Type': 'application/json; charset=utf-8',
  'Cache-Control': 'no-store',
  'X-Content-Type-Options': 'nosniff',
};

/**
 * Typed HTTP error carrying a status code and optional extra response headers.
 */
export class HttpError extends Error {
  /**
   * @param {number} status
   * @param {string} message
   * @param {Record<string, string>} [headers]
   */
  constructor(status, message, headers = {}) {
    super(message);
    this.name = 'HttpError';
    this.status = status;
    this.headers = headers;
  }
}

/**
 * Builds a JSON Response with standard no-store and nosniff headers.
 * @param {unknown} payload
 * @param {number} [status]
 * @param {Record<string, string>} [extraHeaders]
 * @returns {Response}
 */
export function jsonResponse(payload, status = 200, extraHeaders = {}) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: {
      ...BASE_SECURITY_HEADERS,
      ...extraHeaders,
    },
  });
}

/**
 * Extracts a Bearer token from an Authorization header.
 * @param {Request | Headers | Record<string, string>} source
 * @returns {string | null}
 */
export function extractBearerToken(source) {
  let authHeader = null;
  if (source && typeof source.headers?.get === 'function') {
    authHeader = source.headers.get('Authorization');
  } else if (source && typeof source.get === 'function') {
    authHeader = source.get('Authorization');
  } else if (source && typeof source === 'object') {
    authHeader = source.Authorization ?? source.authorization ?? null;
  }

  if (typeof authHeader !== 'string') {
    return null;
  }

  const match = authHeader.trim().match(/^Bearer\s+([^\s]+)$/i);
  return match ? match[1] : null;
}

/**
 * Verifies a Firebase ID token via Firebase Identity Toolkit `accounts:lookup` and returns its UID.
 * @param {string} idToken
 * @param {string} firebaseWebApiKey
 * @param {typeof fetch} [fetchImpl]
 * @returns {Promise<string>}
 */
export async function verifyFirebaseIdToken(
  idToken,
  firebaseWebApiKey,
  fetchImpl = globalThis.fetch
) {
  if (typeof idToken !== 'string' || !idToken.trim()) {
    throw new HttpError(401, 'Unauthorized: missing Firebase ID token.');
  }

  if (typeof firebaseWebApiKey !== 'string' || !firebaseWebApiKey.trim()) {
    throw new HttpError(500, 'Server misconfigured: FIREBASE_WEB_API_KEY is missing.');
  }

  if (typeof fetchImpl !== 'function') {
    throw new HttpError(500, 'Fetch API is unavailable.');
  }

  const url = `https://identitytoolkit.googleapis.com/v1/accounts:lookup?key=${encodeURIComponent(
    firebaseWebApiKey.trim()
  )}`;

  let response;
  try {
    response = await fetchImpl(url, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ idToken: idToken.trim() }),
    });
  } catch {
    throw new HttpError(502, 'Firebase Auth verification request failed.');
  }

  if (!response.ok) {
    if (response.status >= 500) {
      throw new HttpError(502, 'Firebase Auth verification service temporarily unavailable.');
    }
    throw new HttpError(401, 'Unauthorized: invalid or expired Firebase ID token.');
  }

  let data;
  try {
    data = await response.json();
  } catch {
    throw new HttpError(502, 'Invalid response from Firebase Auth verification service.');
  }

  const user = Array.isArray(data?.users) ? data.users[0] : null;
  const uid = typeof user?.localId === 'string' ? user.localId.trim() : '';

  if (!uid || user?.disabled === true) {
    throw new HttpError(401, 'Unauthorized: invalid or disabled Firebase user.');
  }

  if (uid.includes('/') || uid.includes('\\') || uid.includes('..') || /\s/.test(uid)) {
    throw new HttpError(401, 'Unauthorized: invalid Firebase UID.');
  }

  return uid;
}

/**
 * Validates and normalizes the JSON payload for POST /send-push.
 * @param {unknown} rawPayload
 * @returns {{ title: string, body: string, data: Record<string, string> }}
 */
export function validatePushPayload(rawPayload) {
  if (!rawPayload || typeof rawPayload !== 'object' || Array.isArray(rawPayload)) {
    throw new HttpError(400, 'Request body must be a JSON object.');
  }

  const { title, body, data } = /** @type {Record<string, unknown>} */ (rawPayload);

  if (typeof title !== 'string' || title.trim().length === 0) {
    throw new HttpError(400, 'Field "title" must be a non-empty string.');
  }
  if (title.length > MAX_TITLE_LENGTH) {
    throw new HttpError(400, `Field "title" must be at most ${MAX_TITLE_LENGTH} characters.`);
  }

  if (typeof body !== 'string' || body.trim().length === 0) {
    throw new HttpError(400, 'Field "body" must be a non-empty string.');
  }
  if (body.length > MAX_BODY_LENGTH) {
    throw new HttpError(400, `Field "body" must be at most ${MAX_BODY_LENGTH} characters.`);
  }

  /** @type {Record<string, string>} */
  const normalizedData = Object.create(null);

  if (data !== undefined && data !== null) {
    if (typeof data !== 'object' || Array.isArray(data)) {
      throw new HttpError(400, 'Field "data" must be a flat string-to-string object.');
    }

    const entries = Object.entries(data);
    if (entries.length > MAX_DATA_ENTRIES) {
      throw new HttpError(
        400,
        `Field "data" must contain at most ${MAX_DATA_ENTRIES} entries.`
      );
    }

    for (const [key, value] of entries) {
      if (typeof key !== 'string' || key.trim().length === 0 || key.length > MAX_DATA_KEY_LENGTH) {
        throw new HttpError(
          400,
          `Each key in "data" must be a non-empty string up to ${MAX_DATA_KEY_LENGTH} characters.`
        );
      }
      if (key === '__proto__' || key === 'constructor' || key === 'prototype') {
        throw new HttpError(400, `Reserved key "${key}" is not allowed in "data".`);
      }
      if (typeof value !== 'string') {
        throw new HttpError(400, `Value for data["${key}"] must be a string.`);
      }
      if (value.length > MAX_DATA_VALUE_LENGTH) {
        throw new HttpError(
          400,
          `Value for data["${key}"] must be at most ${MAX_DATA_VALUE_LENGTH} characters.`
        );
      }
      normalizedData[key] = value;
    }
  }

  return {
    title: title.trim(),
    body: body.trim(),
    data: { ...normalizedData },
  };
}

/**
 * Parses a Request JSON body safely with a maximum byte/char size guard.
 * @param {Request} request
 * @returns {Promise<{ title: string, body: string, data: Record<string, string> }>}
 */
async function parseAndValidateRequestBody(request) {
  const contentLengthHeader = request.headers.get('Content-Length');
  if (contentLengthHeader) {
    const contentLength = Number(contentLengthHeader);
    if (Number.isFinite(contentLength) && contentLength > MAX_REQUEST_BYTES) {
      throw new HttpError(400, 'Request body exceeds maximum allowed size.');
    }
  }

  let rawText;
  try {
    rawText = await request.text();
  } catch {
    throw new HttpError(400, 'Unable to read request body.');
  }

  if (!rawText || !rawText.trim()) {
    throw new HttpError(400, 'Request body must not be empty.');
  }

  if (rawText.length > MAX_REQUEST_BYTES) {
    throw new HttpError(400, 'Request body exceeds maximum allowed size.');
  }

  let parsed;
  try {
    parsed = JSON.parse(rawText);
  } catch {
    throw new HttpError(400, 'Request body must be valid JSON.');
  }

  return validatePushPayload(parsed);
}

/**
 * Creates a sliding-window per-UID rate limiter with automatic stale-entry pruning.
 * @param {object} [options]
 * @param {number} [options.maxRequests]
 * @param {number} [options.windowMs]
 */
export function createRateLimiter({
  maxRequests = RATE_LIMIT_MAX_REQUESTS,
  windowMs = RATE_LIMIT_WINDOW_MS,
} = {}) {
  /** @type {Map<string, number[]>} */
  const buckets = new Map();
  let lastSweepMs = 0;

  /**
   * Prunes expired timestamps across all tracked UIDs and deletes empty buckets.
   * @param {number} [nowMs]
   * @returns {number} Remaining active UID bucket count.
   */
  function prune(nowMs = Date.now()) {
    const cutoff = nowMs - windowMs;
    for (const [uid, timestamps] of buckets.entries()) {
      const fresh = timestamps.filter((ts) => ts > cutoff);
      if (fresh.length === 0) {
        buckets.delete(uid);
      } else if (fresh.length !== timestamps.length) {
        buckets.set(uid, fresh);
      }
    }
    lastSweepMs = nowMs;
    return buckets.size;
  }

  /**
   * Records a request for `uid` if within quota, returning allowance metadata.
   * @param {string} uid
   * @param {number} [nowMs]
   * @returns {{ allowed: boolean, remaining: number, retryAfterSec: number, activeBuckets: number }}
   */
  function consume(uid, nowMs = Date.now()) {
    const sweepIntervalMs = Math.min(windowMs, 60_000);
    if (nowMs - lastSweepMs >= sweepIntervalMs || buckets.size > 500) {
      prune(nowMs);
    }

    const cutoff = nowMs - windowMs;
    const existing = buckets.get(uid) ?? [];
    const active = existing.filter((ts) => ts > cutoff);

    if (active.length >= maxRequests) {
      buckets.set(uid, active);
      const retryAfterSec = Math.max(1, Math.ceil((active[0] + windowMs - nowMs) / 1000));
      return {
        allowed: false,
        remaining: 0,
        retryAfterSec,
        activeBuckets: buckets.size,
      };
    }

    active.push(nowMs);
    buckets.set(uid, active);

    return {
      allowed: true,
      remaining: Math.max(0, maxRequests - active.length),
      retryAfterSec: 0,
      activeBuckets: buckets.size,
    };
  }

  return {
    consume,
    prune,
    size: () => buckets.size,
    clear: () => {
      buckets.clear();
      lastSweepMs = 0;
    },
  };
}

export const defaultRateLimiter = createRateLimiter();
export const defaultAgreementRateLimiter = createRateLimiter({
  maxRequests: 1,
  windowMs: AGREEMENT_COOLDOWN_MS,
});

/**
 * Checks whether a child Agreement Mode proposal is allowed under the 15-minute
 * server-side cooldown (Option B — independent of the Windows PC clock).
 * @param {string} key
 * @param {number} nowTimestampMs
 * @param {ReturnType<typeof createRateLimiter>} [limiter]
 */
export function checkAgreementCooldown(
  key,
  nowTimestampMs = Date.now(),
  limiter = defaultAgreementRateLimiter
) {
  return limiter.consume(String(key ?? '').trim(), nowTimestampMs);
}

/**
 * Builds the Firestore v1 REST URL for `families/{uid}/config/global`.
 * @param {string} projectId
 * @param {string} uid
 * @returns {string}
 */
export function buildGlobalConfigDocUrl(projectId, uid) {
  return `https://firestore.googleapis.com/v1/projects/${encodeURIComponent(
    projectId
  )}/databases/(default)/documents/families/${encodeURIComponent(uid)}/config/global`;
}

/**
 * Extracts unique non-empty `parentFcmTokens` strings from a Firestore v1 REST document.
 * @param {unknown} firestoreDoc
 * @returns {string[]}
 */
export function extractParentFcmTokens(firestoreDoc) {
  const values = /** @type {any} */ (firestoreDoc)?.fields?.parentFcmTokens?.arrayValue?.values;
  if (!Array.isArray(values)) {
    return [];
  }

  const seen = new Set();
  const tokens = [];
  for (const item of values) {
    const token = typeof item?.stringValue === 'string' ? item.stringValue.trim() : '';
    if (token && !seen.has(token)) {
      seen.add(token);
      tokens.push(token);
      if (tokens.length >= MAX_PARENT_FCM_TOKENS) {
        break;
      }
    }
  }
  return tokens;
}

/**
 * Reads `parentFcmTokens` strictly from `families/{uid}/config/global` via Firestore v1 REST.
 * @param {object} params
 * @param {string} params.projectId
 * @param {string} params.uid
 * @param {string} params.googleAccessToken
 * @param {typeof fetch} [params.fetchImpl]
 * @returns {Promise<string[]>}
 */
export async function readParentFcmTokens({
  projectId,
  uid,
  googleAccessToken,
  fetchImpl = globalThis.fetch,
}) {
  const url = buildGlobalConfigDocUrl(projectId, uid);
  let response;
  try {
    response = await fetchImpl(url, {
      method: 'GET',
      headers: {
        Authorization: `Bearer ${googleAccessToken}`,
      },
    });
  } catch {
    throw new HttpError(502, 'Firestore request failed while reading family config.');
  }

  if (response.status === 404) {
    return [];
  }

  if (!response.ok) {
    throw new HttpError(502, `Firestore read failed with status ${response.status}.`);
  }

  let doc;
  try {
    doc = await response.json();
  } catch {
    throw new HttpError(502, 'Invalid JSON returned by Firestore.');
  }

  return extractParentFcmTokens(doc);
}

/**
 * Updates `parentFcmTokens` on `families/{uid}/config/global` via Firestore v1 REST PATCH.
 * @param {object} params
 * @param {string} params.projectId
 * @param {string} params.uid
 * @param {string[]} params.remainingTokens
 * @param {string} params.googleAccessToken
 * @param {typeof fetch} [params.fetchImpl]
 * @returns {Promise<boolean>}
 */
export async function pruneParentFcmTokens({
  projectId,
  uid,
  remainingTokens,
  googleAccessToken,
  fetchImpl = globalThis.fetch,
}) {
  const url = `${buildGlobalConfigDocUrl(
    projectId,
    uid
  )}?updateMask.fieldPaths=parentFcmTokens`;

  const body = JSON.stringify({
    fields: {
      parentFcmTokens: {
        arrayValue: {
          values: remainingTokens.map((token) => ({ stringValue: token })),
        },
      },
    },
  });

  try {
    const response = await fetchImpl(url, {
      method: 'PATCH',
      headers: {
        Authorization: `Bearer ${googleAccessToken}`,
        'Content-Type': 'application/json',
      },
      body,
    });
    return response.ok;
  } catch {
    return false;
  }
}

/**
 * Validates and trims an optional HTTPS Web App URL for FCM webpush.fcm_options.link.
 * Returns empty string for empty or non-HTTPS/invalid URLs so FCM HTTP v1 never rejects.
 * @param {unknown} rawUrl
 * @returns {string}
 */
function sanitizeHttpsWebAppUrl(rawUrl) {
  if (typeof rawUrl !== 'string') {
    return '';
  }
  const trimmed = rawUrl.trim();
  if (!trimmed || !trimmed.toLowerCase().startsWith('https://')) {
    return '';
  }
  try {
    const parsed = new URL(trimmed);
    if (parsed.protocol !== 'https:' || !parsed.hostname) {
      return '';
    }
    return trimmed;
  } catch {
    return '';
  }
}

/**
 * Builds the Web Push deep-link target URL matching the PWA query routing (`?tab=...`).
 * Preserves the exact normalized `baseHttpsUrl` when no deep-link parameters apply.
 * @param {string} baseHttpsUrl
 * @param {Record<string, string>} data
 * @returns {string}
 */
function buildWebPushTargetLink(baseHttpsUrl, data) {
  if (!baseHttpsUrl) return '';
  const type = String(data?.type || '').trim().toUpperCase();
  const deviceName = String(data?.deviceName || '').trim();
  const deviceId = String(data?.deviceId || '').trim();

  if (type === 'BLOCKED_WEB' || type === 'TAMPER_ALERT') {
    const url = new URL('/', baseHttpsUrl);
    url.searchParams.set('tab', 'logs');
    if (type === 'TAMPER_ALERT') {
      url.searchParams.set('filter', 'security');
    }
    if (deviceName) {
      url.searchParams.set('device', deviceName);
    }
    return url.href;
  }

  if (type === 'TIME_LIMIT' || type === 'EXTRA_TIME_REQUEST' || type === 'WEEKLY_DIGEST') {
    const url = new URL('/', baseHttpsUrl);
    url.searchParams.set('tab', 'devices');
    if (deviceId) {
      url.searchParams.set('deviceId', deviceId);
    }
    return url.href;
  }

  return baseHttpsUrl;
}

/**
 * Builds an FCM HTTP v1 `messages:send` payload with high-priority Android and Web Push notification settings.
 * @param {object} params
 * @param {string} params.token
 * @param {string} params.title
 * @param {string} params.body
 * @param {Record<string, string>} [params.data]
 * @param {string} [params.webAppUrl]
 */
export function buildFcmMessage({ token, title, body, data = {}, webAppUrl = '' }) {
  const safeWebAppUrl = sanitizeHttpsWebAppUrl(webAppUrl);
  const targetLink = buildWebPushTargetLink(safeWebAppUrl, data);
  const webIconUrl = safeWebAppUrl
    ? new URL('/icons/icon-192.png', safeWebAppUrl).href
    : '/icons/icon-192.png';

  /** @type {Record<string, unknown>} */
  const message = {
    token,
    notification: {
      title,
      body,
    },
    android: {
      priority: 'HIGH',
      notification: {
        channel_id: FCM_ANDROID_CHANNEL_ID,
        sound: 'default',
      },
    },
    webpush: {
      headers: { Urgency: 'high' },
      notification: {
        title,
        body,
        icon: webIconUrl,
        badge: webIconUrl,
      },
      ...(targetLink ? { fcm_options: { link: targetLink } } : {}),
    },
  };

  if (data && Object.keys(data).length > 0) {
    message.data = data;
  }

  return { message };
}

/**
 * Extracts the FCM messaging error code (`UNREGISTERED`, `INVALID_ARGUMENT`, etc.) from an error payload.
 * @param {unknown} errorPayload
 * @param {number} httpStatus
 * @returns {string | null}
 */
export function extractFcmErrorCode(errorPayload, httpStatus = 0) {
  const err = /** @type {any} */ (errorPayload)?.error;
  if (Array.isArray(err?.details)) {
    for (const detail of err.details) {
      if (typeof detail?.errorCode === 'string' && detail.errorCode.trim()) {
        return detail.errorCode.trim();
      }
    }
  }

  if (typeof err?.errorCode === 'string' && err.errorCode.trim()) {
    return err.errorCode.trim();
  }

  if (typeof /** @type {any} */ (errorPayload)?.errorCode === 'string') {
    return /** @type {any} */ (errorPayload).errorCode.trim();
  }

  if (err?.status === 'UNREGISTERED') {
    return 'UNREGISTERED';
  }

  if (
    err?.status === 'INVALID_ARGUMENT' &&
    typeof err?.message === 'string' &&
    /registration token|\btoken\b/i.test(err.message)
  ) {
    return 'INVALID_ARGUMENT';
  }

  if (httpStatus === 404 && err?.status === 'NOT_FOUND') {
    return 'UNREGISTERED';
  }

  return null;
}

/**
 * Returns true if the FCM error code indicates a permanently dead/invalid device token.
 * @param {string | null} errorCode
 * @returns {boolean}
 */
export function isPrunableFcmErrorCode(errorCode) {
  return errorCode === 'UNREGISTERED' || errorCode === 'INVALID_ARGUMENT';
}

/**
 * Sends a notification to a single FCM token via FCM HTTP v1.
 * @param {object} params
 * @param {string} params.fcmSendUrl
 * @param {string} params.googleAccessToken
 * @param {string} params.token
 * @param {string} params.title
 * @param {string} params.body
 * @param {Record<string, string>} params.data
 * @param {string} [params.webAppUrl]
 * @param {typeof fetch} params.fetchImpl
 * @returns {Promise<{ ok: boolean, token: string, prunable: boolean }>}
 */
async function sendSingleFcmMessage({
  fcmSendUrl,
  googleAccessToken,
  token,
  title,
  body,
  data,
  webAppUrl = '',
  fetchImpl,
}) {
  let response;
  try {
    response = await fetchImpl(fcmSendUrl, {
      method: 'POST',
      headers: {
        Authorization: `Bearer ${googleAccessToken}`,
        'Content-Type': 'application/json',
      },
      body: JSON.stringify(buildFcmMessage({ token, title, body, data, webAppUrl })),
    });
  } catch {
    return { ok: false, token, prunable: false };
  }

  if (response.ok) {
    return { ok: true, token, prunable: false };
  }

  let errorPayload = null;
  try {
    errorPayload = await response.json();
  } catch {
    errorPayload = null;
  }

  const errorCode = extractFcmErrorCode(errorPayload, response.status);
  return {
    ok: false,
    token,
    prunable: isPrunableFcmErrorCode(errorCode),
  };
}

/**
 * Sends FCM HTTP v1 notifications to all `tokens` and prunes invalid/unregistered tokens.
 * @param {object} params
 * @param {string} params.projectId
 * @param {string} params.uid
 * @param {string[]} params.tokens
 * @param {string} params.title
 * @param {string} params.body
 * @param {Record<string, string>} params.data
 * @param {string} [params.webAppUrl]
 * @param {string} params.googleAccessToken
 * @param {typeof fetch} [params.fetchImpl]
 * @returns {Promise<{ ok: true, sent: number, failed: number, pruned: number }>}
 */
export async function sendFcmMessages({
  projectId,
  uid,
  tokens,
  title,
  body,
  data,
  webAppUrl = '',
  googleAccessToken,
  fetchImpl = globalThis.fetch,
}) {
  if (!Array.isArray(tokens) || tokens.length === 0) {
    return { ok: true, sent: 0, failed: 0, pruned: 0 };
  }

  const fcmSendUrl = `https://fcm.googleapis.com/v1/projects/${encodeURIComponent(
    projectId
  )}/messages:send`;

  let sent = 0;
  let failed = 0;
  const invalidTokens = new Set();

  for (let i = 0; i < tokens.length; i += FCM_SEND_CONCURRENCY) {
    const chunk = tokens.slice(i, i + FCM_SEND_CONCURRENCY);
    const results = await Promise.all(
      chunk.map((token) =>
        sendSingleFcmMessage({
          fcmSendUrl,
          googleAccessToken,
          token,
          title,
          body,
          data,
          webAppUrl,
          fetchImpl,
        })
      )
    );

    for (const result of results) {
      if (result.ok) {
        sent += 1;
      } else {
        failed += 1;
        if (result.prunable) {
          invalidTokens.add(result.token);
        }
      }
    }
  }

  let pruned = 0;
  if (invalidTokens.size > 0) {
    const remainingTokens = tokens.filter((token) => !invalidTokens.has(token));
    const patched = await pruneParentFcmTokens({
      projectId,
      uid,
      remainingTokens,
      googleAccessToken,
      fetchImpl,
    });
    if (patched) {
      pruned = invalidTokens.size;
    } else {
      console.warn(`Failed to prune ${invalidTokens.size} invalid FCM token(s) for family ${uid}.`);
    }
  }

  return { ok: true, sent, failed, pruned };
}

/**
 * Handles `POST /send-push`.
 * @param {Request} request
 * @param {Record<string, any>} env
 * @param {object} [deps]
 * @returns {Promise<Response>}
 */
async function handleSendPush(request, env, deps = {}) {
  const fetchImpl = deps.fetchImpl ?? globalThis.fetch;
  const rateLimiter = deps.rateLimiter ?? defaultRateLimiter;
  const nowMs = deps.nowMs ?? (() => Date.now());

  const idToken = extractBearerToken(request);
  if (!idToken) {
    throw new HttpError(401, 'Unauthorized: missing or malformed Authorization Bearer token.');
  }

  const uid = await verifyFirebaseIdToken(idToken, env?.FIREBASE_WEB_API_KEY, fetchImpl);
  const payload = await parseAndValidateRequestBody(request);

  const rateResult = rateLimiter.consume(uid, nowMs());
  if (!rateResult.allowed) {
    throw new HttpError(
      429,
      'Too many push requests. Maximum 60 requests per 10 minutes per family.',
      { 'Retry-After': String(rateResult.retryAfterSec) }
    );
  }

  let serviceAccount;
  try {
    serviceAccount = parseServiceAccountJson(env?.FIREBASE_SERVICE_ACCOUNT_JSON);
  } catch {
    throw new HttpError(
      500,
      'Server misconfigured: invalid or missing FIREBASE_SERVICE_ACCOUNT_JSON.'
    );
  }

  let accessToken;
  try {
    const tokenResult = await getGoogleAccessToken(serviceAccount, {
      fetchImpl,
      nowMs,
    });
    accessToken = tokenResult.accessToken;
  } catch {
    throw new HttpError(502, 'Failed to mint Google OAuth2 access token.');
  }

  const tokens = await readParentFcmTokens({
    projectId: serviceAccount.project_id,
    uid,
    googleAccessToken: accessToken,
    fetchImpl,
  });

  if (tokens.length === 0) {
    return jsonResponse({ ok: true, sent: 0, failed: 0, pruned: 0 }, 200);
  }

  const summary = await sendFcmMessages({
    projectId: serviceAccount.project_id,
    uid,
    tokens,
    title: payload.title,
    body: payload.body,
    data: payload.data,
    webAppUrl: typeof env?.WEB_APP_URL === 'string' ? env.WEB_APP_URL.trim() : '',
    googleAccessToken: accessToken,
    fetchImpl,
  });

  return jsonResponse(summary, 200);
}

/**
 * Main HTTP router for the KidGuard FCM Relay Worker.
 * @param {Request} request
 * @param {Record<string, any>} [env]
 * @param {object} [deps]
 * @returns {Promise<Response>}
 */
export async function handleRequest(request, env = {}, deps = {}) {
  try {
    const url = new URL(request.url);
    const pathname = url.pathname;
    const method = request.method.toUpperCase();

    if (pathname === '/health') {
      if (method !== 'GET') {
        return jsonResponse(
          { ok: false, error: 'Method not allowed.' },
          405,
          { Allow: 'GET' }
        );
      }
      return jsonResponse(
        { ok: true, service: SERVICE_NAME, version: SERVICE_VERSION },
        200
      );
    }

    if (pathname === '/send-push') {
      if (method !== 'POST') {
        return jsonResponse(
          { ok: false, error: 'Method not allowed.' },
          405,
          { Allow: 'POST' }
        );
      }
      return await handleSendPush(request, env, deps);
    }

    return jsonResponse({ ok: false, error: 'Not found.' }, 404);
  } catch (err) {
    if (err instanceof HttpError) {
      return jsonResponse({ ok: false, error: err.message }, err.status, err.headers);
    }
    return jsonResponse({ ok: false, error: 'Internal server error.' }, 500);
  }
}

export default {
  /**
   * Cloudflare Workers Fetch Handler entrypoint.
   * @param {Request} request
   * @param {Record<string, any>} env
   * @returns {Promise<Response>}
   */
  async fetch(request, env) {
    return handleRequest(request, env);
  },
};
