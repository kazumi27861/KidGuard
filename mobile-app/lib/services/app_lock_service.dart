import 'dart:convert';

import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:local_auth/local_auth.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'firestore_service.dart';

/// Manages the local App Lock preference, biometric prompt, and parent PIN verification.
class AppLockService {
  AppLockService._();

  static final AppLockService instance = AppLockService._();

  static const String prefKeyAppLockEnabled = 'app_lock_enabled';
  static const String _prefKeyCachedParentPinHash = 'cached_parent_pin_hash';
  static const String _defaultPin = '1234';

  final LocalAuthentication _localAuth = LocalAuthentication();

  /// Reactive state of whether App Lock is enabled on this device.
  final ValueNotifier<bool> isEnabledNotifier = ValueNotifier<bool>(false);

  SharedPreferences? _prefs;
  bool _initialized = false;

  bool get isEnabled => isEnabledNotifier.value;

  Future<void> initialize() async {
    if (_initialized) {
      return;
    }
    try {
      final prefs = await SharedPreferences.getInstance();
      _prefs = prefs;
      isEnabledNotifier.value = prefs.getBool(prefKeyAppLockEnabled) ?? false;
    } catch (_) {
      isEnabledNotifier.value = false;
    }
    _initialized = true;
  }

  Future<void> setEnabled(bool enabled) async {
    final prefs = await _getPrefs();
    await prefs?.setBool(prefKeyAppLockEnabled, enabled);
    isEnabledNotifier.value = enabled;
  }

  Future<void> cacheParentPinHash(String hash) async {
    final normalized = hash.trim().toLowerCase();
    if (normalized.isEmpty) {
      return;
    }
    final prefs = await _getPrefs();
    await prefs?.setString(_prefKeyCachedParentPinHash, normalized);
  }

  Future<bool> canUseBiometrics() async {
    try {
      final supported = await _localAuth.isDeviceSupported();
      if (supported) {
        return true;
      }
      return await _localAuth.canCheckBiometrics;
    } catch (_) {
      return false;
    }
  }

  Future<bool> authenticateWithBiometrics() async {
    try {
      final supported = await canUseBiometrics();
      if (!supported) {
        return false;
      }
      return await _localAuth.authenticate(
        localizedReason: 'Xác thực vân tay hoặc sinh trắc học để mở KidGuard',
        biometricOnly: false,
        persistAcrossBackgrounding: true,
      );
    } on LocalAuthException {
      return false;
    } catch (_) {
      return false;
    }
  }

  Future<bool> verifyParentPin(String rawPin) async {
    final trimmed = rawPin.trim();
    if (trimmed.isEmpty) {
      return false;
    }

    final expectedHash = await _resolveExpectedPinHash();
    final inputHash = hashPin(trimmed);
    return inputHash == expectedHash;
  }

  static const Set<String> _weakPins = <String>{
    '1234', '0000', '1111', '2222', '3333', '4444', '5555',
    '6666', '7777', '8888', '9999', '4321', '123456', '000000', '111111', '654321',
  };

  /// Returns true when [pin] is empty or a commonly guessed weak/default PIN.
  static bool isWeakPin(String? pin) {
    final trimmed = pin?.trim() ?? '';
    return trimmed.isEmpty || _weakPins.contains(trimmed);
  }

  /// Validates a newly configured parent PIN (4-6 ASCII digits, non-weak).
  /// Returns a Vietnamese error message when invalid, or `null` when valid.
  static String? validateNewParentPin(String? pin) {
    final trimmed = pin?.trim() ?? '';
    if (!RegExp(r'^\d{4,6}$').hasMatch(trimmed)) {
      return 'Mã PIN phụ huynh mới phải gồm từ 4 đến 6 chữ số.';
    }
    if (_weakPins.contains(trimmed)) {
      return 'Mã PIN này quá dễ đoán (không dùng 1234, 0000, 1111...). Vui lòng chọn mã PIN riêng khó đoán hơn.';
    }
    return null;
  }

  /// Returns true if [hash] matches a known weak/default PIN (used to warn legacy families).
  static bool isLegacyWeakPinHash(String? hash) {
    final normalized = hash?.trim().toLowerCase() ?? '';
    if (normalized.isEmpty) {
      return false;
    }
    for (final weak in _weakPins) {
      if (hashPin(weak) == normalized) {
        return true;
      }
    }
    return false;
  }

  static String hashPin(String pin) {
    return sha256.convert(utf8.encode(pin)).toString().toLowerCase();
  }

  Future<String> _resolveExpectedPinHash() async {
    try {
      final remoteHash = await FirestoreService.instance
          .fetchParentPinHash()
          .timeout(const Duration(seconds: 4));
      if (remoteHash.isNotEmpty) {
        await cacheParentPinHash(remoteHash);
        return remoteHash;
      }
    } catch (_) {
      // Fall back to cached hash or default PIN hash when offline or timed out.
    }

    final prefs = await _getPrefs();
    final cached = prefs?.getString(_prefKeyCachedParentPinHash)?.trim().toLowerCase() ?? '';
    if (cached.isNotEmpty) {
      return cached;
    }

    return hashPin(_defaultPin);
  }

  Future<SharedPreferences?> _getPrefs() async {
    if (_prefs != null) {
      return _prefs;
    }
    try {
      _prefs = await SharedPreferences.getInstance();
    } catch (_) {
      return null;
    }
    return _prefs;
  }
}
