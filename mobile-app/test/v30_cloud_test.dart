import 'package:firebase_auth/firebase_auth.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/config/cloud_defaults.dart';
import 'package:kidguard_parent/models/global_config.dart';
import 'package:kidguard_parent/screens/firebase_setup_screen.dart';
import 'package:kidguard_parent/screens/login_screen.dart';
import 'package:kidguard_parent/services/firebase_config_service.dart';
import 'package:kidguard_parent/services/firestore_path_provider.dart';
import 'package:kidguard_parent/services/firestore_service.dart';
import 'package:kidguard_parent/services/update_check_service.dart';
import 'package:kidguard_parent/utils/firebase_error_formatter.dart';
import 'package:material_ui/material_ui.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  group('Version & CloudDefaults', () {
    test('exposes v3.2.0+15 version constants', () {
      expect(UpdateCheckService.currentVersion, '3.2.0');
      expect(UpdateCheckService.currentBuildVersion, '3.2.0+15');
    });

    test('CloudDefaults.isConfigured matches compiled configuration constants', () {
      final expectedConfigured = CloudDefaults.hasRequiredFields(
        projectId: CloudDefaults.projectId,
        apiKey: CloudDefaults.apiKey,
        appId: CloudDefaults.appId,
        messagingSenderId: CloudDefaults.messagingSenderId,
      );
      expect(CloudDefaults.isConfigured, expectedConfigured);
      if (CloudDefaults.isConfigured) {
        final options = CloudDefaults.toFirebaseOptions();
        expect(options.projectId, CloudDefaults.projectId);
        expect(options.apiKey, CloudDefaults.apiKey);
      } else {
        expect(() => CloudDefaults.toFirebaseOptions(), throwsStateError);
      }
    });

    test('CloudDefaults.hasRequiredFields validates required fields cleanly', () {
      expect(
        CloudDefaults.hasRequiredFields(
          projectId: 'kg-cloud-01',
          apiKey: 'AIzaSyTest123',
          appId: '1:123:android:abc',
          messagingSenderId: '123',
        ),
        isTrue,
      );

      expect(
        CloudDefaults.hasRequiredFields(
          projectId: '   ',
          apiKey: 'AIzaSyTest123',
          appId: '1:123:android:abc',
          messagingSenderId: '123',
        ),
        isFalse,
      );

      expect(
        CloudDefaults.hasRequiredFields(
          projectId: 'kg-cloud-01',
          apiKey: '',
          appId: '1:123:android:abc',
          messagingSenderId: '123',
        ),
        isFalse,
      );
    });
  });

  group('FirebaseConfigService v3.0.0 & FirestorePathProvider', () {
    setUp(() {
      SharedPreferences.setMockInitialValues(<String, Object>{});
    });

    tearDown(() async {
      await FirebaseConfigService.instance.clearRuntimeConfig();
    });

    test('normalizes connectionMode values consistently', () {
      expect(
        FirebaseConfigService.normalizeConnectionMode('cloud_shared'),
        FirebaseConfigService.modeCloudShared,
      );
      expect(
        FirebaseConfigService.normalizeConnectionMode('  CLOUD_SHARED  '),
        FirebaseConfigService.modeCloudShared,
      );
      expect(
        FirebaseConfigService.normalizeConnectionMode('self_hosted'),
        FirebaseConfigService.modeSelfHosted,
      );
      expect(
        FirebaseConfigService.normalizeConnectionMode(null),
        FirebaseConfigService.modeSelfHosted,
      );
      expect(
        FirebaseConfigService.normalizeConnectionMode('anything-else'),
        FirebaseConfigService.modeSelfHosted,
      );
    });

    test('resolveStartupSource preserves v2.x self_hosted before CloudDefaults', () {
      const selfHostedSaved = SavedFirebaseConfig(
        apiKey: 'AIzaSySELF123456',
        appId: '1:111:android:self',
        messagingSenderId: '111',
        projectId: 'my-self-hosted',
        connectionMode: FirebaseConfigService.modeSelfHosted,
      );
      const cloudSaved = SavedFirebaseConfig(
        apiKey: 'AIzaSyCLOUD12345',
        appId: '1:222:android:cloud',
        messagingSenderId: '222',
        projectId: 'shared-cloud',
        connectionMode: FirebaseConfigService.modeCloudShared,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: selfHostedSaved,
          storedConnectionMode: FirebaseConfigService.modeSelfHosted,
          cloudDefaultsConfigured: true,
        ),
        StartupFirebaseSource.savedSelfHosted,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: null,
          storedConnectionMode: null,
          cloudDefaultsConfigured: true,
        ),
        StartupFirebaseSource.cloudDefaults,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: cloudSaved,
          storedConnectionMode: FirebaseConfigService.modeCloudShared,
          cloudDefaultsConfigured: true,
        ),
        StartupFirebaseSource.cloudDefaults,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: cloudSaved,
          storedConnectionMode: FirebaseConfigService.modeCloudShared,
          cloudDefaultsConfigured: false,
        ),
        StartupFirebaseSource.savedCloudShared,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: null,
          storedConnectionMode: null,
          cloudDefaultsConfigured: false,
        ),
        StartupFirebaseSource.nativeDefault,
      );

      // Private APK build (`KIDGUARD_PREFER_NATIVE_FIREBASE=true`) prefers bundled native
      // google-services.json over CloudDefaults unless parent explicitly switched to cloud_shared.
      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: null,
          storedConnectionMode: null,
          cloudDefaultsConfigured: true,
          preferNativeFirebase: true,
        ),
        StartupFirebaseSource.nativeDefault,
      );

      expect(
        FirebaseConfigService.resolveStartupSource(
          savedConfig: cloudSaved,
          storedConnectionMode: FirebaseConfigService.modeCloudShared,
          cloudDefaultsConfigured: true,
          preferNativeFirebase: true,
        ),
        StartupFirebaseSource.cloudDefaults,
      );
    });

    test('syncCloudFamilyUid updates notifier and FirestorePathProvider.instance paths', () async {
      final config = FirebaseConfigService.instance;
      await config.setConnectionMode(FirebaseConfigService.modeCloudShared);

      expect(config.isCloudSharedMode, isTrue);
      expect(config.cloudFamilyUidNotifier.value, isNull);
      expect(FirestorePathProvider.instance.isCloudShared, isFalse);
      expect(FirestorePathProvider.instance.globalConfigDocPath, 'config/global');

      config.syncCloudFamilyUid('  uid_family_999  ');
      expect(config.cloudFamilyUid, 'uid_family_999');
      expect(config.cloudFamilyUidNotifier.value, 'uid_family_999');
      expect(FirestorePathProvider.instance.isCloudShared, isTrue);
      expect(
        FirestorePathProvider.instance.globalConfigDocPath,
        'families/uid_family_999/config/global',
      );
      expect(
        FirestorePathProvider.instance.devicesCollectionPath,
        'families/uid_family_999/devices',
      );
      expect(
        FirestorePathProvider.instance.blockedLogsCollectionPath,
        'families/uid_family_999/blocked_logs',
      );
      expect(
        FirestorePathProvider.instance.deviceDocPath('pc-01'),
        'families/uid_family_999/devices/pc-01',
      );
      expect(
        FirestorePathProvider.instance.deviceCommandsCollectionPath('pc-01'),
        'families/uid_family_999/devices/pc-01/commands',
      );

      config.syncCloudFamilyUid(null);
      expect(config.cloudFamilyUid, isNull);
      expect(config.cloudFamilyUidNotifier.value, isNull);
      expect(FirestorePathProvider.instance.isCloudShared, isFalse);
      expect(FirestorePathProvider.instance.globalConfigDocPath, 'config/global');

      await config.setConnectionMode(FirebaseConfigService.modeSelfHosted);
      config.syncCloudFamilyUid('uid_should_ignore');
      expect(config.cloudFamilyUid, isNull);
      expect(config.cloudFamilyUidNotifier.value, isNull);
      expect(FirestorePathProvider.instance.isCloudShared, isFalse);
    });

    test('activateCloudMode respects compiled CloudDefaults configuration state', () async {
      if (!CloudDefaults.isConfigured) {
        await expectLater(
          () => FirebaseConfigService.instance.activateCloudMode(),
          throwsStateError,
        );
      } else {
        final options = CloudDefaults.toFirebaseOptions();
        expect(options.projectId, CloudDefaults.projectId);
        expect(options.apiKey, CloudDefaults.apiKey);
      }
    });
  });

  group('FirestoreService.buildMissingGlobalConfigDefaults', () {
    test('populates full defaults for new family and preserves FCM tokens on partial doc', () {
      final full = FirestoreService.buildMissingGlobalConfigDefaults(null);
      expect(full['maxContinuousMinutes'], 30);
      expect(full['blockedDomainKeywords'], isNotEmpty);

      final partial = FirestoreService.buildMissingGlobalConfigDefaults(
        <String, dynamic>{
          'parentFcmTokens': <String>['fcm_tok_1'],
          'maxContinuousMinutes': 45,
        },
      );
      expect(partial.containsKey('parentFcmTokens'), isFalse);
      expect(partial.containsKey('maxContinuousMinutes'), isFalse);
      expect(partial['resetBreakMinutes'], 15);
      expect(partial['autoUpdatePc'], isTrue);

      final alreadyPopulated = FirestoreService.buildMissingGlobalConfigDefaults(
        GlobalConfig.defaults().toFirestore(),
      );
      expect(alreadyPopulated, isEmpty);
    });
  });

  group('FirebaseErrorFormatter auth registration messages', () {
    test('formats email-already-in-use, weak-password, and wrong-password in Vietnamese', () {
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'email-already-in-use'),
        ),
        contains('đã được đăng ký'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'weak-password'),
        ),
        contains('ít nhất 6 ký tự'),
      );
      expect(
        FirebaseErrorFormatter.format(
          FirebaseAuthException(code: 'wrong-password'),
        ),
        contains('Email hoặc mật khẩu không đúng'),
      );
    });
  });

  group('LoginScreen & FirebaseSetupScreen v3.0.0 UI', () {
    setUp(() {
      SharedPreferences.setMockInitialValues(<String, Object>{});
    });

    tearDown(() async {
      await FirebaseConfigService.instance.clearRuntimeConfig();
    });

    testWidgets(
      'LoginScreen toggles between Đăng nhập and Tạo tài khoản mới and validates password confirmation in Vietnamese',
      (WidgetTester tester) async {
        await FirebaseConfigService.instance.setConnectionMode(
          FirebaseConfigService.modeCloudShared,
        );

        await tester.pumpWidget(const MaterialApp(home: LoginScreen()));

        // Mode pill + bottom advanced link + initial sign-in mode
        expect(find.text('Cloud gia đình (0 file JSON)'), findsOneWidget);
        expect(
          find.text('Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)'),
          findsOneWidget,
        );
        expect(find.text('Đăng nhập'), findsOneWidget);
        expect(find.text('Tạo tài khoản mới'), findsOneWidget);
        expect(find.text('Quên mật khẩu?'), findsOneWidget);
        expect(find.text('Xác nhận mật khẩu'), findsNothing);

        // Switch to "Tạo tài khoản mới"
        await tester.tap(find.text('Tạo tài khoản mới'));
        await tester.pumpAndSettle();

        expect(find.text('Xác nhận mật khẩu'), findsOneWidget);
        expect(find.text('Quên mật khẩu?'), findsNothing);
        expect(find.text('Tạo tài khoản'), findsOneWidget);

        // Enter email + mismatched password and confirmation
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Email phụ huynh'),
          'parent@kidguard.vn',
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Mật khẩu'),
          'secret123',
        );
        await tester.enterText(
          find.widgetWithText(TextFormField, 'Xác nhận mật khẩu'),
          'different999',
        );

        final submitButton = find.widgetWithText(FilledButton, 'Tạo tài khoản');
        await tester.ensureVisible(submitButton);
        await tester.tap(submitButton);
        await tester.pumpAndSettle();

        expect(find.text('Mật khẩu xác nhận không khớp'), findsOneWidget);

        // Toggle back to "Đăng nhập"
        await tester.tap(find.text('Đăng nhập'));
        await tester.pumpAndSettle();
        expect(find.text('Xác nhận mật khẩu'), findsNothing);
        expect(find.text('Đăng nhập ngay'), findsOneWidget);
      },
    );

    testWidgets(
      'LoginScreen shows Tự chủ Firebase riêng pill when mode is self_hosted',
      (WidgetTester tester) async {
        await FirebaseConfigService.instance.setConnectionMode(
          FirebaseConfigService.modeSelfHosted,
        );

        await tester.pumpWidget(const MaterialApp(home: LoginScreen()));
        expect(find.text('Tự chủ Firebase riêng'), findsOneWidget);
      },
    );

    testWidgets(
      'FirebaseSetupScreen displays Cloud banner consistent with CloudDefaults and self-hosted options',
      (WidgetTester tester) async {
        await tester.pumpWidget(const MaterialApp(home: FirebaseSetupScreen()));

        if (CloudDefaults.isConfigured) {
          expect(
            find.text('Dùng ngay trên Cloud miễn phí (0 file JSON)'),
            findsOneWidget,
          );
        } else {
          expect(
            find.text('Chế độ Cloud dùng chung chưa được cấu hình sẵn'),
            findsOneWidget,
          );
        }
        expect(find.text('Quét mã QR từ máy tính'), findsOneWidget);
        expect(find.text('Chọn tệp google-services.json'), findsOneWidget);
        expect(find.text('Dán nội dung JSON'), findsOneWidget);
      },
    );
  });
}
