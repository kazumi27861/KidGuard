export const TOTP_STEP_SECONDS = 900; // 15 minutes
export const TOTP_DIGITS = 6;
export const TOTP_SECRET_STORAGE_KEY = 'kidguard_web_totp_secret';

const BASE32_ALPHABET = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';

function rotl32(value: number, bits: number): number {
  return ((value << bits) | (value >>> (32 - bits))) >>> 0;
}

/**
 * Pure JavaScript synchronous SHA-1 (RFC 3174).
 * Works identically in browsers, service workers, and Node/Vitest without async flicker.
 */
export function sha1Bytes(input: Uint8Array): Uint8Array {
  const bitLen = input.length * 8;
  // Pad with 0x80, then zeros until length ≡ 56 (mod 64), then 8-byte big-endian length
  const paddedLen = Math.ceil((input.length + 9) / 64) * 64;
  const padded = new Uint8Array(paddedLen);
  padded.set(input);
  padded[input.length] = 0x80;

  const view = new DataView(padded.buffer);
  const highBits = Math.floor(bitLen / 0x100000000);
  const lowBits = bitLen >>> 0;
  view.setUint32(paddedLen - 8, highBits, false);
  view.setUint32(paddedLen - 4, lowBits, false);

  let h0 = 0x67452301;
  let h1 = 0xefcdab89;
  let h2 = 0x98badcfe;
  let h3 = 0x10325476;
  let h4 = 0xc3d2e1f0;

  const w = new Uint32Array(80);

  for (let offset = 0; offset < paddedLen; offset += 64) {
    for (let i = 0; i < 16; i += 1) {
      w[i] = view.getUint32(offset + i * 4, false);
    }
    for (let i = 16; i < 80; i += 1) {
      w[i] = rotl32(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
    }

    let a = h0;
    let b = h1;
    let c = h2;
    let d = h3;
    let e = h4;

    for (let i = 0; i < 80; i += 1) {
      let f = 0;
      let k = 0;
      if (i < 20) {
        f = (b & c) | (~b & d);
        k = 0x5a827999;
      } else if (i < 40) {
        f = b ^ c ^ d;
        k = 0x6ed9eba1;
      } else if (i < 60) {
        f = (b & c) | (b & d) | (c & d);
        k = 0x8f1bbcdc;
      } else {
        f = b ^ c ^ d;
        k = 0xca62c1d6;
      }

      const temp = (rotl32(a, 5) + f + e + k + w[i]) >>> 0;
      e = d;
      d = c;
      c = rotl32(b, 30);
      b = a;
      a = temp;
    }

    h0 = (h0 + a) >>> 0;
    h1 = (h1 + b) >>> 0;
    h2 = (h2 + c) >>> 0;
    h3 = (h3 + d) >>> 0;
    h4 = (h4 + e) >>> 0;
  }

  const out = new Uint8Array(20);
  const outView = new DataView(out.buffer);
  outView.setUint32(0, h0, false);
  outView.setUint32(4, h1, false);
  outView.setUint32(8, h2, false);
  outView.setUint32(12, h3, false);
  outView.setUint32(16, h4, false);
  return out;
}

/**
 * Pure JavaScript synchronous HMAC-SHA1 (RFC 2104).
 */
export function hmacSha1(key: Uint8Array, message: Uint8Array): Uint8Array {
  const blockSize = 64;
  const normalizedKey = new Uint8Array(blockSize);
  if (key.length > blockSize) {
    normalizedKey.set(sha1Bytes(key));
  } else {
    normalizedKey.set(key);
  }

  const oKeyPad = new Uint8Array(blockSize + 20);
  const iKeyPad = new Uint8Array(blockSize + message.length);

  for (let i = 0; i < blockSize; i += 1) {
    oKeyPad[i] = normalizedKey[i] ^ 0x5c;
    iKeyPad[i] = normalizedKey[i] ^ 0x36;
  }
  iKeyPad.set(message, blockSize);
  const innerHash = sha1Bytes(iKeyPad);
  oKeyPad.set(innerHash, blockSize);
  return sha1Bytes(oKeyPad);
}

/**
 * Encodes bytes into RFC 4648 Base32 (uppercase, no padding).
 */
export function encodeBase32(bytes: Uint8Array): string {
  if (bytes.length === 0) return '';
  let bits = 0;
  let value = 0;
  let output = '';

  for (let i = 0; i < bytes.length; i += 1) {
    value = (value << 8) | bytes[i];
    bits += 8;
    while (bits >= 5) {
      output += BASE32_ALPHABET[(value >>> (bits - 5)) & 0x1f];
      bits -= 5;
    }
  }
  if (bits > 0) {
    output += BASE32_ALPHABET[(value << (5 - bits)) & 0x1f];
  }
  return output;
}

/**
 * Decodes RFC 4648 Base32 (case-insensitive, ignores spaces/hyphens/padding '=').
 */
export function decodeBase32(input: string): Uint8Array {
  const cleaned = input.trim().toUpperCase().replace(/[\s=-]+/g, '');
  if (!cleaned) return new Uint8Array(0);

  const bytes: number[] = [];
  let bits = 0;
  let value = 0;

  for (let i = 0; i < cleaned.length; i += 1) {
    const idx = BASE32_ALPHABET.indexOf(cleaned[i]);
    if (idx === -1) {
      throw new Error(`Invalid Base32 character: ${cleaned[i]}`);
    }
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }

  return new Uint8Array(bytes);
}

/**
 * Generates a cryptographically random Base32 TOTP secret (default 20 bytes = 160 bits = 32 Base32 chars).
 */
export function generateBase32Secret(byteLength = 20): string {
  const bytes = new Uint8Array(Math.max(10, byteLength));
  if (typeof globalThis !== 'undefined' && globalThis.crypto?.getRandomValues) {
    globalThis.crypto.getRandomValues(bytes);
  } else {
    for (let i = 0; i < bytes.length; i += 1) {
      bytes[i] = Math.floor(Math.random() * 256);
    }
  }
  return encodeBase32(bytes);
}

function generateHotpForCounter(keyBytes: Uint8Array, counter: number, digits: number): string {
  const counterBytes = new Uint8Array(8);
  const view = new DataView(counterBytes.buffer);
  const high = Math.floor(counter / 0x100000000);
  const low = counter >>> 0;
  view.setUint32(0, high, false);
  view.setUint32(4, low, false);

  const hash = hmacSha1(keyBytes, counterBytes);
  const offset = hash[hash.length - 1] & 0x0f;
  const binary =
    ((hash[offset] & 0x7f) << 24) |
    ((hash[offset + 1] & 0xff) << 16) |
    ((hash[offset + 2] & 0xff) << 8) |
    (hash[offset + 3] & 0xff);

  const mod = 10 ** digits;
  return String(binary % mod).padStart(digits, '0');
}

/**
 * Generates an RFC 6238 TOTP code (HMAC-SHA1, 6 digits, 900s = 15-minute window by default).
 */
export function generateTotpCode(
  secret: string,
  utcDate: Date = new Date(),
  stepSeconds: number = TOTP_STEP_SECONDS,
  digits: number = TOTP_DIGITS,
): string {
  const keyBytes = decodeBase32(secret);
  if (keyBytes.length === 0) {
    throw new Error('TOTP secret must not be empty.');
  }
  const unixSeconds = Math.floor(utcDate.getTime() / 1000);
  const counter = Math.floor(unixSeconds / stepSeconds);
  return generateHotpForCounter(keyBytes, counter, digits);
}

/**
 * Returns remaining seconds (1..stepSeconds) in the current TOTP window.
 */
export function getTotpRemainingSeconds(
  utcDate: Date = new Date(),
  stepSeconds: number = TOTP_STEP_SECONDS,
): number {
  const unixSeconds = Math.floor(utcDate.getTime() / 1000);
  const mod = ((unixSeconds % stepSeconds) + stepSeconds) % stepSeconds;
  return stepSeconds - mod;
}

function constantTimeEquals(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i += 1) {
    diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  }
  return diff === 0;
}

/**
 * Verifies an RFC 6238 TOTP code within ±toleranceSteps windows (default ±1 step).
 */
export function verifyTotpCode(
  secret: string,
  code: string,
  utcDate: Date = new Date(),
  toleranceSteps = 1,
  stepSeconds: number = TOTP_STEP_SECONDS,
  digits: number = TOTP_DIGITS,
): boolean {
  const cleanCode = code.replace(/\s+/g, '').trim();
  if (cleanCode.length !== digits || !/^\d+$/.test(cleanCode)) {
    return false;
  }

  let keyBytes: Uint8Array;
  try {
    keyBytes = decodeBase32(secret);
  } catch {
    return false;
  }
  if (keyBytes.length === 0) return false;

  const unixSeconds = Math.floor(utcDate.getTime() / 1000);
  const baseCounter = Math.floor(unixSeconds / stepSeconds);
  const safeTolerance = Math.max(0, Math.floor(toleranceSteps));

  let matched = false;
  for (let delta = -safeTolerance; delta <= safeTolerance; delta += 1) {
    const candidateCounter = baseCounter + delta;
    if (candidateCounter < 0) continue;
    const expected = generateHotpForCounter(keyBytes, candidateCounter, digits);
    if (constantTimeEquals(cleanCode, expected)) {
      matched = true;
    }
  }
  return matched;
}

export function formatTotpCode(code: string): string {
  const digits = code.replace(/\D/g, '');
  if (digits.length === 6) {
    return `${digits.slice(0, 3)} ${digits.slice(3)}`;
  }
  return digits;
}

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

export function cacheTotpSecret(secret: string): void {
  const clean = secret.trim();
  if (!clean) return;
  const storage = getStorage();
  if (!storage) return;
  try {
    storage.setItem(TOTP_SECRET_STORAGE_KEY, clean);
  } catch {
    // Ignore storage errors
  }
}

export function getCachedTotpSecret(): string {
  const storage = getStorage();
  if (!storage) return '';
  try {
    return (storage.getItem(TOTP_SECRET_STORAGE_KEY) ?? '').trim();
  } catch {
    return '';
  }
}

export function clearCachedTotpSecret(): void {
  const storage = getStorage();
  if (!storage) return;
  try {
    storage.removeItem(TOTP_SECRET_STORAGE_KEY);
  } catch {
    // Ignore
  }
}
