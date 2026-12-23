import 'dart:async';

import 'package:firebase_auth/firebase_auth.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/services/app_lock_service.dart';
import 'package:kidguard_parent/services/firebase_config_service.dart';
import 'package:kidguard_parent/utils/firebase_error_formatter.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  group('FirebaseErrorFormatter auth mapping', () {
    test('invalid-credential suggests creating a Cloud account or switching mode', () {
      final msg = FirebaseErrorFormatter.format(
        FirebaseAuthException(code: 'invalid-credential'),
      );
      expect(msg, contains('Email hoặc mật khẩu không đúng'));
      expect(msg, contains('Tạo tài khoản mới'));
      expect(msg, contains('Chế độ Firebase riêng'));
    });

    test('distinguishes network, rate-limit, disabled, config, and timeout errors', () {
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'network-request-failed'),
        ),
        contains('Không có kết nối mạng'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'too-many-requests'),
        ),
        contains('quá nhiều lần'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'operation-not-allowed'),
        ),
        contains('Sign-in method'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'invalid-api-key'),
        ),
        contains('API Key'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'user-disabled'),
        ),
        contains('vô hiệu hóa'),
      );
      expect(
        FirebaseErrorFormatter.format(TimeoutException('timed out')),
        contains('quá thời gian chờ'),
      );
    });
  });

  group('FirebaseConfigService mode persistence', () {
    test('setConnectionMode persists and restores cloud_shared and self_hosted', () async {
      SharedPreferences.setMockInitialValues({});

      await FirebaseConfigService.instance.setConnectionMode(
        FirebaseConfigService.modeCloudShared,
        cloudFamilyUid: 'fam_test_123',
      );
      expect(FirebaseConfigService.instance.connectionMode, FirebaseConfigService.modeCloudShared);
      expect(FirebaseConfigService.instance.cloudFamilyUid, 'fam_test_123');

      await FirebaseConfigService.instance.setConnectionMode(
        FirebaseConfigService.modeSelfHosted,
      );
      expect(FirebaseConfigService.instance.connectionMode, FirebaseConfigService.modeSelfHosted);
      expect(FirebaseConfigService.instance.cloudFamilyUid, isNull);
    });
  });

  group('AppLockService PIN validation', () {
    test('rejects weak/default PINs on new setup and flags legacy 1234 hash', () {
      expect(AppLockService.isWeakPin('1234'), isTrue);
      expect(AppLockService.validateNewParentPin('1234'), isNotNull);
      expect(AppLockService.validateNewParentPin('0000'), isNotNull);
      expect(AppLockService.validateNewParentPin('1111'), isNotNull);
      expect(AppLockService.validateNewParentPin('123'), isNotNull);
      expect(AppLockService.validateNewParentPin('2580'), isNull);
      expect(AppLockService.isLegacyWeakPinHash(AppLockService.hashPin('1234')), isTrue);
      expect(AppLockService.isLegacyWeakPinHash(AppLockService.hashPin('2580')), isFalse);
    });
  });
}
