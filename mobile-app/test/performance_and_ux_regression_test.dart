import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/blocked_log.dart';
import 'package:kidguard_parent/models/device_status.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/fcm_service.dart';
import 'package:kidguard_parent/services/firebase_config_service.dart';
import 'package:kidguard_parent/services/firestore_service.dart';
import 'package:kidguard_parent/services/update_check_service.dart';

void main() {
  group('3-tab navigation & FCM routing regression', () {
    test('maps notification types to 3-tab shell indices', () {
      expect(FcmService.tabIndexForNotificationType('TIME_LIMIT'), 0);
      expect(FcmService.tabIndexForNotificationType('EXTRA_TIME_REQUEST'), 0);
      expect(FcmService.tabIndexForNotificationType('APPROVAL_REQUEST'), 0);
      expect(FcmService.tabIndexForNotificationType('AGREEMENT_REQUEST'), 0);
      expect(FcmService.tabIndexForNotificationType('CURFEW_SHUTDOWN'), 0);
      expect(FcmService.tabIndexForNotificationType('WEEKLY_DIGEST'), 0);

      expect(FcmService.tabIndexForNotificationType('BLOCKED_WEB'), 1);
      expect(FcmService.tabIndexForNotificationType('TAMPER_ALERT'), 1);
      expect(FcmService.tabIndexForNotificationType('UNKNOWN'), isNull);
    });

    test('prioritizes actionable & security alerts over routine sync', () {
      expect(FcmService.isHighPriorityNotification('APPROVAL_REQUEST'), isTrue);
      expect(
        FcmService.isHighPriorityNotification('EXTRA_TIME_REQUEST'),
        isTrue,
      );
      expect(
        FcmService.isHighPriorityNotification('AGREEMENT_REQUEST'),
        isTrue,
      );
      expect(FcmService.isHighPriorityNotification('TAMPER_ALERT'), isTrue);
      expect(FcmService.isHighPriorityNotification('TIME_LIMIT'), isTrue);
      expect(FcmService.isHighPriorityNotification('BLOCKED_WEB'), isFalse);

      expect(FcmService.isRoutineSyncNotification('SYNC_OK'), isTrue);
      expect(FcmService.isRoutineSyncNotification('HEARTBEAT'), isTrue);
      expect(FcmService.isRoutineSyncNotification('BACKGROUND_SYNC'), isTrue);
      expect(FcmService.isRoutineSyncNotification('APPROVAL_REQUEST'), isFalse);
    });
  });

  group('ABI-aware APK release selection', () {
    final releaseAssets = <Map<String, dynamic>>[
      {'name': 'KidGuard-Parent-Public-arm64.apk', 'size': 30000000},
      {'name': 'KidGuard-Parent-Public-armv7.apk', 'size': 28000000},
      {'name': 'KidGuard-Parent-Public-x86_64.apk', 'size': 32000000},
      {'name': 'KidGuard-Parent-Public.apk', 'size': 73000000},
      {'name': 'KidGuard-Parent-arm64.apk', 'size': 30500000},
      {'name': 'KidGuard-Parent.apk', 'size': 73500000},
    ];

    test('maps Android ABIs to release suffixes', () {
      expect(UpdateCheckService.abiAssetSuffixFor('arm64-v8a'), 'arm64');
      expect(UpdateCheckService.abiAssetSuffixFor('armeabi-v7a'), 'armv7');
      expect(UpdateCheckService.abiAssetSuffixFor('x86_64'), 'x86_64');
      expect(UpdateCheckService.abiAssetSuffixFor('mips64'), isNull);
    });

    test('selects matching ABI public APK before Universal fallback', () {
      final arm64 = UpdateCheckService.selectApkAsset(
        releaseAssets,
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a', 'armeabi-v7a'],
      );
      expect(arm64?['name'], 'KidGuard-Parent-Public-arm64.apk');

      final armv7 = UpdateCheckService.selectApkAsset(
        releaseAssets,
        preferPublicApk: true,
        preferredAbis: const ['armeabi-v7a'],
      );
      expect(armv7?['name'], 'KidGuard-Parent-Public-armv7.apk');

      final x86 = UpdateCheckService.selectApkAsset(
        releaseAssets,
        preferPublicApk: true,
        preferredAbis: const ['x86_64'],
      );
      expect(x86?['name'], 'KidGuard-Parent-Public-x86_64.apk');
    });

    test('falls back to Universal APK when ABI-specific asset is absent', () {
      final universalOnly = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-Public.apk', 'size': 73000000},
      ];
      final selected = UpdateCheckService.selectApkAsset(
        universalOnly,
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
      );
      expect(selected?['name'], 'KidGuard-Parent-Public.apk');
    });

    test('selects internal ABI APK when preferPublicApk is false', () {
      final selected = UpdateCheckService.selectApkAsset(
        releaseAssets,
        preferPublicApk: false,
        preferredAbis: const ['arm64-v8a'],
      );
      expect(selected?['name'], 'KidGuard-Parent-arm64.apk');
    });

    test('prefers versioned single ARM64 APK filename when present', () {
      final versionedAssets = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-Public-v3.2.6.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent-v3.2.6.apk', 'size': 29800000},
      ];
      final pub = UpdateCheckService.selectApkAsset(
        versionedAssets,
        preferPublicApk: true,
        preferredAbis: const ['arm64-v8a'],
        releaseVersion: '3.2.6',
      );
      expect(pub?['name'], 'KidGuard-Parent-Public-v3.2.6.apk');

      final priv = UpdateCheckService.selectApkAsset(
        versionedAssets,
        preferPublicApk: false,
        preferredAbis: const ['arm64-v8a'],
        releaseVersion: '3.2.6',
      );
      expect(priv?['name'], 'KidGuard-Parent-v3.2.6.apk');
    });

    test('never hands ARM64-only APK to ARMv7 device and picks -armv7 even when reversed', () {
      final arm64AndArmv7 = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-Public-v3.2.6.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent-Public-arm64.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent-Public-armv7.apk', 'size': 25900000},
      ];
      final picked = UpdateCheckService.selectApkAsset(
        arm64AndArmv7,
        preferPublicApk: true,
        preferredAbis: const ['armeabi-v7a'],
        releaseVersion: '3.2.6',
      );
      expect(picked?['name'], 'KidGuard-Parent-Public-armv7.apk');

      // When ONLY ARM64 exists, ARMv7 must receive null (never an incompatible 64-bit APK)
      final arm64Only = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-Public-v3.2.6.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent-Public-v3.2.6-arm64.apk', 'size': 29800000},
      ];
      final armv7Missing = UpdateCheckService.selectApkAsset(
        arm64Only,
        preferPublicApk: true,
        preferredAbis: const ['armeabi-v7a'],
        releaseVersion: '3.2.6',
      );
      expect(armv7Missing, isNull);
    });

    test('never crosses Public <-> Private channels when target channel APK is absent', () {
      final privateOnly = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-v3.2.6-arm64.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent.apk', 'size': 73000000},
      ];
      expect(
        UpdateCheckService.selectApkAsset(
          privateOnly,
          preferPublicApk: true,
          preferredAbis: const ['arm64-v8a'],
          releaseVersion: '3.2.6',
        ),
        isNull,
      );

      final publicOnly = <Map<String, dynamic>>[
        {'name': 'KidGuard-Parent-Public-v3.2.6-arm64.apk', 'size': 29800000},
        {'name': 'KidGuard-Parent-Public.apk', 'size': 73000000},
      ];
      expect(
        UpdateCheckService.selectApkAsset(
          publicOnly,
          preferPublicApk: false,
          preferredAbis: const ['arm64-v8a'],
          releaseVersion: '3.2.6',
        ),
        isNull,
      );
    });

    test('isNewerVersion compares +buildNumber tie-breakers accurately', () {
      expect(UpdateCheckService.isNewerVersion('3.2.6+18', '3.2.6+17'), isTrue);
      expect(UpdateCheckService.isNewerVersion('3.2.6+17', '3.2.6+18'), isFalse);
      expect(UpdateCheckService.isNewerVersion('3.2.6+18', '3.2.6+18'), isFalse);
      expect(UpdateCheckService.isNewerVersion('3.2.7', '3.2.6+18'), isTrue);
    });
  });

  group('BlockedLogs pagination merge & full-scope paginated deletion', () {
    BlockedLog makeLog(
      String id, {
      required String deviceId,
      required String deviceName,
      required DateTime tsUtc,
      String category = 'Người lớn',
    }) {
      return BlockedLog(
        id: id,
        deviceId: deviceId,
        deviceName: deviceName,
        domain: '$id.example.com',
        category: category,
        timestamp: tsUtc,
      );
    }

    test('mergeBlockedLogPages deduplicates IDs and orders ties deterministically', () {
      final t1 = DateTime.utc(2026, 12, 28, 10, 0, 0);
      final t0 = DateTime.utc(2026, 12, 28, 9, 0, 0);
      final live = [
        makeLog('log_b', deviceId: 'pc_1', deviceName: 'PC', tsUtc: t1),
        makeLog('log_a', deviceId: 'pc_1', deviceName: 'PC', tsUtc: t1),
      ];
      final older = [
        makeLog('log_a', deviceId: 'pc_1', deviceName: 'PC', tsUtc: t1),
        makeLog('log_old', deviceId: 'pc_1', deviceName: 'PC', tsUtc: t0),
      ];

      final merged = FirestoreService.mergeBlockedLogPages(live, older);
      expect(merged.map((l) => l.id).toList(), ['log_b', 'log_a', 'log_old']);
    });

    test('matchesBlockedLogScope separates same-named devices and excludes post-confirm logs', () {
      final confirmAt = DateTime.utc(2026, 12, 28, 12, 0, 0);
      final logPc1 = makeLog(
        'l1',
        deviceId: 'pc_1',
        deviceName: 'ADMIN-PC',
        tsUtc: confirmAt.subtract(const Duration(minutes: 1)),
      );
      final logPc2SameName = makeLog(
        'l2',
        deviceId: 'pc_2',
        deviceName: 'ADMIN-PC',
        tsUtc: confirmAt.subtract(const Duration(minutes: 1)),
      );
      final logAfterConfirm = makeLog(
        'l3',
        deviceId: 'pc_1',
        deviceName: 'ADMIN-PC',
        tsUtc: confirmAt.add(const Duration(seconds: 5)),
      );

      expect(
        FirestoreService.matchesBlockedLogScope(
          logPc1,
          deviceId: 'pc_1',
          deviceName: 'ADMIN-PC',
          confirmedAtUtc: confirmAt,
        ),
        isTrue,
      );
      expect(
        FirestoreService.matchesBlockedLogScope(
          logPc2SameName,
          deviceId: 'pc_1',
          deviceName: 'ADMIN-PC',
          confirmedAtUtc: confirmAt,
        ),
        isFalse,
      );
      expect(
        FirestoreService.matchesBlockedLogScope(
          logAfterConfirm,
          deviceId: 'pc_1',
          deviceName: 'ADMIN-PC',
          confirmedAtUtc: confirmAt,
        ),
        isFalse,
      );
    });

    test('runPaginatedDeletion deletes all 501 matching docs while preserving 40 out-of-scope and post-confirm docs', () async {
      final confirmAt = DateTime.utc(2026, 12, 28, 12, 0, 0);
      final dataset = <BlockedLog>[
        // 5 post-confirm docs that must NOT be deleted
        for (var i = 0; i < 5; i++)
          makeLog(
            'after_$i',
            deviceId: 'pc_target',
            deviceName: 'PC',
            tsUtc: confirmAt.add(Duration(seconds: i + 1)),
          ),
        // 40 out-of-scope docs (same name, different deviceId) placed on page 1
        for (var i = 0; i < 40; i++)
          makeLog(
            'other_$i',
            deviceId: 'pc_other',
            deviceName: 'PC',
            tsUtc: confirmAt.subtract(Duration(seconds: i + 1)),
          ),
        // 501 matching docs spanning across page 1 and page 2
        for (var i = 0; i < 501; i++)
          makeLog(
            'match_$i',
            deviceId: 'pc_target',
            deviceName: 'PC',
            tsUtc: confirmAt.subtract(Duration(seconds: 100 + i)),
          ),
      ];

      final deletedIds = <String>{};
      final deletedCount = await FirestoreService.runPaginatedDeletion<BlockedLog, String>(
        pageSize: 500,
        fetchPage: (cursor, pageSize) async {
          final start = cursor == null ? 0 : dataset.indexOf(cursor) + 1;
          if (start >= dataset.length) {
            return const <BlockedLog>[];
          }
          final end = (start + pageSize < dataset.length)
              ? start + pageSize
              : dataset.length;
          return dataset.sublist(start, end);
        },
        matchRef: (log) => FirestoreService.matchesBlockedLogScope(
          log,
          deviceId: 'pc_target',
          deviceName: 'PC',
          confirmedAtUtc: confirmAt,
        )
            ? log.id
            : null,
        deleteBatch: (refs) async {
          deletedIds.addAll(refs);
          return refs.length;
        },
      );

      expect(deletedCount, 501);
      final remaining = dataset.where((l) => !deletedIds.contains(l.id)).toList();
      expect(remaining.length, 45); // 40 out-of-scope + 5 post-confirm
      expect(remaining.every((l) => !l.id.startsWith('match_')), isTrue);
    });

    test('runPaginatedDeletion advances past 0-match first page and surfaces PartialDeleteException on mid-way drop', () async {
      final confirmAt = DateTime.utc(2026, 12, 28, 12, 0, 0);
      final dataset = <BlockedLog>[
        // Entire page 1 (20 docs) belongs to Machine A (0 matches for Machine B)
        for (var i = 0; i < 20; i++)
          makeLog(
            'a_$i',
            deviceId: 'pc_a',
            deviceName: 'PC-A',
            tsUtc: confirmAt.subtract(Duration(seconds: i + 1)),
          ),
        // Page 2 has 15 docs for Machine B
        for (var i = 0; i < 15; i++)
          makeLog(
            'b_$i',
            deviceId: 'pc_b',
            deviceName: 'PC-B',
            tsUtc: confirmAt.subtract(Duration(seconds: 100 + i)),
          ),
      ];

      final deleted = <String>[];
      final count = await FirestoreService.runPaginatedDeletion<BlockedLog, String>(
        pageSize: 20,
        fetchPage: (cursor, pageSize) async {
          final start = cursor == null ? 0 : dataset.indexOf(cursor) + 1;
          if (start >= dataset.length) return const <BlockedLog>[];
          final end = (start + pageSize < dataset.length)
              ? start + pageSize
              : dataset.length;
          return dataset.sublist(start, end);
        },
        matchRef: (log) => FirestoreService.matchesBlockedLogScope(
          log,
          deviceId: 'pc_b',
          deviceName: 'PC-B',
          confirmedAtUtc: confirmAt,
        )
            ? log.id
            : null,
        deleteBatch: (refs) async {
          deleted.addAll(refs);
          return refs.length;
        },
      );
      expect(count, 15);
      expect(deleted.length, 15);

      // Mid-way network drop on page 2 after deleting 20 items on page 1
      var callNum = 0;
      await expectLater(
        () => FirestoreService.runPaginatedDeletion<BlockedLog, String>(
          pageSize: 20,
          fetchPage: (cursor, pageSize) async {
            callNum++;
            if (callNum == 2) {
              throw Exception('network-lost');
            }
            return dataset.sublist(0, 20);
          },
          matchRef: (log) => log.id,
          deleteBatch: (refs) async => refs.length,
        ),
        throwsA(
          isA<PartialDeleteException>().having(
            (e) => e.deletedCount,
            'deletedCount',
            20,
          ),
        ),
      );
    });
  });

  group('DailyHistoryEntry per-day entertainment app breakdown', () {
    test('parses appUsage map cleanly and ignores invalid entries', () {
      final entry = DailyHistoryEntry.fromMap(<Object?, Object?>{
        'activeSeconds': 1800,
        'blockedCount': 2,
        'appUsage': <Object?, Object?>{
          'RobloxPlayerBeta': 1200,
          'msedge [Facebook Reels]': 600,
          '': 100,
          'zeroApp': 0,
        },
      });
      expect(entry.activeSeconds, 1800);
      expect(entry.blockedCount, 2);
      expect(entry.appUsage['RobloxPlayerBeta'], 1200);
      expect(entry.appUsage['msedge [Facebook Reels]'], 600);
      expect(entry.appUsage.length, 2);
    });
  });

  group('Backward compatibility defaults', () {
    test('GlobalConfig.defaults preserves core limits and experimental flags', () {
      final config = GlobalConfig.defaults();
      expect(config.maxContinuousMinutes, greaterThan(0));
      expect(config.weekdayDailyLimitMinutes, greaterThan(0));
      expect(config.experimentalAuditOnlyMode, isFalse);
      expect(config.experimentalAgreementMode, isFalse);
    });

    test('internalSelfHostedOnly always resolves to nativeDefault over stale cloud_shared', () {
      final source = FirebaseConfigService.resolveStartupSource(
        savedConfig: null,
        storedConnectionMode: FirebaseConfigService.modeCloudShared,
        cloudDefaultsConfigured: true,
        preferNativeFirebase: true,
        internalSelfHostedOnly: true,
      );
      expect(source, StartupFirebaseSource.nativeDefault);
    });
  });
}
