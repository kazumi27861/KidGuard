import 'package:cloud_firestore/cloud_firestore.dart';

enum BlockedCategoryFilter {
  all('Tất cả'),
  adult('Người lớn'),
  gambling('Cờ bạc'),
  phishing('Lừa đảo'),
  securityAlert('Cảnh báo bảo mật');

  const BlockedCategoryFilter(this.label);
  final String label;
}

/// Represents a blocked web access record in Firestore collection "blocked_logs".
class BlockedLog {
  const BlockedLog({
    required this.id,
    required this.deviceId,
    required this.deviceName,
    required this.domain,
    required this.category,
    required this.timestamp,
  });

  final String id;
  final String deviceId;
  final String deviceName;
  final String domain;
  final String category;
  final DateTime? timestamp;

  factory BlockedLog.fromFirestore(
    DocumentSnapshot<Map<String, dynamic>> doc,
  ) {
    final data = doc.data() ?? const <String, dynamic>{};
    return BlockedLog(
      id: doc.id,
      deviceId: data['deviceId'] is String ? data['deviceId'] as String : '',
      deviceName: data['deviceName'] is String
          ? (data['deviceName'] as String).trim()
          : 'Không rõ máy',
      domain: data['domain'] is String ? data['domain'] as String : '',
      category: data['category'] is String ? data['category'] as String : '',
      timestamp: data['timestamp'] is Timestamp
          ? (data['timestamp'] as Timestamp).toDate()
          : null,
    );
  }

  bool matchesFilter(BlockedCategoryFilter filter) {
    final cat = category.trim().toLowerCase();
    switch (filter) {
      case BlockedCategoryFilter.all:
        return true;
      case BlockedCategoryFilter.adult:
        return cat == 'porn' ||
            cat == 'adult' ||
            cat == 'nsfw' ||
            cat.contains('người lớn');
      case BlockedCategoryFilter.gambling:
        return cat == 'gambling' || cat.contains('cờ bạc');
      case BlockedCategoryFilter.phishing:
        return cat == 'phishing' ||
            cat == 'malware' ||
            cat == 'scam' ||
            cat.contains('lừa đảo') ||
            cat.contains('mã độc');
      case BlockedCategoryFilter.securityAlert:
        return cat == 'cảnh báo bảo mật' || cat.contains('cảnh báo bảo mật');
    }
  }

  bool get isSecurityAlert =>
      matchesFilter(BlockedCategoryFilter.securityAlert);

  String get categoryLabelVi {
    switch (category.trim().toLowerCase()) {
      case 'porn':
      case 'adult':
      case 'nsfw':
        return 'Người lớn';
      case 'gambling':
        return 'Cờ bạc';
      case 'phishing':
      case 'scam':
        return 'Lừa đảo';
      case 'malware':
        return 'Mã độc';
      case 'custom':
        return 'Tự chặn';
      default:
        return category.isEmpty ? 'Khác' : category;
    }
  }
}
