import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

/// Persists active remote-shutdown countdown deadlines per `deviceId` in [SharedPreferences]
/// so leaving/re-entering screens or restarting the app keeps the `Hủy tắt máy` banner visible.
class ShutdownRegistry extends ChangeNotifier {
  ShutdownRegistry({DateTime Function()? clock})
      : _clock = clock ?? DateTime.now;

  static final ShutdownRegistry instance = ShutdownRegistry();

  static const String _keyPrefix = 'kidguard_shutdown_deadline_v1_';

  final DateTime Function() _clock;
  final Map<String, DateTime> _deadlines = <String, DateTime>{};

  static String _prefKey(String deviceId) => '$_keyPrefix$deviceId';

  bool get hasAnyPending {
    final now = _clock();
    for (final deadline in _deadlines.values) {
      if (deadline.isAfter(now)) {
        return true;
      }
    }
    return false;
  }

  /// Loads persisted shutdown deadlines from [SharedPreferences] and prunes expired entries.
  Future<void> load() async {
    final prefs = await SharedPreferences.getInstance();
    final now = _clock();
    final keysToRemove = <String>[];
    final loaded = <String, DateTime>{};

    for (final key in prefs.getKeys()) {
      if (!key.startsWith(_keyPrefix)) {
        continue;
      }
      final deviceId = key.substring(_keyPrefix.length);
      if (deviceId.isEmpty) {
        keysToRemove.add(key);
        continue;
      }
      final rawMs = prefs.getInt(key);
      if (rawMs == null || rawMs <= 0) {
        keysToRemove.add(key);
        continue;
      }
      final deadline = DateTime.fromMillisecondsSinceEpoch(rawMs);
      if (!deadline.isAfter(now)) {
        keysToRemove.add(key);
        continue;
      }
      loaded[deviceId] = deadline;
    }

    for (final key in keysToRemove) {
      await prefs.remove(key);
    }

    _deadlines
      ..clear()
      ..addAll(loaded);
    notifyListeners();
  }

  /// Persists a shutdown deadline for [deviceId] and notifies listeners.
  Future<void> set(String deviceId, DateTime deadline) async {
    final trimmedId = deviceId.trim();
    if (trimmedId.isEmpty) {
      return;
    }
    _deadlines[trimmedId] = deadline;
    notifyListeners();
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.setInt(_prefKey(trimmedId), deadline.millisecondsSinceEpoch);
    } catch (e) {
      debugPrint('ShutdownRegistry.set failed to persist ($trimmedId): $e');
    }
  }

  /// Returns the active shutdown deadline for [deviceId], or `null` if missing or expired.
  DateTime? deadlineFor(String deviceId) {
    final deadline = _deadlines[deviceId];
    if (deadline == null) {
      return null;
    }
    if (!deadline.isAfter(_clock())) {
      return null;
    }
    return deadline;
  }

  /// Returns `true` when [deviceId] has an unexpired remote-shutdown countdown.
  bool isPending(String deviceId) => deadlineFor(deviceId) != null;

  /// Returns remaining countdown seconds for [deviceId], clamped to `>= 0`.
  int remainingSeconds(String deviceId) {
    final deadline = deadlineFor(deviceId);
    if (deadline == null) {
      return 0;
    }
    final diff = deadline.difference(_clock()).inSeconds;
    return diff < 0 ? 0 : diff;
  }

  /// Clears any pending shutdown deadline for [deviceId] in memory and storage.
  Future<void> clear(String deviceId) async {
    final trimmedId = deviceId.trim();
    if (trimmedId.isEmpty) {
      return;
    }
    final existed = _deadlines.remove(trimmedId) != null;
    if (existed) {
      notifyListeners();
    }
    try {
      final prefs = await SharedPreferences.getInstance();
      await prefs.remove(_prefKey(trimmedId));
    } catch (e) {
      debugPrint('ShutdownRegistry.clear failed ($trimmedId): $e');
    }
  }

  /// Removes all expired entries from memory and storage.
  /// Returns the number of expired entries removed and notifies listeners once if any were removed.
  Future<int> pruneExpired() async {
    final now = _clock();
    final expiredIds = <String>[];
    _deadlines.forEach((id, deadline) {
      if (!deadline.isAfter(now)) {
        expiredIds.add(id);
      }
    });
    if (expiredIds.isEmpty) {
      return 0;
    }

    for (final id in expiredIds) {
      _deadlines.remove(id);
    }
    notifyListeners();

    try {
      final prefs = await SharedPreferences.getInstance();
      for (final id in expiredIds) {
        await prefs.remove(_prefKey(id));
      }
    } catch (e) {
      debugPrint('ShutdownRegistry.pruneExpired failed: $e');
    }
    return expiredIds.length;
  }
}
