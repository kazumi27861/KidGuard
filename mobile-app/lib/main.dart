import 'dart:async';

import 'package:firebase_auth/firebase_auth.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:material_ui/material_ui.dart';

import 'screens/firebase_setup_screen.dart';
import 'screens/home_shell.dart';
import 'screens/login_screen.dart';
import 'services/app_lock_service.dart';
import 'services/fcm_service.dart';
import 'services/firebase_config_service.dart';
import 'services/firestore_service.dart';
import 'services/parent_role_service.dart';
import 'services/shutdown_registry.dart';
import 'services/theme_service.dart';
import 'services/totp_generator.dart';
import 'theme/app_theme.dart';
import 'widgets/app_lock_gate.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await ThemeService.instance.initialize();
  await AppLockService.instance.initialize();
  await ParentRoleService.instance.initialize();
  await ShutdownRegistry.instance.load();
  await TotpGenerator.loadCachedSecret();

  final firebaseReady = await FirebaseConfigService.instance
      .initializeOnStartup();
  if (firebaseReady) {
    FirebaseMessaging.onBackgroundMessage(firebaseMessagingBackgroundHandler);
    await FcmService.instance.initialize();
  }

  runApp(const KidGuardApp());
}

class KidGuardApp extends StatelessWidget {
  const KidGuardApp({super.key});

  @override
  Widget build(BuildContext context) {
    return ValueListenableBuilder<ThemeMode>(
      valueListenable: ThemeService.instance.themeModeNotifier,
      builder: (context, themeMode, _) {
        return MaterialApp(
          title: 'KidGuard Phụ Huynh',
          debugShowCheckedModeBanner: false,
          theme: AppTheme.light(),
          darkTheme: AppTheme.dark(),
          themeMode: themeMode,
          home: ValueListenableBuilder<bool>(
            valueListenable: FirebaseConfigService.instance.isReadyNotifier,
            builder: (context, isFirebaseReady, _) {
              if (!isFirebaseReady) {
                return const FirebaseSetupScreen();
              }
              return const AppLockGate(child: _AuthGate());
            },
          ),
        );
      },
    );
  }
}

class _AuthGate extends StatefulWidget {
  const _AuthGate();

  @override
  State<_AuthGate> createState() => _AuthGateState();
}

class _AuthGateState extends State<_AuthGate> {
  StreamSubscription<User?>? _authSub;
  User? _currentUser;
  bool _authResolved = false;
  String? _ensuredCloudUid;

  @override
  void initState() {
    super.initState();
    FirebaseConfigService.instance.appGenerationNotifier.addListener(
      _bindAuthStream,
    );
    _bindAuthStream();
  }

  void _bindAuthStream() {
    _authSub?.cancel();
    FirestoreService.instance.resetSessionStreams();
    final auth = FirebaseConfigService.instance.activeAuth;
    final initialUser = auth.currentUser;
    FirebaseConfigService.instance.syncCloudFamilyUid(initialUser?.uid);
    _ensuredCloudUid = null;
    if (mounted) {
      setState(() {
        _currentUser = initialUser;
        _authResolved = true;
      });
    } else {
      _currentUser = initialUser;
    }
    _authSub = auth.authStateChanges().listen(_handleAuthStateChanged);
  }

  @override
  void dispose() {
    FirebaseConfigService.instance.appGenerationNotifier.removeListener(
      _bindAuthStream,
    );
    _authSub?.cancel();
    super.dispose();
  }

  void _handleAuthStateChanged(User? user) {
    FirebaseConfigService.instance.syncCloudFamilyUid(user?.uid);
    if (user != null && FirebaseConfigService.instance.isCloudSharedMode) {
      if (_ensuredCloudUid != user.uid) {
        _ensuredCloudUid = user.uid;
        unawaited(_ensureFamilyGlobalConfig(user.uid));
      }
    } else if (user == null) {
      _ensuredCloudUid = null;
      FirestoreService.instance.resetSessionStreams();
    }

    if (!mounted) {
      return;
    }
    setState(() {
      _currentUser = user;
      _authResolved = true;
    });
  }

  Future<void> _ensureFamilyGlobalConfig(String uid) async {
    try {
      await FirestoreService.instance.ensureGlobalConfigForNewFamily();
    } catch (_) {
      if (_ensuredCloudUid == uid) {
        _ensuredCloudUid = null;
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    if (!_authResolved) {
      return const Scaffold(
        body: Center(child: CircularProgressIndicator()),
      );
    }

    if (_currentUser != null) {
      return const HomeShell();
    }
    return const LoginScreen();
  }
}
