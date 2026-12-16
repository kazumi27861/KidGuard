import 'dart:async';
import 'dart:convert';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';

import '../models/blocked_log.dart';
import 'firebase_config_service.dart';
import 'firestore_service.dart';

@pragma('vm:entry-point')
Future<void> firebaseMessagingBackgroundHandler(RemoteMessage message) async {
  await FirebaseConfigService.ensureBackgroundInitialized();
}

/// Manages FCM permissions, token registration to config/global, foreground alerts, and tap tab routing.
class FcmService {
  FcmService._();

  static final FcmService instance = FcmService._();

  static const String alertChannelId = 'kidguard_alerts';
  static const String alertChannelName = 'Cảnh báo KidGuard';
  static const String alertChannelDescription =
      'Thông báo hết giờ giải trí, xin thêm giờ và chặn web từ máy tính của con.';

  static final Int64List _vibrationPattern = Int64List.fromList(<int>[
    0,
    300,
    200,
    300,
  ]);

  final FlutterLocalNotificationsPlugin _localNotifications =
      FlutterLocalNotificationsPlugin();

  /// Active tab index in [HomeShell]; updated automatically when tapping a notification.
  final ValueNotifier<int> selectedTabIndex = ValueNotifier<int>(0);

  /// Optional category filter requested for Tab 2 when tapping a notification (e.g. TAMPER_ALERT).
  final ValueNotifier<BlockedCategoryFilter?> requestedLogsCategoryFilter =
      ValueNotifier<BlockedCategoryFilter?>(null);

  /// Optional deviceId requested for opening [DeviceDetailScreen] when tapping a WEEKLY_DIGEST notification.
  final ValueNotifier<String?> requestedDeviceDetailId =
      ValueNotifier<String?>(null);

  StreamSubscription<RemoteMessage>? _foregroundSub;
  StreamSubscription<RemoteMessage>? _openedAppSub;
  StreamSubscription<String>? _tokenRefreshSub;
  bool _initialized = false;
  String? _currentToken;

  /// Maps notification payload `type` to the target HomeShell tab index.
  static int? tabIndexForNotificationType(String? type) {
    switch (type?.trim().toUpperCase()) {
      case 'BLOCKED_WEB':
      case 'TAMPER_ALERT':
        return 1; // Tab 2 — Lịch sử chặn
      case 'TIME_LIMIT':
      case 'EXTRA_TIME_REQUEST':
      case 'CURFEW_SHUTDOWN':
      case 'WEEKLY_DIGEST':
        return 0; // Tab 1 — Tổng quan
      default:
        return null;
    }
  }

  Future<void> initialize() async {
    if (_initialized) {
      return;
    }

    const androidSettings = AndroidInitializationSettings(
      '@mipmap/ic_launcher',
    );
    const initSettings = InitializationSettings(android: androidSettings);

    await _localNotifications.initialize(
      settings: initSettings,
      onDidReceiveNotificationResponse: _handleLocalNotificationTap,
    );

    final androidPlugin = _localNotifications
        .resolvePlatformSpecificImplementation<
          AndroidFlutterLocalNotificationsPlugin
        >();

    if (androidPlugin != null) {
      await androidPlugin.createNotificationChannel(
        AndroidNotificationChannel(
          alertChannelId,
          alertChannelName,
          description: alertChannelDescription,
          importance: Importance.max,
          playSound: true,
          enableVibration: true,
          vibrationPattern: _vibrationPattern,
        ),
      );
      await androidPlugin.requestNotificationsPermission();
    }

    // Foreground messages
    _foregroundSub = FirebaseMessaging.onMessage.listen(
      _showForegroundNotification,
    );

    // Background tap (app in background -> brought to foreground)
    _openedAppSub = FirebaseMessaging.onMessageOpenedApp.listen(
      _handleRemoteMessageTap,
    );

    // Terminated tap via FCM
    final initialMessage = await FirebaseMessaging.instance.getInitialMessage();
    if (initialMessage != null) {
      _handleRemoteMessageTap(initialMessage);
    }

    // Terminated tap via local notification
    final launchDetails = await _localNotifications
        .getNotificationAppLaunchDetails();
    if (launchDetails?.didNotificationLaunchApp == true) {
      final payload = launchDetails?.notificationResponse?.payload;
      _routeFromPayloadString(payload);
    }

    _initialized = true;
  }

  Future<void> syncFcmToken() async {
    try {
      await FirebaseMessaging.instance.requestPermission(
        alert: true,
        badge: true,
        sound: true,
      );

      final androidPlugin = _localNotifications
          .resolvePlatformSpecificImplementation<
            AndroidFlutterLocalNotificationsPlugin
          >();
      await androidPlugin?.requestNotificationsPermission();

      // ignore: deprecated_member_use - PC FirebaseBridge sends via MulticastMessage.Tokens (FCM registration tokens).
      final token = await FirebaseMessaging.instance.getToken();
      if (token != null && token.isNotEmpty) {
        _currentToken = token;
        await FirestoreService.instance.registerParentFcmToken(token);
      }

      await _tokenRefreshSub?.cancel();
      // ignore: deprecated_member_use - Keep FCM registration token synchronized for PC backend.
      _tokenRefreshSub = FirebaseMessaging.instance.onTokenRefresh.listen((
        newToken,
      ) async {
        _currentToken = newToken;
        try {
          await FirestoreService.instance.registerParentFcmToken(newToken);
        } catch (_) {
          // Will retry on next app open
        }
      });
    } catch (_) {
      // Non-fatal if FCM unavailable on device/emulator without Play Services
    }
  }

  Future<void> unregisterCurrentToken() async {
    try {
      final token =
          // ignore: deprecated_member_use - Matches stored FCM registration tokens.
          _currentToken ?? await FirebaseMessaging.instance.getToken();
      if (token != null && token.isNotEmpty) {
        await FirestoreService.instance.unregisterParentFcmToken(token);
      }
      _currentToken = null;
    } catch (_) {
      // Ignore during sign out
    }
  }

  Future<void> _showForegroundNotification(RemoteMessage message) async {
    final title =
        message.notification?.title ??
        (message.data['title'] as String?) ??
        'Thông báo KidGuard';
    final body =
        message.notification?.body ??
        (message.data['body'] as String?) ??
        'Có cảnh báo mới từ máy tính của con.';

    final id = DateTime.now().millisecondsSinceEpoch.remainder(1 << 31);
    await _localNotifications.show(
      id: id,
      title: title,
      body: body,
      payload: jsonEncode(message.data),
      notificationDetails: NotificationDetails(
        android: AndroidNotificationDetails(
          alertChannelId,
          alertChannelName,
          channelDescription: alertChannelDescription,
          importance: Importance.max,
          priority: Priority.max,
          playSound: true,
          enableVibration: true,
          vibrationPattern: _vibrationPattern,
          visibility: NotificationVisibility.public,
        ),
      ),
    );
  }

  void _handleRemoteMessageTap(RemoteMessage message) {
    _routeFromData(message.data);
  }

  void _handleLocalNotificationTap(NotificationResponse response) {
    _routeFromPayloadString(response.payload);
  }

  void _routeFromPayloadString(String? payload) {
    if (payload == null || payload.isEmpty) {
      return;
    }
    try {
      final decoded = jsonDecode(payload);
      if (decoded is Map<String, dynamic>) {
        _routeFromData(decoded);
      }
    } catch (_) {
      // Ignore malformed payload
    }
  }

  void _routeFromData(Map<String, dynamic> data) {
    final type = data['type'] as String?;
    final normalized = type?.trim().toUpperCase();
    if (normalized == 'TAMPER_ALERT') {
      requestedLogsCategoryFilter.value = BlockedCategoryFilter.securityAlert;
      selectedTabIndex.value = 1;
      return;
    }
    if (normalized == 'WEEKLY_DIGEST') {
      selectedTabIndex.value = 0;
      final deviceId = (data['deviceId'] as String?)?.trim() ?? '';
      if (deviceId.isNotEmpty) {
        requestedDeviceDetailId.value = deviceId;
      }
      return;
    }
    final targetTab = tabIndexForNotificationType(normalized);
    if (targetTab != null) {
      selectedTabIndex.value = targetTab;
    }
  }

  Future<void> dispose() async {
    await _foregroundSub?.cancel();
    await _openedAppSub?.cancel();
    await _tokenRefreshSub?.cancel();
  }
}
