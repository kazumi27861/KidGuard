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

  it('backfill missing experimental flags as false for legacy Firestore documents', () => {
    const missing = buildMissingGlobalConfigDefaults({
      maxContinuousMinutes: 30,
      resetBreakMinutes: 15,
    });
    expect(missing.experimentalAuditOnlyMode).toBe(false);
    expect(missing.experimentalAgreementMode).toBe(false);
  });
});
