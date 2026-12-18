const STORAGE_KEY = 'kidguard_pending_shutdowns_v1';

type ShutdownMap = Record<string, number>;

function getStorage(): Storage | null {
  try {
    if (typeof globalThis === 'undefined' || !('localStorage' in globalThis)) {
      return null;
    }
    return globalThis.localStorage ?? null;
  } catch {
    return null;
  }
}

function readRawMap(): ShutdownMap {
  const storage = getStorage();
  if (!storage) return {};
  try {
    const raw = storage.getItem(STORAGE_KEY);
    if (!raw) return {};
    const parsed: unknown = JSON.parse(raw);
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
      return {};
    }
    const result: ShutdownMap = {};
    for (const [key, val] of Object.entries(parsed as Record<string, unknown>)) {
      const id = key.trim();
      if (id && typeof val === 'number' && Number.isFinite(val) && val > 0) {
        result[id] = Math.round(val);
      }
    }
    return result;
  } catch {
    return {};
  }
}

function writeRawMap(map: ShutdownMap): void {
  const storage = getStorage();
  if (!storage) return;
  try {
    if (Object.keys(map).length === 0) {
      storage.removeItem(STORAGE_KEY);
    } else {
      storage.setItem(STORAGE_KEY, JSON.stringify(map));
    }
  } catch {
    // Defensive against private browsing / quota errors
  }
}

export const shutdownRegistry = {
  storageKey: STORAGE_KEY,

  set(deviceId: string, deadlineMs: number, nowMs: number = Date.now()): void {
    const cleanId = deviceId.trim();
    if (!cleanId || !Number.isFinite(deadlineMs)) return;
    const rounded = Math.round(deadlineMs);
    const active = this.pruneExpired(nowMs);
    if (rounded <= nowMs) {
      delete active[cleanId];
    } else {
      active[cleanId] = rounded;
    }
    writeRawMap(active);
  },

  get(deviceId: string, nowMs: number = Date.now()): number | null {
    const cleanId = deviceId.trim();
    if (!cleanId) return null;
    const active = this.pruneExpired(nowMs);
    const deadline = active[cleanId];
    return typeof deadline === 'number' && deadline > nowMs ? deadline : null;
  },

  clear(deviceId: string): void {
    const cleanId = deviceId.trim();
    if (!cleanId) return;
    const current = readRawMap();
    if (!(cleanId in current)) return;
    delete current[cleanId];
    writeRawMap(current);
  },

  pruneExpired(nowMs: number = Date.now()): ShutdownMap {
    const current = readRawMap();
    const next: ShutdownMap = {};
    let changed = false;
    for (const [id, deadline] of Object.entries(current)) {
      if (deadline > nowMs) {
        next[id] = deadline;
      } else {
        changed = true;
      }
    }
    if (changed) {
      writeRawMap(next);
    }
    return next;
  },

  listActive(nowMs: number = Date.now()): ShutdownMap {
    return this.pruneExpired(nowMs);
  },
};
