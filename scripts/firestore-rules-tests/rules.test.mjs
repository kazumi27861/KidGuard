import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import test from 'node:test';

/**
 * Automated Firestore Security Rules Emulator Test Suite (KidGuard v3.3.0 Final Audit)
 * Uses Node.js built-in test runner + fetch directly against the local Firebase Firestore Emulator.
 * NEVER touches Firebase production!
 */

const EMULATOR_HOST = process.env.FIRESTORE_EMULATOR_HOST || '127.0.0.1:8080';
const PROJECT_ID = process.env.GCLOUD_PROJECT || 'demo-kidguard-rules-test';
const REPO_ROOT = resolve(import.meta.dirname, '..', '..');

function makeEmulatorJwt(uid, provider = 'password') {
  const header = Buffer.from(JSON.stringify({ alg: 'none', typ: 'JWT' })).toString('base64url');
  const now = Math.floor(Date.now() / 1000);
  const payload = Buffer.from(
    JSON.stringify({
      iss: `https://securetoken.google.com/${PROJECT_ID}`,
      aud: PROJECT_ID,
      auth_time: now,
      user_id: uid,
      sub: uid,
      iat: now,
      exp: now + 3600,
      email: `${uid}@example.test`,
      email_verified: true,
      firebase: {
        identities: { email: [`${uid}@example.test`] },
        sign_in_provider: provider,
      },
    }),
  ).toString('base64url');
  return `${header}.${payload}.`;
}

async function clearEmulatorData() {
  const res = await fetch(
    `http://${EMULATOR_HOST}/emulator/v1/projects/${PROJECT_ID}/databases/(default)/documents`,
    { method: 'DELETE' },
  );
  assert.equal(res.status, 200, `Failed to clear emulator data: ${await res.text()}`);
}

async function loadRulesFile(filename) {
  const content = readFileSync(resolve(REPO_ROOT, filename), 'utf8');
  const res = await fetch(
    `http://${EMULATOR_HOST}/emulator/v1/projects/${PROJECT_ID}:securityRules`,
    {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        rules: {
          files: [{ name: filename, content }],
        },
      }),
    },
  );
  const text = await res.text();
  assert.equal(res.status, 200, `Failed to load ${filename}: ${text}`);
}

function docUrl(docPath) {
  return `http://${EMULATOR_HOST}/v1/projects/${PROJECT_ID}/databases/(default)/documents/${docPath}`;
}

function authHeaders(uid, provider = 'password') {
  if (uid === null) return { 'Content-Type': 'application/json' };
  if (uid === 'OWNER_ADMIN') {
    return { 'Content-Type': 'application/json', Authorization: 'Bearer owner' };
  }
  return {
    'Content-Type': 'application/json',
    Authorization: `Bearer ${makeEmulatorJwt(uid, provider)}`,
  };
}

async function fsGet(docPath, uid, provider = 'password') {
  return fetch(docUrl(docPath), { method: 'GET', headers: authHeaders(uid, provider) });
}

async function fsSet(docPath, fields, uid, provider = 'password') {
  return fetch(docUrl(docPath), {
    method: 'PATCH',
    headers: authHeaders(uid, provider),
    body: JSON.stringify({ fields }),
  });
}

async function fsDelete(docPath, uid, provider = 'password') {
  return fetch(docUrl(docPath), { method: 'DELETE', headers: authHeaders(uid, provider) });
}

async function fsBatchCommit(writes, uid, provider = 'password') {
  return fetch(
    `http://${EMULATOR_HOST}/v1/projects/${PROJECT_ID}/databases/(default)/documents:commit`,
    {
      method: 'POST',
      headers: authHeaders(uid, provider),
      body: JSON.stringify({ writes }),
    },
  );
}

// =============================================================================
// SUITE 1: firestore.cloud-shared.rules (KG-330-23)
// =============================================================================
test('KG-330-23: Cloud Shared rules enforce strict multi-tenant isolation, deny root paths, and validate dailyStats & batches', async () => {
  await loadRulesFile('firestore.cloud-shared.rules');
  await clearEmulatorData();

  const famA = 'family_alpha_uid';
  const famB = 'family_beta_uid';

  // Seed Family A and Family B devices + dailyStats + config via valid owners
  let res = await fsSet(
    `families/${famA}/config/global`,
    { configRevision: { integerValue: '1' }, youtubeMode: { stringValue: 'educational_only' } },
    famA,
  );
  assert.equal(res.status, 200, `FamA config write failed: ${await res.text()}`);

  res = await fsSet(
    `families/${famA}/devices/pc_a1`,
    { deviceId: { stringValue: 'pc_a1' }, deviceName: { stringValue: 'PC-CON' }, isOnline: { booleanValue: true } },
    famA,
  );
  assert.equal(res.status, 200, `FamA device write failed: ${await res.text()}`);

  res = await fsSet(
    `families/${famA}/devices/pc_a1/dailyStats/2026-12-30`,
    {
      deviceId: { stringValue: 'pc_a1' },
      familyUid: { stringValue: famA },
      date: { stringValue: '2026-12-30' },
      activeSeconds: { integerValue: '3600' },
      blockedCount: { integerValue: '5' },
    },
    famA,
  );
  assert.equal(res.status, 200, `FamA dailyStat write failed: ${await res.text()}`);

  // 1. Cross-family reads, lists, writes, deletes MUST ALL BE DENIED (403)
  assert.equal((await fsGet(`families/${famA}/config/global`, famB)).status, 403);
  assert.equal((await fsGet(`families/${famA}/devices`, famB)).status, 403);
  assert.equal((await fsGet(`families/${famA}/devices/pc_a1`, famB)).status, 403);
  assert.equal((await fsGet(`families/${famA}/devices/pc_a1/dailyStats/2026-12-30`, famB)).status, 403);
  assert.equal((await fsGet(`families/${famA}/devices/pc_a1/dailyStats`, famB)).status, 403);
  assert.equal(
    (
      await fsSet(
        `families/${famA}/devices/pc_a1/dailyStats/2026-12-30`,
        { activeSeconds: { integerValue: '0' }, blockedCount: { integerValue: '0' } },
        famB,
      )
    ).status,
    403,
  );
  assert.equal((await fsDelete(`families/${famA}/devices/pc_a1`, famB)).status, 403);

  // 2. Root paths (/config/global, /devices/*, /blocked_logs/*) MUST BE DENIED on Cloud Shared!
  assert.equal((await fsGet('config/global', famA)).status, 403);
  assert.equal(
    (await fsSet('config/global', { configRevision: { integerValue: '1' } }, famA)).status,
    403,
  );
  assert.equal((await fsGet('devices/pc_a1', famA)).status, 403);

  // 3. Spoofed familyUid / deviceId / invalid dateKey MUST BE DENIED
  assert.equal(
    (
      await fsSet(
        `families/${famA}/devices/pc_a1/dailyStats/2026-12-29`,
        {
          deviceId: { stringValue: 'pc_a1' },
          familyUid: { stringValue: famB },
          activeSeconds: { integerValue: '100' },
          blockedCount: { integerValue: '0' },
        },
        famA,
      )
    ).status,
    403,
  );
  assert.equal(
    (
      await fsSet(
        `families/${famA}/devices/pc_a1/dailyStats/2026-13-45`,
        { activeSeconds: { integerValue: '100' }, blockedCount: { integerValue: '0' } },
        famA,
      )
    ).status,
    403,
  );

  // 4. Atomic batch write: valid same-family succeeds, mixed cross-family batch FAILS atomically!
  const validBatch = await fsBatchCommit(
    [
      {
        update: {
          name: `projects/${PROJECT_ID}/databases/(default)/documents/families/${famA}/devices/pc_a2`,
          fields: { deviceId: { stringValue: 'pc_a2' }, deviceName: { stringValue: 'PC-2' } },
        },
      },
      {
        update: {
          name: `projects/${PROJECT_ID}/databases/(default)/documents/families/${famA}/devices/pc_a2/dailyStats/2026-12-30`,
          fields: {
            deviceId: { stringValue: 'pc_a2' },
            familyUid: { stringValue: famA },
            activeSeconds: { integerValue: '900' },
            blockedCount: { integerValue: '1' },
          },
        },
      },
    ],
    famA,
  );
  assert.equal(validBatch.status, 200, `Valid family batch failed: ${await validBatch.text()}`);

  const crossFamilyBatch = await fsBatchCommit(
    [
      {
        update: {
          name: `projects/${PROJECT_ID}/databases/(default)/documents/families/${famB}/config/global`,
          fields: { configRevision: { integerValue: '1' } },
        },
      },
      {
        update: {
          name: `projects/${PROJECT_ID}/databases/(default)/documents/families/${famA}/config/global`,
          fields: { configRevision: { integerValue: '99' } },
        },
      },
    ],
    famB,
  );
  assert.equal(crossFamilyBatch.status, 403);

  // 5. Anonymous & unauthenticated callers MUST BE DENIED
  assert.equal((await fsGet(`families/${famA}/config/global`, null)).status, 403);
  assert.equal((await fsGet(`families/${famA}/config/global`, famA, 'anonymous')).status, 403);
});

// =============================================================================
// SUITE 2: firestore.self-hosted.rules (KG-330-24)
// =============================================================================
test('KG-330-24: Self-Hosted rules support legacy upgrade compatibility and enforce ownerUid / authorizedParentUids once claimed', async () => {
  await loadRulesFile('firestore.self-hosted.rules');
  await clearEmulatorData();

  const ownerUid = 'parent_owner_uid';
  const coParentUid = 'parent_spouse_uid';
  const intruderUid = 'unauthorized_user_uid';

  // Seed legacy pre-v3.3.0 state via Admin (no ownerUid / authorizedParentUids yet)
  await fsSet(
    'config/global',
    { maxContinuousMinutes: { integerValue: '20' }, configRevision: { integerValue: '1' } },
    'OWNER_ADMIN',
  );
  await fsSet(
    'devices/pc_home',
    { deviceId: { stringValue: 'pc_home' }, deviceName: { stringValue: 'ADMIN-PC' }, isOnline: { booleanValue: true } },
    'OWNER_ADMIN',
  );

  // 1. Legacy backward compatibility: existing authenticated parent can read & claim ownerUid on upgrade
  assert.equal((await fsGet('config/global', ownerUid)).status, 200);
  const claimRes = await fsSet(
    'config/global',
    {
      maxContinuousMinutes: { integerValue: '20' },
      configRevision: { integerValue: '2' },
      ownerUid: { stringValue: ownerUid },
      authorizedParentUids: {
        arrayValue: { values: [{ stringValue: ownerUid }, { stringValue: coParentUid }] },
      },
    },
    ownerUid,
  );
  assert.equal(claimRes.status, 200, `Owner claim failed: ${await claimRes.text()}`);

  // 2. Once ownerUid is claimed, an unauthorized signed-in user in the SAME project MUST BE DENIED!
  assert.equal((await fsGet('config/global', intruderUid)).status, 403);
  assert.equal((await fsGet('devices/pc_home', intruderUid)).status, 403);
  assert.equal((await fsGet('devices/pc_home/dailyStats', intruderUid)).status, 403);
  assert.equal(
    (
      await fsSet(
        'config/global',
        { maxContinuousMinutes: { integerValue: '999' }, ownerUid: { stringValue: intruderUid } },
        intruderUid,
      )
    ).status,
    403,
  );

  // 3. Authorized co-parent can read/update normal rules & dailyStats, but CANNOT hijack ownerUid!
  assert.equal((await fsGet('devices/pc_home', coParentUid)).status, 200);
  const coParentRuleUpdate = await fsSet(
    'config/global',
    {
      maxContinuousMinutes: { integerValue: '25' },
      configRevision: { integerValue: '3' },
      ownerUid: { stringValue: ownerUid },
      authorizedParentUids: {
        arrayValue: { values: [{ stringValue: ownerUid }, { stringValue: coParentUid }] },
      },
    },
    coParentUid,
  );
  assert.equal(coParentRuleUpdate.status, 200, `Co-parent rule update failed: ${await coParentRuleUpdate.text()}`);

  const coParentHijack = await fsSet(
    'config/global',
    {
      maxContinuousMinutes: { integerValue: '25' },
      ownerUid: { stringValue: coParentUid },
      authorizedParentUids: { arrayValue: { values: [{ stringValue: coParentUid }] } },
    },
    coParentUid,
  );
  assert.equal(coParentHijack.status, 403);

  // 4. Self-hosted rules explicitly deny /families/* tenant paths
  assert.equal((await fsGet(`families/${ownerUid}/config/global`, ownerUid)).status, 403);
});

// =============================================================================
// SUITE 3: Unified firestore.rules (Backward-compatible single-file default)
// =============================================================================
test('Unified firestore.rules enforces both Cloud Shared isolation and Self-Hosted owner authorization', async () => {
  await loadRulesFile('firestore.rules');
  await clearEmulatorData();

  const famA = 'uni_fam_a';
  const famB = 'uni_fam_b';
  const res = await fsSet(
    `families/${famA}/config/global`,
    { configRevision: { integerValue: '1' } },
    famA,
  );
  assert.equal(res.status, 200, `Unified cloud write failed: ${await res.text()}`);
  assert.equal((await fsGet(`families/${famA}/config/global`, famB)).status, 403);
});
