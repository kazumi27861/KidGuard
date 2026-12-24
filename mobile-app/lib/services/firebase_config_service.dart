import 'dart:convert';

import 'package:cloud_firestore/cloud_firestore.dart';
import 'package:firebase_auth/firebase_auth.dart';
import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/widgets.dart';
import 'package:shared_preferences/shared_preferences.dart';

import '../config/cloud_defaults.dart';
import 'fcm_service.dart';

/// Parsed Firebase client configuration extracted from `google-services.json`
/// or a compact KidGuard PC pairing QR payload (`kg_qr: 1`).
class SavedFirebaseConfig {
  const SavedFirebaseConfig({
    required this.apiKey,
    required this.appId,
    required this.messagingSenderId,
    required this.projectId,
    this.storageBucket,
    this.packageName,
    this.connectionMode = FirebaseConfigService.modeSelfHosted,
    this.cloudFamilyUid,
  });

  final String apiKey;
  final String appId;
  final String messagingSenderId;
  final String projectId;
  final String? storageBucket;
  final String? packageName;
  final String connectionMode;
  final String? cloudFamilyUid;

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
      'connectionMode': FirebaseConfigService.normalizeConnectionMode(
        connectionMode,
      ),
      if (cloudFamilyUid != null && cloudFamilyUid!.trim().isNotEmpty)
        'cloudFamilyUid': cloudFamilyUid!.trim(),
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
      connectionMode: FirebaseConfigService.normalizeConnectionMode(
        (json['connectionMode'] as String?) ?? (json['mode'] as String?),
      ),
      cloudFamilyUid: _readNullableTrimmed(
        json['cloudFamilyUid'] ?? json['familyUid'],
      ),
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

  static String? _readNullableTrimmed(Object? raw) {
    if (raw is String && raw.trim().isNotEmpty) {
      return raw.trim();
    }
    return null;
  }
}

/// Startup configuration source resolved by [FirebaseConfigService.resolveStartupSource].
enum StartupFirebaseSource {
  savedSelfHosted,
  cloudDefaults,
  savedCloudShared,
  nativeDefault,
}

/// Manages runtime Firebase initialization from [CloudDefaults], `google-services.json`,
/// or PC pairing QR code, plus connection mode persistence (`self_hosted` | `cloud_shared`).
class FirebaseConfigService {
  FirebaseConfigService._();

  static final FirebaseConfigService instance = FirebaseConfigService._();

  static const String prefsKey = 'kidguard_firebase_config_v1';
  static const String connectionModePrefsKey = 'kidguard_connection_mode_v1';
  static const String cloudFamilyUidPrefsKey = 'kidguard_cloud_family_uid_v1';
  static const String expectedPackageName = 'com.kidguard.parent';

  static const String modeSelfHosted = 'self_hosted';
  static const String modeCloudShared = 'cloud_shared';

  /// Compile-time flag enabled ONLY on Private APK builds (`--dart-define=KIDGUARD_PREFER_NATIVE_FIREBASE=true`)
  /// so bundled native `google-services.json` takes precedence over [CloudDefaults].
  static const bool preferNativeFirebase = bool.fromEnvironment(
    'KIDGUARD_PREFER_NATIVE_FIREBASE',
    defaultValue: false,
  );

  /// Compile-time lock for internal self-hosted APK builds (`--dart-define=KIDGUARD_INTERNAL_ONLY=true`).
  static const bool internalSelfHostedOnly = bool.fromEnvironment(
    'KIDGUARD_INTERNAL_ONLY',
    defaultValue: false,
  );

  final ValueNotifier<bool> isReadyNotifier = ValueNotifier<bool>(false);
  final ValueNotifier<String> connectionModeNotifier = ValueNotifier<String>(
    modeSelfHosted,
  );
  final ValueNotifier<String?> cloudFamilyUidNotifier = ValueNotifier<String?>(
    null,
  );

  SavedFirebaseConfig? currentConfig;
  bool isUsingRuntimeConfig = false;
  bool lastSwitchRequiresRestart = false;
  String? lastError;
  String _connectionMode = modeSelfHosted;
  String? _cloudFamilyUid;
  FirebaseApp? _activeApp;

  /// Incremented whenever [activeApp] switches to a different FirebaseApp instance.
  final ValueNotifier<int> appGenerationNotifier = ValueNotifier<int>(0);

  /// Active [FirebaseApp] for the currently selected connection mode.
  FirebaseApp get activeApp => _activeApp ?? Firebase.app();

  /// [FirebaseAuth] bound to [activeApp].
  FirebaseAuth get activeAuth => Firebase.apps.isEmpty
      ? FirebaseAuth.instance
      : FirebaseAuth.instanceFor(app: activeApp);

  /// [FirebaseFirestore] bound to [activeApp].
  FirebaseFirestore get activeFirestore => Firebase.apps.isEmpty
      ? FirebaseFirestore.instance
      : FirebaseFirestore.instanceFor(app: activeApp);

  /// Connection mode: `'self_hosted'` (default) or `'cloud_shared'`.
  String get connectionMode => _connectionMode;

  /// Whether the active connection mode is `'cloud_shared'`.
  bool get isCloudSharedMode => _connectionMode == modeCloudShared;

  /// Optional family UID used when [connectionMode] is `'cloud_shared'`.
  String? get cloudFamilyUid => _cloudFamilyUid;

  /// Whether this app is running with a saved runtime/dynamic Firebase config (Public APK flow).
  bool get hasSavedDynamicConfig =>
      isUsingRuntimeConfig || currentConfig != null;

  String get connectionModeLabel => _connectionMode == modeCloudShared
      ? 'Cloud miễn phí (0 file JSON)'
      : 'Tự chủ Firebase riêng';

  String? get activeProjectId {
    final savedId = currentConfig?.projectId;
    if (savedId != null && savedId.isNotEmpty) {
      return savedId;
    }
    if (_connectionMode == modeCloudShared && CloudDefaults.isConfigured) {
      return CloudDefaults.projectId.trim();
    }
    if (Firebase.apps.isNotEmpty) {
      return activeApp.options.projectId;
    }
    return null;
  }

  /// Resolves the startup Firebase source following v3.0.1 precedence:
  /// 1. Previously saved `self_hosted` custom config (preserves v2.x users).
  /// 2. When [preferNativeFirebase] is true (Private APK build): preserves an explicitly switched
  ///    `cloud_shared` session if present, otherwise uses bundled `google-services.json` (`nativeDefault`).
  /// 3. Public APK (`preferNativeFirebase == false`): centralized [CloudDefaults] -> saved `cloud_shared` -> native default.
  static StartupFirebaseSource resolveStartupSource({
    required SavedFirebaseConfig? savedConfig,
    required String? storedConnectionMode,
    required bool cloudDefaultsConfigured,
    bool preferNativeFirebase = FirebaseConfigService.preferNativeFirebase,
    bool internalSelfHostedOnly = FirebaseConfigService.internalSelfHostedOnly,
  }) {
    if (internalSelfHostedOnly) {
      if (savedConfig != null &&
          savedConfig.isComplete &&
          normalizeConnectionMode(savedConfig.connectionMode) == modeSelfHosted) {
        return StartupFirebaseSource.savedSelfHosted;
      }
      return StartupFirebaseSource.nativeDefault;
    }
    if (savedConfig != null &&
        savedConfig.isComplete &&
        normalizeConnectionMode(savedConfig.connectionMode) == modeSelfHosted &&
        normalizeConnectionMode(storedConnectionMode) == modeSelfHosted) {
      return StartupFirebaseSource.savedSelfHosted;
    }
    if (preferNativeFirebase) {
      if (savedConfig != null &&
          savedConfig.isComplete &&
          normalizeConnectionMode(savedConfig.connectionMode) ==
              modeCloudShared &&
          normalizeConnectionMode(storedConnectionMode) == modeCloudShared) {
        return cloudDefaultsConfigured
            ? StartupFirebaseSource.cloudDefaults
            : StartupFirebaseSource.savedCloudShared;
      }
      return StartupFirebaseSource.nativeDefault;
    }
    if (cloudDefaultsConfigured) {
      return StartupFirebaseSource.cloudDefaults;
    }
    if (savedConfig != null && savedConfig.isComplete) {
      return StartupFirebaseSource.savedCloudShared;
    }
    return StartupFirebaseSource.nativeDefault;
  }

  /// Builds a [SavedFirebaseConfig] from [CloudDefaults] for `cloud_shared` mode.
  static SavedFirebaseConfig buildCloudDefaultsConfig({String? cloudFamilyUid}) {
    if (!CloudDefaults.isConfigured) {
      throw StateError(
        'Ứng dụng chưa được cấu hình máy chủ Cloud mặc định (CloudDefaults). '
        'Vui lòng dùng chế độ Tự chủ Firebase riêng (Quét QR / google-services.json).',
      );
    }
    final bucket = CloudDefaults.storageBucket.trim();
    final trimmedUid = cloudFamilyUid?.trim();
    return SavedFirebaseConfig(
      apiKey: CloudDefaults.apiKey.trim(),
      appId: CloudDefaults.appId.trim(),
      messagingSenderId: CloudDefaults.messagingSenderId.trim(),
      projectId: CloudDefaults.projectId.trim(),
      storageBucket: bucket.isNotEmpty ? bucket : null,
      packageName: expectedPackageName,
      connectionMode: modeCloudShared,
      cloudFamilyUid: (trimmedUid != null && trimmedUid.isNotEmpty)
          ? trimmedUid
          : null,
    );
  }

  static String normalizeConnectionMode(String? raw) {
    final normalized = raw?.trim().toLowerCase() ?? '';
    if (normalized == modeCloudShared) {
      return modeCloudShared;
    }
    return modeSelfHosted;
  }

  /// Parses EITHER full `google-services.json` OR compact PC pairing QR JSON:
  /// `{"kg_qr":1,"projectId":"...","apiKey":"...","appId":"...","messagingSenderId":"...","mode":"self_hosted"}`.
  static SavedFirebaseConfig parseJsonConfig(String rawJson) {
    final cleaned = rawJson.replaceFirst('\uFEFF', '').trim();
    if (cleaned.isEmpty) {
      throw const FormatException('Nội dung cấu hình JSON đang trống.');
    }

    dynamic decoded;
    try {
      decoded = jsonDecode(cleaned);
    } catch (_) {
      throw const FormatException(
        'Nội dung không đúng định dạng JSON hợp lệ. Hãy quét lại mã QR từ máy tính hoặc chọn đúng tệp google-services.json.',
      );
    }

    if (decoded is! Map<String, dynamic>) {
      throw const FormatException(
        'Cấu trúc JSON không hợp lệ (cần đối tượng JSON từ mã QR KidGuard hoặc google-services.json).',
      );
    }

    // Security check: NEVER allow PC firebase-admin.json (service account private key) on phone.
    if (decoded['type'] == 'service_account' ||
        decoded.containsKey('private_key') ||
        decoded.containsKey('private_key_id') ||
        decoded.containsKey('client_email')) {
      throw const FormatException(
        'KHÔNG nạp hoặc quét tệp firebase-admin.json (chứa private_key) lên điện thoại! '
        'Tệp đó chỉ dành cho máy tính PC. Trên điện thoại, hãy quét mã QR từ KidGuard PC hoặc chọn tệp google-services.json.',
      );
    }

    if (_isCompactQrPayload(decoded)) {
      return _parseCompactQrPayload(decoded);
    }

    return _parseFullGoogleServicesMap(decoded);
  }

  /// Backward-compatible alias for [parseJsonConfig].
  static SavedFirebaseConfig parseGoogleServicesJson(String rawJson) {
    return parseJsonConfig(rawJson);
  }

  static bool _isCompactQrPayload(Map<String, dynamic> decoded) {
    if (decoded.containsKey('kg_qr')) {
      return true;
    }
    return !decoded.containsKey('project_info') &&
        (decoded.containsKey('projectId') ||
            decoded.containsKey('apiKey') ||
            decoded.containsKey('appId') ||
            decoded.containsKey('messagingSenderId'));
  }

  static SavedFirebaseConfig _parseCompactQrPayload(
    Map<String, dynamic> decoded,
  ) {
    if (decoded.containsKey('kg_qr')) {
      final rawVersion = decoded['kg_qr'];
      final version = rawVersion is num ? rawVersion.toInt() : -1;
      if (version != 1) {
        throw FormatException(
          'Phiên bản mã QR KidGuard không được hỗ trợ (kg_qr=$rawVersion). Vui lòng cập nhật KidGuard trên cả PC và điện thoại.',
        );
      }
    }

    final projectId = (decoded['projectId'] as String? ?? '').trim();
    final apiKey = (decoded['apiKey'] as String? ?? '').trim();
    final appId = (decoded['appId'] as String? ?? '').trim();
    final messagingSenderId =
        (decoded['messagingSenderId'] as String? ?? '').trim();
    final storageBucket = (decoded['storageBucket'] as String?)?.trim();
    final packageName = (decoded['packageName'] as String?)?.trim();
    final mode = normalizeConnectionMode(
      (decoded['mode'] as String?) ?? (decoded['connectionMode'] as String?),
    );
    final rawUid = decoded['cloudFamilyUid'] ?? decoded['familyUid'];
    final cloudFamilyUid = rawUid is String && rawUid.trim().isNotEmpty
        ? rawUid.trim()
        : null;

    final missing = <String>[];
    if (projectId.isEmpty) missing.add('projectId');
    if (apiKey.isEmpty) missing.add('apiKey');
    if (appId.isEmpty) missing.add('appId');
    if (messagingSenderId.isEmpty) missing.add('messagingSenderId');

    if (missing.isNotEmpty) {
      throw FormatException(
        'Mã QR ghép nối thiếu thông số bắt buộc: ${missing.join(', ')}.',
      );
    }

    return SavedFirebaseConfig(
      apiKey: apiKey,
      appId: appId,
      messagingSenderId: messagingSenderId,
      projectId: projectId,
      storageBucket: storageBucket,
      packageName: packageName ?? expectedPackageName,
      connectionMode: mode,
      cloudFamilyUid: cloudFamilyUid,
    );
  }

  static SavedFirebaseConfig _parseFullGoogleServicesMap(
    Map<String, dynamic> decoded,
  ) {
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
      connectionMode: modeSelfHosted,
    );
  }

  /// Persists [connectionMode] (`'self_hosted'` | `'cloud_shared'`) and optional [cloudFamilyUid].
  Future<void> setConnectionMode(
    String mode, {
    String? cloudFamilyUid,
  }) async {
    final normalizedMode = normalizeConnectionMode(mode);
    final trimmedUid = cloudFamilyUid?.trim();
    final effectiveUid = (trimmedUid != null && trimmedUid.isNotEmpty)
        ? trimmedUid
        : null;

    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(connectionModePrefsKey, normalizedMode);
    if (effectiveUid != null) {
      await prefs.setString(cloudFamilyUidPrefsKey, effectiveUid);
    } else {
      await prefs.remove(cloudFamilyUidPrefsKey);
    }

    _connectionMode = normalizedMode;
    _cloudFamilyUid = normalizedMode == modeCloudShared ? effectiveUid : null;
    connectionModeNotifier.value = normalizedMode;
    cloudFamilyUidNotifier.value = _cloudFamilyUid;
  }

  /// Synchronizes [cloudFamilyUid] and [cloudFamilyUidNotifier] when signing in/out
  /// in `cloud_shared` mode.
  void syncCloudFamilyUid(String? uid) {
    if (_connectionMode != modeCloudShared) {
      if (_cloudFamilyUid != null || cloudFamilyUidNotifier.value != null) {
        _cloudFamilyUid = null;
        cloudFamilyUidNotifier.value = null;
      }
      return;
    }
    final trimmed = uid?.trim();
    final nextUid = (trimmed != null && trimmed.isNotEmpty) ? trimmed : null;
    if (_cloudFamilyUid != nextUid || cloudFamilyUidNotifier.value != nextUid) {
      _cloudFamilyUid = nextUid;
      cloudFamilyUidNotifier.value = nextUid;
    }
  }

  /// Switches to `cloud_shared` mode using [CloudDefaults] and initializes the `[DEFAULT]`
  /// Firebase app if needed.
  Future<void> activateCloudMode() async {
    final cloudConfig = buildCloudDefaultsConfig(
      cloudFamilyUid: _cloudFamilyUid,
    );
    final outcome = await saveAndInitialize(cloudConfig);
    lastSwitchRequiresRestart = outcome.requiresRestart;
  }

  /// Attempts to initialize Firebase at app launch:
  /// 1. Previously saved `self_hosted` config (preserves v2.x self-hosted users)
  /// 2. Centralized [CloudDefaults] (`cloud_shared`, zero `google-services.json`)
  /// 3. Saved `cloud_shared` config or bundled native `google-services.json` (Private builds)
  /// 4. Returns `false` so [KidGuardApp] opens [FirebaseSetupScreen]
  Future<bool> initializeOnStartup() async {
    lastError = null;
    lastSwitchRequiresRestart = false;
    await _loadConnectionMode();

    final saved = await _loadSavedConfig();
    final source = resolveStartupSource(
      savedConfig: saved,
      storedConnectionMode: _connectionMode,
      cloudDefaultsConfigured: CloudDefaults.isConfigured,
    );

    if (source == StartupFirebaseSource.savedSelfHosted && saved != null) {
      try {
        if (Firebase.apps.isEmpty) {
          _activeApp = await Firebase.initializeApp(
            options: saved.toFirebaseOptions(),
          );
        } else {
          _activeApp = Firebase.app();
        }
        currentConfig = saved;
        isUsingRuntimeConfig = true;
        _connectionMode = modeSelfHosted;
        _cloudFamilyUid = null;
        connectionModeNotifier.value = modeSelfHosted;
        cloudFamilyUidNotifier.value = null;
        isReadyNotifier.value = true;
        return true;
      } catch (e) {
        lastError = e.toString();
      }
    }

    if (source == StartupFirebaseSource.cloudDefaults) {
      try {
        final cloudConfig = buildCloudDefaultsConfig(
          cloudFamilyUid: _cloudFamilyUid,
        );
        if (Firebase.apps.isEmpty) {
          _activeApp = await Firebase.initializeApp(
            options: cloudConfig.toFirebaseOptions(),
          );
        } else {
          _activeApp = Firebase.app();
        }
        await _persistConfigToPrefs(
          cloudConfig,
          mode: modeCloudShared,
          cloudFamilyUid: _cloudFamilyUid,
        );
        currentConfig = cloudConfig;
        isUsingRuntimeConfig = true;
        _connectionMode = modeCloudShared;
        connectionModeNotifier.value = modeCloudShared;
        cloudFamilyUidNotifier.value = _cloudFamilyUid;
        isReadyNotifier.value = true;
        return true;
      } catch (e) {
        lastError = e.toString();
      }
    }

    if (saved != null &&
        saved.isComplete &&
        normalizeConnectionMode(saved.connectionMode) == modeCloudShared) {
      try {
        if (Firebase.apps.isEmpty) {
          _activeApp = await Firebase.initializeApp(
            options: saved.toFirebaseOptions(),
          );
        } else {
          _activeApp = Firebase.app();
        }
        currentConfig = saved;
        isUsingRuntimeConfig = true;
        _connectionMode = modeCloudShared;
        _cloudFamilyUid = saved.cloudFamilyUid ?? _cloudFamilyUid;
        connectionModeNotifier.value = modeCloudShared;
        cloudFamilyUidNotifier.value = _cloudFamilyUid;
        isReadyNotifier.value = true;
        return true;
      } catch (e) {
        lastError = e.toString();
      }
    }

    try {
      if (Firebase.apps.isEmpty) {
        _activeApp = await Firebase.initializeApp();
      } else {
        _activeApp = Firebase.app();
      }
      currentConfig = null;
      isUsingRuntimeConfig = false;
      _connectionMode = modeSelfHosted;
      _cloudFamilyUid = null;
      connectionModeNotifier.value = modeSelfHosted;
      cloudFamilyUidNotifier.value = null;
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

  /// Ensures the default `[DEFAULT]` FirebaseApp is initialized inside the
  /// background FCM isolate — including on Public APK builds (`KIDGUARD_PUBLIC_BUILD=1`)
  /// compiled without `google-services.json`.
  static Future<bool> ensureBackgroundInitialized() async {
    WidgetsFlutterBinding.ensureInitialized();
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
            try {
              await Firebase.initializeApp(options: saved.toFirebaseOptions());
            } on FirebaseException catch (e) {
              if (e.code != 'duplicate-app') {
                rethrow;
              }
            }
            return Firebase.apps.isNotEmpty;
          }
        }
      }
    } catch (_) {
      // Fall through to CloudDefaults or native default FirebaseApp initialization.
    }

    if (!preferNativeFirebase && CloudDefaults.isConfigured) {
      try {
        await Firebase.initializeApp(options: CloudDefaults.toFirebaseOptions());
        return Firebase.apps.isNotEmpty;
      } on FirebaseException catch (e) {
        if (e.code == 'duplicate-app' && Firebase.apps.isNotEmpty) {
          return true;
        }
      } catch (_) {
        // Fall through to native default FirebaseApp initialization.
      }
    }

    try {
      await Firebase.initializeApp();
      return Firebase.apps.isNotEmpty;
    } on FirebaseException catch (e) {
      return e.code == 'duplicate-app' && Firebase.apps.isNotEmpty;
    } catch (_) {
      return false;
    }
  }

  /// Persists the extracted config and connection mode, then initializes Firebase + FCM live.
  Future<({bool requiresRestart, String projectId})> saveAndInitialize(
    SavedFirebaseConfig config,
  ) async {
    final normalizedMode = normalizeConnectionMode(config.connectionMode);
    final trimmedUid = config.cloudFamilyUid?.trim();
    final effectiveUid =
        (normalizedMode == modeCloudShared &&
            trimmedUid != null &&
            trimmedUid.isNotEmpty)
        ? trimmedUid
        : null;

    await _persistConfigToPrefs(
      config,
      mode: normalizedMode,
      cloudFamilyUid: effectiveUid,
    );

    currentConfig = config;
    isUsingRuntimeConfig = true;
    _connectionMode = normalizedMode;
    _cloudFamilyUid = effectiveUid;
    connectionModeNotifier.value = normalizedMode;
    cloudFamilyUidNotifier.value = effectiveUid;
    lastError = null;

    var requiresRestart = false;

    if (Firebase.apps.isEmpty) {
      _activeApp = await Firebase.initializeApp(
        options: config.toFirebaseOptions(),
      );
      FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);
      await FcmService.instance.initialize();
    } else {
      final existing = activeApp.options;
      final sameProject =
          existing.projectId == config.projectId &&
          existing.apiKey == config.apiKey &&
          existing.appId == config.appId;
      if (!sameProject) {
        try {
          await activeAuth.signOut();
        } catch (_) {}

        final matchingExisting = Firebase.apps.cast<FirebaseApp?>().firstWhere(
          (app) =>
              app != null &&
              app.options.projectId == config.projectId &&
              app.options.apiKey == config.apiKey &&
              app.options.appId == config.appId,
          orElse: () => null,
        );

        if (matchingExisting != null) {
          _activeApp = matchingExisting;
          appGenerationNotifier.value++;
        } else {
          try {
            await Firebase.app().delete();
            _activeApp = await Firebase.initializeApp(
              options: config.toFirebaseOptions(),
            );
            FirebaseMessaging.onBackgroundMessage(
              firebaseMessagingBackgroundHandler,
            );
            await FcmService.instance.initialize();
            appGenerationNotifier.value++;
          } catch (_) {
            // Android Firebase SDK may prohibit deleting [DEFAULT]; initialize a named app instead.
            try {
              final appName = 'kidguard-${config.projectId}';
              _activeApp = await Firebase.initializeApp(
                name: appName,
                options: config.toFirebaseOptions(),
              );
              appGenerationNotifier.value++;
            } catch (e) {
              if (e is FirebaseException && e.code == 'duplicate-app') {
                _activeApp = Firebase.app('kidguard-${config.projectId}');
                appGenerationNotifier.value++;
              } else {
                requiresRestart = true;
              }
            }
          }
        }
      }
    }

    lastSwitchRequiresRestart = requiresRestart;
    if (!requiresRestart) {
      isReadyNotifier.value = true;
    }

    return (requiresRestart: requiresRestart, projectId: config.projectId);
  }

  /// Clears stored runtime Firebase configuration so the parent can switch mode or project.
  Future<void> clearRuntimeConfig() async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(prefsKey);
    await prefs.remove(connectionModePrefsKey);
    await prefs.remove(cloudFamilyUidPrefsKey);
    currentConfig = null;
    isUsingRuntimeConfig = false;
    lastSwitchRequiresRestart = false;
    _connectionMode = modeSelfHosted;
    _cloudFamilyUid = null;
    connectionModeNotifier.value = modeSelfHosted;
    cloudFamilyUidNotifier.value = null;
    lastError = null;
    isReadyNotifier.value = false;
  }

  Future<void> _persistConfigToPrefs(
    SavedFirebaseConfig config, {
    required String mode,
    String? cloudFamilyUid,
  }) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(prefsKey, jsonEncode(config.toJson()));
    await prefs.setString(connectionModePrefsKey, mode);
    if (cloudFamilyUid != null && cloudFamilyUid.trim().isNotEmpty) {
      await prefs.setString(cloudFamilyUidPrefsKey, cloudFamilyUid.trim());
    } else {
      await prefs.remove(cloudFamilyUidPrefsKey);
    }
  }

  Future<void> _loadConnectionMode() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final storedMode = prefs.getString(connectionModePrefsKey);
      final storedUid = prefs.getString(cloudFamilyUidPrefsKey)?.trim();
      _connectionMode = normalizeConnectionMode(storedMode);
      _cloudFamilyUid =
          (_connectionMode == modeCloudShared &&
              storedUid != null &&
              storedUid.isNotEmpty)
          ? storedUid
          : null;
      connectionModeNotifier.value = _connectionMode;
      cloudFamilyUidNotifier.value = _cloudFamilyUid;
    } catch (_) {
      _connectionMode = modeSelfHosted;
      _cloudFamilyUid = null;
      connectionModeNotifier.value = modeSelfHosted;
      cloudFamilyUidNotifier.value = null;
    }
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
