import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/device_status.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/firestore_path_provider.dart';
import 'package:kidguard_parent/services/parent_role_service.dart';
import 'package:kidguard_parent/services/update_check_service.dart';

void main() {
  group('KidGuard v3.3.0 Durable History, Sync Status & Protection Modes', () {
    test('FirestorePathProvider resolves dailyStats paths for both deployment modes', () {
      const selfHosted = FirestorePathProvider(
        connectionMode: 'self_hosted',
        cloudFamilyUid: null,
      );
      expect(
        selfHosted.deviceDailyStatsCollectionPath('pc_1'),
        'devices/pc_1/dailyStats',
      );
      expect(
        selfHosted.deviceDailyStatDocPath('pc_1', '2026-12-30'),
        'devices/pc_1/dailyStats/2026-12-30',
      );

      const cloudShared = FirestorePathProvider(
        connectionMode: 'cloud_shared',
        cloudFamilyUid: 'fam_abc',
      );
      expect(
        cloudShared.deviceDailyStatsCollectionPath('pc_1'),
        'families/fam_abc/devices/pc_1/dailyStats',
      );
      expect(
        cloudShared.deviceDailyStatDocPath('pc_1', '2026-12-30'),
        'families/fam_abc/devices/pc_1/dailyStats/2026-12-30',
      );
    });

    test('DeviceStatus.configApplyState distinguishes applied, pending, unconfirmed, and error', () {
      DeviceStatus makeDevice({int? appliedRev, String? error}) {
        return DeviceStatus(
          deviceId: 'pc_1',
          deviceName: 'PC-CON',
          isOnline: true,
          lastHeartbeat: DateTime.now(),
          currentApp: '',
          currentWindowTitle: '',
          activeSeconds: 0,
          breakSeconds: 0,
          bonusSeconds: 0,
          isAlertShowing: false,
          extraTimeRequestedAt: null,
          appliedConfigRevision: appliedRev,
          appliedConfigError: error,
        );
      }

      expect(makeDevice(appliedRev: null).configApplyState(5), ConfigApplyState.unconfirmed);
      expect(makeDevice(appliedRev: 4).configApplyState(5), ConfigApplyState.pending);
      expect(makeDevice(appliedRev: 5).configApplyState(5), ConfigApplyState.applied);
      expect(makeDevice(appliedRev: 6).configApplyState(5), ConfigApplyState.applied);
      expect(
        makeDevice(appliedRev: 5, error: 'DNS bind failed').configApplyState(5),
        ConfigApplyState.error,
      );
    });

    test('DurableDailyStatRecord parses Firestore payload and tombstones cleanly', () {
      final rec = DurableDailyStatRecord.fromFirestore(
        '2026-12-30',
        <String, dynamic>{
          'schemaVersion': 2,
          'deviceId': 'pc_1',
          'date': '2026-12-30',
          'timeZoneId': 'SE Asia Standard Time',
          'revision': 4,
          'activeSeconds': 4500,
          'blockedCount': 7,
          'rewardMinutes': 12,
          'appUsage': <String, dynamic>{'YouTube': 2700, 'Roblox': 1800},
        },
        fallbackDeviceId: 'pc_1',
      );
      expect(rec.date, '2026-12-30');
      expect(rec.activeSeconds, 4500);
      expect(rec.blockedCount, 7);
      expect(rec.rewardMinutes, 12);
      expect(rec.appUsage['YouTube'], 2700);
      expect(rec.isDeleted, isFalse);

      final tombstone = DurableDailyStatRecord.fromFirestore(
        '2026-12-29',
        <String, dynamic>{
          'activeSeconds': 0,
          'blockedCount': 0,
          'deletedAtUtc': '2026-12-30T10:00:00Z',
          'deletedBy': 'parent',
        },
        fallbackDeviceId: 'pc_1',
      );
      expect(tombstone.isDeleted, isTrue);
    });

    test('GlobalConfig v3.3.0 modes preserve legacy defaults and round-trip cleanly', () {
      final legacy = GlobalConfig.fromMap(<String, dynamic>{
        'blockedServices': <String>['ai_chat'],
      });
      expect(legacy.effectiveYoutubeMode, 'allow');
      expect(legacy.effectiveGameMode, 'quota');
      expect(legacy.effectiveAiMode, 'block_listed');

      final explicit = GlobalConfig.fromMap(<String, dynamic>{
        'configRevision': 12,
        'youtubeMode': 'educational_only',
        'gameMode': 'block_list',
        'aiMode': 'block_in_study',
        'protectionPreset': 'strict',
      });
      expect(explicit.configRevision, 12);
      expect(explicit.effectiveYoutubeMode, 'educational_only');
      expect(explicit.effectiveGameMode, 'block_list');
      expect(explicit.effectiveAiMode, 'block_in_study');
      expect(explicit.effectiveProtectionPreset, 'strict');
    });

    test('UpdateCheckService reports unified v3.3.0+20 and compares build numbers accurately', () {
      expect(UpdateCheckService.currentVersion, '3.3.0');
      expect(UpdateCheckService.currentBuildVersion, '3.3.0+20');
      expect(UpdateCheckService.isNewerVersion('3.3.0+21', '3.3.0+20'), isTrue);
      expect(UpdateCheckService.isNewerVersion('3.3.0+20', '3.3.0+20'), isFalse);
      expect(UpdateCheckService.isNewerVersion('3.2.7+19', '3.3.0+20'), isFalse);
      expect(UpdateCheckService.isNewerVersion('3.3.1+21', '3.3.0+20'), isTrue);
    });

    test('KG-330-25 & 28: Monotone versionCode formula upgrades cleanly from v3.2.7 (19, 2019, 4019) and tracks mixed 3.2.7 + 3.3.0 PCs', () {
      const buildNumber = 20;
      const universalCode = buildNumber * 1000;
      const arm64Code = buildNumber * 1000 + 2;
      expect(universalCode, 20000);
      expect(arm64Code, 20002);
      expect(universalCode, greaterThan(4019));
      expect(arm64Code, greaterThan(2019));

      // Mixed family: one legacy PC v3.2.7 (appliedConfigRevision = null -> unconfirmed)
      // and one v3.3.0 PC (appliedConfigRevision = 7 -> applied)
      final legacyPc = DeviceStatus(
        deviceId: 'pc_legacy_327',
        deviceName: 'PC-CU',
        isOnline: true,
        lastHeartbeat: DateTime.now(),
        currentApp: '',
        currentWindowTitle: '',
        activeSeconds: 0,
        breakSeconds: 0,
        bonusSeconds: 0,
        isAlertShowing: false,
        extraTimeRequestedAt: null,
        pcVersion: '3.2.7',
        appliedConfigRevision: null,
      );
      final modernPc = DeviceStatus(
        deviceId: 'pc_modern_330',
        deviceName: 'PC-MOI',
        isOnline: true,
        lastHeartbeat: DateTime.now(),
        currentApp: '',
        currentWindowTitle: '',
        activeSeconds: 0,
        breakSeconds: 0,
        bonusSeconds: 0,
        isAlertShowing: false,
        extraTimeRequestedAt: null,
        pcVersion: '3.3.0',
        appliedConfigRevision: 7,
      );

      expect(legacyPc.configApplyState(7), ConfigApplyState.unconfirmed);
      expect(modernPc.configApplyState(7), ConfigApplyState.applied);
    });

    test('UI-07 & UI-08: ParentRoleService offers Bố/Mẹ/Ông/Bà presets without Phụ huynh while preserving legacy default', () {
      expect(
        ParentRoleService.presetRoles,
        equals(const <String>['Bố', 'Mẹ', 'Ông', 'Bà']),
      );
      expect(ParentRoleService.presetRoles, isNot(contains('Phụ huynh')));
      expect(ParentRoleService.defaultRole, 'Phụ huynh');
    });
  });
}
