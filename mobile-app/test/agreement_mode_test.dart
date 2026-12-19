// Dùng mock/fake Firestore, không kết nối production.
import 'package:flutter_test/flutter_test.dart';
import 'package:kidguard_parent/models/global_config.dart';

void main() {
  group('Experimental flags (Phase C1 & C2)', () {
    test('default to false for backward compatibility', () {
      final defaults = GlobalConfig.defaults();
      expect(defaults.experimentalAuditOnlyMode, isFalse);
      expect(defaults.experimentalAgreementMode, isFalse);

      final fromLegacy = GlobalConfig.fromMap(const <String, dynamic>{
        'maxContinuousMinutes': 30,
        'resetBreakMinutes': 15,
      });
      expect(fromLegacy.experimentalAuditOnlyMode, isFalse);
      expect(fromLegacy.experimentalAgreementMode, isFalse);
    });

    test('round-trip cleanly through toFirestore and fromMap', () {
      final cfg = GlobalConfig.fromMap(const <String, dynamic>{
        'experimentalAuditOnlyMode': true,
        'experimentalAgreementMode': true,
      });
      final map = cfg.toFirestore();
      expect(map['experimentalAuditOnlyMode'], isTrue);
      expect(map['experimentalAgreementMode'], isTrue);
    });
  });
}
