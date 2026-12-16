import 'package:cloud_firestore/cloud_firestore.dart';

/// Per-day summary entry stored under "devices/{deviceId}.weeklyHistory[yyyy-MM-dd]".
class DailyHistoryEntry {
  const DailyHistoryEntry({
    this.activeSeconds = 0,
    this.blockedCount = 0,
  });

  final int activeSeconds;
  final int blockedCount;

  factory DailyHistoryEntry.fromMap(Map<Object?, Object?> map) {
    final activeRaw = map['activeSeconds'];
    final blockedRaw = map['blockedCount'];
    return DailyHistoryEntry(
      activeSeconds: activeRaw is num ? activeRaw.toInt() : 0,
      blockedCount: blockedRaw is num ? blockedRaw.toInt() : 0,
    );
  }
}

/// Represents a child PC device status stored at Firestore "devices/{deviceId}".
class DeviceStatus {
  const DeviceStatus({
    required this.deviceId,
    required this.deviceName,
    required this.isOnline,
    required this.lastHeartbeat,
    required this.currentApp,
    required this.currentWindowTitle,
    required this.activeSeconds,
    required this.breakSeconds,
    required this.bonusSeconds,
    required this.isAlertShowing,
    required this.extraTimeRequestedAt,
    this.dailyDate = '',
    this.dailyTotalActiveSeconds = 0,
    this.dailyAppUsage = const <String, int>{},
    this.weeklyUsage = const <String, int>{},
    this.weeklyHistory = const <String, DailyHistoryEntry>{},
    this.customMaxContinuousMinutes,
    this.customResetBreakMinutes,
    this.dailyQuotaEnabled,
    this.weekdayDailyLimitMinutes,
    this.weekendDailyLimitMinutes,
    this.customWeekdayQuotaMinutes,
    this.customWeekendQuotaMinutes,
    this.curfewEnabled = false,
    this.curfewStart = '22:00',
    this.curfewEnd = '06:00',
    this.weekendCurfewStart,
    this.weekendCurfewEnd,
    this.curfewAction = 'LOCK_SCREEN',
    this.isLockedByParent = false,
    this.focusModeUntil,
    this.parentModeUntil,
    this.rewardBankMinutes = 0,
    this.lastActionSummary = '',
  });

  final String deviceId;
  final String deviceName;
  final bool isOnline;
  final DateTime? lastHeartbeat;
  final String currentApp;
  final String currentWindowTitle;
  final int activeSeconds;
  final int breakSeconds;
  final int bonusSeconds;
  final bool isAlertShowing;
  final DateTime? extraTimeRequestedAt;
  final String dailyDate;
  final int dailyTotalActiveSeconds;
  final Map<String, int> dailyAppUsage;
  final Map<String, int> weeklyUsage;
  final Map<String, DailyHistoryEntry> weeklyHistory;
  final int? customMaxContinuousMinutes;
  final int? customResetBreakMinutes;
  final bool? dailyQuotaEnabled;
  final int? weekdayDailyLimitMinutes;
  final int? weekendDailyLimitMinutes;
  final int? customWeekdayQuotaMinutes;
  final int? customWeekendQuotaMinutes;
  final bool curfewEnabled;
  final String curfewStart;
  final String curfewEnd;
  final String? weekendCurfewStart;
  final String? weekendCurfewEnd;
  final String curfewAction;
  final bool isLockedByParent;
  final DateTime? focusModeUntil;
  final DateTime? parentModeUntil;
  final int rewardBankMinutes;
  final String lastActionSummary;

  factory DeviceStatus.fromFirestore(
    DocumentSnapshot<Map<String, dynamic>> doc,
  ) {
    final data = doc.data() ?? const <String, dynamic>{};
    return DeviceStatus(
      deviceId: _readString(data['deviceId'], fallback: doc.id),
      deviceName: _readString(data['deviceName'], fallback: doc.id),
      isOnline: data['isOnline'] == true,
      lastHeartbeat: _readTimestamp(data['lastHeartbeat']),
      currentApp: _readString(data['currentApp']),
      currentWindowTitle: _readString(data['currentWindowTitle']),
      activeSeconds: _readInt(data['activeSeconds']),
      breakSeconds: _readInt(data['breakSeconds']),
      bonusSeconds: _readInt(data['bonusSeconds']),
      isAlertShowing: data['isAlertShowing'] == true,
      extraTimeRequestedAt: _readTimestamp(data['extraTimeRequestedAt']),
      dailyDate: _readString(data['dailyDate']),
      dailyTotalActiveSeconds: _readInt(data['dailyTotalActiveSeconds']),
      dailyAppUsage: _readIntMap(data['dailyAppUsage']),
      weeklyUsage: _readIntMap(data['weeklyUsage']),
      weeklyHistory: _readWeeklyHistory(data['weeklyHistory']),
      customMaxContinuousMinutes: _readNullableInt(
        data['customMaxContinuousMinutes'],
      ),
      customResetBreakMinutes: _readNullableInt(
        data['customResetBreakMinutes'],
      ),
      dailyQuotaEnabled: data['dailyQuotaEnabled'] is bool
          ? data['dailyQuotaEnabled'] as bool
          : null,
      weekdayDailyLimitMinutes: _readNullableInt(
        data['customWeekdayQuotaMinutes'] ?? data['weekdayDailyLimitMinutes'],
      ),
      weekendDailyLimitMinutes: _readNullableInt(
        data['customWeekendQuotaMinutes'] ?? data['weekendDailyLimitMinutes'],
      ),
      customWeekdayQuotaMinutes: _readNullableInt(
        data['customWeekdayQuotaMinutes'] ?? data['weekdayDailyLimitMinutes'],
      ),
      customWeekendQuotaMinutes: _readNullableInt(
        data['customWeekendQuotaMinutes'] ?? data['weekendDailyLimitMinutes'],
      ),
      curfewEnabled: data['curfewEnabled'] == true,
      curfewStart: _readString(data['curfewStart'], fallback: '22:00'),
      curfewEnd: _readString(data['curfewEnd'], fallback: '06:00'),
      weekendCurfewStart: _readNullableString(data['weekendCurfewStart']),
      weekendCurfewEnd: _readNullableString(data['weekendCurfewEnd']),
      curfewAction: _readString(data['curfewAction'], fallback: 'LOCK_SCREEN'),
      isLockedByParent: data['isLockedByParent'] == true,
      focusModeUntil: _readTimestamp(data['focusModeUntil']),
      parentModeUntil: _readTimestamp(data['parentModeUntil']),
      rewardBankMinutes: _readInt(data['rewardBankMinutes']).clamp(0, 99999),
      lastActionSummary: _readString(data['lastActionSummary']),
    );
  }

  bool isInFocusMode(DateTime now) {
    return focusModeUntil != null && focusModeUntil!.isAfter(now);
  }

  int remainingFocusMinutes(DateTime now) {
    if (focusModeUntil == null || !focusModeUntil!.isAfter(now)) {
      return 0;
    }
    final remainingSec = focusModeUntil!.difference(now).inSeconds;
    return (remainingSec / 60).ceil().clamp(1, 999);
  }

  bool isInParentMode(DateTime now) {
    return parentModeUntil != null && parentModeUntil!.isAfter(now);
  }

  int remainingParentModeMinutes(DateTime now) {
    if (parentModeUntil == null || !parentModeUntil!.isAfter(now)) {
      return 0;
    }
    final remainingSec = parentModeUntil!.difference(now).inSeconds;
    return (remainingSec / 60).ceil().clamp(1, 999);
  }

  /// Considered online only if [isOnline] is true and [lastHeartbeat] is within the last 90 seconds.
  bool isEffectivelyOnline(DateTime now) {
    if (!isOnline || lastHeartbeat == null) {
      return false;
    }
    return now.difference(lastHeartbeat!).inSeconds <= 90;
  }

  bool get needsAttention => extraTimeRequestedAt != null || isAlertShowing;

  int effectiveMaxContinuousMinutes(int globalDefault) {
    final custom = customMaxContinuousMinutes;
    return (custom != null && custom > 0) ? custom : globalDefault;
  }

  int effectiveResetBreakMinutes(int globalDefault) {
    final custom = customResetBreakMinutes;
    return (custom != null && custom > 0) ? custom : globalDefault;
  }

  bool effectiveDailyQuotaEnabled(bool globalDefault) {
    return dailyQuotaEnabled ?? globalDefault;
  }

  int effectiveWeekdayDailyLimitMinutes(int globalDefault) {
    final custom = customWeekdayQuotaMinutes ?? weekdayDailyLimitMinutes;
    return (custom != null && custom > 0) ? custom : globalDefault;
  }

  int effectiveWeekendDailyLimitMinutes(int globalDefault) {
    final custom = customWeekendQuotaMinutes ?? weekendDailyLimitMinutes;
    return (custom != null && custom > 0) ? custom : globalDefault;
  }

  int limitSeconds(int maxContinuousMinutes) {
    final baseMinutes = maxContinuousMinutes > 0 ? maxContinuousMinutes : 30;
    return (baseMinutes * 60) + bonusSeconds;
  }

  double progress(int maxContinuousMinutes) {
    final limit = limitSeconds(maxContinuousMinutes);
    if (limit <= 0) {
      return 0;
    }
    return (activeSeconds / limit).clamp(0.0, 1.0);
  }

  static String _readString(Object? value, {String fallback = ''}) {
    if (value is String && value.trim().isNotEmpty) {
      return value.trim();
    }
    return fallback;
  }

  static String? _readNullableString(Object? value) {
    if (value is String && value.trim().isNotEmpty) {
      return value.trim();
    }
    return null;
  }

  static int _readInt(Object? value) {
    if (value is int) {
      return value;
    }
    if (value is num) {
      return value.toInt();
    }
    return 0;
  }

  static int? _readNullableInt(Object? value) {
    if (value is int) {
      return value;
    }
    if (value is num) {
      return value.toInt();
    }
    return null;
  }

  static Map<String, int> _readIntMap(Object? value) {
    if (value is! Map) {
      return const <String, int>{};
    }
    final result = <String, int>{};
    value.forEach((key, val) {
      if (key is String && key.trim().isNotEmpty && val is num) {
        result[key.trim()] = val.toInt();
      }
    });
    return Map<String, int>.unmodifiable(result);
  }

  static Map<String, DailyHistoryEntry> _readWeeklyHistory(Object? value) {
    if (value is! Map) {
      return const <String, DailyHistoryEntry>{};
    }
    final result = <String, DailyHistoryEntry>{};
    value.forEach((key, val) {
      if (key is String && key.trim().isNotEmpty && val is Map) {
        result[key.trim()] = DailyHistoryEntry.fromMap(val);
      }
    });
    return Map<String, DailyHistoryEntry>.unmodifiable(result);
  }

  static DateTime? _readTimestamp(Object? value) {
    if (value is Timestamp) {
      return value.toDate();
    }
    return null;
  }
}
