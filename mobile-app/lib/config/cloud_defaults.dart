import 'package:firebase_core/firebase_core.dart';

/// Centralized Firebase and push-relay defaults for KidGuard v3.0.0 Cloud Shared Mode.
///
/// Maintainers can populate these constants in one place via `apply-cloud-config.ps1`
/// so Public builds work immediately without requiring `google-services.json`.
class CloudDefaults {
  CloudDefaults._();

  static const String projectId = '';
  static const String apiKey = '';
  static const String appId = '';
  static const String messagingSenderId = '';
  static const String storageBucket = '';
  static const String pushRelayUrl = '';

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
