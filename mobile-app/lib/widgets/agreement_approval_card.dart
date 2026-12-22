import 'package:material_ui/material_ui.dart';

/// Represents a child Agreement Mode adjustment request under
/// `families/{uid}/agreementRequests/{requestId}`.
class AgreementProposalItem {
  const AgreementProposalItem({
    required this.requestId,
    required this.deviceId,
    required this.requestType,
    this.deviceName = '',
    this.target = '',
    this.note = '',
    this.status = 'pending',
    this.createdAt,
  });

  final String requestId;
  final String deviceId;
  final String deviceName;
  final String requestType; // extend_screen_time | extend_sleep_time | open_one_app
  final String target;
  final String note;
  final String status;
  final DateTime? createdAt;

  String get displayTypeLabel {
    switch (requestType) {
      case 'extend_screen_time':
        return 'Điều chỉnh hạn mức giờ chơi';
      case 'extend_sleep_time':
        return 'Nới giờ ngủ hôm nay';
      case 'open_one_app':
        return target.isNotEmpty ? 'Mở ứng dụng: $target' : 'Mở 1 ứng dụng';
      default:
        return 'Đề xuất điều chỉnh';
    }
  }

  /// Unified 24h override semantics shared across Mobile & Web:
  /// - `extend_screen_time` -> now + 24h
  /// - `extend_sleep_time`  -> now + 24h
  /// - `open_one_app`       -> 23:59:59 local end-of-day
  static DateTime computeOverrideUntil(String requestType, DateTime now) {
    if (requestType == 'open_one_app') {
      return DateTime(now.year, now.month, now.day, 23, 59, 59);
    }
    return now.add(const Duration(hours: 24));
  }
}

/// Result returned from an atomic transaction resolving an agreement proposal.
enum AgreementResolveResult {
  updated,
  alreadyResolved,
}

/// Pure coordinator for resolving agreement proposals atomically (mockable in tests).
class AgreementProposalController {
  AgreementProposalController({
    required this.runTransactionUpdate,
  });

  final Future<AgreementResolveResult> Function({
    required String requestId,
    required Map<String, dynamic> updateData,
  }) runTransactionUpdate;

  Future<AgreementResolveResult> accept({
    required AgreementProposalItem item,
    required String acceptedBy,
    DateTime? now,
  }) {
    final ts = now ?? DateTime.now();
    final overrideUntil = AgreementProposalItem.computeOverrideUntil(item.requestType, ts);
    return runTransactionUpdate(
      requestId: item.requestId,
      updateData: <String, dynamic>{
        'status': 'accepted',
        'acceptedBy': acceptedBy,
        'overrideUntil': overrideUntil.toUtc().toIso8601String(),
        'overrideType': item.requestType,
        'overrideTarget': item.target,
      },
    );
  }

  Future<AgreementResolveResult> reject({
    required AgreementProposalItem item,
    required String rejectedBy,
    String rejectMessage = '',
  }) {
    final trimmed = rejectMessage.trim();
    final safeMsg = trimmed.length > 200 ? trimmed.substring(0, 200) : trimmed;
    return runTransactionUpdate(
      requestId: item.requestId,
      updateData: <String, dynamic>{
        'status': 'rejected',
        'rejectedBy': rejectedBy,
        'rejectMessage': safeMsg,
      },
    );
  }
}

/// Tab 1 card displaying pending child agreement proposals.
/// Hidden completely when `experimentalAgreementMode == false` or list is empty.
class AgreementApprovalCard extends StatelessWidget {
  const AgreementApprovalCard({
    super.key,
    required this.experimentalAgreementMode,
    required this.proposals,
    required this.onAccept,
    required this.onReject,
  });

  final bool experimentalAgreementMode;
  final List<AgreementProposalItem> proposals;
  final void Function(AgreementProposalItem item) onAccept;
  final void Function(AgreementProposalItem item) onReject;

  @override
  Widget build(BuildContext context) {
    final pending = proposals.where((p) => p.status == 'pending').toList();
    if (!experimentalAgreementMode || pending.isEmpty) {
      return const SizedBox.shrink();
    }

    return Card(
      margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(18),
        side: const BorderSide(color: Color(0xFF4F46E5), width: 1.2),
      ),
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Text(
              '🤝 Đề xuất thỏa thuận',
              style: TextStyle(fontSize: 15, fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            ...pending.map(
              (item) => Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      item.deviceName.isNotEmpty ? item.deviceName : item.deviceId,
                      style: const TextStyle(fontWeight: FontWeight.w700),
                    ),
                    Text(item.displayTypeLabel),
                    if (item.note.isNotEmpty)
                      Text(
                        '"${item.note}"',
                        style: const TextStyle(fontStyle: FontStyle.italic),
                      ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        FilledButton(
                          onPressed: () => onAccept(item),
                          child: const Text('Chấp nhận điều chỉnh 24h'),
                        ),
                        OutlinedButton(
                          onPressed: () => onReject(item),
                          child: const Text('Từ chối'),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
