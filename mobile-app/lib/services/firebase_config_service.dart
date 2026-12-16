import 'dart:convert';

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:shared_preferences/shared_preferences.dart';

import 'fcm_service.dart';

/// Parsed Firebase client configuration extracted from `google-services.json`.
class SavedFirebaseConfig {
  const SavedFirebaseConfig({
    required this.apiKey,
    required this.appId,
    required this.messagingSenderId,
    required this.projectId,
    this.storageBucket,
    this.packageName,
  });

  final String apiKey;
  final String appId;
  final String messagingSenderId;
  final String projectId;
  final String? storageBucket;
  final String? packageName;

  FirebaseOptions toFirebaseOptions() {
    return FirebaseOptions(
      apiKey: apiKey,
      appId: appId,
      messagingSenderId: messagingSenderId,
      projectId: projectId,
      storageBucket: (storageBucket != null && storageBucket!.trim().isNotEmpty)
          ? storageBucket!.trim()
          : null,
    );
  }

  Map<String, dynamic> toJson() {
    return <String, dynamic>{
      'apiKey': apiKey,
      'appId': appId,
      'messagingSenderId': messagingSenderId,
      'projectId': projectId,
      if (storageBucket != null && storageBucket!.isNotEmpty)
        'storageBucket': storageBucket,
      if (packageName != null && packageName!.isNotEmpty)
        'packageName': packageName,
    };
  }

  factory SavedFirebaseConfig.fromJson(Map<String, dynamic> json) {
    return SavedFirebaseConfig(
      apiKey: (json['apiKey'] as String? ?? '').trim(),
      appId: (json['appId'] as String? ?? '').trim(),
      messagingSenderId: (json['messagingSenderId'] as String? ?? '').trim(),
      projectId: (json['projectId'] as String? ?? '').trim(),
      storageBucket: (json['storageBucket'] as String?)?.trim(),
      packageName: (json['packageName'] as String?)?.trim(),
    );
  }

  bool get isComplete =>
      apiKey.isNotEmpty &&
      appId.isNotEmpty &&
      messagingSenderId.isNotEmpty &&
      projectId.isNotEmpty;

  String get maskedApiKey {
    if (apiKey.length <= 10) {
      return '***';
    }
    return '${apiKey.substring(0, 6)}...${apiKey.substring(apiKey.length - 4)}';
  }
}

/// Manages runtime Firebase initialization from user-supplied `google-services.json`.
class FirebaseConfigService {
  FirebaseConfigService._();

  static final FirebaseConfigService instance = FirebaseConfigService._();

  static const String prefsKey = 'kidguard_firebase_config_v1';
  static const String expectedPackageName = 'com.kidguard.parent';

  final ValueNotifier<bool> isReadyNotifier = ValueNotifier<bool>(false);

  SavedFirebaseConfig? currentConfig;
  bool isUsingRuntimeConfig = false;
  String? lastError;

  String? get activeProjectId {
    final savedId = currentConfig?.projectId;
    if (savedId != null && savedId.isNotEmpty) {
      return savedId;
    }
    if (Firebase.apps.isNotEmpty) {
      return Firebase.app().options.projectId;
    }
    return null;
  }

  /// Parses raw `google-services.json` content into [SavedFirebaseConfig].
  static SavedFirebaseConfig parseGoogleServicesJson(String rawJson) {
    final cleaned = rawJson.replaceFirst('\uFEFF', '').trim();
    if (cleaned.isEmpty) {
      throw const FormatException('Nội dung tệp JSON đang trống.');
    }

    dynamic decoded;
    try {
      decoded = jsonDecode(cleaned);
    } catch (_) {
      throw const FormatException(
        'Tệp không đúng định dạng JSON hợp lệ. Vui lòng chọn đúng tệp google-services.json.',
      );
    }

    if (decoded is! Map<String, dynamic>) {
      throw const FormatException(
        'Cấu trúc JSON không hợp lệ (cần đối tượng JSON của google-services.json).',
      );
    }

    // Detect common mistake: selecting PC's firebase-admin.json on Android.
    if (decoded['type'] == 'service_account' ||
        decoded.containsKey('private_key') ||
        decoded.containsKey('client_email')) {
      throw const FormatException(
        'Bạn vừa chọn nhầm tệp firebase-admin.json (dùng cho máy tính PC). '
        'Trên điện thoại Android, vui lòng chọn tệp google-services.json tải từ mục Android App trong Firebase Console.',
      );
    }

    final projectInfo = decoded['project_info'];
    if (projectInfo is! Map<String, dynamic>) {
      throw const FormatException(
        'Thiếu mục "project_info" trong google-services.json.',
      );
    }

    final projectId = (projectInfo['project_id'] as String? ?? '').trim();
    final messagingSenderId =
        (projectInfo['project_number'] as String? ?? '').trim();
    final storageBucket = (projectInfo['storage_bucket'] as String?)?.trim();

    final clients = decoded['client'];
    if (clients is! List || clients.isEmpty) {
      throw const FormatException(
        'Thiếu danh sách ứng dụng Android ("client") trong google-services.json.',
      );
    }

    Map<String, dynamic>? selectedClient;
    for (final item in clients) {
      if (item is Map<String, dynamic>) {
        final clientInfo = item['client_info'];
        final androidInfo = clientInfo is Map<String, dynamic>
            ? clientInfo['android_client_info']
            : null;
        final pkg = androidInfo is Map<String, dynamic>
            ? (androidInfo['package_name'] as String? ?? '').trim()
            : '';
        if (pkg == expectedPackageName) {
          selectedClient = item;
          break;
        }
        selectedClient ??= item;
      }
    }

    if (selectedClient == null) {
      throw const FormatException(
        'Không tìm thấy cấu hình ứng dụng Android hợp lệ trong mục "client".',
      );
    }

    final clientInfo = selectedClient['client_info'];
    final appId = clientInfo is Map<String, dynamic>
        ? (clientInfo['mobilesdk_app_id'] as String? ?? '').trim()
        : '';
    final androidInfo = clientInfo is Map<String, dynamic>
        ? clientInfo['android_client_info']
        : null;
    final packageName = androidInfo is Map<String, dynamic>
        ? (androidInfo['package_name'] as String?)?.trim()
        : null;

    var apiKey = '';
    final apiKeys = selectedClient['api_key'];
    if (apiKeys is List) {
      for (final keyEntry in apiKeys) {
        if (keyEntry is Map<String, dynamic>) {
          final candidate = (keyEntry['current_key'] as String? ?? '').trim();
          if (candidate.isNotEmpty) {
            apiKey = candidate;
            break;
          }
        }
      }
    }

    final missing = <String>[];
    if (projectId.isEmpty) missing.add('projectId (project_info.project_id)');
    if (messagingSenderId.isEmpty) {
      missing.add('messagingSenderId (project_info.project_number)');
    }
    if (appId.isEmpty) missing.add('appId (client_info.mobilesdk_app_id)');
    if (apiKey.isEmpty) missing.add('apiKey (api_key[0].current_key)');

    if (missing.isNotEmpty) {
      throw FormatException(
        'Tệp google-services.json thiếu trường bắt buộc: ${missing.join(', ')}.',
      );
    }

    return SavedFirebaseConfig(
      apiKey: apiKey,
      appId: appId,
      messagingSenderId: messagingSenderId,
      projectId: projectId,
      storageBucket: storageBucket,
      packageName: packageName,
    );
  }

  /// Attempts to initialize Firebase at app launch from saved config or compiled `google-services.json`.
  Future<bool> initializeOnStartup() async {
    lastError = null;
    final saved = await _loadSavedConfig();
    if (saved != null && saved.isComplete) {
      try {
        if (Firebase.apps.isEmpty) {
          await Firebase.initializeApp(options: saved.toFirebaseOptions());
        }
        currentConfig = saved;
        isUsingRuntimeConfig = true;
        isReadyNotifier.value = true;
        return true;
      } catch (e) {
        lastError = e.toString();
      }
    }

    try {
      if (Firebase.apps.isEmpty) {
        await Firebase.initializeApp();
      }
      currentConfig = null;
      isUsingRuntimeConfig = false;
      isReadyNotifier.value = true;
      return true;
    } catch (e) {
      lastError = e.toString();
      currentConfig = null;
      isUsingRuntimeConfig = false;
      isReadyNotifier.value = false;
      return false;
    }
  }

  /// Ensures Firebase is initialized inside the background FCM isolate.
  static Future<bool> ensureBackgroundInitialized() async {
    if (Firebase.apps.isNotEmpty) {
      return true;
    }
    try {
      final prefs = await SharedPreferences.getInstance();
      final raw = prefs.getString(prefsKey);
      if (raw != null && raw.trim().isNotEmpty) {
        final decoded = jsonDecode(raw);
        if (decoded is Map<String, dynamic>) {
          final saved = SavedFirebaseConfig.fromJson(decoded);
          if (saved.isComplete) {
            await Firebase.initializeApp(options: saved.toFirebaseOptions());
            return true;
          }
        }
      }
    } catch (_) {
      // Fallback to default Firebase options below if runtime config fails.
    }

    try {
      await Firebase.initializeApp();
      return true;
    } catch (_) {
      return false;
    }
  }

  /// Persists the extracted config and initializes Firebase + FCM live.
  Future<({bool requiresRestart, String projectId})> saveAndInitialize(
    SavedFirebaseConfig config,
  ) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(prefsKey, jsonEncode(config.toJson()));
    currentConfig = config;
    isUsingRuntimeConfig = true;
    lastError = null;

    var requiresRestart = false;

    if (Firebase.apps.isEmpty) {
      await Firebase.initializeApp(options: config.toFirebaseOptions());
      FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);
      await FcmService.instance.initialize();
    } else {
      final existing = Firebase.app().options;
      final sameProject =
          existing.projectId == config.projectId &&
          existing.apiKey == config.apiKey &&
          existing.appId == config.appId;
      if (!sameProject) {
        try {
          await Firebase.app().delete();
          await Firebase.initializeApp(options: config.toFirebaseOptions());
          FirebaseMessaging.onBackgroundMessage(
            firebaseMessagingBackgroundHandler,
          );
          await FcmService.instance.initialize();
        } catch (_) {
          // Android Firebase SDK may prohibit deleting the [DEFAULT] app instance live.
          requiresRestart = true;
        }
      }
    }

    if (!requiresRestart) {
      isReadyNotifier.value = true;
    }

    return (requiresRestart: requiresRestart, projectId: config.projectId);
  }

  /// Clears stored runtime Firebase configuration so the parent can connect another project.
  Future<void> clearRuntimeConfig() async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(prefsKey);
    currentConfig = null;
    isUsingRuntimeConfig = false;
    lastError = null;
    isReadyNotifier.value = false;
  }

  Future<SavedFirebaseConfig?> _loadSavedConfig() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final raw = prefs.getString(prefsKey);
      if (raw == null || raw.trim().isEmpty) {
        return null;
      }
      final decoded = jsonDecode(raw);
      if (decoded is! Map<String, dynamic>) {
        return null;
      }
      final config = SavedFirebaseConfig.fromJson(decoded);
      return config.isComplete ? config : null;
    } catch (_) {
      return null;
    }
  }
}
