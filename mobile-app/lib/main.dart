import 'package:firebase_auth/firebase_auth.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:material_ui/material_ui.dart';

import 'screens/firebase_setup_screen.dart';
import 'screens/home_shell.dart';
import 'screens/login_screen.dart';
import 'services/app_lock_service.dart';
import 'services/fcm_service.dart';
import 'services/firebase_config_service.dart';
import 'services/parent_role_service.dart';
import 'services/theme_service.dart';
import 'theme/app_theme.dart';
import 'widgets/app_lock_gate.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  await ThemeService.instance.initialize();
  await AppLockService.instance.initialize();
  await ParentRoleService.instance.initialize();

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

class _AuthGate extends StatelessWidget {
  const _AuthGate();

  @override
  Widget build(BuildContext context) {
    return StreamBuilder<User?>(
      stream: FirebaseAuth.instance.authStateChanges(),
      builder: (context, snapshot) {
        if (snapshot.connectionState == ConnectionState.waiting) {
          return const Scaffold(
            body: Center(child: CircularProgressIndicator()),
          );
        }

        if (snapshot.data != null) {
          return const HomeShell();
        }
        return const LoginScreen();
      },
    );
  }
}
