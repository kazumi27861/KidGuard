import 'dart:convert';

import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:intl/intl.dart';

import '../models/blocked_log.dart';
import '../models/device_status.dart';
import '../models/global_config.dart';
import 'parent_role_service.dart';

/// Encapsulates realtime Firestore streams and mutations matching the KidGuard PC Agent schema.
class FirestoreService {
  FirestoreService._();

  static final FirestoreService instance = FirestoreService._();

  /// Tracks the device currently focused in Tab 1 so Tab 2 can filter logs to that machine.
  final ValueNotifier<DeviceStatus?> selectedDeviceFilter =
      ValueNotifier<DeviceStatus?>(null);

  FirebaseFirestore get _db => FirebaseFirestore.instance;

  DocumentReference<Map<String, dynamic>> get _globalConfigRef =>
      _db.collection('config').doc('global');

  Stream<List<DeviceStatus>> watchDevices() {
    return _db.collection('devices').snapshots().map((snapshot) {
      final now = DateTime.now();
      final devices = snapshot.docs
          .map(DeviceStatus.fromFirestore)
          .toList(growable: false);

      devices.sort((a, b) => compareDevicesByOnlineThenHeartbeat(a, b, now));
      return devices;
    });
  }

  static int compareDevicesByOnlineThenHeartbeat(
    DeviceStatus a,
    DeviceStatus b,
    DateTime now,
  ) {
    final aOnline = a.isEffectivelyOnline(now);
    final bOnline = b.isEffectivelyOnline(now);
    if (aOnline != bOnline) {
      return aOnline ? -1 : 1;
    }

    final aTime = a.lastHeartbeat?.millisecondsSinceEpoch ?? -1;
    final bTime = b.lastHeartbeat?.millisecondsSinceEpoch ?? -1;
    if (aTime != bTime) {
      return bTime.compareTo(aTime);
    }

    return a.deviceName.toLowerCase().compareTo(b.deviceName.toLowerCase());
  }

  Stream<DeviceStatus?> watchDevice(String deviceId) {
    return _db.collection('devices').doc(deviceId).snapshots().map((doc) {
      if (!doc.exists) {
        return null;
      }
      return DeviceStatus.fromFirestore(doc);
    });
  }

  Stream<GlobalConfig> watchGlobalConfig() {
    return _globalConfigRef.snapshots().map(GlobalConfig.fromFirestore);
  }

  Future<String> fetchParentPinHash() async {
    final doc = await _globalConfigRef.get();
    final data = doc.data();
    if (data == null) {
      return '';
    }
    final raw = data['parentPinHash'];
    return raw is String ? raw.trim().toLowerCase() : '';
  }

  Stream<List<BlockedLog>> watchBlockedLogs({int limit = 100}) {
    return _db
        .collection('blocked_logs')
        .orderBy('timestamp', descending: true)
        .limit(limit)
        .snapshots()
        .map(
          (snapshot) => snapshot.docs
              .map(BlockedLog.fromFirestore)
              .toList(growable: false),
        );
  }

  /// Forces a server fetch for Pull-to-Refresh and propagates errors when offline.
  Future<void> refreshCollectionFromServer(String collectionPath) async {
    await _db
        .collection(collectionPath)
        .limit(100)
        .get(const GetOptions(source: Source.server));
  }

  Future<void> refreshDevices() => refreshCollectionFromServer('devices');

  Future<void> refreshBlockedLogs({int limit = 100}) async {
    await _db
        .collection('blocked_logs')
        .orderBy('timestamp', descending: true)
        .limit(limit)
        .get(const GetOptions(source: Source.server));
  }

  Future<int> deleteOldBlockedLogs({
    Duration olderThan = const Duration(days: 30),
  }) async {
    final cutoff = Timestamp.fromDate(DateTime.now().subtract(olderThan));
    final snapshot = await _db
        .collection('blocked_logs')
        .where('timestamp', isLessThan: cutoff)
        .get();
    final refs = snapshot.docs
        .map((doc) => doc.reference)
        .toList(growable: false);
    await _deleteRefsInBatches(refs);
    return snapshot.docs.length;
  }

  Future<int> deleteFilteredBlockedLogs({
    String? deviceId,
    String? deviceName,
    BlockedCategoryFilter category = BlockedCategoryFilter.all,
  }) async {
    final activeDeviceId = deviceId?.trim();
    final activeDeviceName = deviceName?.trim();
    final hasDeviceId = activeDeviceId != null && activeDeviceId.isNotEmpty;
    final hasDeviceName =
        activeDeviceName != null && activeDeviceName.isNotEmpty;

    final QuerySnapshot<Map<String, dynamic>> snapshot;
    if (hasDeviceId && !hasDeviceName) {
      snapshot = await _db
          .collection('blocked_logs')
          .where('deviceId', isEqualTo: activeDeviceId)
          .get();
    } else {
      snapshot = await _db.collection('blocked_logs').get();
    }

    final refsToDelete = <DocumentReference<Map<String, dynamic>>>[];
    for (final doc in snapshot.docs) {
      final log = BlockedLog.fromFirestore(doc);
      if (!log.matchesFilter(category)) {
        continue;
      }
      if (hasDeviceId) {
        if (log.deviceId.isNotEmpty) {
          if (log.deviceId != activeDeviceId) {
            continue;
          }
        } else if (hasDeviceName && log.deviceName != activeDeviceName) {
          continue;
        }
      } else if (hasDeviceName && log.deviceName != activeDeviceName) {
        continue;
      }
      refsToDelete.add(doc.reference);
    }

    await _deleteRefsInBatches(refsToDelete);
    return refsToDelete.length;
  }

  void setSelectedDeviceFilter(DeviceStatus? device) {
    selectedDeviceFilter.value = device;
  }

  void syncSelectedDeviceFromSnapshot(List<DeviceStatus> devices) {
    final current = selectedDeviceFilter.value;
    if (current == null) {
      return;
    }

    for (final d in devices) {
      if (d.deviceId == current.deviceId) {
        if (d.deviceName != current.deviceName) {
          selectedDeviceFilter.value = d;
        }
        return;
      }
    }

    selectedDeviceFilter.value = null;
  }

  static String _normalizeRole(String? actedBy) {
    final trimmed = actedBy?.trim() ?? '';
    if (trimmed.isNotEmpty) {
      return trimmed;
    }
    final localRole = ParentRoleService.instance.role.trim();
    return localRole.isNotEmpty ? localRole : ParentRoleService.defaultRole;
  }

  static String _formatClock(DateTime dateTime) {
    return DateFormat('HH:mm').format(dateTime.toLocal());
  }

  Future<void> sendDeviceCommand({
    required String deviceId,
    required String type,
    Map<String, dynamic>? extraData,
    String? actedBy,
    String? lastActionSummary,
  }) async {
    final role = _normalizeRole(actedBy);
    await _db
        .collection('devices')
        .doc(deviceId)
        .collection('commands')
        .add(<String, dynamic>{
          'type': type,
          'status': 'PENDING',
          'createdAt': FieldValue.serverTimestamp(),
          'actedBy': role,
          ...?extraData,
        });

    if (lastActionSummary != null && lastActionSummary.trim().isNotEmpty) {
      await _db.collection('devices').doc(deviceId).set(<String, dynamic>{
        'lastActionSummary': lastActionSummary.trim(),
      }, SetOptions(merge: true));
    }
  }

  Future<void> grantTimeCommand({
    required String deviceId,
    required int minutes,
    String message = '',
    required String actedBy,
    bool useRewardBank = false,
  }) async {
    if (minutes <= 0) {
      throw const FormatException('Số phút cho thêm phải lớn hơn 0.');
    }

    final role = _normalizeRole(actedBy);
    final timeLabel = _formatClock(DateTime.now());
    final summary = useRewardBank
        ? '$role vừa cho thêm $minutes phút (trừ Ngân hàng thưởng) lúc $timeLabel'
        : '$role vừa cho thêm $minutes phút lúc $timeLabel';

    if (useRewardBank) {
      final deviceRef = _db.collection('devices').doc(deviceId);
      await _db.runTransaction<void>((transaction) async {
        final snap = await transaction.get(deviceRef);
        final data = snap.data() ?? const <String, dynamic>{};
        final rawBank = data['rewardBankMinutes'];
        final currentBank = rawBank is num ? rawBank.toInt() : 0;
        if (currentBank < minutes) {
          throw StateError(
            'Ngân hàng phút thưởng không đủ (hiện có $currentBank phút, cần $minutes phút).',
          );
        }

        transaction.set(deviceRef, <String, dynamic>{
          'rewardBankMinutes': currentBank - minutes,
          'lastActionSummary': summary,
        }, SetOptions(merge: true));

        final commandRef = deviceRef.collection('commands').doc();
        transaction.set(commandRef, <String, dynamic>{
          'type': 'GRANT_TIME',
          'status': 'PENDING',
          'createdAt': FieldValue.serverTimestamp(),
          'minutes': minutes,
          'message': message,
          'actedBy': role,
          'useRewardBank': true,
        });
      });
      return;
    }

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'GRANT_TIME',
      actedBy: role,
      extraData: <String, dynamic>{
        'minutes': minutes,
        'message': message,
        'useRewardBank': false,
      },
      lastActionSummary: summary,
    );
  }

  Future<void> setParentMode({
    required String deviceId,
    required int minutes,
    required String actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final now = DateTime.now();
    final timeLabel = _formatClock(now);
    final deviceRef = _db.collection('devices').doc(deviceId);

    if (minutes > 0) {
      final until = now.add(Duration(minutes: minutes));
      final untilLabel = _formatClock(until);
      final summary =
          '$role vừa bật Chế độ Bố/mẹ ($minutes phút, đến $untilLabel) lúc $timeLabel';

      await deviceRef.set(<String, dynamic>{
        'parentModeUntil': Timestamp.fromDate(until.toUtc()),
        'lastActionSummary': summary,
      }, SetOptions(merge: true));

      await sendDeviceCommand(
        deviceId: deviceId,
        type: 'SET_PARENT_MODE',
        actedBy: role,
        extraData: <String, dynamic>{'minutes': minutes},
      );
      return;
    }

    final summary = '$role vừa tắt Chế độ Bố/mẹ lúc $timeLabel';
    await deviceRef.set(<String, dynamic>{
      'parentModeUntil': FieldValue.delete(),
      'lastActionSummary': summary,
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'SET_PARENT_MODE',
      actedBy: role,
      extraData: const <String, dynamic>{'minutes': 0},
    );
  }

  Future<int> adjustRewardBank({
    required String deviceId,
    required int deltaMinutes,
    required String reason,
    required String actedBy,
  }) async {
    if (deltaMinutes == 0) {
      throw const FormatException('Số phút điều chỉnh phải khác 0.');
    }

    final role = _normalizeRole(actedBy);
    final trimmedReason = reason.trim();
    final timeLabel = _formatClock(DateTime.now());
    final deviceRef = _db.collection('devices').doc(deviceId);

    return _db.runTransaction<int>((transaction) async {
      final snap = await transaction.get(deviceRef);
      final data = snap.data() ?? const <String, dynamic>{};
      final rawBank = data['rewardBankMinutes'];
      final currentBank = rawBank is num ? rawBank.toInt() : 0;
      final nextBank = currentBank + deltaMinutes;

      if (nextBank < 0) {
        throw StateError(
          'Ngân hàng phút thưởng không đủ để trừ ${deltaMinutes.abs()} phút (hiện có $currentBank phút).',
        );
      }

      final reasonSuffix = trimmedReason.isEmpty ? '' : ' ($trimmedReason)';
      final summary = deltaMinutes > 0
          ? '$role vừa thưởng +$deltaMinutes phút$reasonSuffix lúc $timeLabel'
          : '$role vừa trừ ${deltaMinutes.abs()} phút thưởng$reasonSuffix lúc $timeLabel';

      transaction.set(deviceRef, <String, dynamic>{
        'rewardBankMinutes': nextBank,
        'lastActionSummary': summary,
      }, SetOptions(merge: true));

      return nextBank;
    });
  }

  Future<void> renameDevice({
    required String deviceId,
    required String newName,
  }) async {
    final trimmed = newName.trim();
    if (trimmed.isEmpty) {
      throw const FormatException('Tên máy tính không được để trống.');
    }

    await _db.collection('devices').doc(deviceId).update(<String, dynamic>{
      'deviceName': trimmed,
    });
  }

  Future<void> setFocusMode({
    required String deviceId,
    required DateTime? until,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final now = DateTime.now();
    final timeLabel = _formatClock(now);
    final summary = until == null
        ? '$role vừa tắt Giờ học bài lúc $timeLabel'
        : '$role vừa bật Giờ học bài đến ${_formatClock(until)} lúc $timeLabel';

    await _db.collection('devices').doc(deviceId).set(<String, dynamic>{
      'focusModeUntil': until == null
          ? FieldValue.delete()
          : Timestamp.fromDate(until.toUtc()),
      'lastActionSummary': summary,
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
    );
  }

  Future<void> deleteDevices({
    required List<DeviceStatus> targets,
    DateTime? now,
  }) async {
    if (targets.isEmpty) {
      return;
    }

    final checkTime = now ?? DateTime.now();
    var sentUnlinkToOnline = false;

    for (final device in targets) {
      if (!device.isEffectivelyOnline(checkTime)) {
        continue;
      }
      await _db
          .collection('devices')
          .doc(device.deviceId)
          .collection('commands')
          .add(<String, dynamic>{
            'type': 'UNLINK',
            'status': 'PENDING',
            'createdAt': FieldValue.serverTimestamp(),
          });
      sentUnlinkToOnline = true;
    }

    if (sentUnlinkToOnline) {
      // Give online PC agents a brief window to process UNLINK before removing Firestore docs.
      await Future<void>.delayed(const Duration(milliseconds: 1500));
    }

    final refsToDelete = <DocumentReference<Map<String, dynamic>>>[];
    for (final device in targets) {
      final deviceRef = _db.collection('devices').doc(device.deviceId);
      final commandSnap = await deviceRef.collection('commands').get();
      refsToDelete.addAll(commandSnap.docs.map((doc) => doc.reference));
      refsToDelete.add(deviceRef);
    }

    await _deleteRefsInBatches(refsToDelete);

    final deletedIds = targets.map((d) => d.deviceId).toSet();
    final selectedId = selectedDeviceFilter.value?.deviceId;
    if (selectedId != null && deletedIds.contains(selectedId)) {
      selectedDeviceFilter.value = null;
    }
  }

  Future<void> _deleteRefsInBatches(
    List<DocumentReference<Map<String, dynamic>>> refs,
  ) async {
    if (refs.isEmpty) {
      return;
    }
    const chunkSize = 400;
    for (var i = 0; i < refs.length; i += chunkSize) {
      final batch = _db.batch();
      final end = (i + chunkSize < refs.length) ? i + chunkSize : refs.length;
      for (var j = i; j < end; j++) {
        batch.delete(refs[j]);
      }
      await batch.commit();
    }
  }

  Future<void> addCustomBlockedDomain(String rawDomain) async {
    final normalized = normalizeDomain(rawDomain);
    if (normalized.isEmpty) {
      throw const FormatException('Tên miền không hợp lệ.');
    }

    await _globalConfigRef.set(<String, dynamic>{
      'customBlockedDomains': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeCustomBlockedDomain(String domain) async {
    await _globalConfigRef.set(<String, dynamic>{
      'customBlockedDomains': FieldValue.arrayRemove(<String>[domain]),
    }, SetOptions(merge: true));
  }

  Future<void> addMonitoredGame(String rawGame) async {
    var trimmed = rawGame.trim();
    if (trimmed.toLowerCase().endsWith('.exe')) {
      trimmed = trimmed.substring(0, trimmed.length - 4).trim();
    }
    if (trimmed.isEmpty) {
      throw const FormatException('Tên tiến trình game không được để trống.');
    }

    await _globalConfigRef.set(<String, dynamic>{
      'monitoredGames': FieldValue.arrayUnion(<String>[trimmed]),
    }, SetOptions(merge: true));
  }

  Future<void> removeMonitoredGame(String game) async {
    await _globalConfigRef.set(<String, dynamic>{
      'monitoredGames': FieldValue.arrayRemove(<String>[game]),
    }, SetOptions(merge: true));
  }

  Future<void> addMonitoredWebKeyword(String rawKeyword) async {
    final trimmed = rawKeyword.trim();
    if (trimmed.isEmpty) {
      throw const FormatException('Từ khóa web không được để trống.');
    }

    await _globalConfigRef.set(<String, dynamic>{
      'monitoredWebKeywords': FieldValue.arrayUnion(<String>[trimmed]),
    }, SetOptions(merge: true));
  }

  static const Set<String> _disallowedShortTlds = <String>{
    'com',
    'net',
    'org',
    'edu',
    'gov',
    'vn',
  };

  Future<void> removeMonitoredWebKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'monitoredWebKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> addBlockedDomainKeyword(String rawKeyword) async {
    final normalized = normalizeKeywordInput(rawKeyword, stripPath: true);
    if (normalized.length < 3) {
      throw const FormatException(
        'Từ khóa chặn tên miền phải có ít nhất 3 ký tự.',
      );
    }
    if (_disallowedShortTlds.contains(normalized)) {
      throw FormatException(
        'Không thể chặn từ khóa tên miền chung ".$normalized".',
      );
    }

    await _globalConfigRef.set(<String, dynamic>{
      'blockedDomainKeywords': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeBlockedDomainKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'blockedDomainKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultBlockedDomainKeywords() async {
    await _globalConfigRef.set(<String, dynamic>{
      'blockedDomainKeywords': FieldValue.arrayUnion(
        GlobalConfig.defaultBlockedDomainKeywords,
      ),
    }, SetOptions(merge: true));
  }

  Future<void> addBlockedTitleKeyword(String rawKeyword) async {
    final normalized = normalizeKeywordInput(rawKeyword, stripPath: false);
    if (normalized.length < 3) {
      throw const FormatException(
        'Từ khóa tiêu đề web phải có ít nhất 3 ký tự.',
      );
    }

    await _globalConfigRef.set(<String, dynamic>{
      'blockedTitleKeywords': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeBlockedTitleKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'blockedTitleKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultBlockedTitleKeywords() async {
    await _globalConfigRef.set(<String, dynamic>{
      'blockedTitleKeywords': FieldValue.arrayUnion(
        GlobalConfig.defaultBlockedTitleKeywords,
      ),
    }, SetOptions(merge: true));
  }

  Future<void> addWhitelistDomainKeyword(String rawKeyword) async {
    final normalized = normalizeKeywordInput(rawKeyword, stripPath: true);
    if (normalized.length < 3) {
      throw const FormatException('Từ khóa ngoại lệ phải có ít nhất 3 ký tự.');
    }

    await _globalConfigRef.set(<String, dynamic>{
      'whitelistDomainKeywords': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeWhitelistDomainKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'whitelistDomainKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultWhitelistDomainKeywords() async {
    await _globalConfigRef.set(<String, dynamic>{
      'whitelistDomainKeywords': FieldValue.arrayUnion(
        GlobalConfig.defaultWhitelistDomainKeywords,
      ),
    }, SetOptions(merge: true));
  }

  Future<void> updateDeviceSettings({
    required String deviceId,
    int? customMaxContinuousMinutes,
    int? customResetBreakMinutes,
    bool? dailyQuotaEnabled,
    int? weekdayDailyLimitMinutes,
    int? weekendDailyLimitMinutes,
    int? customWeekdayQuotaMinutes,
    int? customWeekendQuotaMinutes,
    required bool curfewEnabled,
    required String curfewStart,
    required String curfewEnd,
    String? weekendCurfewStart,
    String? weekendCurfewEnd,
    required String curfewAction,
  }) async {
    final effectiveWeekday =
        customWeekdayQuotaMinutes ?? weekdayDailyLimitMinutes;
    final effectiveWeekend =
        customWeekendQuotaMinutes ?? weekendDailyLimitMinutes;

    await _db.collection('devices').doc(deviceId).set(<String, dynamic>{
      'customMaxContinuousMinutes': customMaxContinuousMinutes,
      'customResetBreakMinutes': customResetBreakMinutes,
      'dailyQuotaEnabled': dailyQuotaEnabled,
      'weekdayDailyLimitMinutes': effectiveWeekday,
      'weekendDailyLimitMinutes': effectiveWeekend,
      'customWeekdayQuotaMinutes': effectiveWeekday,
      'customWeekendQuotaMinutes': effectiveWeekend,
      'curfewEnabled': curfewEnabled,
      'curfewStart': curfewStart.trim(),
      'curfewEnd': curfewEnd.trim(),
      'weekendCurfewStart': weekendCurfewStart?.trim(),
      'weekendCurfewEnd': weekendCurfewEnd?.trim(),
      'curfewAction': curfewAction.trim().isEmpty
          ? 'LOCK_SCREEN'
          : curfewAction.trim(),
    }, SetOptions(merge: true));
  }

  Future<void> updateTimeLimits({
    required int maxContinuousMinutes,
    required int resetBreakMinutes,
    bool? dailyQuotaEnabled,
    int? weekdayDailyLimitMinutes,
    int? weekendDailyLimitMinutes,
    int? weekdayDailyQuotaMinutes,
    int? weekendDailyQuotaMinutes,
  }) async {
    final payload = <String, dynamic>{
      'maxContinuousMinutes': maxContinuousMinutes,
      'resetBreakMinutes': resetBreakMinutes,
    };
    if (dailyQuotaEnabled != null) {
      payload['dailyQuotaEnabled'] = dailyQuotaEnabled;
    }
    final effectiveWeekday =
        weekdayDailyQuotaMinutes ?? weekdayDailyLimitMinutes;
    final effectiveWeekend =
        weekendDailyQuotaMinutes ?? weekendDailyLimitMinutes;
    if (effectiveWeekday != null) {
      payload['weekdayDailyLimitMinutes'] = effectiveWeekday;
      payload['weekdayDailyQuotaMinutes'] = effectiveWeekday;
    }
    if (effectiveWeekend != null) {
      payload['weekendDailyLimitMinutes'] = effectiveWeekend;
      payload['weekendDailyQuotaMinutes'] = effectiveWeekend;
    }
    await _globalConfigRef.set(payload, SetOptions(merge: true));
  }

  Future<void> updateGlobalProtectionSettings({
    bool? enforceYoutubeRestrictedMode,
    bool? blockIncognito,
    bool? blockVpnAndProxy,
    bool? eyeCareEnabled,
  }) async {
    final payload = <String, dynamic>{};
    if (enforceYoutubeRestrictedMode != null) {
      payload['enforceYoutubeRestrictedMode'] = enforceYoutubeRestrictedMode;
    }
    if (blockIncognito != null) {
      payload['blockIncognito'] = blockIncognito;
    }
    if (blockVpnAndProxy != null) {
      payload['blockVpnAndProxy'] = blockVpnAndProxy;
      payload['blockVpn'] = blockVpnAndProxy;
    }
    if (eyeCareEnabled != null) {
      payload['eyeCareEnabled'] = eyeCareEnabled;
    }
    if (payload.isEmpty) {
      return;
    }
    await _globalConfigRef.set(payload, SetOptions(merge: true));
  }

  Future<void> updateAntiBypassSettings({
    bool? blockIncognito,
    bool? blockVpn,
  }) async {
    await updateGlobalProtectionSettings(
      blockIncognito: blockIncognito,
      blockVpnAndProxy: blockVpn,
    );
  }

  Future<void> updateParentPin(String newPin) async {
    final hash = sha256.convert(utf8.encode(newPin)).toString().toLowerCase();
    await _globalConfigRef.set(<String, dynamic>{
      'parentPinHash': hash,
    }, SetOptions(merge: true));
  }

  Future<void> registerParentFcmToken(String token) async {
    if (token.trim().isEmpty) {
      return;
    }
    await _globalConfigRef.set(<String, dynamic>{
      'parentFcmTokens': FieldValue.arrayUnion(<String>[token.trim()]),
    }, SetOptions(merge: true));
  }

  Future<void> unregisterParentFcmToken(String token) async {
    if (token.trim().isEmpty) {
      return;
    }
    await _globalConfigRef.set(<String, dynamic>{
      'parentFcmTokens': FieldValue.arrayRemove(<String>[token.trim()]),
    }, SetOptions(merge: true));
  }

  static String normalizeDomain(String input) {
    var value = input.trim().toLowerCase();
    if (value.isEmpty) {
      return '';
    }

    value = value.replaceFirst(RegExp(r'^https?://'), '');
    final slashIdx = value.indexOf('/');
    if (slashIdx >= 0) {
      value = value.substring(0, slashIdx);
    }
    final colonIdx = value.indexOf(':');
    if (colonIdx >= 0) {
      value = value.substring(0, colonIdx);
    }
    if (value.startsWith('*.')) {
      value = value.substring(2);
    }
    while (value.endsWith('.')) {
      value = value.substring(0, value.length - 1);
    }

    if (!value.contains('.') || value.contains(' ')) {
      return '';
    }
    return value;
  }

  static String normalizeKeywordInput(String input, {required bool stripPath}) {
    var value = input.trim().toLowerCase();
    if (value.isEmpty) {
      return '';
    }

    value = value.replaceFirst(RegExp(r'^https?://'), '');
    if (value.startsWith('www.')) {
      value = value.substring(4);
    }

    if (stripPath) {
      final slashIdx = value.indexOf('/');
      if (slashIdx >= 0) {
        value = value.substring(0, slashIdx);
      }
      final colonIdx = value.indexOf(':');
      if (colonIdx >= 0) {
        value = value.substring(0, colonIdx);
      }
    }

    while (value.endsWith('/')) {
      value = value.substring(0, value.length - 1);
    }
    while (value.endsWith('.')) {
      value = value.substring(0, value.length - 1);
    }
    return value.trim();
  }
}
