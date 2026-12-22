// Dùng mock/fake Firestore hoàn toàn, không kết nối production.
import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/widgets/agreement_approval_card.dart';

void main() {
  const sampleItem = AgreementProposalItem(
    requestId: 'req-1',
    deviceId: 'pc-minh',
    deviceName: 'PC Minh',
    requestType: 'extend_screen_time',
    note: 'Con xin thêm giờ ôn bài',
    status: 'pending',
  );

  group('AgreementApprovalCard & Controller (P1c)', () {
    testWidgets('1. renders card details when flag true and pending request exists',
        (tester) async {
      await tester.pumpWidget(
        MaterialApp(
          home: Scaffold(
            body: AgreementApprovalCard(
              experimentalAgreementMode: true,
              proposals: const [sampleItem],
              onAccept: (_) {},
              onReject: (_) {},
            ),
          ),
        ),
      );

      expect(find.text('🤝 Đề xuất thỏa thuận'), findsOneWidget);
      expect(find.text('PC Minh'), findsOneWidget);
      expect(find.text('Điều chỉnh hạn mức giờ chơi'), findsOneWidget);
      expect(find.text('"Con xin thêm giờ ôn bài"'), findsOneWidget);
    });

    testWidgets('2. renders nothing when experimentalAgreementMode is false',
        (tester) async {
      await tester.pumpWidget(
        MaterialApp(
          home: Scaffold(
            body: AgreementApprovalCard(
              experimentalAgreementMode: false,
              proposals: const [sampleItem],
              onAccept: (_) {},
              onReject: (_) {},
            ),
          ),
        ),
      );

      expect(find.text('🤝 Đề xuất thỏa thuận'), findsNothing);
    });

    test('3. accept writes accepted status and unified overrideUntil formula', () async {
      Map<String, dynamic>? captured;
      final controller = AgreementProposalController(
        runTransactionUpdate: ({required requestId, required updateData}) async {
          captured = updateData;
          return AgreementResolveResult.updated;
        },
      );

      final fixedNow = DateTime(2026, 12, 21, 10, 0, 0);
      final res = await controller.accept(
        item: sampleItem,
        acceptedBy: 'Mẹ',
        now: fixedNow,
      );

      expect(res, AgreementResolveResult.updated);
      expect(captured?['status'], 'accepted');
      expect(captured?['overrideType'], 'extend_screen_time');
      expect(
        captured?['overrideUntil'],
        fixedNow.add(const Duration(hours: 24)).toUtc().toIso8601String(),
      );

      final appUntil = AgreementProposalItem.computeOverrideUntil('open_one_app', fixedNow);
      expect(appUntil.hour, 23);
      expect(appUntil.minute, 59);
      expect(appUntil.second, 59);
    });

    test('4. reject writes rejected status and caps rejectMessage at 200 chars', () async {
      Map<String, dynamic>? captured;
      final controller = AgreementProposalController(
        runTransactionUpdate: ({required requestId, required updateData}) async {
          captured = updateData;
          return AgreementResolveResult.updated;
        },
      );

      final res = await controller.reject(
        item: sampleItem,
        rejectedBy: 'Bố',
        rejectMessage: 'a' * 250,
      );

      expect(res, AgreementResolveResult.updated);
      expect(captured?['status'], 'rejected');
      expect((captured?['rejectMessage'] as String).length, 200);
    });

    test('5. race condition returns alreadyResolved when request is no longer pending', () async {
      final controller = AgreementProposalController(
        runTransactionUpdate: ({required requestId, required updateData}) async {
          return AgreementResolveResult.alreadyResolved;
        },
      );

      final res = await controller.accept(item: sampleItem, acceptedBy: 'Mẹ');
      expect(res, AgreementResolveResult.alreadyResolved);
    });
  });
}
