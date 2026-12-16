import 'dart:convert';
import 'dart:io';

import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:firebase_auth/firebase_auth.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/device_status.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/firebase_config_service.dart';
import 'package:kidguard_parent/services/firestore_path_provider.dart';
import 'package:kidguard_parent/services/update_check_service.dart';
import 'package:kidguard_parent/utils/firebase_error_formatter.dart';

void main() {
  group('FocusScheduleItem', () {
    test('evaluates same-day window and remainingSecondsUntilEnd', () {
      const schedule = FocusScheduleItem(
        id: 'mon-study',
        name: 'Tối học bài',
        daysOfWeek: <int>[DateTime.monday, DateTime.wednesday],
        startTime: '19:00',
        endTime: '21:00',
      );

      // Monday 2026-12-14 19:30:15 -> active with 89m45s = 5385s left
      final activeMon = DateTime(2026, 12, 14, 19, 30, 15);
      expect(activeMon.weekday, DateTime.monday);
      expect(schedule.isActiveAt(activeMon), isTrue);
      expect(schedule.remainingSecondsUntilEnd(activeMon), 5385);

      // Monday 21:00:00 -> boundary excluded
      final endBoundary = DateTime(2026, 12, 14, 21, 0, 0);
      expect(schedule.isActiveAt(endBoundary), isFalse);
      expect(schedule.remainingSecondsUntilEnd(endBoundary), 0);

      // Tuesday 19:30:00 -> wrong weekday
      final tuesday = DateTime(2026, 12, 15, 19, 30, 0);
      expect(tuesday.weekday, DateTime.tuesday);
      expect(schedule.isActiveAt(tuesday), isFalse);
    });

    test('evaluates overnight window across midnight and Monday wrap', () {
      const overnight = FocusScheduleItem(
        id: 'sun-night',
        name: 'Ngủ sớm cuối tuần',
        daysOfWeek: <int>[DateTime.sunday],
        startTime: '22:00',
        endTime: '06:00',
      );

      // Sunday 2026-12-13 23:30:00 -> active, ends in 6h30m = 23400s
      final sunEvening = DateTime(2026, 12, 13, 23, 30, 0);
      expect(sunEvening.weekday, DateTime.sunday);
      expect(overnight.isActiveAt(sunEvening), isTrue);
      expect(overnight.remainingSecondsUntilEnd(sunEvening), 23400);

      // Monday 2026-12-14 02:15:30 -> previous weekday was Sunday, active, 3h44m30s = 13470s left
      final monEarlyMorning = DateTime(2026, 12, 14, 2, 15, 30);
      expect(monEarlyMorning.weekday, DateTime.monday);
      expect(overnight.isActiveAt(monEarlyMorning), isTrue);
      expect(overnight.remainingSecondsUntilEnd(monEarlyMorning), 13470);

      // Monday 06:00:00 -> ended
      final monEnded = DateTime(2026, 12, 14, 6, 0, 0);
      expect(overnight.isActiveAt(monEnded), isFalse);
      expect(overnight.remainingSecondsUntilEnd(monEnded), 0);
    });

    test('disabled schedule is always inactive', () {
      const disabled = FocusScheduleItem(
        id: 'off',
        name: 'Tạm tắt',
        daysOfWeek: <int>[1, 2, 3, 4, 5, 6, 7],
        startTime: '00:00',
        endTime: '23:59',
        enabled: false,
      );
      expect(disabled.isActiveAt(DateTime(2026, 12, 14, 12, 0)), isFalse);
      expect(
        disabled.remainingSecondsUntilEnd(DateTime(2026, 12, 14, 12, 0)),
        0,
      );
    });
  });

  group('WeeklyDigest.fromMap', () {
    test('parses numeric, timestamp, and ISO string fields cleanly', () {
      final ts = Timestamp.fromDate(DateTime.utc(2026, 12, 14, 1, 0, 0));
      final digest = WeeklyDigest.fromMap(<String, dynamic>{
        'weekLabel': '07/12 – 13/12',
        'totalActiveMinutes': 345.0,
        'diffPercent': -12.6,
        'rewardBankMinutes': 40,
        'blockedCount': 7,
        'securityAlertCount': 1,
        'generatedAt': ts,
      });

      expect(digest.weekLabel, '07/12 – 13/12');
      expect(digest.totalActiveMinutes, 345);
      expect(digest.diffPercent, -13);
      expect(digest.rewardBankMinutes, 40);
      expect(digest.blockedCount, 7);
      expect(digest.securityAlertCount, 1);
      expect(digest.generatedAt, isNotNull);

      final fromIso = WeeklyDigest.fromMap(<String, dynamic>{
        'weekLabel': 'Tuần trước',
        'generatedAt': '2026-12-14T08:00:00Z',
      });
      expect(fromIso.totalActiveMinutes, 0);
      expect(fromIso.generatedAt, DateTime.utc(2026, 12, 14, 8, 0, 0));
    });
  });

  group('GlobalConfig', () {
    test('defaults autoUpdatePc to true and supports false fromMap', () {
      final defaults = GlobalConfig.defaults();
      expect(defaults.autoUpdatePc, isTrue);

      final disabled = GlobalConfig.fromMap(<String, dynamic>{
        'autoUpdatePc': false,
        'maxContinuousMinutes': 45,
      });
      expect(disabled.autoUpdatePc, isFalse);
      expect(disabled.maxContinuousMinutes, 45);
      expect(disabled.toFirestore()['autoUpdatePc'], isFalse);
    });

    test('toBackupJson includes autoUpdatePc and excludes PIN & FCM tokens', () {
      final config = GlobalConfig.fromMap(<String, dynamic>{
        'parentPinHash': 'deadbeef123456',
        'parentFcmTokens': <String>['token-a', 'token-b'],
        'autoUpdatePc': false,
      });

      final backup = config.toBackupJson();
      expect(backup['autoUpdatePc'], isFalse);
      expect(backup.containsKey('parentPinHash'), isFalse);
      expect(backup.containsKey('parentFcmTokens'), isFalse);
    });
  });

  group('FirebaseConfigService.parseJsonConfig', () {
    test('parses full google-services.json and picks com.kidguard.parent', () {
      final fullJson = jsonEncode(<String, dynamic>{
        'project_info': <String, dynamic>{
          'project_number': '123456789012',
          'project_id': 'kidguard-family-demo',
          'storage_bucket': 'kidguard-family-demo.appspot.com',
        },
        'client': <Map<String, dynamic>>[
          <String, dynamic>{
            'client_info': <String, dynamic>{
              'mobilesdk_app_id': '1:123456789012:android:otherapp',
              'android_client_info': <String, dynamic>{
                'package_name': 'com.other.app',
              },
            },
            'api_key': <Map<String, dynamic>>[
              <String, dynamic>{'current_key': 'AIzaSyOTHERKEY123456789'},
            ],
          },
          <String, dynamic>{
            'client_info': <String, dynamic>{
              'mobilesdk_app_id': '1:123456789012:android:abcdef123456',
              'android_client_info': <String, dynamic>{
                'package_name': 'com.kidguard.parent',
              },
            },
            'api_key': <Map<String, dynamic>>[
              <String, dynamic>{'current_key': 'AIzaSyPARENTKEY987654321'},
            ],
          },
        ],
      });

      final parsed = FirebaseConfigService.parseJsonConfig(fullJson);
      expect(parsed.projectId, 'kidguard-family-demo');
      expect(parsed.messagingSenderId, '123456789012');
      expect(parsed.appId, '1:123456789012:android:abcdef123456');
      expect(parsed.apiKey, 'AIzaSyPARENTKEY987654321');
      expect(parsed.packageName, 'com.kidguard.parent');
      expect(parsed.connectionMode, FirebaseConfigService.modeSelfHosted);
      expect(parsed.isComplete, isTrue);
    });

    test('parses compact PC pairing QR JSON (kg_qr: 1)', () {
      const qrJson =
          '{"kg_qr":1,"projectId":"kg-home-01","apiKey":"AIzaSyQRTESTKEY001","appId":"1:999:android:abc","messagingSenderId":"999","mode":"self_hosted"}';

      final parsed = FirebaseConfigService.parseJsonConfig(qrJson);
      expect(parsed.projectId, 'kg-home-01');
      expect(parsed.apiKey, 'AIzaSyQRTESTKEY001');
      expect(parsed.appId, '1:999:android:abc');
      expect(parsed.messagingSenderId, '999');
      expect(parsed.connectionMode, FirebaseConfigService.modeSelfHosted);
      expect(parsed.isComplete, isTrue);
    });

    test('rejects firebase-admin.json containing private_key with Vietnamese warning', () {
      final adminJson = jsonEncode(<String, dynamic>{
        'type': 'service_account',
        'project_id': 'kidguard-demo',
        'private_key': '-----BEGIN PRIVATE KEY-----\nSECRET\n-----END PRIVATE KEY-----',
        'client_email': 'firebase-adminsdk@kidguard-demo.iam.gserviceaccount.com',
      });

      expect(
        () => FirebaseConfigService.parseJsonConfig(adminJson),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            allOf(
              contains('firebase-admin.json'),
              contains('private_key'),
            ),
          ),
        ),
      );
    });
  });

  group('FirestorePathProvider', () {
    test('returns root paths in self_hosted mode or when uid is empty', () {
      const selfHosted = FirestorePathProvider(
        connectionMode: FirebaseConfigService.modeSelfHosted,
      );
      expect(selfHosted.isCloudShared, isFalse);
      expect(selfHosted.globalConfigDocPath, 'config/global');
      expect(selfHosted.devicesCollectionPath, 'devices');
      expect(selfHosted.blockedLogsCollectionPath, 'blocked_logs');
      expect(selfHosted.deviceDocPath('pc-01'), 'devices/pc-01');
      expect(
        selfHosted.deviceCommandsCollectionPath('pc-01'),
        'devices/pc-01/commands',
      );

      const cloudWithoutUid = FirestorePathProvider(
        connectionMode: FirebaseConfigService.modeCloudShared,
        cloudFamilyUid: '   ',
      );
      expect(cloudWithoutUid.isCloudShared, isFalse);
      expect(cloudWithoutUid.globalConfigDocPath, 'config/global');
      expect(cloudWithoutUid.devicesCollectionPath, 'devices');
      expect(cloudWithoutUid.blockedLogsCollectionPath, 'blocked_logs');
    });

    test('returns tenant-scoped families/uid paths in cloud_shared mode', () {
      const cloudShared = FirestorePathProvider(
        connectionMode: FirebaseConfigService.modeCloudShared,
        cloudFamilyUid: 'fam_abc123',
      );
      expect(cloudShared.isCloudShared, isTrue);
      expect(cloudShared.globalConfigDocPath, 'families/fam_abc123/config/global');
      expect(cloudShared.devicesCollectionPath, 'families/fam_abc123/devices');
      expect(
        cloudShared.blockedLogsCollectionPath,
        'families/fam_abc123/blocked_logs',
      );
      expect(
        cloudShared.deviceDocPath('pc-01'),
        'families/fam_abc123/devices/pc-01',
      );
      expect(
        cloudShared.deviceCommandsCollectionPath('pc-01'),
        'families/fam_abc123/devices/pc-01/commands',
      );
    });
  });

  group('FirebaseErrorFormatter', () {
    test('translates FirebaseAuthException codes into Vietnamese', () {
      final invalidCred = FirebaseErrorFormatter.format(
        FirebaseAuthException(code: 'invalid-credential'),
      );
      expect(invalidCred, contains('Email hoặc mật khẩu không đúng'));

      final netErr = FirebaseErrorFormatter.format(
        FirebaseAuthException(code: 'network-request-failed'),
      );
      expect(netErr, contains('Không có kết nối mạng'));
    });

    test('translates FirebaseException, SocketException, and Firestore API errors', () {
      final permDenied = FirebaseErrorFormatter.format(
        FirebaseException(plugin: 'cloud_firestore', code: 'permission-denied'),
      );
      expect(permDenied, contains('Không có quyền truy cập'));
      expect(permDenied, contains('Firestore Rules'));

      final unavailable = FirebaseErrorFormatter.format(
        FirebaseException(plugin: 'cloud_firestore', code: 'unavailable'),
      );
      expect(unavailable, contains('Không thể kết nối'));

      final socketErr = FirebaseErrorFormatter.format(
        const SocketException('Failed host lookup'),
      );
      expect(socketErr, contains('Wi-Fi/4G'));

      final apiDisabled = FirebaseErrorFormatter.format(
        Exception(
          'Cloud Firestore API has not been used in project kidguard-test before or it is disabled.',
        ),
      );
      expect(apiDisabled, contains('Cloud Firestore API chưa được bật'));
    });
  });

  group('UpdateCheckService', () {
    test('isNewerVersion compares semver correctly', () {
      expect(UpdateCheckService.isNewerVersion('2.2.1', '2.2.0'), isTrue);
      expect(UpdateCheckService.isNewerVersion('v2.3.0', '2.2.0'), isTrue);
      expect(UpdateCheckService.isNewerVersion('3.0.0', '2.9.9'), isTrue);
      expect(UpdateCheckService.isNewerVersion('2.2.0', '2.2.0'), isFalse);
      expect(UpdateCheckService.isNewerVersion('2.1.9', '2.2.0'), isFalse);
      expect(UpdateCheckService.isNewerVersion('v2.2.0+6', '2.2.0'), isFalse);
    });

    test('parseSha256ForAsset extracts matching 64-hex hash ignoring case and paths', () {
      const publicHash =
          'a1b2c3d4e5f60718293a4b5c6d7e8f90123456789abcdef0123456789abcdef0';
      const standardHash =
          '00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff';
      final sums = '''
# KidGuard v2.2.0 checksums
${publicHash.toUpperCase()}  ./dist/KidGuard-Parent-Public.apk
$standardHash *KidGuard-Parent.apk
''';

      expect(
        UpdateCheckService.parseSha256ForAsset(sums, 'KidGuard-Parent-Public.apk'),
        publicHash,
      );
      expect(
        UpdateCheckService.parseSha256ForAsset(sums, 'KidGuard-Parent.apk'),
        standardHash,
      );
      expect(
        UpdateCheckService.parseSha256ForAsset(sums, 'NonExistent.apk'),
        isNull,
      );
    });

    test('selectApkAsset prefers Public APK when dynamic config is active', () {
      final assets = <Map<String, dynamic>>[
        <String, dynamic>{
          'name': 'KidGuard-Parent.apk',
          'browser_download_url': 'https://example.com/KidGuard-Parent.apk',
        },
        <String, dynamic>{
          'name': 'KidGuard-Parent-Public.apk',
          'browser_download_url':
              'https://example.com/KidGuard-Parent-Public.apk',
        },
      ];

      final forPublic = UpdateCheckService.selectApkAsset(
        assets,
        preferPublicApk: true,
      );
      expect(forPublic?['name'], 'KidGuard-Parent-Public.apk');

      final forStandard = UpdateCheckService.selectApkAsset(
        assets,
        preferPublicApk: false,
      );
      expect(forStandard?['name'], 'KidGuard-Parent.apk');
    });
  });
}
