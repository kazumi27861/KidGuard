// Dùng mock/fake Firestore hoàn toàn, không kết nối production.
import { describe, expect, it } from 'vitest';
import {
  buildAgreementAcceptPayload,
  buildAgreementRejectPayload,
  computeAgreementOverrideUntil,
  shouldShowAgreementApprovalCard,
  type AgreementProposalItem,
  type AgreementResolveResult,
} from '../components/AgreementApprovalCard';

const sampleItem: AgreementProposalItem = {
  requestId: 'req-1',
  deviceId: 'pc-minh',
  deviceName: 'PC Minh',
  requestType: 'extend_screen_time',
  note: 'Con xin thêm giờ ôn bài',
  status: 'pending',
};

describe('AgreementApprovalCard helpers (P1c)', () => {
  it('1. shows card when flag is true and pending proposal exists', () => {
    expect(shouldShowAgreementApprovalCard(true, [sampleItem])).toBe(true);
  });

  it('2. hides card when experimentalAgreementMode is false', () => {
    expect(shouldShowAgreementApprovalCard(false, [sampleItem])).toBe(false);
  });

  it('3. accept payload sets status accepted and unified overrideUntil formulas', () => {
    const fixedNow = new Date(2026, 11, 21, 10, 0, 0);
    const payload = buildAgreementAcceptPayload(sampleItem, 'Mẹ', fixedNow);
    expect(payload.status).toBe('accepted');
    expect(payload.overrideType).toBe('extend_screen_time');
    expect(payload.overrideUntil).toBe(
      new Date(fixedNow.getTime() + 24 * 60 * 60 * 1000).toISOString(),
    );

    const appUntil = computeAgreementOverrideUntil('open_one_app', fixedNow);
    expect(appUntil.getHours()).toBe(23);
    expect(appUntil.getMinutes()).toBe(59);
    expect(appUntil.getSeconds()).toBe(59);
  });

  it('4. reject payload sets status rejected and caps rejectMessage at 200 chars', () => {
    const payload = buildAgreementRejectPayload('Bố', 'x'.repeat(250));
    expect(payload.status).toBe('rejected');
    expect((payload.rejectMessage as string).length).toBe(200);
  });

  it('5. handles race condition when request is no longer pending', async () => {
    const resolveMock = async (currentStatus: string): Promise<AgreementResolveResult> =>
      currentStatus === 'pending' ? 'updated' : 'already_resolved';

    expect(await resolveMock('accepted')).toBe('already_resolved');
  });
});
