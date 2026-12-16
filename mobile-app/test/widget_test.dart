import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/blocked_log.dart';
import 'package:kidguard_parent/screens/login_screen.dart';
import 'package:kidguard_parent/services/fcm_service.dart';
import 'package:kidguard_parent/services/firestore_service.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  testWidgets('LoginScreen renders Vietnamese parent login form', (
    WidgetTester tester,
  ) async {
    await tester.pumpWidget(const MaterialApp(home: LoginScreen()));

    expect(find.text('KidGuard Phụ Huynh'), findsOneWidget);
    expect(find.text('Email phụ huynh'), findsOneWidget);
    expect(find.text('Mật khẩu'), findsOneWidget);
    expect(find.text('Đăng nhập'), findsOneWidget);
  });

  test('FcmService maps notification types to expected tabs', () {
    expect(FcmService.tabIndexForNotificationType('BLOCKED_WEB'), 1);
    expect(FcmService.tabIndexForNotificationType('TIME_LIMIT'), 0);
    expect(FcmService.tabIndexForNotificationType('EXTRA_TIME_REQUEST'), 0);
    expect(FcmService.tabIndexForNotificationType('UNKNOWN'), isNull);
  });

  test('FirestoreService normalizes domain keywords and BlockedLog filters match Vietnamese categories', () {
    expect(
      FirestoreService.normalizeKeywordInput(' HTTPS://www.BuomTV.guru/home/ ', stripPath: true),
      'buomtv.guru',
    );
    expect(
      FirestoreService.normalizeKeywordInput('  Phim Sex  ', stripPath: false),
      'phim sex',
    );

    const adultLog = BlockedLog(
      id: '1',
      deviceId: 'd1',
      deviceName: 'PC',
      domain: 'buomtv.guru',
      category: 'Người lớn (Từ khóa)',
      timestamp: null,
    );
    const gamblingLog = BlockedLog(
      id: '2',
      deviceId: 'd1',
      deviceName: 'PC',
      domain: 'kubet88.com',
      category: 'Cờ bạc (Từ khóa)',
      timestamp: null,
    );
    expect(adultLog.matchesFilter(BlockedCategoryFilter.adult), isTrue);
    expect(gamblingLog.matchesFilter(BlockedCategoryFilter.gambling), isTrue);
  });
}
