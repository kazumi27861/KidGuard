import { describe, it, expect, vi, beforeEach } from 'vitest';

const mocks = vi.hoisted(() => {
  const addDoc = vi.fn(async (..._args: unknown[]) => ({ id: 'cmd-1' }));
  const updateDoc = vi.fn(async (..._args: unknown[]) => undefined);
  const doc = vi.fn((...args: unknown[]) => ({ path: args.map(String).join('/') }));
  const collection = vi.fn((...args: unknown[]) => ({ path: args.map(String).join('/') }));
  const serverTimestamp = vi.fn(() => 'SERVER_TS');
  return { addDoc, updateDoc, doc, collection, serverTimestamp };
});

vi.mock('firebase/firestore', async (importOriginal) => {
  const actual = await importOriginal<typeof import('firebase/firestore')>();
  return {
    ...actual,
    addDoc: mocks.addDoc,
    updateDoc: mocks.updateDoc,
    doc: mocks.doc,
    collection: mocks.collection,
    serverTimestamp: mocks.serverTimestamp,
  };
});

vi.mock('../services/firebaseClient', () => ({
  firebaseClient: { db: { __mockDb: true } },
}));

vi.mock('../services/preferencesService', () => ({
  preferencesService: { getParentRole: () => 'Mẹ' },
}));

import { firestoreService } from '../services/firestoreService';

function permissionDenied() {
  return Object.assign(new Error('Missing or insufficient permissions.'), {
    code: 'permission-denied',
  });
}

/** Rejects any updateDoc whose payload contains lastActionSummary (summary-only rules gap). */
function denySummaryField() {
  mocks.updateDoc.mockImplementation(async (...args: unknown[]) => {
    const payload = args[1] as Record<string, unknown>;
    if ('lastActionSummary' in payload) throw permissionDenied();
    return undefined;
  });
}

const commandTypes = () =>
  mocks.addDoc.mock.calls.map((c) => (c[1] as { type: string }).type);

describe('best-effort lastActionSummary writes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.updateDoc.mockImplementation(async () => undefined);
    mocks.addDoc.mockImplementation(async () => ({ id: 'cmd-1' }));
  });

  it('sendCommand resolves when the summary write is denied after the command was created', async () => {
    denySummaryField();
    await expect(
      firestoreService.sendCommand({
        deviceId: 'pc-2',
        type: 'SHUTDOWN',
        delaySeconds: 60,
        lastActionSummary: 'Mẹ đã hẹn tắt máy',
      }),
    ).resolves.toBeUndefined();
    expect(commandTypes()).toEqual(['SHUTDOWN']);
  });

  it('grantTime (non-bank) resolves when the summary write is denied', async () => {
    denySummaryField();
    await expect(
      firestoreService.grantTime({ deviceId: 'pc-2', minutes: 15 }),
    ).resolves.toBeUndefined();
    expect(commandTypes()).toEqual(['GRANT_TIME']);
  });

  it('setFocusMode keeps the focus field and sends REFRESH_CONFIG when summary is denied', async () => {
    denySummaryField();
    await expect(firestoreService.setFocusMode('pc-2', 30)).resolves.toBeUndefined();
    const writes = mocks.updateDoc.mock.calls.map((c) => c[1] as Record<string, unknown>);
    expect(writes[writes.length - 1]).toHaveProperty('focusModeUntil');
    expect(writes[writes.length - 1]).not.toHaveProperty('lastActionSummary');
    expect(commandTypes()).toEqual(['REFRESH_CONFIG']);
  });

  it('saveFocusSchedules falls back to writing schedules without summary', async () => {
    denySummaryField();
    await expect(
      firestoreService.saveFocusSchedules('pc-2', [
        { id: 'a', name: 'Học', daysOfWeek: [1], startTime: '19:00', endTime: '21:00', enabled: true },
      ]),
    ).resolves.toBeUndefined();
    const last = mocks.updateDoc.mock.calls[mocks.updateDoc.mock.calls.length - 1][1] as Record<
      string,
      unknown
    >;
    expect(last).toHaveProperty('focusSchedules');
    expect(last).not.toHaveProperty('lastActionSummary');
    expect(commandTypes()).toEqual(['REFRESH_CONFIG']);
  });

  it('setAllowEducationalYoutubeInFocus falls back without summary', async () => {
    denySummaryField();
    await firestoreService.setAllowEducationalYoutubeInFocus('pc-2', true);
    const last = mocks.updateDoc.mock.calls[mocks.updateDoc.mock.calls.length - 1][1] as Record<
      string,
      unknown
    >;
    expect(last).toEqual({ allowEducationalYoutubeInFocus: true });
    expect(commandTypes()).toEqual(['REFRESH_CONFIG']);
  });

  it('setParentMode falls back without summary and still sends SET_PARENT_MODE', async () => {
    denySummaryField();
    await firestoreService.setParentMode('pc-2', 20);
    const last = mocks.updateDoc.mock.calls[mocks.updateDoc.mock.calls.length - 1][1] as Record<
      string,
      unknown
    >;
    expect(last).toHaveProperty('parentModeUntil');
    expect(last).not.toHaveProperty('lastActionSummary');
    expect(commandTypes()).toEqual(['SET_PARENT_MODE']);
  });

  it('updateDeviceSettings falls back without summary and sends REFRESH_CONFIG', async () => {
    denySummaryField();
    await firestoreService.updateDeviceSettings('pc-2', { dailyLimitMinutes: 90 });
    const last = mocks.updateDoc.mock.calls[mocks.updateDoc.mock.calls.length - 1][1] as Record<
      string,
      unknown
    >;
    expect(last).toEqual({ dailyLimitMinutes: 90 });
    expect(commandTypes()).toEqual(['REFRESH_CONFIG']);
  });

  it('uses a single write (with summary) when nothing is denied', async () => {
    await firestoreService.updateDeviceSettings('pc-2', { dailyLimitMinutes: 90 });
    expect(mocks.updateDoc).toHaveBeenCalledTimes(1);
    expect(mocks.updateDoc.mock.calls[0][1]).toHaveProperty('lastActionSummary');
  });

  it('still throws (and sends no command) when the real settings fields are denied', async () => {
    mocks.updateDoc.mockImplementation(async () => {
      throw permissionDenied();
    });
    await expect(
      firestoreService.updateDeviceSettings('pc-2', { dailyLimitMinutes: 90 }),
    ).rejects.toThrow(/permissions/);
    expect(mocks.addDoc).not.toHaveBeenCalled();
  });

  it('does not retry on non permission errors (e.g. offline)', async () => {
    mocks.updateDoc.mockImplementation(async () => {
      throw Object.assign(new Error('unavailable'), { code: 'unavailable' });
    });
    await expect(firestoreService.setFocusMode('pc-2', 30)).rejects.toThrow(/unavailable/);
    expect(mocks.updateDoc).toHaveBeenCalledTimes(1);
    expect(mocks.addDoc).not.toHaveBeenCalled();
  });
});
