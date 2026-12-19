// Dùng mock/fake dữ liệu, không kết nối Firebase/Firestore production thật.
import assert from 'node:assert/strict';
import test from 'node:test';
import {
  AGREEMENT_COOLDOWN_MS,
  checkAgreementCooldown,
  createRateLimiter,
} from '../src/index.js';

test('agreement cooldown blocks duplicate proposal within 15 minutes and allows after window', () => {
  const limiter = createRateLimiter({
    maxRequests: 1,
    windowMs: AGREEMENT_COOLDOWN_MS,
  });

  const baseNow = Date.UTC(2026, 11, 19, 4, 0, 0);
  const first = checkAgreementCooldown('family-1:pc-1', baseNow, limiter);
  assert.equal(first.allowed, true);

  // 5 minutes later -> still blocked by server-side cooldown
  const second = checkAgreementCooldown('family-1:pc-1', baseNow + 5 * 60 * 1000, limiter);
  assert.equal(second.allowed, false);
  assert.ok(second.retryAfterSec >= 599);

  // Different device in same family -> allowed independently
  const otherDevice = checkAgreementCooldown('family-1:pc-2', baseNow + 5 * 60 * 1000, limiter);
  assert.equal(otherDevice.allowed, true);

  // 15 minutes + 1s later -> allowed again
  const afterWindow = checkAgreementCooldown(
    'family-1:pc-1',
    baseNow + AGREEMENT_COOLDOWN_MS + 1000,
    limiter
  );
  assert.equal(afterWindow.allowed, true);
});
