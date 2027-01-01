import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:intl/intl.dart';

/// One-day temporary exception stored under "devices/{deviceId}.todayOverride" (auto-expires after 00:00).
class TodayOverride {
  const TodayOverride({
    required this.date,
    this.extraQuotaMinutes = 0,
    this.bedtimeExtensionMinutes = 0,
    this.disableBedtimeToday = false,
    this.updatedBy = '',
  });

  final String date;
  final int extraQuotaMinutes;
  final int bedtimeExtensionMinutes;
  final bool disableBedtimeToday;
  final String updatedBy;

  bool get hasAnyChange =>
      extraQuotaMinutes > 0 ||
      bedtimeExtensionMinutes > 0 ||
      disableBedtimeToday;

  bool isActiveForDate(DateTime localNow) {
    if (!hasAnyChange) {
      return false;
    }
    final todayStr = DateFormat('yyyy-MM-dd').format(localNow);
    return date.trim() == todayStr;
  }

  factory TodayOverride.fromMap(Map<dynamic, dynamic> map) {
    final rawDate = map['date'];
    final rawExtra = map['extraQuotaMinutes'];
    final rawBedtimeExt = map['bedtimeExtensionMinutes'];
    final rawUpdatedBy = map['updatedBy'];
    return TodayOverride(
      date: rawDate is String ? rawDate.trim() : '',
      extraQuotaMinutes: rawExtra is num ? rawExtra.toInt().clamp(0, 720) : 0,
      bedtimeExtensionMinutes: rawBedtimeExt is num
          ? rawBedtimeExt.toInt().clamp(0, 360)
          : 0,
      disableBedtimeToday: map['disableBedtimeToday'] == true,
      updatedBy: rawUpdatedBy is String ? rawUpdatedBy.trim() : '',
    );
  }

  Map<String, dynamic> toMap() {
    return <String, dynamic>{
      'date': date,
      'extraQuotaMinutes': extraQuotaMinutes,
      'bedtimeExtensionMinutes': bedtimeExtensionMinutes,
      'disableBedtimeToday': disableBedtimeToday,
      'updatedBy': updatedBy,
    };
  }
}

/// Child approval request stored under "devices/{deviceId}.pendingApprovalRequests".
class ApprovalRequest {
  const ApprovalRequest({
    required this.requestId,
    required this.type,
    required this.target,
    this.fileSha256,
    this.reason = '',
    this.createdAtUtc,
    this.status = 'PENDING',
    this.resolvedBy,
    this.resolvedAtUtc,
  });

  final String requestId;
  final String type; // FILE_EXEC | WEB_DOMAIN
  final String target;
  final String? fileSha256;
  final String reason;
  final DateTime? createdAtUtc;
  final String status; // PENDING | APPROVED_ONCE | APPROVED_ALWAYS | DENIED
  final String? resolvedBy;
  final DateTime? resolvedAtUtc;

  bool get isPending => status.trim().toUpperCase() == 'PENDING';
  bool get isFileExec => type.trim().toUpperCase() == 'FILE_EXEC';
  bool get isWebDomain => type.trim().toUpperCase() == 'WEB_DOMAIN';

  ApprovalRequest copyWith({
    String? status,
    String? resolvedBy,
    DateTime? resolvedAtUtc,
  }) {
    return ApprovalRequest(
      requestId: requestId,
      type: type,
      target: target,
      fileSha256: fileSha256,
      reason: reason,
      createdAtUtc: createdAtUtc,
      status: status ?? this.status,
      resolvedBy: resolvedBy ?? this.resolvedBy,
      resolvedAtUtc: resolvedAtUtc ?? this.resolvedAtUtc,
    );
  }

  factory ApprovalRequest.fromMap(Map<dynamic, dynamic> map) {
    final rawId = map['requestId'];
    final rawType = map['type'];
    final rawTarget = map['target'];
    final rawSha = map['fileSha256'];
    final rawReason = map['reason'];
    final rawStatus = map['status'];
    final rawResolvedBy = map['resolvedBy'];

    return ApprovalRequest(
      requestId: rawId is String ? rawId.trim() : '',
      type: rawType is String && rawType.trim().isNotEmpty
          ? rawType.trim().toUpperCase()
          : 'FILE_EXEC',
      target: rawTarget is String ? rawTarget.trim() : '',
      fileSha256: rawSha is String && rawSha.trim().isNotEmpty
          ? rawSha.trim()
          : null,
      reason: rawReason is String ? rawReason.trim() : '',
      createdAtUtc: DeviceStatus._readTimestamp(map['createdAtUtc']),
      status: rawStatus is String && rawStatus.trim().isNotEmpty
          ? rawStatus.trim().toUpperCase()
          : 'PENDING',
      resolvedBy: rawResolvedBy is String && rawResolvedBy.trim().isNotEmpty
          ? rawResolvedBy.trim()
          : null,
      resolvedAtUtc: DeviceStatus._readTimestamp(map['resolvedAtUtc']),
    );
  }

  Map<String, dynamic> toMap() {
    return <String, dynamic>{
      'requestId': requestId,
      'type': type,
      'target': target,
      if (fileSha256 != null && fileSha256!.isNotEmpty)
        'fileSha256': fileSha256,
      'reason': reason,
      if (createdAtUtc != null)
        'createdAtUtc': Timestamp.fromDate(createdAtUtc!.toUtc()),
      'status': status,
      if (resolvedBy != null && resolvedBy!.isNotEmpty)
        'resolvedBy': resolvedBy,
      if (resolvedAtUtc != null)
        'resolvedAtUtc': Timestamp.fromDate(resolvedAtUtc!.toUtc()),
    };
  }
}

/// Per-day summary entry stored under "devices/{deviceId}.weeklyHistory[yyyy-MM-dd]".
class DailyHistoryEntry {
  const DailyHistoryEntry({
    this.activeSeconds = 0,
    this.blockedCount = 0,
    this.appUsage = const <String, int>{},
  });

  final int activeSeconds;
  final int blockedCount;
  final Map<String, int> appUsage;

  factory DailyHistoryEntry.fromMap(Map<Object?, Object?> map) {
    final activeRaw = map['activeSeconds'];
    final blockedRaw = map['blockedCount'];
    final appUsageRaw = map['appUsage'];
    final parsedAppUsage = <String, int>{};
    if (appUsageRaw is Map) {
      appUsageRaw.forEach((key, val) {
        final name = key?.toString().trim() ?? '';
        final seconds = val is num ? val.toInt() : 0;
        if (name.isNotEmpty && seconds > 0) {
          parsedAppUsage[name] = seconds;
        }
      });
    }
    return DailyHistoryEntry(
      activeSeconds: activeRaw is num ? activeRaw.toInt() : 0,
      blockedCount: blockedRaw is num ? blockedRaw.toInt() : 0,
      appUsage: Map<String, int>.unmodifiable(parsedAppUsage),
    );
  }
}

/// Durable per-day usage record stored at `devices/{deviceId}/dailyStats/{yyyy-MM-dd}`.
class DurableDailyStatRecord {
  const DurableDailyStatRecord({
    required this.date,
    required this.deviceId,
    this.familyUid,
    this.schemaVersion = 2,
    this.timeZoneId = '',
    this.revision = 1,
    this.authoritativeSource = 'pc',
    this.activeSeconds = 0,
    this.entertainmentSeconds = 0,
    this.bonusSeconds = 0,
    this.blockedCount = 0,
    this.securityAlertCount = 0,
    this.rewardMinutes = 0,
    this.appUsage = const <String, int>{},
    this.updatedAtUtc,
    this.deletedAtUtc,
    this.deletedBy,
    this.isFromLegacyWeeklyHistory = false,
  });

  final String date;
  final String deviceId;
  final String? familyUid;
  final int schemaVersion;
  final String timeZoneId;
  final int revision;
  final String authoritativeSource;
  final int activeSeconds;
  final int entertainmentSeconds;
  final int bonusSeconds;
  final int blockedCount;
  final int securityAlertCount;
  final int rewardMinutes;
  final Map<String, int> appUsage;
  final DateTime? updatedAtUtc;
  final DateTime? deletedAtUtc;
  final String? deletedBy;
  final bool isFromLegacyWeeklyHistory;

  bool get isDeleted => deletedAtUtc != null;

  factory DurableDailyStatRecord.fromFirestore(
    String docId,
    Map<String, dynamic> map, {
    required String fallbackDeviceId,
  }) {
    final rawDate = map['date'];
    final dateKey = (rawDate is String && rawDate.trim().length == 10)
        ? rawDate.trim()
        : docId.trim();
    final appUsageRaw = map['appUsage'];
    final parsedApps = <String, int>{};
    if (appUsageRaw is Map) {
      appUsageRaw.forEach((k, v) {
        final name = k?.toString().trim() ?? '';
        final sec = v is num ? v.toInt() : 0;
        if (name.isNotEmpty && sec > 0) {
          parsedApps[name] = sec;
        }
      });
    }
    return DurableDailyStatRecord(
      date: dateKey,
      deviceId: DeviceStatus._readString(map['deviceId'], fallback: fallbackDeviceId),
      familyUid: DeviceStatus._readNullableString(map['familyUid']),
      schemaVersion: DeviceStatus._readInt(map['schemaVersion']) > 0
          ? DeviceStatus._readInt(map['schemaVersion'])
          : 2,
      timeZoneId: DeviceStatus._readString(map['timeZoneId']),
      revision: DeviceStatus._readInt(map['revision']) > 0
          ? DeviceStatus._readInt(map['revision'])
          : 1,
      authoritativeSource: DeviceStatus._readString(
        map['authoritativeSource'],
        fallback: 'pc',
      ),
      activeSeconds: DeviceStatus._readInt(map['activeSeconds']).clamp(0, 86400),
      entertainmentSeconds:
          DeviceStatus._readInt(map['entertainmentSeconds']).clamp(0, 86400),
      bonusSeconds: DeviceStatus._readInt(map['bonusSeconds']).clamp(0, 86400),
      blockedCount: DeviceStatus._readInt(map['blockedCount']).clamp(0, 100000),
      securityAlertCount:
          DeviceStatus._readInt(map['securityAlertCount']).clamp(0, 100000),
      rewardMinutes: DeviceStatus._readInt(map['rewardMinutes']).clamp(0, 1440),
      appUsage: Map<String, int>.unmodifiable(parsedApps),
      updatedAtUtc: DeviceStatus._readTimestamp(map['updatedAtUtc']),
      deletedAtUtc: DeviceStatus._readTimestamp(map['deletedAtUtc']),
      deletedBy: DeviceStatus._readNullableString(map['deletedBy']),
    );
  }

  Map<String, dynamic> toBackupMap() {
    return <String, dynamic>{
      'schemaVersion': schemaVersion,
      'deviceId': deviceId,
      if (familyUid != null && familyUid!.isNotEmpty) 'familyUid': familyUid,
      'date': date,
      'timeZoneId': timeZoneId,
      'revision': revision,
      'authoritativeSource': authoritativeSource,
      'activeSeconds': activeSeconds,
      'entertainmentSeconds': entertainmentSeconds,
      'bonusSeconds': bonusSeconds,
      'blockedCount': blockedCount,
      'securityAlertCount': securityAlertCount,
      'rewardMinutes': rewardMinutes,
      'appUsage': appUsage,
      if (updatedAtUtc != null)
        'updatedAtUtc': updatedAtUtc!.toUtc().toIso8601String(),
    };
  }
}

/// Real config-application acknowledgement status for one PC.
enum ConfigApplyState { applied, pending, unconfirmed, error }

/// Recurring weekly Focus Mode ("Giờ học bài") schedule stored under "devices/{deviceId}.focusSchedules".
class FocusScheduleItem {
  const FocusScheduleItem({
    required this.id,
    required this.name,
    required this.daysOfWeek,
    required this.startTime,
    required this.endTime,
    this.enabled = true,
  });

  final String id;
  final String name;
  final List<int> daysOfWeek;
  final String startTime;
  final String endTime;
  final bool enabled;

  factory FocusScheduleItem.fromMap(Map<dynamic, dynamic> map) {
    final rawDays = map['daysOfWeek'];
    final days = <int>[];
    if (rawDays is List) {
      for (final item in rawDays) {
        if (item is num) {
          final day = item.toInt();
          if (day >= 1 && day <= 7 && !days.contains(day)) {
            days.add(day);
          }
        }
      }
      days.sort();
    }

    final rawId = map['id'];
    final rawName = map['name'];
    final rawStart = map['startTime'];
    final rawEnd = map['endTime'];

    return FocusScheduleItem(
      id: rawId is String ? rawId.trim() : '',
      name: rawName is String && rawName.trim().isNotEmpty
          ? rawName.trim()
          : 'Giờ học bài',
      daysOfWeek: List<int>.unmodifiable(days),
      startTime: rawStart is String && rawStart.trim().isNotEmpty
          ? rawStart.trim()
          : '19:00',
      endTime: rawEnd is String && rawEnd.trim().isNotEmpty
          ? rawEnd.trim()
          : '21:00',
      enabled: map['enabled'] is bool ? map['enabled'] as bool : true,
    );
  }

  Map<String, dynamic> toMap() {
    return <String, dynamic>{
      'id': id,
      'name': name,
      'daysOfWeek': daysOfWeek,
      'startTime': startTime,
      'endTime': endTime,
      'enabled': enabled,
    };
  }

  /// Evaluates whether this schedule is active at [localNow] (ISO weekday 1=Mon..7=Sun).
  bool isActiveAt(DateTime localNow) {
    if (!enabled || daysOfWeek.isEmpty) {
      return false;
    }
    final startMinutes = _parseTimeMinutes(startTime);
    final endMinutes = _parseTimeMinutes(endTime);
    if (startMinutes == null || endMinutes == null || startMinutes == endMinutes) {
      return false;
    }

    final nowMinutes = localNow.hour * 60 + localNow.minute;
    final weekday = localNow.weekday;

    if (startMinutes < endMinutes) {
      return daysOfWeek.contains(weekday) &&
          nowMinutes >= startMinutes &&
          nowMinutes < endMinutes;
    }

    // Overnight window (e.g., 22:00 -> 06:00).
    if (nowMinutes >= startMinutes && daysOfWeek.contains(weekday)) {
      return true;
    }
    if (nowMinutes < endMinutes) {
      final prevWeekday = weekday == DateTime.monday
          ? DateTime.sunday
          : weekday - 1;
      return daysOfWeek.contains(prevWeekday);
    }
    return false;
  }

  /// Returns remaining seconds until this active schedule ends at [localNow], or 0 if inactive.
  int remainingSecondsUntilEnd(DateTime localNow) {
    if (!isActiveAt(localNow)) {
      return 0;
    }
    final startMinutes = _parseTimeMinutes(startTime);
    final endMinutes = _parseTimeMinutes(endTime);
    if (startMinutes == null || endMinutes == null) {
      return 0;
    }

    final nowMinutes = localNow.hour * 60 + localNow.minute;
    final nowSecondsOfDay = nowMinutes * 60 + localNow.second;
    if (startMinutes < endMinutes || nowMinutes < endMinutes) {
      final remaining = (endMinutes * 60) - nowSecondsOfDay;
      return remaining > 0 ? remaining : 0;
    }

    // Overnight evening portion: ends on the following day at endMinutes.
    final remaining = ((24 * 60 + endMinutes) * 60) - nowSecondsOfDay;
    return remaining > 0 ? remaining : 0;
  }

  static int? _parseTimeMinutes(String raw) {
    final parts = raw.trim().split(':');
    if (parts.length != 2) {
      return null;
    }
    final hour = int.tryParse(parts[0].trim());
    final minute = int.tryParse(parts[1].trim());
    if (hour == null ||
        minute == null ||
        hour < 0 ||
        hour > 23 ||
        minute < 0 ||
        minute > 59) {
      return null;
    }
    return hour * 60 + minute;
  }
}

/// Weekly summary digest stored under "devices/{deviceId}.latestWeeklyDigest".
class WeeklyDigest {
  const WeeklyDigest({
    required this.weekLabel,
    required this.totalActiveMinutes,
    required this.diffPercent,
    required this.rewardBankMinutes,
    required this.blockedCount,
    required this.securityAlertCount,
    this.generatedAt,
  });

  final String weekLabel;
  final int totalActiveMinutes;
  final int diffPercent;
  final int rewardBankMinutes;
  final int blockedCount;
  final int securityAlertCount;
  final DateTime? generatedAt;

  factory WeeklyDigest.fromMap(Map<dynamic, dynamic> map) {
    final rawLabel = map['weekLabel'];
    final rawTotal = map['totalActiveMinutes'];
    final rawDiff = map['diffPercent'];
    final rawReward = map['rewardBankMinutes'];
    final rawBlocked = map['blockedCount'];
    final rawSecurity = map['securityAlertCount'];
    final rawGeneratedAt = map['generatedAt'];

    DateTime? parsedGeneratedAt;
    if (rawGeneratedAt is Timestamp) {
      parsedGeneratedAt = rawGeneratedAt.toDate();
    } else if (rawGeneratedAt is String && rawGeneratedAt.trim().isNotEmpty) {
      parsedGeneratedAt = DateTime.tryParse(rawGeneratedAt.trim());
    }

    return WeeklyDigest(
      weekLabel: rawLabel is String && rawLabel.trim().isNotEmpty
          ? rawLabel.trim()
          : '',
      totalActiveMinutes: rawTotal is num ? rawTotal.toInt() : 0,
      diffPercent: rawDiff is num ? rawDiff.round() : 0,
      rewardBankMinutes: rawReward is num ? rawReward.toInt() : 0,
      blockedCount: rawBlocked is num ? rawBlocked.toInt() : 0,
      securityAlertCount: rawSecurity is num ? rawSecurity.toInt() : 0,
      generatedAt: parsedGeneratedAt,
    );
  }

  Map<String, dynamic> toMap() {
    return <String, dynamic>{
      'weekLabel': weekLabel,
      'totalActiveMinutes': totalActiveMinutes,
      'diffPercent': diffPercent,
      'rewardBankMinutes': rewardBankMinutes,
      'blockedCount': blockedCount,
      'securityAlertCount': securityAlertCount,
      if (generatedAt != null)
        'generatedAt': Timestamp.fromDate(generatedAt!.toUtc()),
    };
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
    this.focusSchedules = const <FocusScheduleItem>[],
    this.allowEducationalYoutubeInFocus = false,
    this.latestWeeklyDigest,
    this.parentModeUntil,
    this.rewardBankMinutes = 0,
    this.lastActionSummary = '',
    this.perAppLimits = const <String, int>{},
    this.todayOverride,
    this.pauseInternet = false,
    this.pauseInternetUntilUtc,
    this.examAllowlistMode = false,
    this.examModeUntilUtc,
    this.pendingApprovalRequests = const <ApprovalRequest>[],
    this.pcVersion,
    this.appliedConfigRevision,
    this.appliedConfigAt,
    this.appliedConfigError,
    this.deviceTimezone,
    this.dailyStatsSchemaVersion,
    this.inheritGlobalSchedule,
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
  final List<FocusScheduleItem> focusSchedules;
  final bool allowEducationalYoutubeInFocus;
  final WeeklyDigest? latestWeeklyDigest;
  final DateTime? parentModeUntil;
  final int rewardBankMinutes;
  final String lastActionSummary;
  final Map<String, int> perAppLimits;
  final TodayOverride? todayOverride;
  final bool pauseInternet;
  final DateTime? pauseInternetUntilUtc;
  final bool examAllowlistMode;
  final DateTime? examModeUntilUtc;
  final List<ApprovalRequest> pendingApprovalRequests;
  final String? pcVersion;
  final int? appliedConfigRevision;
  final DateTime? appliedConfigAt;
  final String? appliedConfigError;
  final String? deviceTimezone;
  final int? dailyStatsSchemaVersion;
  final bool? inheritGlobalSchedule;

  /// Evaluates real config-application confirmation vs [globalConfigRevision].
  /// Older PCs without `appliedConfigRevision` report [ConfigApplyState.unconfirmed].
  ConfigApplyState configApplyState(int globalConfigRevision) {
    if (appliedConfigError != null && appliedConfigError!.trim().isNotEmpty) {
      return ConfigApplyState.error;
    }
    if (appliedConfigRevision == null) {
      return ConfigApplyState.unconfirmed;
    }
    if (globalConfigRevision <= 0 ||
        appliedConfigRevision! >= globalConfigRevision) {
      return ConfigApplyState.applied;
    }
    return ConfigApplyState.pending;
  }

  /// Whether this device has its own custom limits or schedule overrides instead of inheriting global.
  bool get hasCustomScheduleOverrides =>
      customMaxContinuousMinutes != null ||
      customResetBreakMinutes != null ||
      dailyQuotaEnabled != null ||
      customWeekdayQuotaMinutes != null ||
      customWeekendQuotaMinutes != null ||
      curfewEnabled ||
      focusSchedules.isNotEmpty ||
      perAppLimits.isNotEmpty;

  factory DeviceStatus.fromFirestore(
    DocumentSnapshot<Map<String, dynamic>> doc,
  ) {
    final data = doc.data() ?? const <String, dynamic>{};
    return DeviceStatus.fromMap(data, fallbackId: doc.id);
  }

  factory DeviceStatus.fromMap(
    Map<String, dynamic> data, {
    String fallbackId = '',
  }) {
    return DeviceStatus(
      deviceId: _readString(data['deviceId'], fallback: fallbackId),
      deviceName: _readString(data['deviceName'], fallback: fallbackId),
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
      focusSchedules: _readFocusSchedules(data['focusSchedules']),
      allowEducationalYoutubeInFocus:
          data['allowEducationalYoutubeInFocus'] == true,
      latestWeeklyDigest: data['latestWeeklyDigest'] is Map
          ? WeeklyDigest.fromMap(
              data['latestWeeklyDigest'] as Map<dynamic, dynamic>,
            )
          : null,
      parentModeUntil: _readTimestamp(data['parentModeUntil']),
      rewardBankMinutes: _readInt(data['rewardBankMinutes']).clamp(0, 99999),
      lastActionSummary: _readString(data['lastActionSummary']),
      perAppLimits: _readIntMap(data['perAppLimits']),
      todayOverride: data['todayOverride'] is Map
          ? TodayOverride.fromMap(
              data['todayOverride'] as Map<dynamic, dynamic>,
            )
          : null,
      pauseInternet: data['pauseInternet'] == true,
      pauseInternetUntilUtc: _readTimestamp(data['pauseInternetUntilUtc']),
      examAllowlistMode: data['examAllowlistMode'] == true,
      examModeUntilUtc: _readTimestamp(data['examModeUntilUtc']),
      pendingApprovalRequests: _readApprovalRequests(
        data['pendingApprovalRequests'],
      ),
      pcVersion: _readNullableString(data['pcVersion']),
      appliedConfigRevision: _readNullableInt(data['appliedConfigRevision']),
      appliedConfigAt: _readTimestamp(data['appliedConfigAt']),
      appliedConfigError: _readNullableString(data['appliedConfigError']),
      deviceTimezone: _readNullableString(data['deviceTimezone']),
      dailyStatsSchemaVersion: _readNullableInt(data['dailyStatsSchemaVersion']),
      inheritGlobalSchedule: data['inheritGlobalSchedule'] is bool
          ? data['inheritGlobalSchedule'] as bool
          : null,
    );
  }

  bool isInternetPaused(DateTime now) {
    if (!pauseInternet) {
      return false;
    }
    if (pauseInternetUntilUtc == null) {
      return true;
    }
    return pauseInternetUntilUtc!.isAfter(now);
  }

  int remainingPauseInternetMinutes(DateTime now) {
    if (!isInternetPaused(now) || pauseInternetUntilUtc == null) {
      return 0;
    }
    final sec = pauseInternetUntilUtc!.difference(now).inSeconds;
    return sec <= 0 ? 0 : (sec / 60).ceil().clamp(1, 9999);
  }

  bool isInExamMode(DateTime now) {
    if (!examAllowlistMode) {
      return false;
    }
    if (examModeUntilUtc == null) {
      return true;
    }
    return examModeUntilUtc!.isAfter(now);
  }

  int remainingExamModeMinutes(DateTime now) {
    if (!isInExamMode(now) || examModeUntilUtc == null) {
      return 0;
    }
    final sec = examModeUntilUtc!.difference(now).inSeconds;
    return sec <= 0 ? 0 : (sec / 60).ceil().clamp(1, 9999);
  }

  TodayOverride? activeTodayOverride(DateTime localNow) {
    final ov = todayOverride;
    if (ov == null || !ov.isActiveForDate(localNow)) {
      return null;
    }
    return ov;
  }

  List<ApprovalRequest> get activePendingApprovalRequests {
    return pendingApprovalRequests
        .where((req) => req.isPending && req.requestId.isNotEmpty)
        .toList(growable: false);
  }

  bool isAutoFocusScheduleActive(DateTime localNow) {
    return focusSchedules.any((item) => item.isActiveAt(localNow));
  }

  bool isInFocusMode(DateTime now) {
    return (focusModeUntil != null && focusModeUntil!.isAfter(now)) ||
        isAutoFocusScheduleActive(now);
  }

  int remainingFocusMinutes(DateTime now) {
    var maxRemainingSec = 0;
    if (focusModeUntil != null && focusModeUntil!.isAfter(now)) {
      maxRemainingSec = focusModeUntil!.difference(now).inSeconds;
    }
    for (final schedule in focusSchedules) {
      final sec = schedule.remainingSecondsUntilEnd(now);
      if (sec > maxRemainingSec) {
        maxRemainingSec = sec;
      }
    }
    if (maxRemainingSec <= 0) {
      return 0;
    }
    return (maxRemainingSec / 60).ceil().clamp(1, 999);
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

  static List<FocusScheduleItem> _readFocusSchedules(Object? value) {
    if (value is! List) {
      return const <FocusScheduleItem>[];
    }
    return value
        .whereType<Map<dynamic, dynamic>>()
        .map(FocusScheduleItem.fromMap)
        .toList(growable: false);
  }

  static List<ApprovalRequest> _readApprovalRequests(Object? value) {
    if (value is! List) {
      return const <ApprovalRequest>[];
    }
    return value
        .whereType<Map<dynamic, dynamic>>()
        .map(ApprovalRequest.fromMap)
        .where((req) => req.requestId.isNotEmpty)
        .toList(growable: false);
  }

  static DateTime? _readTimestamp(Object? value) {
    if (value is Timestamp) {
      return value.toDate();
    }
    if (value is DateTime) {
      return value;
    }
    if (value is String && value.trim().isNotEmpty) {
      return DateTime.tryParse(value.trim());
    }
    return null;
  }
}
