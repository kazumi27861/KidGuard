import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/device_status.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/services/shutdown_registry.dart';
import 'package:kidguard_parent/services/totp_generator.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  const vectorSecret = 'JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP';

  group('TotpGenerator (RFC 6238, 15-min step)', () {
    test('Base32 encode/decode round-trip and vector secret bytes', () {
      final decoded = TotpGenerator.decodeBase32(vectorSecret);
      expect(
        decoded,
        Uint8List.fromList(<int>[
          0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x21, 0xDE, 0xAD, 0xBE, 0xEF,
          0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x21, 0xDE, 0xAD, 0xBE, 0xEF,
        ]),
      );
      expect(TotpGenerator.encodeBase32(decoded), vectorSecret);

      final generated = TotpGenerator.generateBase32Secret();
      expect(generated.length, 32); // 20 bytes -> 32 Base32 chars
      expect(TotpGenerator.decodeBase32(generated).length, 20);
    });

    test('matches exact cross-platform RFC 6238 test vectors', () {
      final t1 = DateTime.utc(2026, 1, 1, 0, 0, 0);
      final t2 = DateTime.utc(2026, 6, 15, 12, 30, 0);
      final t3 = DateTime.utc(2026, 12, 31, 23, 59, 59);

      final c1 = TotpGenerator.generateCode(vectorSecret, t1);
      final c2 = TotpGenerator.generateCode(vectorSecret, t2);
      final c3 = TotpGenerator.generateCode(vectorSecret, t3);

      expect(c1, '613849');
      expect(c2, '156486');
      expect(c3, '308820');
      expect(c1.length, 6);
      expect(c2.length, 6);
      expect(c3.length, 6);
      expect(TotpGenerator.formatDisplayCode(c1), '613 849');
    });

    test('preserves leading-zero padding for 6-digit codes', () {
      // Find a step within the first 500 steps of 2026 that yields a leading zero.
      final base = DateTime.utc(2026, 1, 1, 0, 0, 0);
      String? leadingZeroCode;
      for (var i = 0; i < 500; i++) {
        final code = TotpGenerator.generateCode(
          vectorSecret,
          base.add(Duration(seconds: i * TotpGenerator.defaultStepSeconds)),
        );
        if (code.startsWith('0')) {
          leadingZeroCode = code;
          break;
        }
      }
      expect(leadingZeroCode, isNotNull);
      expect(leadingZeroCode!.length, 6);
      expect(leadingZeroCode.startsWith('0'), isTrue);
    });

    test('verifyCode accepts ±1 step and rejects ±2 steps', () {
      final now = DateTime.utc(2026, 6, 15, 12, 30, 0);
      final currentCode = TotpGenerator.generateCode(vectorSecret, now);
      final prev1Code = TotpGenerator.generateCode(
        vectorSecret,
        now.subtract(const Duration(seconds: 900)),
      );
      final next1Code = TotpGenerator.generateCode(
        vectorSecret,
        now.add(const Duration(seconds: 900)),
      );
      final prev2Code = TotpGenerator.generateCode(
        vectorSecret,
        now.subtract(const Duration(seconds: 1800)),
      );
      final next2Code = TotpGenerator.generateCode(
        vectorSecret,
        now.add(const Duration(seconds: 1800)),
      );

      expect(
        TotpGenerator.verifyCode(vectorSecret, currentCode, now, toleranceSteps: 1),
        isTrue,
      );
      expect(
        TotpGenerator.verifyCode(
          vectorSecret,
          TotpGenerator.formatDisplayCode(currentCode),
          now,
          toleranceSteps: 1,
        ),
        isTrue,
      );
      expect(
        TotpGenerator.verifyCode(vectorSecret, prev1Code, now, toleranceSteps: 1),
        isTrue,
      );
      expect(
        TotpGenerator.verifyCode(vectorSecret, next1Code, now, toleranceSteps: 1),
        isTrue,
      );
      expect(
        TotpGenerator.verifyCode(vectorSecret, prev2Code, now, toleranceSteps: 1),
        isFalse,
      );
      expect(
        TotpGenerator.verifyCode(vectorSecret, next2Code, now, toleranceSteps: 1),
        isFalse,
      );
      expect(
        TotpGenerator.verifyCode(vectorSecret, 'abcdef', now, toleranceSteps: 1),
        isFalse,
      );
    });

    test('remainingSecondsInStep calculates exact 15-minute step remainder', () {
      expect(
        TotpGenerator.remainingSecondsInStep(DateTime.utc(2026, 1, 1, 0, 0, 0)),
        900,
      );
      expect(
        TotpGenerator.remainingSecondsInStep(DateTime.utc(2026, 1, 1, 0, 0, 1)),
        899,
      );
      expect(
        TotpGenerator.remainingSecondsInStep(DateTime.utc(2026, 1, 1, 0, 14, 59)),
        1,
      );
      expect(
        TotpGenerator.remainingSecondsInStep(DateTime.utc(2026, 12, 31, 23, 59, 59)),
        1,
      );
    });

    test('caches and clears TOTP secret in SharedPreferences for offline access', () async {
      SharedPreferences.setMockInitialValues(<String, Object>{});
      await TotpGenerator.clearCachedSecret();
      expect(await TotpGenerator.loadCachedSecret(), isNull);

      await TotpGenerator.cacheSecret(vectorSecret);
      expect(TotpGenerator.cachedSecretNotifier.value, vectorSecret);
      expect(await TotpGenerator.loadCachedSecret(), vectorSecret);

      await TotpGenerator.clearCachedSecret();
      expect(TotpGenerator.cachedSecretNotifier.value, isNull);
      expect(await TotpGenerator.loadCachedSecret(), isNull);
    });
  });

  group('GlobalConfig v3.1.0 & Backup/Restore security', () {
    test('defaults populate v3.1.0 fields and preserve enforceSafeSearch=true', () {
      final defaults = GlobalConfig.defaults();
      expect(defaults.enforceSafeSearch, isTrue);
      expect(defaults.requireOneTimeCodeOnPc, isFalse);
      expect(defaults.parentTotpSecret, isNull);
      expect(defaults.blockedServices, isEmpty);
      expect(
        defaults.alwaysAllowedApps,
        containsAll(<String>['winword', 'excel', 'zoom', 'code', 'scratch']),
      );
      expect(
        defaults.examAllowedDomains,
        containsAll(<String>['olm.vn', 'azota.vn', 'meet.google.com', 'docs.google.com']),
      );
    });

    test('toBackupJson & parseBackupJson preserve v3.1.0 fields and strictly exclude secrets', () {
      final config = GlobalConfig.fromMap(<String, dynamic>{
        'parentTotpSecret': vectorSecret,
        'parentPinHash': 'deadbeef00112233',
        'parentFcmTokens': <String>['fcm-1', 'fcm-2'],
        'requireOneTimeCodeOnPc': true,
        'enforceSafeSearch': true,
        'alwaysAllowedApps': <String>['winword', 'scratch', 'geogebra'],
        'blockedServices': <String>['tiktok', 'roblox', 'ai_chat'],
        'examAllowedDomains': <String>['olm.vn', 'azota.vn'],
      });

      final exported = config.toBackupJson();
      expect(exported.containsKey('parentTotpSecret'), isFalse);
      expect(exported.containsKey('parentPinHash'), isFalse);
      expect(exported.containsKey('parentFcmTokens'), isFalse);
      expect(exported['enforceSafeSearch'], isTrue);
      expect(exported['alwaysAllowedApps'], <String>['winword', 'scratch', 'geogebra']);
      expect(exported['blockedServices'], <String>['tiktok', 'roblox', 'ai_chat']);
      expect(exported['examAllowedDomains'], <String>['olm.vn', 'azota.vn']);

      // Simulate malicious/tampered backup attempting to inject secrets on restore.
      final tamperedBackup = <String, dynamic>{
        ...exported,
        'parentTotpSecret': 'AAAAAAAAAAAAAAAA',
        'parentPinHash': '0000000000000000',
        'parentFcmTokens': <String>['evil-token'],
      };
      final sanitized = GlobalConfig.parseBackupJson(tamperedBackup);
      expect(sanitized.containsKey('parentTotpSecret'), isFalse);
      expect(sanitized.containsKey('parentPinHash'), isFalse);
      expect(sanitized.containsKey('parentFcmTokens'), isFalse);
      expect(sanitized['enforceSafeSearch'], isTrue);
      expect(sanitized['alwaysAllowedApps'], <String>['winword', 'scratch', 'geogebra']);
      expect(sanitized['blockedServices'], <String>['tiktok', 'roblox', 'ai_chat']);
      expect(sanitized['examAllowedDomains'], <String>['olm.vn', 'azota.vn']);
    });
  });

  group('DeviceStatus v3.1.0 models', () {
    test('parses perAppLimits, todayOverride, pauseInternet, examMode, and pendingApprovalRequests', () {
      final now = DateTime(2026, 6, 15, 14, 0, 0);
      final status = DeviceStatus.fromMap(<String, dynamic>{
        'deviceId': 'pc-02',
        'deviceName': 'ADMIN-KEM',
        'isOnline': true,
        'perAppLimits': <String, dynamic>{'robloxplayerbeta': 30, 'chrome': 60},
        'todayOverride': <String, dynamic>{
          'date': '2026-06-15',
          'extraQuotaMinutes': 30,
          'bedtimeExtensionMinutes': 30,
          'disableBedtimeToday': false,
          'updatedBy': 'Mẹ',
        },
        'pauseInternet': true,
        'pauseInternetUntilUtc': '2026-06-15T16:00:00Z',
        'examAllowlistMode': true,
        'examModeUntilUtc': '2026-06-15T15:30:00Z',
        'pendingApprovalRequests': <Map<String, dynamic>>[
          <String, dynamic>{
            'requestId': 'req-1',
            'type': 'FILE_EXEC',
            'target': 'ScratchSetup.exe',
            'fileSha256': 'abc123def456',
            'reason': 'Cài phần mềm học lập trình',
            'status': 'PENDING',
            'createdAtUtc': '2026-06-15T13:55:00Z',
          },
          <String, dynamic>{
            'requestId': 'req-2',
            'type': 'WEB_DOMAIN',
            'target': 'khanacademy.org',
            'reason': 'Học Toán',
            'status': 'APPROVED_ALWAYS',
            'resolvedBy': 'Bố',
          },
        ],
      });

      expect(status.perAppLimits, <String, int>{'robloxplayerbeta': 30, 'chrome': 60});
      expect(status.activeTodayOverride(now)?.extraQuotaMinutes, 30);
      expect(status.activeTodayOverride(DateTime(2026, 6, 16, 8, 0)), isNull);
      expect(status.isInternetPaused(DateTime.utc(2026, 6, 15, 15, 0)), isTrue);
      expect(status.isInternetPaused(DateTime.utc(2026, 6, 15, 17, 0)), isFalse);
      expect(status.isInExamMode(DateTime.utc(2026, 6, 15, 15, 0)), isTrue);
      expect(status.isInExamMode(DateTime.utc(2026, 6, 15, 16, 0)), isFalse);
      expect(status.pendingApprovalRequests.length, 2);
      expect(status.activePendingApprovalRequests.length, 1);
      expect(status.activePendingApprovalRequests.first.requestId, 'req-1');
      expect(status.activePendingApprovalRequests.first.isFileExec, isTrue);
    });
  });

  group('ShutdownRegistry multi-device lifecycle', () {
    test('persists, restores, expires, and clears multiple devices independently', () async {
      SharedPreferences.setMockInitialValues(<String, Object>{});
      var clock = DateTime(2026, 12, 18, 8, 0, 0);
      final reg = ShutdownRegistry(clock: () => clock);

      await reg.set('pc-1', clock.add(const Duration(seconds: 60)));
      await reg.set('pc-2', clock.add(const Duration(seconds: 15)));
      expect(reg.isPending('pc-1'), isTrue);
      expect(reg.isPending('pc-2'), isTrue);

      // Advance 20s: pc-2 expires, pc-1 remains active
      clock = clock.add(const Duration(seconds: 20));
      final restored = ShutdownRegistry(clock: () => clock);
      await restored.load();
      expect(restored.isPending('pc-1'), isTrue);
      expect(restored.remainingSeconds('pc-1'), 40);
      expect(restored.isPending('pc-2'), isFalse);

      // Clear pc-1
      await restored.clear('pc-1');
      expect(restored.isPending('pc-1'), isFalse);
      expect(restored.hasAnyPending, isFalse);
    });
  });
}
