// Dùng mock/fake hoàn toàn, không kết nối Firebase/Firestore hay Cloudflare Worker production.
import assert from 'node:assert/strict';
import test from 'node:test';
import {
  AGREEMENT_COOLDOWN_MS,
  createIdempotencyStore,
  createRateLimiter,
  handleRequest,
} from '../src/index.js';

async function makeMockEnv() {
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
  const pkcs8 = new Uint8Array(await crypto.subtle.exportKey('pkcs8', keyPair.privateKey));
  const b64 = Buffer.from(pkcs8).toString('base64');
  const pem = `-----BEGIN PRIVATE KEY-----\n${b64.match(/.{1,64}/g).join('\n')}\n-----END PRIVATE KEY-----\n`;

  return {
    FIREBASE_WEB_API_KEY: 'FAKE_WEB_API_KEY_FOR_UNIT_TEST',
    WEB_APP_URL: 'https://kidguard.pages.dev',
    FIREBASE_SERVICE_ACCOUNT_JSON: JSON.stringify({
      type: 'service_account',
      project_id: 'fake-test-project',
      client_email: 'fake@fake-test-project.iam.gserviceaccount.com',
      private_key: pem,
    }),
  };
}

function createMockFetch({ tokenUid = 'fam-123', tokens = ['tok_parent_1'], onDocCreate, onFcmSend }) {
  return async (url, init = {}) => {
    const parsed = new URL(String(url));
    if (parsed.hostname === 'identitytoolkit.googleapis.com') {
      return new Response(
        JSON.stringify({ users: [{ localId: tokenUid }] }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      );
    }
    if (parsed.hostname === 'oauth2.googleapis.com' && parsed.pathname === '/token') {
      return new Response(
        JSON.stringify({ access_token: 'mock-google-token', expires_in: 3600 }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      );
    }
    if (parsed.pathname.includes('/agreementRequests') && init.method === 'POST') {
      const body = init.body ? JSON.parse(init.body) : {};
      if (onDocCreate) onDocCreate(body);
      return new Response(
        JSON.stringify({ name: `projects/fake-test-project/databases/(default)/documents/families/${tokenUid}/agreementRequests/req-mock-1` }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      );
    }
    if (parsed.pathname.includes('/config/global')) {
      return new Response(
        JSON.stringify({
          fields: {
            parentFcmTokens: {
              arrayValue: {
                values: tokens.map((t) => ({ stringValue: t })),
              },
            },
          },
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      );
    }
    if (parsed.hostname === 'fcm.googleapis.com') {
      if (onFcmSend) onFcmSend(init.body ? JSON.parse(init.body) : {});
      return new Response(JSON.stringify({ name: 'projects/fake-test-project/messages/1' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      });
    }
    return new Response('Not mocked', { status: 500 });
  };
}

function makeDeps(mockFetch, nowMsVal = Date.UTC(2026, 11, 21, 2, 0, 0)) {
  return {
    fetchImpl: mockFetch,
    nowMs: () => nowMsVal,
    agreementRateLimiter: createRateLimiter({ maxRequests: 1, windowMs: AGREEMENT_COOLDOWN_MS }),
    idempotencyStore: createIdempotencyStore(),
  };
}

test('1. valid payload returns 200, writes agreementRequests doc, and calls FCM once', async () => {
  const env = await makeMockEnv();
  let createdDoc = null;
  let fcmCount = 0;
  const mockFetch = createMockFetch({
    tokenUid: 'fam-valid',
    onDocCreate: (d) => { createdDoc = d; },
    onFcmSend: () => { fcmCount++; },
  });

  const req = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: {
      Authorization: 'Bearer valid-mock-token',
      'Content-Type': 'application/json',
      'X-Idempotency-Key': '11111111-1111-1111-1111-111111111111',
    },
    body: JSON.stringify({
      familyUid: 'fam-valid',
      deviceId: 'pc-1',
      requestType: 'extend_screen_time',
      note: 'Con làm xong bài tập rồi ạ',
    }),
  });

  const resp = await handleRequest(req, env, makeDeps(mockFetch));
  assert.equal(resp.status, 200);
  const data = await resp.json();
  assert.equal(data.status, 'ok');
  assert.equal(data.requestId, 'req-mock-1');
  assert.equal(createdDoc?.fields?.status?.stringValue, 'pending');
  assert.equal(fcmCount, 1);
});

test('2. same familyUid and same deviceId within 15m returns 429 with retryAfter in (0..900] and no extra write', async () => {
  const env = await makeMockEnv();
  let writeCount = 0;
  const mockFetch = createMockFetch({
    tokenUid: 'fam-rl-1',
    onDocCreate: () => { writeCount++; },
  });
  const baseNow = Date.UTC(2026, 11, 21, 2, 0, 0);
  const deps = makeDeps(mockFetch, baseNow);

  const req1 = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'fam-rl-1', deviceId: 'pc-1', requestType: 'extend_sleep_time' }),
  });
  assert.equal((await handleRequest(req1, env, deps)).status, 200);
  assert.equal(writeCount, 1);

  deps.nowMs = () => baseNow + 5 * 60 * 1000;
  const req2 = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'fam-rl-1', deviceId: 'pc-1', requestType: 'extend_sleep_time' }),
  });
  const resp2 = await handleRequest(req2, env, deps);
  assert.equal(resp2.status, 429);
  const body2 = await resp2.json();
  assert.equal(body2.error, 'rate_limited');
  assert.ok(body2.retryAfter > 0 && body2.retryAfter <= 900);
  assert.equal(writeCount, 1);
});

test('3. same familyUid and DIFFERENT deviceId within 15m still returns 429 (per-family enforcement)', async () => {
  const env = await makeMockEnv();
  let writeCount = 0;
  const mockFetch = createMockFetch({
    tokenUid: 'fam-rl-2',
    onDocCreate: () => { writeCount++; },
  });
  const baseNow = Date.UTC(2026, 11, 21, 2, 0, 0);
  const deps = makeDeps(mockFetch, baseNow);

  const req1 = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'fam-rl-2', deviceId: 'pc-A', requestType: 'extend_screen_time' }),
  });
  assert.equal((await handleRequest(req1, env, deps)).status, 200);

  deps.nowMs = () => baseNow + 60 * 1000;
  const req2 = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'fam-rl-2', deviceId: 'pc-B', requestType: 'extend_screen_time' }),
  });
  const resp2 = await handleRequest(req2, env, deps);
  assert.equal(resp2.status, 429);
  assert.equal(writeCount, 1);
});

test('4. missing familyUid or requestType returns 400 invalid_payload', async () => {
  const env = await makeMockEnv();
  const mockFetch = createMockFetch({ tokenUid: 'fam-val' });
  const req = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ deviceId: 'pc-1' }),
  });
  const resp = await handleRequest(req, env, makeDeps(mockFetch));
  assert.equal(resp.status, 400);
  const body = await resp.json();
  assert.equal(body.error, 'invalid_payload');
  assert.ok(body.missing.includes('familyUid'));
  assert.ok(body.missing.includes('requestType'));
});

test('5. requestType=open_one_app without target returns 400', async () => {
  const env = await makeMockEnv();
  const mockFetch = createMockFetch({ tokenUid: 'fam-val' });
  const req = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'fam-val', deviceId: 'pc-1', requestType: 'open_one_app' }),
  });
  const resp = await handleRequest(req, env, makeDeps(mockFetch));
  assert.equal(resp.status, 400);
  const body = await resp.json();
  assert.equal(body.error, 'invalid_payload');
  assert.ok(body.missing.includes('target'));
});

test('6. OPTIONS /agreement-request returns 204 preflight with CORS headers', async () => {
  const env = await makeMockEnv();
  const req = new Request('https://relay.example.test/agreement-request', {
    method: 'OPTIONS',
    headers: { Origin: 'https://kidguard.pages.dev' },
  });
  const resp = await handleRequest(req, env, makeDeps(createMockFetch({})));
  assert.ok(resp.status >= 200 && resp.status < 300);
  assert.equal(resp.headers.get('Access-Control-Allow-Origin'), 'https://kidguard.pages.dev');
  assert.ok((resp.headers.get('Access-Control-Allow-Methods') ?? '').includes('POST'));
  assert.ok((resp.headers.get('Access-Control-Allow-Headers') ?? '').includes('X-Idempotency-Key'));
});

test('7. missing auth token returns 401 and mismatched familyUid returns 403', async () => {
  const env = await makeMockEnv();
  const mockFetch = createMockFetch({ tokenUid: 'real-uid' });
  const deps = makeDeps(mockFetch);

  const reqNoAuth = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'real-uid', deviceId: 'pc-1', requestType: 'extend_screen_time' }),
  });
  assert.equal((await handleRequest(reqNoAuth, env, deps)).status, 401);

  const reqMismatch = new Request('https://relay.example.test/agreement-request', {
    method: 'POST',
    headers: { Authorization: 'Bearer tok', 'Content-Type': 'application/json' },
    body: JSON.stringify({ familyUid: 'other-uid', deviceId: 'pc-1', requestType: 'extend_screen_time' }),
  });
  assert.equal((await handleRequest(reqMismatch, env, deps)).status, 403);
});
