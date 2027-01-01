import 'firebase_config_service.dart';

/// Resolves Firestore document and collection paths for both connection modes:
/// - `'self_hosted'` (or empty `cloudFamilyUid`): root paths (`config/global`, `devices`, `blocked_logs`)
/// - `'cloud_shared'` with a non-empty `uid`: tenant-scoped paths under `families/$uid/...`
class FirestorePathProvider {
  const FirestorePathProvider({
    String? connectionMode,
    String? cloudFamilyUid,
  }) : _connectionModeOverride = connectionMode,
       _cloudFamilyUidOverride = cloudFamilyUid;

  /// Default runtime provider reading live mode & family UID from [FirebaseConfigService].
  static const FirestorePathProvider instance = FirestorePathProvider();

  final String? _connectionModeOverride;
  final String? _cloudFamilyUidOverride;

  String get connectionMode =>
      _connectionModeOverride ?? FirebaseConfigService.instance.connectionMode;

  String? get cloudFamilyUid =>
      _cloudFamilyUidOverride ?? FirebaseConfigService.instance.cloudFamilyUid;

  bool get isCloudShared {
    final uid = cloudFamilyUid?.trim() ?? '';
    return FirebaseConfigService.normalizeConnectionMode(connectionMode) ==
            FirebaseConfigService.modeCloudShared &&
        uid.isNotEmpty;
  }

  String get _prefix => isCloudShared ? 'families/${cloudFamilyUid!.trim()}/' : '';

  /// Document path for global config (`config/global` or `families/$uid/config/global`).
  String get globalConfigDocPath => '${_prefix}config/global';

  /// Collection path for devices (`devices` or `families/$uid/devices`).
  String get devicesCollectionPath => '${_prefix}devices';

  /// Collection path for blocked logs (`blocked_logs` or `families/$uid/blocked_logs`).
  String get blockedLogsCollectionPath => '${_prefix}blocked_logs';

  /// Document path for a specific device.
  String deviceDocPath(String deviceId) => '$devicesCollectionPath/$deviceId';

  /// Sub-collection path for remote commands sent to a specific device.
  String deviceCommandsCollectionPath(String deviceId) =>
      '$devicesCollectionPath/$deviceId/commands';

  /// Sub-collection path for durable per-day statistics (`devices/{id}/dailyStats`).
  String deviceDailyStatsCollectionPath(String deviceId) =>
      '$devicesCollectionPath/$deviceId/dailyStats';

  /// Document path for one day's durable statistics (`devices/{id}/dailyStats/{yyyy-MM-dd}`).
  String deviceDailyStatDocPath(String deviceId, String dateKey) =>
      '${deviceDailyStatsCollectionPath(deviceId)}/$dateKey';
}
