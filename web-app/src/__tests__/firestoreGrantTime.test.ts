import { describe, it, expect, vi, beforeEach } from 'vitest';

const mocks = vi.hoisted(() => {
  const txGet = vi.fn();
  const txUpdate = vi.fn();
  const txSet = vi.fn();
  const runTransaction = vi.fn(async (_db: unknown, cb: (tx: unknown) => Promise<unknown>) => {
    return cb({ get: txGet, update: txUpdate, set: txSet });
  });
  const addDoc = vi.fn(async () => ({ id: 'cmd-outside-tx' }));
  const updateDoc = vi.fn(async () => undefined);
  const doc = vi.fn((...args: unknown[]) => ({ path: args.map(String).join('/') }));
  const collection = vi.fn((...args: unknown[]) => ({ path: args.map(String).join('/') }));
  const serverTimestamp = vi.fn(() => 'SERVER_TS');

  return {
    txGet,
    txUpdate,
    txSet,
    runTransaction,
    addDoc,
    updateDoc,
    doc,
    collection,
    serverTimestamp,
  };
});

vi.mock('firebase/firestore', async (importOriginal) => {
  const actual = await importOriginal<typeof import('firebase/firestore')>();
  return {
    ...actual,
    runTransaction: mocks.runTransaction,
    addDoc: mocks.addDoc,
    updateDoc: mocks.updateDoc,
    doc: mocks.doc,
    collection: mocks.collection,
    serverTimestamp: mocks.serverTimestamp,
  };
});

vi.mock('../services/firebaseClient', () => ({
  firebaseClient: {
    db: { __mockDb: true },
  },
}));

vi.mock('../services/preferencesService', () => ({
  preferencesService: {
    getParentRole: () => 'Mẹ',
  },
}));

import { firestoreService } from '../services/firestoreService';

describe('firestoreService.grantTime atomic reward bank transaction', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('writes GRANT_TIME command inside runTransaction and never calls addDoc outside when useRewardBank=true', async () => {
    mocks.txGet.mockResolvedValue({
      exists: () => true,
      data: () => ({ rewardBankMinutes: 30 }),
    });

    await firestoreService.grantTime({
      deviceId: 'pc-01',
      minutes: 15,
      message: 'Giỏi lắm',
      useRewardBank: true,
    });

    expect(mocks.runTransaction).toHaveBeenCalledTimes(1);
    expect(mocks.txUpdate).toHaveBeenCalledTimes(1);
    expect(mocks.txSet).toHaveBeenCalledTimes(1);
    expect(mocks.txSet).toHaveBeenCalledWith(
      expect.anything(),
      expect.objectContaining({
        type: 'GRANT_TIME',
        status: 'PENDING',
        minutes: 15,
        message: 'Giỏi lắm',
        useRewardBank: true,
        actedBy: 'Mẹ',
      }),
    );
    expect(mocks.addDoc).not.toHaveBeenCalled();
  });

  it('aborts transaction without deducting reward minutes or writing command when balance is insufficient', async () => {
    mocks.txGet.mockResolvedValue({
      exists: () => true,
      data: () => ({ rewardBankMinutes: 10 }),
    });

    await expect(
      firestoreService.grantTime({
        deviceId: 'pc-01',
        minutes: 15,
        useRewardBank: true,
      }),
    ).rejects.toThrow(/Ngân hàng phút thưởng chỉ còn 10 phút/);

    expect(mocks.txUpdate).not.toHaveBeenCalled();
    expect(mocks.txSet).not.toHaveBeenCalled();
    expect(mocks.addDoc).not.toHaveBeenCalled();
  });
});
