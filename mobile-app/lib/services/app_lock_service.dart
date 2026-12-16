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
