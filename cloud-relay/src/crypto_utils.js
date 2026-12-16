/**
 * Pure Web Crypto (`crypto.subtle`) utilities for KidGuard v3.0.0 FCM Relay.
 * Zero npm dependencies; compatible with Cloudflare Workers and Node.js >= 20.
 */

export const GOOGLE_OAUTH_TOKEN_URI = 'https://oauth2.googleapis.com/token';
export const GOOGLE_OAUTH_SCOPE =
  'https://www.googleapis.com/auth/firebase.messaging https://www.googleapis.com/auth/datastore';

/** Cache OAuth2 access tokens for ~50 minutes (Google tokens expire at 60 minutes). */
export const TOKEN_CACHE_TTL_MS = 50 * 60 * 1000;
const TOKEN_SAFETY_BUFFER_SEC = 600;
const MAX_TOKEN_CACHE_ENTRIES = 16;

const textEncoder = new TextEncoder();

/** @type {Map<string, { accessToken: string, expiresAtMs: number }>} */
const tokenCache = new Map();

/** @type {Map<string, Promise<string>>} */
const inFlightTokenRequests = new Map();

/**
 * Encodes a string, Uint8Array, or ArrayBuffer into unpadded base64url.
 * @param {string | Uint8Array | ArrayBuffer} input
 * @returns {string}
 */
export function base64UrlEncode(input) {
  let bytes;
  if (typeof input === 'string') {
    bytes = textEncoder.encode(input);
  } else if (input instanceof Uint8Array) {
    bytes = input;
  } else if (input instanceof ArrayBuffer) {
    bytes = new Uint8Array(input);
  } else {
    throw new TypeError('base64UrlEncode expects a string, Uint8Array, or ArrayBuffer.');
  }

  let binary = '';
  const chunkSize = 0x8000;
  for (let i = 0; i < bytes.length; i += chunkSize) {
    binary += String.fromCharCode(...bytes.subarray(i, i + chunkSize));
  }

  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '');
}

/**
 * Serializes a JSON value and encodes it as unpadded base64url.
 * @param {unknown} value
 * @returns {string}
 */
export function base64UrlEncodeJson(value) {
  return base64UrlEncode(JSON.stringify(value));
}

/**
 * Converts a PKCS#8 PEM private key string into a DER ArrayBuffer.
 * @param {string} pem
 * @returns {ArrayBuffer}
 */
export function pemToArrayBuffer(pem) {
  if (typeof pem !== 'string' || !pem.trim()) {
    throw new Error('Private key PEM must be a non-empty string.');
  }

  const normalized = pem.replace(/\\n/g, '\n').trim();
  const beginMarker = '-----BEGIN PRIVATE KEY-----';
  const endMarker = '-----END PRIVATE KEY-----';

  const beginIdx = normalized.indexOf(beginMarker);
  const endIdx = normalized.indexOf(endMarker);
  if (beginIdx === -1 || endIdx === -1 || endIdx <= beginIdx) {
    throw new Error('Private key must be a valid PKCS#8 PEM block.');
  }

  const base64Body = normalized
    .slice(beginIdx + beginMarker.length, endIdx)
    .replace(/\s+/g, '');

  if (!base64Body) {
    throw new Error('Private key PEM body is empty.');
  }

  const binary = atob(base64Body);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return bytes.buffer;
}

/**
 * Imports a PKCS#8 PEM RSA private key for RSASSA-PKCS1-v1_5 SHA-256 signing.
 * @param {string} pem
 * @returns {Promise<CryptoKey>}
 */
export async function importPrivateKey(pem) {
  const derBuffer = pemToArrayBuffer(pem);
  return crypto.subtle.importKey(
    'pkcs8',
    derBuffer,
    {
      name: 'RSASSA-PKCS1-v1_5',
      hash: 'SHA-256',
    },
    false,
    ['sign']
  );
}

/**
 * Parses and validates the FIREBASE_SERVICE_ACCOUNT_JSON secret.
 * @param {string | Record<string, unknown>} raw
 * @returns {{ project_id: string, client_email: string, private_key: string, token_uri: string }}
 */
export function parseServiceAccountJson(raw) {
  let parsed;
  if (typeof raw === 'string') {
    if (!raw.trim()) {
      throw new Error('FIREBASE_SERVICE_ACCOUNT_JSON is empty.');
    }
    try {
      parsed = JSON.parse(raw);
    } catch {
      throw new Error('FIREBASE_SERVICE_ACCOUNT_JSON is not valid JSON.');
    }
  } else if (raw && typeof raw === 'object' && !Array.isArray(raw)) {
    parsed = raw;
  } else {
    throw new Error('FIREBASE_SERVICE_ACCOUNT_JSON must be a JSON string or object.');
  }

  const projectId = typeof parsed.project_id === 'string' ? parsed.project_id.trim() : '';
  const clientEmail = typeof parsed.client_email === 'string' ? parsed.client_email.trim() : '';
  const privateKey = typeof parsed.private_key === 'string' ? parsed.private_key : '';
  const rawTokenUri =
    typeof parsed.token_uri === 'string' && parsed.token_uri.trim()
      ? parsed.token_uri.trim()
      : GOOGLE_OAUTH_TOKEN_URI;

  if (!projectId || !clientEmail || !privateKey.trim()) {
    throw new Error(
      'Service account JSON must contain non-empty project_id, client_email, and private_key.'
    );
  }

  if (!rawTokenUri.startsWith('https://')) {
    throw new Error('Service account token_uri must use HTTPS.');
  }

  return {
    project_id: projectId,
    client_email: clientEmail,
    private_key: privateKey,
    token_uri: rawTokenUri,
  };
}

/**
 * Creates and signs a Google OAuth2 RS256 JWT assertion using Web Crypto.
 * @param {object} params
 * @param {string} params.clientEmail
 * @param {string | CryptoKey} params.privateKey
 * @param {string} [params.scope]
 * @param {string} [params.tokenUri]
 * @param {number} [params.nowSeconds]
 * @returns {Promise<string>}
 */
export async function createSignedJwt({
  clientEmail,
  privateKey,
  scope = GOOGLE_OAUTH_SCOPE,
  tokenUri = GOOGLE_OAUTH_TOKEN_URI,
  nowSeconds,
}) {
  if (typeof clientEmail !== 'string' || !clientEmail.trim()) {
    throw new Error('clientEmail must be a non-empty string.');
  }

  const iat = Number.isFinite(nowSeconds) ? Math.floor(nowSeconds) : Math.floor(Date.now() / 1000);
  const exp = iat + 3600;

  const header = { alg: 'RS256', typ: 'JWT' };
  const payload = {
    iss: clientEmail.trim(),
    scope,
    aud: tokenUri,
    iat,
    exp,
  };

  const signingInput = `${base64UrlEncodeJson(header)}.${base64UrlEncodeJson(payload)}`;
  const cryptoKey =
    typeof privateKey === 'string' ? await importPrivateKey(privateKey) : privateKey;

  const signature = await crypto.subtle.sign(
    'RSASSA-PKCS1-v1_5',
    cryptoKey,
    textEncoder.encode(signingInput)
  );

  return `${signingInput}.${base64UrlEncode(signature)}`;
}

/**
 * Computes how long an OAuth2 access token should remain cached in the isolate.
 * @param {unknown} expiresIn
 * @returns {number}
 */
function computeCacheTtlMs(expiresIn) {
  const expiresInSec = Number(expiresIn);
  if (!Number.isFinite(expiresInSec) || expiresInSec <= 0) {
    return TOKEN_CACHE_TTL_MS;
  }
  if (expiresInSec > TOKEN_SAFETY_BUFFER_SEC) {
    return Math.min(TOKEN_CACHE_TTL_MS, (expiresInSec - TOKEN_SAFETY_BUFFER_SEC) * 1000);
  }
  return Math.max(0, (expiresInSec - 30) * 1000);
}

/**
 * Exchanges a service account JWT for a Google OAuth2 access token with isolate-level caching.
 * @param {string | Record<string, unknown>} serviceAccountInput
 * @param {object} [options]
 * @param {string} [options.scope]
 * @param {typeof fetch} [options.fetchImpl]
 * @param {() => number} [options.nowMs]
 * @param {boolean} [options.forceRefresh]
 * @returns {Promise<{ accessToken: string, projectId: string, cached: boolean }>}
 */
export async function getGoogleAccessToken(serviceAccountInput, options = {}) {
  const {
    scope = GOOGLE_OAUTH_SCOPE,
    fetchImpl = globalThis.fetch,
    nowMs = () => Date.now(),
    forceRefresh = false,
  } = options;

  if (typeof fetchImpl !== 'function') {
    throw new Error('fetch implementation is required to exchange OAuth2 token.');
  }

  const serviceAccount = parseServiceAccountJson(serviceAccountInput);
  const cacheKey = `${serviceAccount.project_id}::${serviceAccount.client_email}::${scope}`;
  const currentNowMs = nowMs();

  if (!forceRefresh) {
    const cached = tokenCache.get(cacheKey);
    if (cached && cached.expiresAtMs > currentNowMs) {
      return {
        accessToken: cached.accessToken,
        projectId: serviceAccount.project_id,
        cached: true,
      };
    }

    const inFlight = inFlightTokenRequests.get(cacheKey);
    if (inFlight) {
      const accessToken = await inFlight;
      return {
        accessToken,
        projectId: serviceAccount.project_id,
        cached: true,
      };
    }
  }

  const exchangePromise = (async () => {
    const assertion = await createSignedJwt({
      clientEmail: serviceAccount.client_email,
      privateKey: serviceAccount.private_key,
      scope,
      tokenUri: serviceAccount.token_uri,
      nowSeconds: Math.floor(currentNowMs / 1000),
    });

    const body = new URLSearchParams({
      grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer',
      assertion,
    }).toString();

    const response = await fetchImpl(serviceAccount.token_uri, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/x-www-form-urlencoded',
      },
      body,
    });

    if (!response.ok) {
      const errorText = await response.text().catch(() => '');
      throw new Error(
        `Google OAuth2 token exchange failed (${response.status}): ${errorText.slice(0, 250)}`
      );
    }

    const data = await response.json();
    const accessToken = typeof data?.access_token === 'string' ? data.access_token.trim() : '';
    if (!accessToken) {
      throw new Error('Google OAuth2 token response omitted access_token.');
    }

    const ttlMs = computeCacheTtlMs(data?.expires_in);
    if (ttlMs > 0) {
      if (tokenCache.size >= MAX_TOKEN_CACHE_ENTRIES && !tokenCache.has(cacheKey)) {
        const oldestKey = tokenCache.keys().next().value;
        if (oldestKey !== undefined) {
          tokenCache.delete(oldestKey);
        }
      }
      tokenCache.set(cacheKey, {
        accessToken,
        expiresAtMs: currentNowMs + ttlMs,
      });
    }

    return accessToken;
  })();

  if (!forceRefresh) {
    inFlightTokenRequests.set(cacheKey, exchangePromise);
  }

  try {
    const accessToken = await exchangePromise;
    return {
      accessToken,
      projectId: serviceAccount.project_id,
      cached: false,
    };
  } finally {
    if (inFlightTokenRequests.get(cacheKey) === exchangePromise) {
      inFlightTokenRequests.delete(cacheKey);
    }
  }
}

/**
 * Clears the isolate-level OAuth2 token cache (primarily for unit tests).
 */
export function clearTokenCache() {
  tokenCache.clear();
  inFlightTokenRequests.clear();
}
