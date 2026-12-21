// Dùng mock/fake Firestore, không kết nối production.
import { describe, expect, it } from 'vitest';
import {
  buildMissingGlobalConfigDefaults,
  createDefaultGlobalConfig,
} from '../utils/defaults';

describe('Experimental flags (Phase C1 & C2)', () => {
  it('default experimentalAuditOnlyMode and experimentalAgreementMode to false', () => {
    const cfg = createDefaultGlobalConfig();
    expect(cfg.experimentalAuditOnlyMode).toBe(false);
    expect(cfg.experimentalAgreementMode).toBe(false);
  });

  it('do not auto-write experimental flags on init for legacy Firestore documents', () => {
    const missing = buildMissingGlobalConfigDefaults({
      maxContinuousMinutes: 30,
      resetBreakMinutes: 15,
    });
    expect('experimentalAuditOnlyMode' in missing).toBe(false);
    expect('experimentalAgreementMode' in missing).toBe(false);
  });
});
