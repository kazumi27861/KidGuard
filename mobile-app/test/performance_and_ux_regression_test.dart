import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/device_status.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/fcm_service.dart';
import 'package:kidguard_parent/services/firebase_config_service.dart';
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
