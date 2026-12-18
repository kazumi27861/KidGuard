import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Cross-platform RFC 6238 TOTP (HMAC-SHA1, 6 digits, 15-minute step) generator and offline secret cache.
///
/// Produces byte-for-byte identical 6-digit codes across KidGuard PC Agent (.NET),
/// KidGuard Android (Flutter), and KidGuard Web App (TypeScript).
class TotpGenerator {
  TotpGenerator._();

  static const int defaultStepSeconds = 900; // 15 minutes
  static const int defaultDigits = 6;
  static const String _base32Alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  static const String _prefsSecretKey = 'kidguard_parent_totp_secret_v1';

  /// Live notifier holding the latest known Base32 TOTP secret (online or offline cache).
  static final ValueNotifier<String?> cachedSecretNotifier =
      ValueNotifier<String?>(null);

  /// Generates a cryptographically secure random Base32 secret (default 20 bytes = 160 bits).
  static String generateBase32Secret({int byteLength = 20}) {
    if (byteLength <= 0) {
      throw ArgumentError.value(byteLength, 'byteLength', 'Must be positive');
    }
    final rng = Random.secure();
    final bytes = Uint8List(byteLength);
    for (var i = 0; i < byteLength; i++) {
      bytes[i] = rng.nextInt(256);
    }
    return encodeBase32(bytes);
  }

  /// Encodes raw [bytes] into an unpadded uppercase RFC 4648 Base32 string.
  static String encodeBase32(Uint8List bytes) {
    if (bytes.isEmpty) {
      return '';
    }
    final out = StringBuffer();
    var buffer = 0;
    var bitsLeft = 0;

    for (final byte in bytes) {
      buffer = (buffer << 8) | (byte & 0xff);
      bitsLeft += 8;
      while (bitsLeft >= 5) {
        final index = (buffer >> (bitsLeft - 5)) & 0x1f;
        bitsLeft -= 5;
        out.write(_base32Alphabet[index]);
      }
    }

    if (bitsLeft > 0) {
      final index = (buffer << (5 - bitsLeft)) & 0x1f;
      out.write(_base32Alphabet[index]);
    }
    return out.toString();
  }

  /// Decodes an RFC 4648 Base32 string (ignoring spaces, hyphens, and `=` padding).
  static Uint8List decodeBase32(String input) {
    final cleaned = input
        .toUpperCase()
        .replaceAll(RegExp(r'[\s\-=]'), '');
    if (cleaned.isEmpty) {
      throw const FormatException('Base32 secret must not be empty.');
    }

    final output = <int>[];
    var buffer = 0;
    var bitsLeft = 0;

    for (var i = 0; i < cleaned.length; i++) {
      final ch = cleaned[i];
      final val = _base32Alphabet.indexOf(ch);
      if (val < 0) {
        throw FormatException('Invalid Base32 character: "$ch"');
      }
      buffer = (buffer << 5) | val;
      bitsLeft += 5;
      if (bitsLeft >= 8) {
        bitsLeft -= 8;
        output.add((buffer >> bitsLeft) & 0xff);
      }
    }

    if (output.isEmpty) {
      throw const FormatException('Base32 secret decoded to 0 bytes.');
    }
    return Uint8List.fromList(output);
  }

  /// Generates a zero-padded RFC 6238 TOTP code for [secret] at [utcNow].
  static String generateCode(
    String secret,
    DateTime utcNow, {
    int stepSeconds = defaultStepSeconds,
    int digits = defaultDigits,
  }) {
    if (stepSeconds <= 0) {
      throw ArgumentError.value(stepSeconds, 'stepSeconds', 'Must be positive');
    }
    if (digits < 4 || digits > 9) {
      throw ArgumentError.value(digits, 'digits', 'Must be between 4 and 9');
    }

    final keyBytes = decodeBase32(secret);
    final unixSeconds = _unixSeconds(utcNow);
    final counter = _floorDiv(unixSeconds, stepSeconds);

    final counterBytes = Uint8List(8);
    var value = counter;
    for (var i = 7; i >= 0; i--) {
      counterBytes[i] = value & 0xff;
      value = value >> 8;
    }

    final hmac = Hmac(sha1, keyBytes);
    final hash = hmac.convert(counterBytes).bytes;
    final offset = hash[hash.length - 1] & 0x0f;

    final binary = ((hash[offset] & 0x7f) << 24) |
        ((hash[offset + 1] & 0xff) << 16) |
        ((hash[offset + 2] & 0xff) << 8) |
        (hash[offset + 3] & 0xff);

    var modulo = 1;
    for (var i = 0; i < digits; i++) {
      modulo *= 10;
    }

    final otp = binary % modulo;
    return otp.toString().padLeft(digits, '0');
  }

  /// Returns how many seconds remain until the current TOTP time step rolls over (`1..stepSeconds`).
  static int remainingSecondsInStep(
    DateTime utcNow, {
    int stepSeconds = defaultStepSeconds,
  }) {
    if (stepSeconds <= 0) {
      throw ArgumentError.value(stepSeconds, 'stepSeconds', 'Must be positive');
    }
    final unixSeconds = _unixSeconds(utcNow);
    final elapsed = unixSeconds % stepSeconds;
    final normalizedElapsed = elapsed < 0 ? elapsed + stepSeconds : elapsed;
    return stepSeconds - normalizedElapsed;
  }

  /// Verifies [code] against [secret] at [utcNow] within ±[toleranceSteps] steps using constant-time comparison.
  static bool verifyCode(
    String secret,
    String code,
    DateTime utcNow, {
    int stepSeconds = defaultStepSeconds,
    int toleranceSteps = 1,
    int digits = defaultDigits,
  }) {
    final normalizedCode = code.replaceAll(RegExp(r'[\s\-]'), '');
    if (normalizedCode.length != digits ||
        !RegExp(r'^\d+$').hasMatch(normalizedCode)) {
      return false;
    }
    if (secret.trim().isEmpty) {
      return false;
    }

    final safeTolerance = toleranceSteps < 0 ? 0 : toleranceSteps;
    final baseUtc = utcNow.toUtc();
    var matched = false;

    try {
      for (var stepOffset = -safeTolerance;
          stepOffset <= safeTolerance;
          stepOffset++) {
        final targetUtc = baseUtc.add(
          Duration(seconds: stepOffset * stepSeconds),
        );
        final expected = generateCode(
          secret,
          targetUtc,
          stepSeconds: stepSeconds,
          digits: digits,
        );
        if (_constantTimeEquals(expected, normalizedCode)) {
          matched = true;
        }
      }
    } on FormatException {
      return false;
    }

    return matched;
  }

  /// Formats a 6-digit code with a center space for legibility (`123456` -> `123 456`).
  static String formatDisplayCode(String code) {
    final cleaned = code.replaceAll(RegExp(r'\s+'), '');
    if (cleaned.length == 6) {
      return '${cleaned.substring(0, 3)} ${cleaned.substring(3)}';
    }
    return cleaned;
  }

  /// Loads the offline-cached TOTP secret from [SharedPreferences] into [cachedSecretNotifier].
  static Future<String?> loadCachedSecret() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final saved = prefs.getString(_prefsSecretKey)?.trim();
      final value = (saved != null && saved.isNotEmpty) ? saved : null;
      cachedSecretNotifier.value = value;
      return value;
    } catch (e) {
      debugPrint('TotpGenerator.loadCachedSecret failed: $e');
      return cachedSecretNotifier.value;
    }
  }

  /// Persists [secret] locally so parents can generate 6-digit codes 100% offline.
  static Future<void> cacheSecret(String? secret) async {
    final trimmed = secret?.trim();
    if (trimmed == null || trimmed.isEmpty) {
      return;
    }
    if (cachedSecretNotifier.value == trimmed) {
      // Still ensure SharedPreferences has it if not written yet; cheap check below.
    } else {
      cachedSecretNotifier.value = trimmed;
    }
    try {
      final prefs = await SharedPreferences.getInstance();
      if (prefs.getString(_prefsSecretKey) != trimmed) {
        await prefs.setString(_prefsSecretKey, trimmed);
      }
    } catch (e) {
      debugPrint('TotpGenerator.cacheSecret failed: $e');
    }
  }

  /// Clears the cached TOTP secret (e.g., on sign-out or project switch).
  static Future<void> clearCachedSecret() async {
    cachedSecretNotifier.value = null;
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.remove(_prefsSecretKey);
    } catch (e) {
      debugPrint('TotpGenerator.clearCachedSecret failed: $e');
    }
  }

  static int _unixSeconds(DateTime dt) {
    final ms = dt.toUtc().millisecondsSinceEpoch;
    return _floorDiv(ms, 1000);
  }

  static int _floorDiv(int a, int b) {
    final q = a ~/ b;
    final r = a % b;
    if (r != 0 && ((a < 0) != (b < 0))) {
      return q - 1;
    }
    return q;
  }

  static bool _constantTimeEquals(String a, String b) {
    if (a.length != b.length) {
      return false;
    }
    var diff = 0;
    for (var i = 0; i < a.length; i++) {
      diff |= a.codeUnitAt(i) ^ b.codeUnitAt(i);
    }
    return diff == 0;
  }
}
