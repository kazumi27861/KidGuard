import test, { beforeEach } from 'node:test';
import assert from 'node:assert/strict';

import worker, {
  FCM_ANDROID_CHANNEL_ID,
  RATE_LIMIT_MAX_REQUESTS,
  RATE_LIMIT_WINDOW_MS,
  buildFcmMessage,
  createRateLimiter,
  defaultRateLimiter,
  handleRequest,
} from '../src/index.js';
import {
  TOKEN_CACHE_TTL_MS,
  base64UrlEncode,
  clearTokenCache,
  createSignedJwt,
  getGoogleAccessToken,
  importPrivateKey,
} from '../src/crypto_utils.js';

const textEncoder = new TextEncoder();
const textDecoder = new TextDecoder();

/**
 * Generates an ephemeral RSA-2048 keypair and formats the private key as PKCS#8 PEM.
 */
async function generateEphemeralRsaPem() {
  const keyPair = await crypto.subtle.generateKey(
    {
      name: 'RSASSA-PKCS1-v1_5',
      modulusLength: 2048,
      publicExponent: new Uint8Array([1, 0, 1]),
      hash: 'SHA-256',
    },
    true,
    ['sign', 'verify']
  );

  const pkcs8 = await crypto.subtle.exportKey('pkcs8', keyPair.privateKey);
  const bytes = new Uint8Array(pkcs8);
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  const b64 = btoa(binary);
  const lines = b64.match(/.{1,64}/g)?.join('\n') ?? b64;
  const pem = `-----BEGIN PRIVATE KEY-----\n${lines}\n-----END PRIVATE KEY-----\n`;

  return {
    pem,
    publicKey: keyPair.publicKey,
    privateKey: keyPair.privateKey,
  };
}

function base64UrlToUint8Array(str) {
  const padded = str.replace(/-/g, '+').replace(/_/g, '/') + '==='.slice((str.length + 3) % 4);
  const binary = atob(padded);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return bytes;
}

function jsonHttpResponse(payload, status = 200) {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function buildTestEnv(pem, overrides = {}) {
  return {
    FIREBASE_WEB_API_KEY: 'test-web-api-key',
    FIREBASE_SERVICE_ACCOUNT_JSON: JSON.stringify({
      project_id: 'kidguard-test-proj',
      client_email: 'relay@kidguard-test-proj.iam.gserviceaccount.com',
      private_key: pem,
      token_uri: 'https://oauth2.googleapis.com/token',
    }),
    ...overrides,
  };
}

let cachedRsaFixture;
async function getRsaFixture() {
  if (!cachedRsaFixture) {
    cachedRsaFixture = await generateEphemeralRsaPem();
  }
  return cachedRsaFixture;
}

beforeEach(() => {
  clearTokenCache();
  defaultRateLimiter.clear();
});

test('GET /health returns 200 service status JSON and security headers', async () => {
  const req = new Request('https://relay.example.com/health', { method: 'GET' });
  const res = await worker.fetch(req, {});

  assert.equal(res.status, 200);
  assert.equal(res.headers.get('Cache-Control'), 'no-store');
  assert.equal(res.headers.get('X-Content-Type-Options'), 'nosniff');

  const body = await res.json();
  assert.deepEqual(body, {
    ok: true,
    service: 'kidguard-fcm-relay',
    version: '3.2.0',
  });
});

test('Routing returns 405 for wrong method and 404 for unknown path', async () => {
  const wrongHealth = await worker.fetch(
    new Request('https://relay.example.com/health', { method: 'POST' }),
    {}
  );
  assert.equal(wrongHealth.status, 405);
  assert.equal(wrongHealth.headers.get('Allow'), 'GET');

  const wrongPush = await worker.fetch(
    new Request('https://relay.example.com/send-push', { method: 'GET' }),
    {}
  );
  assert.equal(wrongPush.status, 405);
  assert.equal(wrongPush.headers.get('Allow'), 'POST');

  const notFound = await worker.fetch(
    new Request('https://relay.example.com/does-not-exist', { method: 'GET' }),
    {}
  );
  assert.equal(notFound.status, 404);
});

test('Web Crypto signs valid RS256 Google OAuth2 JWT with ephemeral RSA keypair', async () => {
  const { pem, publicKey } = await getRsaFixture();
  const escapedPem = pem.replace(/\n/g, '\\n');
  const importedKey = await importPrivateKey(escapedPem);

  const nowSeconds = 1_760_000_000;
  const jwt = await createSignedJwt({
    clientEmail: 'relay@kidguard-test-proj.iam.gserviceaccount.com',
    privateKey: importedKey,
    nowSeconds,
  });

  const parts = jwt.split('.');
  assert.equal(parts.length, 3);

  const [headerB64, payloadB64, signatureB64] = parts;
  const header = JSON.parse(textDecoder.decode(base64UrlToUint8Array(headerB64)));
  const payload = JSON.parse(textDecoder.decode(base64UrlToUint8Array(payloadB64)));

  assert.deepEqual(header, { alg: 'RS256', typ: 'JWT' });
  assert.equal(payload.iss, 'relay@kidguard-test-proj.iam.gserviceaccount.com');
  assert.equal(payload.aud, 'https://oauth2.googleapis.com/token');
  assert.match(payload.scope, /firebase\.messaging/);
  assert.match(payload.scope, /datastore/);
  assert.equal(payload.iat, nowSeconds);
  assert.equal(payload.exp, nowSeconds + 3600);

  const verified = await crypto.subtle.verify(
    'RSASSA-PKCS1-v1_5',
    publicKey,
    base64UrlToUint8Array(signatureB64),
    textEncoder.encode(`${headerB64}.${payloadB64}`)
  );
  assert.equal(verified, true);
  assert.equal(base64UrlEncode('hello+world/=').includes('='), false);
});

test('getGoogleAccessToken caches token for ~50 minutes and refreshes after expiry', async () => {
  const { pem } = await getRsaFixture();
  const serviceAccount = {
    project_id: 'kidguard-test-proj',
    client_email: 'cache-test@kidguard-test-proj.iam.gserviceaccount.com',
    private_key: pem,
  };

  let currentNowMs = 1_760_000_000_000;
  let oauthCallCount = 0;

  const mockFetch = async (url, init) => {
    assert.equal(url, 'https://oauth2.googleapis.com/token');
    assert.equal(init.method, 'POST');
    oauthCallCount += 1;
    return jsonHttpResponse({
      access_token: `ya29.token-${oauthCallCount}`,
      expires_in: 3600,
      token_type: 'Bearer',
    });
  };

  const first = await getGoogleAccessToken(serviceAccount, {
    fetchImpl: mockFetch,
    nowMs: () => currentNowMs,
  });
  assert.equal(first.accessToken, 'ya29.token-1');
  assert.equal(first.cached, false);
  assert.equal(oauthCallCount, 1);

  currentNowMs += TOKEN_CACHE_TTL_MS - 60_000; // 49 minutes later
  const second = await getGoogleAccessToken(serviceAccount, {
    fetchImpl: mockFetch,
    nowMs: () => currentNowMs,
  });
  assert.equal(second.accessToken, 'ya29.token-1');
  assert.equal(second.cached, true);
  assert.equal(oauthCallCount, 1);

  currentNowMs += 120_000; // 51 minutes total -> expired cache
  const third = await getGoogleAccessToken(serviceAccount, {
    fetchImpl: mockFetch,
    nowMs: () => currentNowMs,
  });
  assert.equal(third.accessToken, 'ya29.token-2');
  assert.equal(third.cached, false);
  assert.equal(oauthCallCount, 2);
});

test('POST /send-push rejects missing or malformed Authorization with 401', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);

  const missingAuthRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      body: JSON.stringify({ title: 'Alert', body: 'Blocked domain' }),
    }),
    env
  );
  assert.equal(missingAuthRes.status, 401);

  const badSchemeRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: { Authorization: 'Basic abc123' },
      body: JSON.stringify({ title: 'Alert', body: 'Blocked domain' }),
    }),
    env
  );
  assert.equal(badSchemeRes.status, 401);
});

test('POST /send-push rejects invalid, expired, disabled, or unsafe Firebase tokens with 401', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);

  const invalidTokenRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: { Authorization: 'Bearer bad-id-token' },
      body: JSON.stringify({ title: 'Alert', body: 'Test' }),
    }),
    env,
    {
      fetchImpl: async () =>
        jsonHttpResponse({ error: { code: 400, message: 'INVALID_ID_TOKEN' } }, 400),
    }
  );
  assert.equal(invalidTokenRes.status, 401);

  const disabledUserRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: { Authorization: 'Bearer disabled-user-token' },
      body: JSON.stringify({ title: 'Alert', body: 'Test' }),
    }),
    env,
    {
      fetchImpl: async () =>
        jsonHttpResponse({ users: [{ localId: 'uid_disabled', disabled: true }] }, 200),
    }
  );
  assert.equal(disabledUserRes.status, 401);

  const pathInjectionUidRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: { Authorization: 'Bearer odd-uid-token' },
      body: JSON.stringify({ title: 'Alert', body: 'Test' }),
    }),
    env,
    {
      fetchImpl: async () =>
        jsonHttpResponse({ users: [{ localId: '../other_family' }] }, 200),
    }
  );
  assert.equal(pathInjectionUidRes.status, 401);
});

test('POST /send-push rejects invalid and oversized payloads with 400', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);

  const authOnlyFetch = async (url) => {
    if (new URL(String(url)).hostname === 'identitytoolkit.googleapis.com') {
      return jsonHttpResponse({ users: [{ localId: 'uid_payload_check' }] }, 200);
    }
    throw new Error(`Unexpected upstream fetch: ${url}`);
  };

  const invalidCases = [
    { name: 'not json', rawBody: '{broken-json' },
    { name: 'empty title', body: { title: '   ', body: 'valid body' } },
    { name: 'oversized title', body: { title: 'T'.repeat(161), body: 'valid body' } },
    { name: 'missing body', body: { title: 'Valid title' } },
    { name: 'oversized body', body: { title: 'Valid title', body: 'B'.repeat(501) } },
    { name: 'data as array', body: { title: 'Title', body: 'Body', data: ['a'] } },
    {
      name: 'too many data entries',
      body: {
        title: 'Title',
        body: 'Body',
        data: Object.fromEntries(Array.from({ length: 13 }, (_, i) => [`k${i}`, 'v'])),
      },
    },
    { name: 'non-string data value', body: { title: 'Title', body: 'Body', data: { count: 5 } } },
    {
      name: 'oversized data value',
      body: { title: 'Title', body: 'Body', data: { detail: 'x'.repeat(301) } },
    },
  ];

  for (const testCase of invalidCases) {
    const res = await handleRequest(
      new Request('https://relay.example.com/send-push', {
        method: 'POST',
        headers: {
          Authorization: 'Bearer valid-id-token',
          'Content-Type': 'application/json',
        },
        body: testCase.rawBody ?? JSON.stringify(testCase.body),
      }),
      env,
      { fetchImpl: authOnlyFetch }
    );
    assert.equal(res.status, 400, `Expected 400 for case: ${testCase.name}`);
  }
});

test('POST /send-push reads families/{uid}/config/global, sends FCM v1 HIGH priority, and prunes UNREGISTERED & INVALID_ARGUMENT tokens', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);

  const observedFcmPayloads = [];
  let observedFirestoreGetUrl = '';
  let observedFirestorePatch = null;

  const originalFetch = globalThis.fetch;
  globalThis.fetch = async (url, init = {}) => {
    const urlStr = String(url);

    if (urlStr.startsWith('https://identitytoolkit.googleapis.com/v1/accounts:lookup')) {
      assert.match(urlStr, /key=test-web-api-key/);
      const reqBody = JSON.parse(init.body);
      assert.equal(reqBody.idToken, 'firebase-id-token-123');
      return jsonHttpResponse({ users: [{ localId: 'uid_family_123' }] }, 200);
    }

    if (urlStr === 'https://oauth2.googleapis.com/token') {
      return jsonHttpResponse({ access_token: 'google-oauth-token-abc', expires_in: 3600 }, 200);
    }

    if (
      urlStr ===
        'https://firestore.googleapis.com/v1/projects/kidguard-test-proj/databases/(default)/documents/families/uid_family_123/config/global' &&
      init.method === 'GET'
    ) {
      observedFirestoreGetUrl = urlStr;
      assert.equal(init.headers.Authorization, 'Bearer google-oauth-token-abc');
      return jsonHttpResponse(
        {
          fields: {
            parentFcmTokens: {
              arrayValue: {
                values: [
                  { stringValue: 'token-valid-1' },
                  { stringValue: 'token-unregistered' },
                  { stringValue: 'token-invalid-arg' },
                  { stringValue: 'token-transient-503' },
                  { stringValue: 'token-valid-1' }, // duplicate should be deduped
                ],
              },
            },
          },
        },
        200
      );
    }

    if (urlStr === 'https://fcm.googleapis.com/v1/projects/kidguard-test-proj/messages:send') {
      assert.equal(init.headers.Authorization, 'Bearer google-oauth-token-abc');
      const fcmBody = JSON.parse(init.body);
      observedFcmPayloads.push(fcmBody);

      const token = fcmBody.message.token;
      if (token === 'token-valid-1') {
        return jsonHttpResponse({ name: 'projects/kidguard-test-proj/messages/msg-1' }, 200);
      }
      if (token === 'token-unregistered') {
        return jsonHttpResponse(
          {
            error: {
              code: 404,
              message: 'Requested entity was not found.',
              status: 'NOT_FOUND',
              details: [
                {
                  '@type': 'type.googleapis.com/google.firebase.fcm.v1.FcmError',
                  errorCode: 'UNREGISTERED',
                },
              ],
            },
          },
          404
        );
      }
      if (token === 'token-invalid-arg') {
        return jsonHttpResponse(
          {
            error: {
              code: 400,
              message: 'The registration token is not a valid FCM registration token',
              status: 'INVALID_ARGUMENT',
              details: [
                {
                  '@type': 'type.googleapis.com/google.firebase.fcm.v1.FcmError',
                  errorCode: 'INVALID_ARGUMENT',
                },
              ],
            },
          },
          400
        );
      }
      if (token === 'token-transient-503') {
        return jsonHttpResponse(
          {
            error: {
              code: 503,
              message: 'Service unavailable',
              status: 'UNAVAILABLE',
            },
          },
          503
        );
      }
    }

    if (
      urlStr ===
        'https://firestore.googleapis.com/v1/projects/kidguard-test-proj/databases/(default)/documents/families/uid_family_123/config/global?updateMask.fieldPaths=parentFcmTokens' &&
      init.method === 'PATCH'
    ) {
      assert.equal(init.headers.Authorization, 'Bearer google-oauth-token-abc');
      observedFirestorePatch = JSON.parse(init.body);
      return jsonHttpResponse({ name: 'updated' }, 200);
    }

    throw new Error(`Unexpected fetch call: ${init.method} ${urlStr}`);
  };

  try {
    const res = await worker.fetch(
      new Request('https://relay.example.com/send-push', {
        method: 'POST',
        headers: {
          Authorization: 'Bearer firebase-id-token-123',
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({
          title: 'Cảnh báo KidGuard',
          body: 'Phát hiện truy cập tên miền bị chặn',
          data: {
            type: 'BLOCKED_WEB',
            deviceId: 'pc-living-room',
          },
        }),
      }),
      env
    );

    assert.equal(res.status, 200);
    const summary = await res.json();
    assert.deepEqual(summary, {
      ok: true,
      sent: 1,
      failed: 3,
      pruned: 2,
    });

    assert.equal(
      observedFirestoreGetUrl,
      'https://firestore.googleapis.com/v1/projects/kidguard-test-proj/databases/(default)/documents/families/uid_family_123/config/global'
    );
    assert.equal(observedFcmPayloads.length, 4);

    for (const payload of observedFcmPayloads) {
      assert.equal(payload.message.notification.title, 'Cảnh báo KidGuard');
      assert.equal(payload.message.notification.body, 'Phát hiện truy cập tên miền bị chặn');
      assert.deepEqual(payload.message.data, {
        type: 'BLOCKED_WEB',
        deviceId: 'pc-living-room',
      });
      assert.deepEqual(payload.message.android, {
        priority: 'HIGH',
        notification: {
          channel_id: FCM_ANDROID_CHANNEL_ID,
          sound: 'default',
        },
      });
    }

    assert.deepEqual(observedFirestorePatch, {
      fields: {
        parentFcmTokens: {
          arrayValue: {
            values: [
              { stringValue: 'token-valid-1' },
              { stringValue: 'token-transient-503' },
            ],
          },
        },
      },
    });
  } finally {
    globalThis.fetch = originalFetch;
  }
});

test('POST /send-push handles missing global config (404) cleanly with sent=0', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);

  const res = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer valid-token',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Hello', body: 'World' }),
    }),
    env,
    {
      fetchImpl: async (url) => {
        const urlStr = String(url);
        if (urlStr.includes('accounts:lookup')) {
          return jsonHttpResponse({ users: [{ localId: 'uid_new_family' }] }, 200);
        }
        if (urlStr.includes('oauth2.googleapis.com/token')) {
          return jsonHttpResponse({ access_token: 'tok', expires_in: 3600 }, 200);
        }
        if (urlStr.includes('families/uid_new_family/config/global')) {
          return jsonHttpResponse({ error: { code: 404, status: 'NOT_FOUND' } }, 404);
        }
        throw new Error(`Unexpected fetch: ${urlStr}`);
      },
    }
  );

  assert.equal(res.status, 200);
  assert.deepEqual(await res.json(), {
    ok: true,
    sent: 0,
    failed: 0,
    pruned: 0,
  });
});

test('Per-UID sliding-window rate limiter enforces 60 req / 10 min -> 429 and prunes stale entries', async () => {
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem);
  const limiter = createRateLimiter();
  let now = 1_760_000_000_000;

  const makeMockFetch = (uid) => async (url) => {
    const urlStr = String(url);
    if (urlStr.includes('accounts:lookup')) {
      return jsonHttpResponse({ users: [{ localId: uid }] }, 200);
    }
    if (urlStr.includes('oauth2.googleapis.com/token')) {
      return jsonHttpResponse({ access_token: 'tok', expires_in: 3600 }, 200);
    }
    if (urlStr.includes('/config/global')) {
      return jsonHttpResponse({ fields: { parentFcmTokens: { arrayValue: {} } } }, 200);
    }
    throw new Error(`Unexpected fetch: ${urlStr}`);
  };

  for (let i = 0; i < RATE_LIMIT_MAX_REQUESTS; i++) {
    const res = await handleRequest(
      new Request('https://relay.example.com/send-push', {
        method: 'POST',
        headers: {
          Authorization: 'Bearer token-u1',
          'Content-Type': 'application/json',
        },
        body: JSON.stringify({ title: 'Ping', body: `Msg ${i}` }),
      }),
      env,
      {
        fetchImpl: makeMockFetch('uid_rate_1'),
        rateLimiter: limiter,
        nowMs: () => now,
      }
    );
    assert.equal(res.status, 200, `Request #${i + 1} should succeed`);
  }

  // 61st request within 10-minute window -> 429
  const limitedRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer token-u1',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Ping', body: 'Too fast' }),
    }),
    env,
    {
      fetchImpl: makeMockFetch('uid_rate_1'),
      rateLimiter: limiter,
      nowMs: () => now + 1000,
    }
  );
  assert.equal(limitedRes.status, 429);
  assert.ok(Number(limitedRes.headers.get('Retry-After')) >= 1);

  // Different UID is unaffected
  const otherUidRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer token-u2',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Ping', body: 'Other family' }),
    }),
    env,
    {
      fetchImpl: makeMockFetch('uid_rate_2'),
      rateLimiter: limiter,
      nowMs: () => now + 1000,
    }
  );
  assert.equal(otherUidRes.status, 200);
  assert.equal(limiter.size(), 2);

  // Advance beyond 10-minute window: uid_rate_1 is allowed again and stale buckets prune cleanly
  now += RATE_LIMIT_WINDOW_MS + 5000;
  const prunedCount = limiter.prune(now);
  assert.equal(prunedCount, 0);
  assert.equal(limiter.size(), 0);

  const recoveredRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer token-u1',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Ping', body: 'Recovered' }),
    }),
    env,
    {
      fetchImpl: makeMockFetch('uid_rate_1'),
      rateLimiter: limiter,
      nowMs: () => now,
    }
  );
  assert.equal(recoveredRes.status, 200);
});

test('POST /send-push returns 500 without leaking secrets when server env is misconfigured', async () => {
  const missingApiKeyRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: { Authorization: 'Bearer some-token' },
      body: JSON.stringify({ title: 'Alert', body: 'Test' }),
    }),
    {}
  );
  assert.equal(missingApiKeyRes.status, 500);

  const badSaRes = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer some-token',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Alert', body: 'Test' }),
    }),
    {
      FIREBASE_WEB_API_KEY: 'web-key',
      FIREBASE_SERVICE_ACCOUNT_JSON: '{"private_key":"SECRET_SHOULD_NOT_LEAK"}',
    },
    {
      fetchImpl: async () => jsonHttpResponse({ users: [{ localId: 'uid_cfg_err' }] }, 200),
    }
  );
  assert.equal(badSaRes.status, 500);
  const badSaText = await badSaRes.text();
  assert.equal(badSaText.includes('SECRET_SHOULD_NOT_LEAK'), false);
});

test('buildFcmMessage includes Android HIGH priority + Web Push notification and gates fcm_options.link on valid https:// webAppUrl', async () => {
  const withoutUrl = buildFcmMessage({
    token: 'tok-web-1',
    title: 'KidGuard Alert',
    body: 'Blocked adult domain',
    data: { type: 'BLOCKED_WEB' },
  });

  assert.equal(withoutUrl.message.token, 'tok-web-1');
  assert.deepEqual(withoutUrl.message.notification, {
    title: 'KidGuard Alert',
    body: 'Blocked adult domain',
  });
  assert.deepEqual(withoutUrl.message.android, {
    priority: 'HIGH',
    notification: {
      channel_id: FCM_ANDROID_CHANNEL_ID,
      sound: 'default',
    },
  });
  assert.equal(FCM_ANDROID_CHANNEL_ID, 'kidguard_alerts');
  assert.deepEqual(withoutUrl.message.data, { type: 'BLOCKED_WEB' });
  assert.deepEqual(withoutUrl.message.webpush, {
    headers: { Urgency: 'high' },
    notification: {
      title: 'KidGuard Alert',
      body: 'Blocked adult domain',
      icon: '/icons/icon-192.png',
      badge: '/icons/icon-192.png',
    },
  });
  assert.equal('fcm_options' in withoutUrl.message.webpush, false);

  // Valid https:// URL (with surrounding whitespace) populates fcm_options.link
  const withValidHttps = buildFcmMessage({
    token: 'tok-web-2',
    title: 'KidGuard Alert',
    body: 'Extra time requested',
    webAppUrl: '  https://kidguard.pages.dev/dashboard  ',
  });
  assert.deepEqual(withValidHttps.message.webpush.fcm_options, {
    link: 'https://kidguard.pages.dev/dashboard',
  });

  // Invalid / non-https URLs must omit fcm_options so FCM HTTP v1 never rejects
  for (const invalidUrl of ['', '   ', 'http://kidguard.pages.dev', 'https://', 'not-a-url', 'javascript:alert(1)']) {
    const res = buildFcmMessage({
      token: 'tok-web-3',
      title: 'Title',
      body: 'Body',
      webAppUrl: invalidUrl,
    });
    assert.equal('fcm_options' in res.message.webpush, false, `Expected fcm_options omitted for "${invalidUrl}"`);
  }

  // End-to-end check: env.WEB_APP_URL is forwarded through /send-push to FCM payload
  const { pem } = await getRsaFixture();
  const env = buildTestEnv(pem, { WEB_APP_URL: ' https://kidguard-web.pages.dev ' });
  let capturedFcmPayload = null;
  const res = await handleRequest(
    new Request('https://relay.example.com/send-push', {
      method: 'POST',
      headers: {
        Authorization: 'Bearer valid-id-token',
        'Content-Type': 'application/json',
      },
      body: JSON.stringify({ title: 'Web Push Test', body: 'Hello iOS PWA' }),
    }),
    env,
    {
      fetchImpl: async (url, init = {}) => {
        const urlStr = String(url);
        if (urlStr.includes('accounts:lookup')) {
          return jsonHttpResponse({ users: [{ localId: 'uid_webpush' }] }, 200);
        }
        if (urlStr.includes('oauth2.googleapis.com/token')) {
          return jsonHttpResponse({ access_token: 'tok-web', expires_in: 3600 }, 200);
        }
        if (urlStr.includes('/config/global')) {
          return jsonHttpResponse(
            {
              fields: {
                parentFcmTokens: {
                  arrayValue: { values: [{ stringValue: 'ios-pwa-token-1' }] },
                },
              },
            },
            200
          );
        }
        if (urlStr.includes('/messages:send')) {
          capturedFcmPayload = JSON.parse(init.body);
          return jsonHttpResponse({ name: 'projects/kidguard-test-proj/messages/web-1' }, 200);
        }
        throw new Error(`Unexpected fetch: ${urlStr}`);
      },
    }
  );
  assert.equal(res.status, 200);
  assert.equal(capturedFcmPayload?.message?.webpush?.headers?.Urgency, 'high');
  assert.equal(capturedFcmPayload?.message?.webpush?.fcm_options?.link, 'https://kidguard-web.pages.dev');
});

test('buildFcmMessage appends notification deep-link query params and resolves absolute webpush icons', () => {
  const tamper = buildFcmMessage({
    token: 'tok-tamper',
    title: 'Alert',
    body: 'Tamper detected',
    data: { type: 'TAMPER_ALERT', deviceName: 'PC-Minh' },
    webAppUrl: 'https://kidguard.pages.dev',
  });
  assert.equal(
    tamper.message.webpush.fcm_options.link,
    'https://kidguard.pages.dev/?tab=logs&filter=security&device=PC-Minh',
  );
  assert.equal(
    tamper.message.webpush.notification.icon,
    'https://kidguard.pages.dev/icons/icon-192.png',
  );
  assert.equal(
    tamper.message.webpush.notification.badge,
    'https://kidguard.pages.dev/icons/icon-192.png',
  );

  const extraTime = buildFcmMessage({
    token: 'tok-extra',
    title: 'Extra Time',
    body: 'Please grant 15m',
    data: { type: 'EXTRA_TIME_REQUEST', deviceId: 'pc-01' },
    webAppUrl: 'https://kidguard.pages.dev',
  });
  assert.equal(
    extraTime.message.webpush.fcm_options.link,
    'https://kidguard.pages.dev/?tab=devices&deviceId=pc-01',
  );
});

