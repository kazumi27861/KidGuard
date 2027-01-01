import 'dart:async';
import 'dart:convert';

import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:crypto/crypto.dart';
import 'package:flutter/foundation.dart';
import 'package:intl/intl.dart';

import '../models/blocked_log.dart';
import '../models/device_status.dart';
import '../models/global_config.dart';
import '../utils/best_effort.dart';
import 'app_lock_service.dart';
import 'firebase_config_service.dart';
import 'firestore_path_provider.dart';
import 'parent_role_service.dart';
import 'totp_generator.dart';

/// Paginated slice of blocked logs returned by [FirestoreService].
class BlockedLogsPageResult {
  const BlockedLogsPageResult({
    required this.logs,
    required this.lastDocument,
    required this.rawCount,
    required this.hasMore,
  });

  final List<BlockedLog> logs;
  final DocumentSnapshot<Map<String, dynamic>>? lastDocument;
  final int rawCount;
  final bool hasMore;
}

/// Thrown when a paginated bulk deletion is interrupted mid-way (e.g. network drop)
/// after one or more batches were already committed.
class PartialDeleteException implements Exception {
  const PartialDeleteException({
    required this.deletedCount,
    required this.cause,
  });

  final int deletedCount;
  final Object cause;

  @override
  String toString() =>
      'Đã xóa $deletedCount mục trước khi mất kết nối. Vui lòng thử lại để xóa nốt phần còn lại.';
}

/// Deterministic, boundary-safe pagination tracker that keeps live page 1
/// synchronized with cursor-loaded older pages without losing records pushed
/// across the page boundary when new logs arrive, while still honoring deletions
/// and cancelling stale in-flight page fetches across filter/account switches.
class BlockedLogsPaginationTracker {
  BlockedLogsPaginationTracker({this.pageSize = 20});

  final int pageSize;

  List<BlockedLog> _previousLivePage = const <BlockedLog>[];
  final Map<String, BlockedLog> _boundaryPreserved = <String, BlockedLog>{};
  final Map<String, BlockedLog> _olderPages = <String, BlockedLog>{};
  final Set<String> _deletedIds = <String>{};
  int _generation = 0;

  int get generation => _generation;

  /// Deterministic descending comparator: `(timestamp desc, id desc)`.
  static int compareLogsDesc(BlockedLog a, BlockedLog b) {
    final aMs = a.timestamp?.millisecondsSinceEpoch ?? -1;
    final bMs = b.timestamp?.millisecondsSinceEpoch ?? -1;
    final timeCmp = bMs.compareTo(aMs);
    if (timeCmp != 0) {
      return timeCmp;
    }
    return b.id.compareTo(a.id);
  }

  /// Resets all cached pagination state (call on filter/account switch or pull-to-refresh)
  /// and returns the new generation token to invalidate any in-flight older-page fetch.
  int reset() {
    _generation++;
    _previousLivePage = const <BlockedLog>[];
    _boundaryPreserved.clear();
    _olderPages.clear();
    _deletedIds.clear();
    return _generation;
  }

  /// Marks specific log IDs as deleted so they cannot resurface from older pages.
  void markDeletedIds(Iterable<String> ids) {
    for (final id in ids) {
      _deletedIds.add(id);
      _boundaryPreserved.remove(id);
      _olderPages.remove(id);
    }
  }

  /// Applies a fresh realtime snapshot of page 1 and returns the merged,
  /// deduplicated, boundary-consistent list across live + preserved + older pages.
  List<BlockedLog> applyLiveSnapshot(List<BlockedLog> nextLivePage) {
    final sortedNext = List<BlockedLog>.of(nextLivePage)..sort(compareLogsDesc);
    final nextIds = <String>{for (final l in sortedNext) l.id};
    final tail = sortedNext.isNotEmpty ? sortedNext.last : null;
    final liveWindowFull = sortedNext.length >= pageSize;

    for (final id in nextIds) {
      _deletedIds.remove(id);
      _boundaryPreserved.remove(id);
    }

    for (final prev in _previousLivePage) {
      if (nextIds.contains(prev.id)) {
        continue;
      }
      // If the live window is full AND the missing item is strictly older than
      // the new live tail, it was pushed across the page boundary by new inserts
      // at the top — preserve it so it never vanishes between page 1 and page 2.
      if (liveWindowFull &&
          tail != null &&
          compareLogsDesc(prev, tail) > 0) {
        if (!_deletedIds.contains(prev.id)) {
          _boundaryPreserved[prev.id] = prev;
        }
      } else {
        // Otherwise it vanished from inside the live window -> deleted on server.
        _deletedIds.add(prev.id);
        _boundaryPreserved.remove(prev.id);
        _olderPages.remove(prev.id);
      }
    }

    // Any previously cached record strictly newer than the live tail that is no
    // longer in the live window was deleted on the server.
    if (tail != null) {
      final stalePreserved = _boundaryPreserved.values
          .where((l) => !nextIds.contains(l.id) && compareLogsDesc(l, tail) < 0)
          .map((l) => l.id)
          .toList(growable: false);
      for (final id in stalePreserved) {
        _deletedIds.add(id);
        _boundaryPreserved.remove(id);
      }

      final staleOlder = _olderPages.values
          .where((l) => !nextIds.contains(l.id) && compareLogsDesc(l, tail) < 0)
          .map((l) => l.id)
          .toList(growable: false);
      for (final id in staleOlder) {
        _deletedIds.add(id);
        _olderPages.remove(id);
      }
    }

    _previousLivePage = sortedNext;
    return currentMergedLogs;
  }

  /// Appends a cursor-fetched older page if [generation] matches the current token.
  /// Returns `true` if applied, or `false` if discarded as stale.
  bool applyOlderPage(List<BlockedLog> pageLogs, {required int generation}) {
    if (generation != _generation) {
      return false;
    }
    for (final log in pageLogs) {
      if (_deletedIds.contains(log.id)) {
        continue;
      }
      _olderPages[log.id] = log;
    }
    return true;
  }

  List<BlockedLog> get currentMergedLogs {
    final byId = <String, BlockedLog>{};
    for (final entry in _olderPages.entries) {
      if (!_deletedIds.contains(entry.key)) {
        byId[entry.key] = entry.value;
      }
    }
    for (final entry in _boundaryPreserved.entries) {
      if (!_deletedIds.contains(entry.key)) {
        byId[entry.key] = entry.value;
      }
    }
    for (final log in _previousLivePage) {
      if (!_deletedIds.contains(log.id)) {
        byId[log.id] = log;
      }
    }
    final merged = byId.values.toList(growable: false);
    merged.sort(compareLogsDesc);
    return merged;
  }
}

/// Blocked-log bundle grouped by an offline or already-deleted device for cleanup.
class DisconnectedDeviceLogGroup {
  const DisconnectedDeviceLogGroup({
    required this.key,
    required this.displayName,
    required this.isDeletedFromDevices,
    required this.refs,
  });

  final String key;
  final String displayName;
  final bool isDeletedFromDevices;
  final List<DocumentReference<Map<String, dynamic>>> refs;

  int get logCount => refs.length;
}

/// Encapsulates realtime Firestore streams and mutations matching the KidGuard PC Agent schema.
class FirestoreService {
  FirestoreService._();

  static final FirestoreService instance = FirestoreService._();

  /// Tracks the device currently focused in Tab 1 so Tab 2 can filter logs to that machine.
  final ValueNotifier<DeviceStatus?> selectedDeviceFilter =
      ValueNotifier<DeviceStatus?>(null);

  Future<void>? _pendingEnsureGlobalConfig;
  String? _pendingEnsurePath;

  // Session-scoped shared GlobalConfig multicast stream state (P2-02).
  String? _globalConfigSessionKey;
  GlobalConfig? _cachedGlobalConfig;
  StreamSubscription<GlobalConfig>? _globalConfigUpstreamSub;
  final Set<StreamController<GlobalConfig>> _globalConfigListeners =
      <StreamController<GlobalConfig>>{};
  int _globalConfigUpstreamSubscribeCount = 0;
  Stream<GlobalConfig> Function()? _globalConfigSourceOverride;

  /// Active UI listeners attached to the shared [watchGlobalConfig] stream.
  @visibleForTesting
  int get activeGlobalConfigListenerCount => _globalConfigListeners.length;

  /// Total number of upstream Firestore subscriptions opened for [watchGlobalConfig]
  /// since the last [resetSessionStreams] call.
  @visibleForTesting
  int get globalConfigUpstreamSubscribeCount =>
      _globalConfigUpstreamSubscribeCount;

  /// Whether an upstream Firestore listener is currently active for [watchGlobalConfig].
  @visibleForTesting
  bool get hasActiveGlobalConfigUpstream => _globalConfigUpstreamSub != null;

  /// Injects a test source stream for [watchGlobalConfig] without Firebase initialization.
  @visibleForTesting
  void setGlobalConfigSourceForTest(Stream<GlobalConfig> Function()? factory) {
    resetSessionStreams();
    _globalConfigSourceOverride = factory;
  }

  String _computeGlobalConfigSessionKey() {
    if (_globalConfigSourceOverride != null) {
      final cfg = FirebaseConfigService.instance;
      return 'test|${cfg.appGenerationNotifier.value}|${cfg.connectionMode}|${cfg.cloudFamilyUid ?? ''}';
    }
    final cfg = FirebaseConfigService.instance;
    return '${cfg.appGenerationNotifier.value}|${cfg.connectionMode}|${cfg.cloudFamilyUid ?? ''}|${_paths.globalConfigDocPath}';
  }

  /// Cancels any active shared session streams and wipes in-memory cache so
  /// signing out or switching family accounts never leaks cached config across accounts.
  void resetSessionStreams() {
    _globalConfigUpstreamSub?.cancel();
    _globalConfigUpstreamSub = null;
    _cachedGlobalConfig = null;
    _globalConfigSessionKey = null;
    _globalConfigUpstreamSubscribeCount = 0;
    final stale = List<StreamController<GlobalConfig>>.of(
      _globalConfigListeners,
    );
    _globalConfigListeners.clear();
    for (final ctrl in stale) {
      if (!ctrl.isClosed) {
        unawaited(ctrl.close());
      }
    }
  }

  FirebaseFirestore get _db => FirebaseConfigService.instance.activeFirestore;

  FirestorePathProvider get _paths => FirestorePathProvider.instance;

  DocumentReference<Map<String, dynamic>> get _globalConfigRef =>
      _db.doc(_paths.globalConfigDocPath);

  /// Returns only default keys missing from [existing] `config/global` so
  /// initializing a family preserves `parentFcmTokens` and existing overrides.
  static Map<String, dynamic> buildMissingGlobalConfigDefaults(
    Map<String, dynamic>? existing,
  ) {
    final defaults = GlobalConfig.defaults().toFirestore();
    if (existing == null || existing.isEmpty) {
      return defaults;
    }
    final missing = <String, dynamic>{};
    for (final entry in defaults.entries) {
      if (!existing.containsKey(entry.key)) {
        missing[entry.key] = entry.value;
      }
    }
    return missing;
  }

  /// Ensures `config/global` (or `families/{uid}/config/global` in cloud_shared mode)
  /// exists with KidGuard defaults upon login/registration without clobbering FCM tokens.
  Future<void> ensureGlobalConfigForNewFamily() {
    final targetPath = _paths.globalConfigDocPath;
    if (_pendingEnsurePath == targetPath &&
        _pendingEnsureGlobalConfig != null) {
      return _pendingEnsureGlobalConfig!;
    }
    _pendingEnsurePath = targetPath;
    final future = _runEnsureGlobalConfig(targetPath);
    _pendingEnsureGlobalConfig = future;
    return future.whenComplete(() {
      if (identical(_pendingEnsureGlobalConfig, future)) {
        _pendingEnsureGlobalConfig = null;
        _pendingEnsurePath = null;
      }
    });
  }

  Future<void> _runEnsureGlobalConfig(String targetPath) async {
    final docRef = _db.doc(targetPath);
    await _db.runTransaction<void>((transaction) async {
      final snap = await transaction.get(docRef);
      final missingFields = buildMissingGlobalConfigDefaults(snap.data());
      if (missingFields.isEmpty) {
        return;
      }
      transaction.set(docRef, missingFields, SetOptions(merge: true));
    });
  }

  CollectionReference<Map<String, dynamic>> get _devicesCol =>
      _db.collection(_paths.devicesCollectionPath);

  CollectionReference<Map<String, dynamic>> get _blockedLogsCol =>
      _db.collection(_paths.blockedLogsCollectionPath);

  Stream<List<DeviceStatus>> watchDevices() {
    if (FirebaseConfigService.instance.isCloudSharedMode &&
        (FirebaseConfigService.instance.cloudFamilyUid?.trim().isEmpty ??
            true)) {
      return Stream.error(
        FirebaseException(
          plugin: 'cloud_firestore',
          code: 'unauthenticated',
          message: 'Phiên đăng nhập Cloud chưa sẵn sàng. Vui lòng đăng nhập lại.',
        ),
      );
    }
    return _devicesCol.snapshots().map((snapshot) {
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
    return _devicesCol.doc(deviceId).snapshots().map((doc) {
      if (!doc.exists) {
        return null;
      }
      return DeviceStatus.fromFirestore(doc);
    });
  }

  Stream<GlobalConfig> watchGlobalConfig() {
    final sessionKey = _computeGlobalConfigSessionKey();
    if (_globalConfigSessionKey != null &&
        _globalConfigSessionKey != sessionKey) {
      resetSessionStreams();
    }
    _globalConfigSessionKey = sessionKey;

    late final StreamController<GlobalConfig> controller;
    controller = StreamController<GlobalConfig>(
      onListen: () {
        _globalConfigListeners.add(controller);
        final cached = _cachedGlobalConfig;
        if (cached != null && !controller.isClosed) {
          controller.add(cached);
        }
        _ensureGlobalConfigUpstream(sessionKey);
      },
      onCancel: () {
        _globalConfigListeners.remove(controller);
        if (_globalConfigListeners.isEmpty) {
          _globalConfigUpstreamSub?.cancel();
          _globalConfigUpstreamSub = null;
        }
      },
    );
    return controller.stream;
  }

  void _ensureGlobalConfigUpstream(String expectedSessionKey) {
    if (_globalConfigUpstreamSub != null ||
        _globalConfigListeners.isEmpty ||
        _globalConfigSessionKey != expectedSessionKey) {
      return;
    }

    final Stream<GlobalConfig> source =
        _globalConfigSourceOverride != null
        ? _globalConfigSourceOverride!()
        : _globalConfigRef.snapshots().map((doc) {
            final config = GlobalConfig.fromFirestore(doc);
            final secret = config.parentTotpSecret?.trim();
            if (secret != null && secret.isNotEmpty) {
              unawaited(TotpGenerator.cacheSecret(secret));
            }
            return config;
          });

    _globalConfigUpstreamSubscribeCount++;
    _globalConfigUpstreamSub = source.listen(
      (config) {
        if (_globalConfigSessionKey != expectedSessionKey) {
          return;
        }
        _cachedGlobalConfig = config;
        final listeners = List<StreamController<GlobalConfig>>.of(
          _globalConfigListeners,
        );
        for (final ctrl in listeners) {
          if (!ctrl.isClosed) {
            ctrl.add(config);
          }
        }
      },
      onError: (Object error, StackTrace stackTrace) {
        if (_globalConfigSessionKey != expectedSessionKey) {
          return;
        }
        final listeners = List<StreamController<GlobalConfig>>.of(
          _globalConfigListeners,
        );
        for (final ctrl in listeners) {
          if (!ctrl.isClosed) {
            ctrl.addError(error, stackTrace);
          }
        }
      },
    );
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

  /// Merges the live newest page with previously loaded older pages, deduplicating
  /// by document ID and sorting stably by `(timestamp desc, id desc)`.
  static List<BlockedLog> mergeBlockedLogPages(
    List<BlockedLog> livePage,
    List<BlockedLog> olderPages,
  ) {
    final byId = <String, BlockedLog>{};
    for (final log in olderPages) {
      byId[log.id] = log;
    }
    for (final log in livePage) {
      byId[log.id] = log;
    }
    final merged = byId.values.toList(growable: false);
    merged.sort((a, b) {
      final aMs = a.timestamp?.millisecondsSinceEpoch ?? -1;
      final bMs = b.timestamp?.millisecondsSinceEpoch ?? -1;
      final timeCmp = bMs.compareTo(aMs);
      if (timeCmp != 0) {
        return timeCmp;
      }
      return b.id.compareTo(a.id);
    });
    return merged;
  }

  /// Evaluates whether [log] belongs to the confirmed deletion scope.
  /// Strictly distinguishes devices sharing the same name via `deviceId` when available,
  /// and excludes records created after [confirmedAtUtc].
  static bool matchesBlockedLogScope(
    BlockedLog log, {
    String? deviceId,
    String? deviceName,
    BlockedCategoryFilter category = BlockedCategoryFilter.all,
    DateTime? confirmedAtUtc,
  }) {
    if (confirmedAtUtc != null &&
        log.timestamp != null &&
        log.timestamp!.toUtc().isAfter(confirmedAtUtc)) {
      return false;
    }
    if (!log.matchesFilter(category)) {
      return false;
    }

    final activeDeviceId = deviceId?.trim() ?? '';
    final activeDeviceName = deviceName?.trim() ?? '';
    final hasDeviceId = activeDeviceId.isNotEmpty;
    final hasDeviceName = activeDeviceName.isNotEmpty;

    if (hasDeviceId) {
      if (log.deviceId.isNotEmpty) {
        return log.deviceId == activeDeviceId;
      }
      // Legacy records without deviceId fall back to exact deviceName only when known.
      return hasDeviceName && log.deviceName == activeDeviceName;
    }
    if (hasDeviceName) {
      return log.deviceName == activeDeviceName;
    }
    return true;
  }

  /// Paginates through an entire ordered dataset in pages of [pageSize], even across
  /// pages containing zero matching records, deleting matching refs in committed batches.
  static Future<int> runPaginatedDeletion<TDoc, TRef>({
    required Future<List<TDoc>> Function(TDoc? startAfter, int pageSize)
        fetchPage,
    required TRef? Function(TDoc doc) matchRef,
    required Future<int> Function(List<TRef> refs) deleteBatch,
    int pageSize = 500,
  }) async {
    var deletedTotal = 0;
    TDoc? cursor;

    while (true) {
      final List<TDoc> page;
      try {
        page = await fetchPage(cursor, pageSize);
      } catch (e) {
        if (deletedTotal > 0) {
          throw PartialDeleteException(deletedCount: deletedTotal, cause: e);
        }
        rethrow;
      }

      if (page.isEmpty) {
        break;
      }

      final refsToDelete = <TRef>[];
      for (final doc in page) {
        final ref = matchRef(doc);
        if (ref != null) {
          refsToDelete.add(ref);
        }
      }

      if (refsToDelete.isNotEmpty) {
        try {
          deletedTotal += await deleteBatch(refsToDelete);
        } catch (e) {
          if (e is PartialDeleteException) {
            throw PartialDeleteException(
              deletedCount: deletedTotal + e.deletedCount,
              cause: e.cause,
            );
          }
          if (deletedTotal > 0) {
            throw PartialDeleteException(deletedCount: deletedTotal, cause: e);
          }
          rethrow;
        }
      }

      cursor = page.last;
      if (page.length < pageSize) {
        break;
      }
    }

    return deletedTotal;
  }

  Stream<List<BlockedLog>> watchBlockedLogs({int limit = 20}) {
    return watchLatestBlockedLogsPage(pageSize: limit).map((page) => page.logs);
  }

  /// Watches only the newest page of blocked logs so older pages loaded via cursor
  /// pagination do not expand the live Firestore listener.
  Stream<BlockedLogsPageResult> watchLatestBlockedLogsPage({
    int pageSize = 20,
  }) {
    return _blockedLogsCol
        .orderBy('timestamp', descending: true)
        .limit(pageSize)
        .snapshots()
        .map((snapshot) {
          final docs = snapshot.docs;
          return BlockedLogsPageResult(
            logs: docs.map(BlockedLog.fromFirestore).toList(growable: false),
            lastDocument: docs.isNotEmpty ? docs.last : null,
            rawCount: docs.length,
            hasMore: docs.length >= pageSize,
          );
        });
  }

  /// Fetches the next older page of blocked logs using [startAfter] cursor.
  Future<BlockedLogsPageResult> fetchOlderBlockedLogsPage({
    required DocumentSnapshot<Map<String, dynamic>> startAfter,
    int pageSize = 20,
  }) async {
    final snapshot = await _blockedLogsCol
        .orderBy('timestamp', descending: true)
        .startAfterDocument(startAfter)
        .limit(pageSize)
        .get();
    final docs = snapshot.docs;
    return BlockedLogsPageResult(
      logs: docs.map(BlockedLog.fromFirestore).toList(growable: false),
      lastDocument: docs.isNotEmpty ? docs.last : null,
      rawCount: docs.length,
      hasMore: docs.length >= pageSize,
    );
  }

  /// Forces a server fetch for Pull-to-Refresh and propagates errors when offline.
  Future<void> refreshCollectionFromServer(String collectionPath) async {
    await _db
        .collection(collectionPath)
        .limit(100)
        .get(const GetOptions(source: Source.server));
  }

  Future<void> refreshDevices() =>
      refreshCollectionFromServer(_paths.devicesCollectionPath);

  Future<void> refreshBlockedLogs({int limit = 20}) async {
    await _blockedLogsCol
        .orderBy('timestamp', descending: true)
        .limit(limit)
        .get(const GetOptions(source: Source.server));
  }

  Future<int> deleteOldBlockedLogs({
    Duration olderThan = const Duration(days: 30),
  }) async {
    final cutoff = Timestamp.fromDate(DateTime.now().subtract(olderThan));
    return runPaginatedDeletion<
      QueryDocumentSnapshot<Map<String, dynamic>>,
      DocumentReference<Map<String, dynamic>>
    >(
      pageSize: 500,
      fetchPage: (cursor, pageSize) async {
        Query<Map<String, dynamic>> query = _blockedLogsCol
            .where('timestamp', isLessThan: cutoff)
            .orderBy('timestamp', descending: true)
            .limit(pageSize);
        if (cursor != null) {
          query = query.startAfterDocument(cursor);
        }
        final snap = await query.get();
        return snap.docs;
      },
      matchRef: (doc) => doc.reference,
      deleteBatch: _deleteRefsInBatches,
    );
  }

  Future<int> deleteFilteredBlockedLogs({
    String? deviceId,
    String? deviceName,
    BlockedCategoryFilter category = BlockedCategoryFilter.all,
    DateTime? confirmedAtUtc,
  }) async {
    final cutoffUtc = (confirmedAtUtc ?? DateTime.now()).toUtc();
    final confirmedTimestamp = Timestamp.fromDate(cutoffUtc);

    return runPaginatedDeletion<
      QueryDocumentSnapshot<Map<String, dynamic>>,
      DocumentReference<Map<String, dynamic>>
    >(
      pageSize: 500,
      fetchPage: (cursor, pageSize) async {
        Query<Map<String, dynamic>> query = _blockedLogsCol
            .where('timestamp', isLessThanOrEqualTo: confirmedTimestamp)
            .orderBy('timestamp', descending: true)
            .limit(pageSize);
        if (cursor != null) {
          query = query.startAfterDocument(cursor);
        }
        final snap = await query.get();
        return snap.docs;
      },
      matchRef: (doc) {
        final log = BlockedLog.fromFirestore(doc);
        return matchesBlockedLogScope(
              log,
              deviceId: deviceId,
              deviceName: deviceName,
              category: category,
              confirmedAtUtc: cutoffUtc,
            )
            ? doc.reference
            : null;
      },
      deleteBatch: _deleteRefsInBatches,
    );
  }

  Future<List<DisconnectedDeviceLogGroup>> findDisconnectedDeviceBlockedLogs({
    DateTime? now,
  }) async {
    final checkTime = now ?? DateTime.now();
    final devicesSnap = await _devicesCol.get();

    final existingIds = <String>{};
    final existingNames = <String>{};
    final onlineIds = <String>{};
    final onlineNames = <String>{};

    for (final doc in devicesSnap.docs) {
      final device = DeviceStatus.fromFirestore(doc);
      if (device.deviceId.isNotEmpty) {
        existingIds.add(device.deviceId);
      }
      if (device.deviceName.isNotEmpty) {
        existingNames.add(device.deviceName);
      }
      if (device.isEffectivelyOnline(checkTime)) {
        if (device.deviceId.isNotEmpty) {
          onlineIds.add(device.deviceId);
        }
        if (device.deviceName.isNotEmpty) {
          onlineNames.add(device.deviceName);
        }
      }
    }

    final grouped = <String, _MutableLogGroup>{};
    const scanPageSize = 500;
    DocumentSnapshot<Map<String, dynamic>>? scanCursor;

    while (true) {
      Query<Map<String, dynamic>> query = _blockedLogsCol
          .orderBy(FieldPath.documentId)
          .limit(scanPageSize);
      if (scanCursor != null) {
        query = query.startAfterDocument(scanCursor);
      }
      final logsSnap = await query.get();
      if (logsSnap.docs.isEmpty) {
        break;
      }

      for (final doc in logsSnap.docs) {
        final log = BlockedLog.fromFirestore(doc);
        final isOnline =
            (log.deviceId.isNotEmpty && onlineIds.contains(log.deviceId)) ||
            (log.deviceId.isEmpty && onlineNames.contains(log.deviceName));
        if (isOnline) {
          continue;
        }

        final isDeleted =
            (log.deviceId.isNotEmpty && !existingIds.contains(log.deviceId)) ||
            (log.deviceId.isEmpty && !existingNames.contains(log.deviceName));

        final trimmedName = log.deviceName.trim();
        final displayName = trimmedName.isNotEmpty
            ? trimmedName
            : (log.deviceId.isNotEmpty ? log.deviceId : 'Máy không xác định');
        final groupKey = log.deviceId.isNotEmpty
            ? 'id:${log.deviceId}'
            : 'name:$displayName';

        final bucket = grouped.putIfAbsent(
          groupKey,
          () => _MutableLogGroup(
            key: groupKey,
            displayName: displayName,
            isDeletedFromDevices: isDeleted,
          ),
        );
        if (isDeleted) {
          bucket.isDeletedFromDevices = true;
        }
        bucket.refs.add(doc.reference);
      }

      scanCursor = logsSnap.docs.last;
      if (logsSnap.docs.length < scanPageSize) {
        break;
      }
    }

    final groups = grouped.values
        .map(
          (g) => DisconnectedDeviceLogGroup(
            key: g.key,
            displayName: g.displayName,
            isDeletedFromDevices: g.isDeletedFromDevices,
            refs: List<DocumentReference<Map<String, dynamic>>>.unmodifiable(
              g.refs,
            ),
          ),
        )
        .toList(growable: false);

    groups.sort((a, b) {
      if (a.isDeletedFromDevices != b.isDeletedFromDevices) {
        return a.isDeletedFromDevices ? -1 : 1;
      }
      return a.displayName.toLowerCase().compareTo(b.displayName.toLowerCase());
    });
    return groups;
  }

  Future<int> deleteBlockedLogRefs(
    List<DocumentReference<Map<String, dynamic>>> refs,
  ) async {
    await _deleteRefsInBatches(refs);
    return refs.length;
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

  Future<void> _writeLastActionSummaryBestEffort(
    String deviceId,
    String? summary, {
    required String label,
  }) async {
    final trimmed = summary?.trim();
    if (trimmed == null || trimmed.isEmpty) {
      return;
    }
    await runBestEffort(
      () => _devicesCol.doc(deviceId).set(<String, dynamic>{
        'lastActionSummary': trimmed,
      }, SetOptions(merge: true)),
      label: label,
    );
  }

  static const Set<String> _instantExpiringCommands = <String>{
    'SHUTDOWN',
    'LOCK_NOW',
    'UNLOCK_NOW',
    'SEND_MESSAGE',
    'GRANT_TIME',
    'GRANT_15',
    'GRANT_30',
    'ADD_TODAY_QUOTA',
    'RESET_TIMER',
  };

  Future<void> sendDeviceCommand({
    required String deviceId,
    required String type,
    Map<String, dynamic>? extraData,
    String? actedBy,
    String? lastActionSummary,
    Duration? expiresIn,
  }) async {
    final role = _normalizeRole(actedBy);
    final cmdRef = _devicesCol.doc(deviceId).collection('commands').doc();
    final upperType = type.trim().toUpperCase();
    final effectiveTtl =
        expiresIn ??
        (_instantExpiringCommands.contains(upperType)
            ? const Duration(minutes: 5)
            : null);

    await cmdRef.set(<String, dynamic>{
      'commandId': cmdRef.id,
      'type': type,
      'status': 'PENDING',
      'createdAt': FieldValue.serverTimestamp(),
      if (effectiveTtl != null)
        'expiresAt': Timestamp.fromDate(
          DateTime.now().toUtc().add(effectiveTtl),
        ),
      'actedBy': role,
      ...?extraData,
    });

    await _writeLastActionSummaryBestEffort(
      deviceId,
      lastActionSummary,
      label: 'sendDeviceCommand($type).lastActionSummary',
    );
  }

  Future<void> grantTimeCommand({
    required String deviceId,
    required int minutes,
    String message = '',
    required String actedBy,
    bool useRewardBank = false,
    String grantTarget = 'use_now',
  }) async {
    if (minutes <= 0) {
      throw const FormatException('Số phút cho thêm phải lớn hơn 0.');
    }

    final role = _normalizeRole(actedBy);
    final normalizedTarget =
        grantTarget.trim().toLowerCase() == 'today_quota'
            ? 'today_quota'
            : 'use_now';
    final cmdType =
        normalizedTarget == 'today_quota' ? 'ADD_TODAY_QUOTA' : 'GRANT_TIME';
    final timeLabel = _formatClock(DateTime.now());
    final targetLabel =
        normalizedTarget == 'today_quota'
            ? 'tăng hạn mức hôm nay +$minutes phút'
            : 'cho thêm $minutes phút dùng ngay';
    final summary = useRewardBank
        ? '$role vừa $targetLabel (trừ Ngân hàng thưởng) lúc $timeLabel'
        : '$role vừa $targetLabel lúc $timeLabel';

    if (useRewardBank) {
      final deviceRef = _devicesCol.doc(deviceId);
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
          'commandId': commandRef.id,
          'type': cmdType,
          'grantTarget': normalizedTarget,
          'status': 'PENDING',
          'createdAt': FieldValue.serverTimestamp(),
          'expiresAt': Timestamp.fromDate(
            DateTime.now().toUtc().add(const Duration(minutes: 5)),
          ),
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
      type: cmdType,
      actedBy: role,
      extraData: <String, dynamic>{
        'minutes': minutes,
        'message': message,
        'useRewardBank': false,
        'grantTarget': normalizedTarget,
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
    final deviceRef = _devicesCol.doc(deviceId);

    if (minutes > 0) {
      final until = now.add(Duration(minutes: minutes));
      final untilLabel = _formatClock(until);
      final summary =
          '$role vừa bật Chế độ Bố/mẹ ($minutes phút, đến $untilLabel) lúc $timeLabel';

      await deviceRef.set(<String, dynamic>{
        'parentModeUntil': Timestamp.fromDate(until.toUtc()),
      }, SetOptions(merge: true));

      await sendDeviceCommand(
        deviceId: deviceId,
        type: 'SET_PARENT_MODE',
        actedBy: role,
        extraData: <String, dynamic>{'minutes': minutes},
        lastActionSummary: summary,
      );
      return;
    }

    final summary = '$role vừa tắt Chế độ Bố/mẹ lúc $timeLabel';
    await deviceRef.set(<String, dynamic>{
      'parentModeUntil': FieldValue.delete(),
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'SET_PARENT_MODE',
      actedBy: role,
      extraData: const <String, dynamic>{'minutes': 0},
      lastActionSummary: summary,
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
    final deviceRef = _devicesCol.doc(deviceId);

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

    await _devicesCol.doc(deviceId).update(<String, dynamic>{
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

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'focusModeUntil': until == null
          ? FieldValue.delete()
          : Timestamp.fromDate(until.toUtc()),
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
      lastActionSummary: summary,
    );
  }

  /// Resolves a child's approval request (`FILE_EXEC` or `WEB_DOMAIN`), updates
  /// `devices/{deviceId}.pendingApprovalRequests`, sends `RESOLVE_APPROVAL`, and
  /// whitelists `WEB_DOMAIN` on `APPROVED_ALWAYS` (plus `examAllowedDomains` if exam mode active).
  Future<void> resolveApprovalRequest({
    required DeviceStatus device,
    required ApprovalRequest request,
    required String decision,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final normalizedDecision = decision.trim().toUpperCase();
    final now = DateTime.now();
    final nowUtc = now.toUtc();
    final timeLabel = _formatClock(now);

    final updatedRequests = device.pendingApprovalRequests
        .map((item) {
          if (item.requestId == request.requestId) {
            return item.copyWith(
              status: normalizedDecision,
              resolvedBy: role,
              resolvedAtUtc: nowUtc,
            );
          }
          return item;
        })
        .toList(growable: false);

    // Keep the list bounded to recent items (all pending + up to 20 resolved).
    final pending = updatedRequests.where((r) => r.isPending).toList();
    final resolved = updatedRequests.where((r) => !r.isPending).toList();
    final capped = <ApprovalRequest>[
      ...pending,
      ...resolved.take(20),
    ];

    await _devicesCol.doc(device.deviceId).set(<String, dynamic>{
      'pendingApprovalRequests': capped
          .map((r) => r.toMap())
          .toList(growable: false),
    }, SetOptions(merge: true));

    if (request.isWebDomain && normalizedDecision == 'APPROVED_ALWAYS') {
      final domain = normalizeDomain(request.target);
      final fallbackKeyword = normalizeKeywordInput(
        request.target,
        stripPath: true,
      );
      final targetEntry = domain.isNotEmpty ? domain : fallbackKeyword;
      if (targetEntry.isNotEmpty) {
        final configUpdates = <String, dynamic>{
          'whitelistDomainKeywords': FieldValue.arrayUnion(<String>[
            targetEntry,
          ]),
        };
        if (device.isInExamMode(now) && domain.isNotEmpty) {
          configUpdates['examAllowedDomains'] = FieldValue.arrayUnion(<String>[
            domain,
          ]);
        }
        await _globalConfigRef.set(configUpdates, SetOptions(merge: true));
      }
    }

    final actionLabel = switch (normalizedDecision) {
      'APPROVED_ONCE' => 'cho phép 1 lần',
      'APPROVED_ALWAYS' => 'luôn cho phép',
      _ => 'từ chối',
    };
    final summary =
        '$role vừa $actionLabel "${request.target}" lúc $timeLabel';

    await sendDeviceCommand(
      deviceId: device.deviceId,
      type: 'RESOLVE_APPROVAL',
      actedBy: role,
      extraData: <String, dynamic>{
        'requestId': request.requestId,
        'decision': normalizedDecision,
        'target': request.target,
        if (request.fileSha256 != null && request.fileSha256!.isNotEmpty)
          'fileSha256': request.fileSha256,
      },
      lastActionSummary: summary,
    );
  }

  /// Pauses or resumes Internet access on a child PC (DNS block with offline PC access).
  Future<void> setPauseInternet({
    required String deviceId,
    required bool paused,
    DateTime? untilUtc,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final now = DateTime.now();
    final timeLabel = _formatClock(now);

    final summary = !paused
        ? '$role vừa mở lại mạng Internet lúc $timeLabel'
        : (untilUtc == null
              ? '$role vừa cắt mạng Internet (đến khi bật lại) lúc $timeLabel'
              : '$role vừa cắt mạng Internet đến ${_formatClock(untilUtc)} lúc $timeLabel');

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'pauseInternet': paused,
      'pauseInternetUntilUtc': (paused && untilUtc != null)
          ? Timestamp.fromDate(untilUtc.toUtc())
          : FieldValue.delete(),
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
      lastActionSummary: summary,
    );
  }

  /// Enables or disables Exam Allowlist Mode ("Mùa thi — Chỉ cho phép") on a child PC.
  Future<void> setExamAllowlistMode({
    required String deviceId,
    required bool enabled,
    DateTime? untilUtc,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final now = DateTime.now();
    final timeLabel = _formatClock(now);

    final summary = !enabled
        ? '$role vừa tắt Chế độ Mùa thi lúc $timeLabel'
        : (untilUtc == null
              ? '$role vừa bật Chế độ Mùa thi (không giới hạn) lúc $timeLabel'
              : '$role vừa bật Chế độ Mùa thi đến ${_formatClock(untilUtc)} lúc $timeLabel');

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'examAllowlistMode': enabled,
      'examModeUntilUtc': (enabled && untilUtc != null)
          ? Timestamp.fromDate(untilUtc.toUtc())
          : FieldValue.delete(),
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
      lastActionSummary: summary,
    );
  }

  /// Sets or clears a one-day "Chỉ hôm nay thôi" override on a child PC (auto-expires after 00:00).
  Future<void> setTodayOverride({
    required String deviceId,
    required TodayOverride? override,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final timeLabel = _formatClock(DateTime.now());
    final isClearing = override == null || !override.hasAnyChange;

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'todayOverride': isClearing ? FieldValue.delete() : override.toMap(),
    }, SetOptions(merge: true));

    final summary = isClearing
        ? '$role vừa đặt lại ngoại lệ hôm nay về lịch gốc lúc $timeLabel'
        : '$role vừa cập nhật ngoại lệ "Chỉ hôm nay thôi" lúc $timeLabel';

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
      lastActionSummary: summary,
    );
  }

  /// Updates per-application daily usage limits (`Map<processNameLower, limitMinutes>`) for a child PC.
  Future<void> setPerAppLimits({
    required String deviceId,
    required Map<String, int> perAppLimits,
    String? actedBy,
  }) async {
    final role = _normalizeRole(actedBy);
    final timeLabel = _formatClock(DateTime.now());

    final normalized = <String, int>{};
    perAppLimits.forEach((rawKey, minutes) {
      var key = rawKey.trim().toLowerCase();
      if (key.endsWith('.exe')) {
        key = key.substring(0, key.length - 4).trim();
      }
      if (key.isNotEmpty && minutes > 0) {
        normalized[key] = minutes.clamp(1, 1440);
      }
    });

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'perAppLimits': normalized,
    }, SetOptions(merge: true));

    await sendDeviceCommand(
      deviceId: deviceId,
      type: 'REFRESH_CONFIG',
      actedBy: role,
      lastActionSummary:
          '$role vừa cập nhật hạn mức riêng từng ứng dụng lúc $timeLabel',
    );
  }

  /// Toggles one of the 7 1-tap quick-block services in `config/global.blockedServices`.
  Future<void> toggleBlockedService(String serviceId, bool blocked) async {
    final normalized = serviceId.trim().toLowerCase();
    if (normalized.isEmpty) {
      throw const FormatException('Mã dịch vụ không hợp lệ.');
    }
    await _globalConfigRef.set(<String, dynamic>{
      'blockedServices': blocked
          ? FieldValue.arrayUnion(<String>[normalized])
          : FieldValue.arrayRemove(<String>[normalized]),
      'protectionPreset': 'custom',
      'configRevision': FieldValue.increment(1),
    }, SetOptions(merge: true));
  }

  /// Updates v3.3.0 global protection fields and bumps `configRevision` so PCs report real confirmation.
  Future<void> updateGlobalProtectionFields(
    Map<String, dynamic> fields, {
    bool markCustomPreset = true,
  }) async {
    if (fields.isEmpty) return;
    await _globalConfigRef.set(<String, dynamic>{
      ...fields,
      if (markCustomPreset && !fields.containsKey('protectionPreset'))
        'protectionPreset': 'custom',
      'configRevision': FieldValue.increment(1),
    }, SetOptions(merge: true));
  }

  /// Queries durable daily statistics from `devices/{deviceId}/dailyStats` within [fromDate]..[toDate]
  /// (`yyyy-MM-dd`), merging gracefully with legacy `device.weeklyHistory` for older PCs.
  Future<Map<String, DurableDailyStatRecord>> getDailyStatsRange(
    DeviceStatus device, {
    required String fromDate,
    required String toDate,
  }) async {
    final merged = <String, DurableDailyStatRecord>{};

    // 1. Seed from legacy weeklyHistory (for PCs <= v3.2.7 that haven't uploaded dailyStats yet).
    device.weeklyHistory.forEach((dateKey, entry) {
      if (dateKey.length == 10 &&
          dateKey.compareTo(fromDate) >= 0 &&
          dateKey.compareTo(toDate) <= 0) {
        merged[dateKey] = DurableDailyStatRecord(
          date: dateKey,
          deviceId: device.deviceId,
          activeSeconds: entry.activeSeconds,
          entertainmentSeconds: entry.activeSeconds,
          blockedCount: entry.blockedCount,
          appUsage: entry.appUsage,
          isFromLegacyWeeklyHistory: true,
        );
      }
    });

    // 2. Overlay authoritative durable records from `devices/{deviceId}/dailyStats`.
    try {
      final col = _db.collection(
        _paths.deviceDailyStatsCollectionPath(device.deviceId),
      );
      final snap = await col
          .where(FieldPath.documentId, isGreaterThanOrEqualTo: fromDate)
          .where(FieldPath.documentId, isLessThanOrEqualTo: toDate)
          .get();
      for (final doc in snap.docs) {
        final rec = DurableDailyStatRecord.fromFirestore(
          doc.id,
          doc.data(),
          fallbackDeviceId: device.deviceId,
        );
        if (rec.isDeleted) {
          merged.remove(rec.date);
        } else {
          merged[rec.date] = rec;
        }
      }
    } catch (_) {
      // Fall back gracefully to legacy weeklyHistory if older Firestore Rules or offline.
    }

    return merged;
  }

  /// Exports a dedicated, family/device-scoped History Backup JSON (separate from Config Backup).
  Future<Map<String, dynamic>> exportHistoryBackupJson(
    DeviceStatus device, {
    String? fromDate,
    String? toDate,
  }) async {
    final start = fromDate ?? '2020-01-01';
    final end = toDate ?? '2099-12-31';
    final map = await getDailyStatsRange(device, fromDate: start, toDate: end);
    final sortedKeys = map.keys.toList()..sort();
    final records = sortedKeys.map((k) => map[k]!.toBackupMap()).toList();
    final rawCheck = jsonEncode(<String, dynamic>{
      'familyUid': _paths.cloudFamilyUid ?? '',
      'deviceId': device.deviceId,
      'records': records,
    });
    final checksum = sha256.convert(utf8.encode(rawCheck)).toString();
    return <String, dynamic>{
      'backupType': 'kidguard_history_backup',
      'schemaVersion': 2,
      'exportedAtUtc': DateTime.now().toUtc().toIso8601String(),
      'familyUid': _paths.cloudFamilyUid ?? '',
      'deviceId': device.deviceId,
      'deviceName': device.deviceName,
      'recordCount': records.length,
      'records': records,
      'checksumSha256': checksum,
    };
  }

  /// Restores a validated History Backup JSON scoped strictly to the current family.
  /// Never touches `config/global`.
  Future<({int restored, int skippedDuplicates, int conflicts})>
  restoreHistoryBackupJson(
    Map<String, dynamic> payload,
    DeviceStatus targetDevice, {
    bool allowRelinkedInSameFamily = false,
  }) async {
    if (payload['backupType'] != 'kidguard_history_backup') {
      throw const FormatException(
        'Tệp không phải bản sao lưu lịch sử KidGuard hợp lệ.',
      );
    }
    final currentFamily = (_paths.cloudFamilyUid ?? '').trim();
    final backupFamily = (payload['familyUid']?.toString() ?? '').trim();
    if (currentFamily != backupFamily) {
      throw const FormatException(
        'Bản sao lưu thuộc gia đình khác, không thể khôi phục chéo gia đình.',
      );
    }
    final sourceDeviceId = (payload['deviceId']?.toString() ?? '').trim();
    if (sourceDeviceId != targetDevice.deviceId && !allowRelinkedInSameFamily) {
      throw FormatException(
        'Bản sao lưu thuộc máy "$sourceDeviceId". Hãy xác nhận khôi phục liên kết trong cùng gia đình.',
      );
    }

    final rawRecords = payload['records'];
    if (rawRecords is! List) {
      throw const FormatException('Danh sách ngày trong bản sao lưu không hợp lệ.');
    }

    final existing = await getDailyStatsRange(
      targetDevice,
      fromDate: '2020-01-01',
      toDate: '2099-12-31',
    );
    var restored = 0;
    var skipped = 0;
    var conflicts = 0;

    final col = _db.collection(
      _paths.deviceDailyStatsCollectionPath(targetDevice.deviceId),
    );
    WriteBatch batch = _db.batch();
    var pendingOps = 0;

    for (final item in rawRecords) {
      if (item is! Map) continue;
      final recMap = Map<String, dynamic>.from(item);
      final dateKey = (recMap['date']?.toString() ?? '').trim();
      if (!RegExp(r'^\d{4}-\d{2}-\d{2}$').hasMatch(dateKey)) continue;

      final incomingSec =
          recMap['activeSeconds'] is num ? (recMap['activeSeconds'] as num).toInt() : 0;
      final prev = existing[dateKey];
      if (prev != null && !prev.isFromLegacyWeeklyHistory) {
        if (prev.activeSeconds == incomingSec) {
          skipped++;
          continue;
        }
        conflicts++;
        continue;
      }

      batch.set(col.doc(dateKey), <String, dynamic>{
        ...recMap,
        'deviceId': targetDevice.deviceId,
        if (currentFamily.isNotEmpty) 'familyUid': currentFamily,
        'authoritativeSource': 'backup_restore',
        'updatedAtUtc': FieldValue.serverTimestamp(),
      }, SetOptions(merge: true));
      restored++;
      pendingOps++;

      if (pendingOps >= 400) {
        await batch.commit();
        batch = _db.batch();
        pendingOps = 0;
      }
    }

    if (pendingOps > 0) {
      await batch.commit();
    }
    return (restored: restored, skippedDuplicates: skipped, conflicts: conflicts);
  }

  /// Adds an educational/always-allowed app process name to `config/global.alwaysAllowedApps`.
  Future<void> addAlwaysAllowedApp(String rawApp) async {
    var normalized = rawApp.trim().toLowerCase();
    if (normalized.endsWith('.exe')) {
      normalized = normalized.substring(0, normalized.length - 4).trim();
    }
    if (normalized.isEmpty) {
      throw const FormatException('Tên tiến trình ứng dụng không được để trống.');
    }
    await _globalConfigRef.set(<String, dynamic>{
      'alwaysAllowedApps': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeAlwaysAllowedApp(String app) async {
    await _globalConfigRef.set(<String, dynamic>{
      'alwaysAllowedApps': FieldValue.arrayRemove(<String>[app]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultAlwaysAllowedApps() async {
    await _globalConfigRef.set(<String, dynamic>{
      'alwaysAllowedApps': FieldValue.arrayUnion(
        GlobalConfig.defaultAlwaysAllowedApps,
      ),
    }, SetOptions(merge: true));
  }

  /// Adds an educational domain to `config/global.examAllowedDomains` for Exam Allowlist Mode.
  Future<void> addExamAllowedDomain(String rawDomain) async {
    final normalized = normalizeDomain(rawDomain);
    if (normalized.isEmpty) {
      throw const FormatException('Tên miền học tập không hợp lệ.');
    }
    await _globalConfigRef.set(<String, dynamic>{
      'examAllowedDomains': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeExamAllowedDomain(String domain) async {
    await _globalConfigRef.set(<String, dynamic>{
      'examAllowedDomains': FieldValue.arrayRemove(<String>[domain]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultExamAllowedDomains() async {
    await _globalConfigRef.set(<String, dynamic>{
      'examAllowedDomains': FieldValue.arrayUnion(
        GlobalConfig.defaultExamAllowedDomains,
      ),
    }, SetOptions(merge: true));
  }

  /// Ensures `config/global.parentTotpSecret` exists (generating a 20-byte Base32 secret once if absent)
  /// and caches it locally in SharedPreferences for 100% offline 6-digit code generation.
  Future<String> ensureTotpSecretIfMissing() async {
    final snap = await _globalConfigRef.get();
    final existingRaw = snap.data()?['parentTotpSecret'];
    if (existingRaw is String && existingRaw.trim().isNotEmpty) {
      final secret = existingRaw.trim();
      await TotpGenerator.cacheSecret(secret);
      return secret;
    }

    final generated = TotpGenerator.generateBase32Secret();
    await _globalConfigRef.set(<String, dynamic>{
      'parentTotpSecret': generated,
    }, SetOptions(merge: true));
    await TotpGenerator.cacheSecret(generated);
    return generated;
  }

  /// Updates `config/global.requireOneTimeCodeOnPc`. Ensures a TOTP secret exists before enabling.
  Future<void> updateRequireOneTimeCodeOnPc(bool requireOneTimeCode) async {
    if (requireOneTimeCode) {
      await ensureTotpSecretIfMissing();
    }
    await _globalConfigRef.set(<String, dynamic>{
      'requireOneTimeCodeOnPc': requireOneTimeCode,
    }, SetOptions(merge: true));
  }

  Future<void> deleteDevices({
    required List<DeviceStatus> targets,
    DateTime? now,
    bool deleteBlockedLogs = false,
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
      await _devicesCol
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

    final deletedIds = targets.map((d) => d.deviceId).toSet();
    final deletedNames = targets
        .map((d) => d.deviceName.trim())
        .where((name) => name.isNotEmpty)
        .toSet();

    final refsToDelete = <DocumentReference<Map<String, dynamic>>>[];
    for (final device in targets) {
      final deviceRef = _devicesCol.doc(device.deviceId);
      final commandSnap = await deviceRef.collection('commands').get();
      refsToDelete.addAll(commandSnap.docs.map((doc) => doc.reference));
      refsToDelete.add(deviceRef);
    }

    if (deleteBlockedLogs) {
      final logsSnap = await _blockedLogsCol.get();
      for (final doc in logsSnap.docs) {
        final log = BlockedLog.fromFirestore(doc);
        final matchesId =
            log.deviceId.isNotEmpty && deletedIds.contains(log.deviceId);
        final matchesLegacyName =
            log.deviceId.isEmpty && deletedNames.contains(log.deviceName.trim());
        if (matchesId || matchesLegacyName) {
          refsToDelete.add(doc.reference);
        }
      }
    }

    await _deleteRefsInBatches(refsToDelete);

    final selectedId = selectedDeviceFilter.value?.deviceId;
    if (selectedId != null && deletedIds.contains(selectedId)) {
      selectedDeviceFilter.value = null;
    }
  }

  Future<int> _deleteRefsInBatches(
    List<DocumentReference<Map<String, dynamic>>> refs,
  ) async {
    if (refs.isEmpty) {
      return 0;
    }
    const chunkSize = 400;
    var committed = 0;
    for (var i = 0; i < refs.length; i += chunkSize) {
      final batch = _db.batch();
      final end = (i + chunkSize < refs.length) ? i + chunkSize : refs.length;
      for (var j = i; j < end; j++) {
        batch.delete(refs[j]);
      }
      try {
        await batch.commit();
        committed += (end - i);
      } catch (e) {
        if (committed > 0) {
          throw PartialDeleteException(deletedCount: committed, cause: e);
        }
        rethrow;
      }
    }
    return committed;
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

  Future<void> addWhitelistTitleKeyword(String rawKeyword) async {
    final normalized = normalizeKeywordInput(rawKeyword, stripPath: false);
    if (normalized.length < 2) {
      throw const FormatException(
        'Từ khóa tiêu đề ngoại lệ phải có ít nhất 2 ký tự.',
      );
    }

    await _globalConfigRef.set(<String, dynamic>{
      'whitelistTitleKeywords': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeWhitelistTitleKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'whitelistTitleKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultWhitelistTitleKeywords() async {
    await _globalConfigRef.set(<String, dynamic>{
      'whitelistTitleKeywords': FieldValue.arrayUnion(
        GlobalConfig.defaultWhitelistTitleKeywords,
      ),
    }, SetOptions(merge: true));
  }

  Future<void> addEducationalYoutubeKeyword(String rawKeyword) async {
    final normalized = normalizeKeywordInput(rawKeyword, stripPath: false);
    if (normalized.length < 2) {
      throw const FormatException(
        'Từ khóa YouTube học tập phải có ít nhất 2 ký tự.',
      );
    }

    await _globalConfigRef.set(<String, dynamic>{
      'educationalYoutubeKeywords': FieldValue.arrayUnion(<String>[normalized]),
    }, SetOptions(merge: true));
  }

  Future<void> removeEducationalYoutubeKeyword(String keyword) async {
    await _globalConfigRef.set(<String, dynamic>{
      'educationalYoutubeKeywords': FieldValue.arrayRemove(<String>[keyword]),
    }, SetOptions(merge: true));
  }

  Future<void> restoreDefaultEducationalYoutubeKeywords() async {
    await _globalConfigRef.set(<String, dynamic>{
      'educationalYoutubeKeywords': FieldValue.arrayUnion(
        GlobalConfig.defaultEducationalYoutubeKeywords,
      ),
    }, SetOptions(merge: true));
  }

  Future<void> updateFocusSchedules({
    required String deviceId,
    required List<FocusScheduleItem> schedules,
  }) async {
    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'focusSchedules': schedules
          .map((s) => s.toMap())
          .toList(growable: false),
    }, SetOptions(merge: true));
    await sendDeviceCommand(deviceId: deviceId, type: 'REFRESH_CONFIG');
  }

  Future<void> updateAllowEducationalYoutubeInFocus({
    required String deviceId,
    required bool allow,
  }) async {
    await _devicesCol.doc(deviceId).set(<String, dynamic>{
      'allowEducationalYoutubeInFocus': allow,
    }, SetOptions(merge: true));
    await sendDeviceCommand(deviceId: deviceId, type: 'REFRESH_CONFIG');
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

    await _devicesCol.doc(deviceId).set(<String, dynamic>{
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
    bool? enforceSafeSearch,
    bool? enforceYoutubeRestrictedMode,
    bool? blockIncognito,
    bool? blockVpnAndProxy,
    bool? blockExtraBrowsers,
    bool? blockUntrustedDownloadsExe,
    bool? eyeCareEnabled,
    bool? autoUpdatePc,
    bool? experimentalAuditOnlyMode,
    bool? experimentalAgreementMode,
  }) async {
    final payload = <String, dynamic>{};
    if (enforceSafeSearch != null) {
      payload['enforceSafeSearch'] = enforceSafeSearch;
    }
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
    if (blockExtraBrowsers != null) {
      payload['blockExtraBrowsers'] = blockExtraBrowsers;
    }
    if (blockUntrustedDownloadsExe != null) {
      payload['blockUntrustedDownloadsExe'] = blockUntrustedDownloadsExe;
    }
    if (eyeCareEnabled != null) {
      payload['eyeCareEnabled'] = eyeCareEnabled;
    }
    if (autoUpdatePc != null) {
      payload['autoUpdatePc'] = autoUpdatePc;
    }
    if (experimentalAuditOnlyMode != null) {
      payload['experimentalAuditOnlyMode'] = experimentalAuditOnlyMode;
    }
    if (experimentalAgreementMode != null) {
      payload['experimentalAgreementMode'] = experimentalAgreementMode;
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
    final validationError = AppLockService.validateNewParentPin(newPin);
    if (validationError != null) {
      throw FormatException(validationError);
    }
    final hash = sha256.convert(utf8.encode(newPin.trim())).toString().toLowerCase();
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

  /// Exports global config (excluding PIN & FCM tokens) and device settings to a JSON-serializable map.
  Future<Map<String, dynamic>> exportBackupConfigJson() async {
    final globalDoc = await _globalConfigRef.get();
    final config = GlobalConfig.fromFirestore(globalDoc);
    final devicesSnap = await _devicesCol.get();

    final devicesMap = <String, dynamic>{};
    for (final doc in devicesSnap.docs) {
      final device = DeviceStatus.fromFirestore(doc);
      devicesMap[doc.id] = <String, dynamic>{
        'deviceName': device.deviceName,
        'customMaxContinuousMinutes': device.customMaxContinuousMinutes,
        'customResetBreakMinutes': device.customResetBreakMinutes,
        'dailyQuotaEnabled': device.dailyQuotaEnabled,
        'customWeekdayQuotaMinutes': device.customWeekdayQuotaMinutes,
        'customWeekendQuotaMinutes': device.customWeekendQuotaMinutes,
        'curfewEnabled': device.curfewEnabled,
        'curfewStart': device.curfewStart,
        'curfewEnd': device.curfewEnd,
        'weekendCurfewStart': device.weekendCurfewStart,
        'weekendCurfewEnd': device.weekendCurfewEnd,
        'curfewAction': device.curfewAction,
        'allowEducationalYoutubeInFocus': device.allowEducationalYoutubeInFocus,
        'perAppLimits': device.perAppLimits,
        'focusSchedules': device.focusSchedules
            .map((s) => s.toMap())
            .toList(growable: false),
      };
    }

    return <String, dynamic>{
      'schemaVersion': '3.1',
      'exportedAt': DateTime.now().toIso8601String(),
      'globalConfig': config.toBackupJson(),
      'devices': devicesMap,
    };
  }

  /// Validates and restores global settings and matching existing device settings from a backup payload.
  Future<int> importBackupConfigJson(Map<String, dynamic> payload) async {
    final schemaVersion = payload['schemaVersion'];
    final rawGlobal = payload['globalConfig'];
    if (schemaVersion is! String ||
        schemaVersion.trim().isEmpty ||
        rawGlobal is! Map) {
      throw const FormatException(
        'Tệp sao lưu không hợp lệ (thiếu schemaVersion hoặc globalConfig).',
      );
    }

    final globalPayload = _sanitizeGlobalBackupPayload(rawGlobal);
    if (globalPayload.isNotEmpty) {
      await _globalConfigRef.set(globalPayload, SetOptions(merge: true));
    }

    var updatedDevices = 0;
    final rawDevices = payload['devices'];
    if (rawDevices is Map) {
      final existingSnap = await _devicesCol.get();
      final existingIds = existingSnap.docs.map((doc) => doc.id).toSet();

      for (final entry in rawDevices.entries) {
        final deviceId = entry.key;
        final rawDevice = entry.value;
        if (deviceId is! String ||
            !existingIds.contains(deviceId) ||
            rawDevice is! Map) {
          continue;
        }
        final devicePayload = _sanitizeDeviceBackupPayload(rawDevice);
        if (devicePayload.isEmpty) {
          continue;
        }
        await _devicesCol
            .doc(deviceId)
            .set(devicePayload, SetOptions(merge: true));
        updatedDevices++;
      }
    }

    return updatedDevices;
  }

  static Map<String, dynamic> _sanitizeGlobalBackupPayload(
    Map<dynamic, dynamic> raw,
  ) {
    return GlobalConfig.parseBackupJson(raw);
  }

  static Map<String, dynamic> _sanitizeDeviceBackupPayload(
    Map<dynamic, dynamic> raw,
  ) {
    final payload = <String, dynamic>{};

    final rawName = raw['deviceName'];
    if (rawName is String && rawName.trim().isNotEmpty) {
      payload['deviceName'] = rawName.trim();
    }

    const nullableIntKeys = <String>[
      'customMaxContinuousMinutes',
      'customResetBreakMinutes',
      'customWeekdayQuotaMinutes',
      'customWeekendQuotaMinutes',
    ];
    for (final key in nullableIntKeys) {
      if (!raw.containsKey(key)) {
        continue;
      }
      final val = raw[key];
      if (val == null) {
        payload[key] = null;
      } else if (val is num && val.toInt() > 0) {
        payload[key] = val.toInt();
      }
    }
    if (payload.containsKey('customWeekdayQuotaMinutes')) {
      payload['weekdayDailyLimitMinutes'] = payload['customWeekdayQuotaMinutes'];
    }
    if (payload.containsKey('customWeekendQuotaMinutes')) {
      payload['weekendDailyLimitMinutes'] = payload['customWeekendQuotaMinutes'];
    }

    if (raw.containsKey('dailyQuotaEnabled')) {
      final dq = raw['dailyQuotaEnabled'];
      if (dq == null || dq is bool) {
        payload['dailyQuotaEnabled'] = dq;
      }
    }
    if (raw['curfewEnabled'] is bool) {
      payload['curfewEnabled'] = raw['curfewEnabled'] as bool;
    }
    for (final key in const <String>['curfewStart', 'curfewEnd', 'curfewAction']) {
      final val = raw[key];
      if (val is String && val.trim().isNotEmpty) {
        payload[key] = val.trim();
      }
    }
    for (final key in const <String>['weekendCurfewStart', 'weekendCurfewEnd']) {
      if (!raw.containsKey(key)) {
        continue;
      }
      final val = raw[key];
      if (val == null) {
        payload[key] = null;
      } else if (val is String && val.trim().isNotEmpty) {
        payload[key] = val.trim();
      }
    }
    if (raw['allowEducationalYoutubeInFocus'] is bool) {
      payload['allowEducationalYoutubeInFocus'] =
          raw['allowEducationalYoutubeInFocus'] as bool;
    }
    if (raw['focusSchedules'] is List) {
      payload['focusSchedules'] = (raw['focusSchedules'] as List)
          .whereType<Map<dynamic, dynamic>>()
          .map((m) => FocusScheduleItem.fromMap(m).toMap())
          .toList(growable: false);
    }
    if (raw['perAppLimits'] is Map) {
      final limits = <String, int>{};
      (raw['perAppLimits'] as Map).forEach((key, val) {
        if (key is String && key.trim().isNotEmpty && val is num && val.toInt() > 0) {
          limits[key.trim().toLowerCase()] = val.toInt().clamp(1, 1440);
        }
      });
      payload['perAppLimits'] = limits;
    }

    return payload;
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

class _MutableLogGroup {
  _MutableLogGroup({
    required this.key,
    required this.displayName,
    required this.isDeletedFromDevices,
  });

  final String key;
  final String displayName;
  bool isDeletedFromDevices;
  final List<DocumentReference<Map<String, dynamic>>> refs =
      <DocumentReference<Map<String, dynamic>>>[];
}
