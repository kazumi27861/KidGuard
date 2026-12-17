import 'package:firebase_core/firebase_core.dart';

/// Centralized Firebase and push-relay defaults for KidGuard v3.0.0 Cloud Shared Mode.
///
/// Maintainers can populate these constants in one place via `apply-cloud-config.ps1`
/// so Public builds work immediately without requiring `google-services.json`.
class CloudDefaults {
  CloudDefaults._();

  static const String projectId = 'kidguard-cloud-31680';
  static const String apiKey = 'AIzaSyDUU7CmNW2dYeF43jRasjyRfKMhcUoq_9Q';
  static const String appId = '1:618904477836:android:0e81b40dbfb89981a25ba9';
  static const String messagingSenderId = '618904477836';
  static const String storageBucket = 'kidguard-cloud-31680.firebasestorage.app';
  static const String pushRelayUrl = 'https://kidguard-fcm-relay.kidguard-fcm-relay.workers.dev';

  /// Returns true when all required Firebase client configuration fields are set.
  static bool get isConfigured => hasRequiredFields(
    projectId: projectId,
    apiKey: apiKey,
    appId: appId,
    messagingSenderId: messagingSenderId,
  );

  /// Pure validation helper used by [isConfigured] and unit tests.
  static bool hasRequiredFields({
    required String projectId,
    required String apiKey,
    required String appId,
    required String messagingSenderId,
  }) {
    return projectId.trim().isNotEmpty &&
        apiKey.trim().isNotEmpty &&
        appId.trim().isNotEmpty &&
        messagingSenderId.trim().isNotEmpty;
  }

  /// Builds [FirebaseOptions] from [CloudDefaults], throwing [StateError] when unconfigured.
  static FirebaseOptions toFirebaseOptions() {
    if (!isConfigured) {
      throw StateError(
        'CloudDefaults chưa được cấu hình (thiếu projectId, apiKey, appId hoặc messagingSenderId).',
      );
    }
    final bucket = storageBucket.trim();
    return FirebaseOptions(
      apiKey: apiKey.trim(),
      appId: appId.trim(),
      messagingSenderId: messagingSenderId.trim(),
      projectId: projectId.trim(),
      storageBucket: bucket.isNotEmpty ? bucket : null,
    );
  }
}
