import 'dart:async';

import 'package:firebase_auth/firebase_auth.dart';
import 'package:material_ui/material_ui.dart';

import '../services/app_lock_service.dart';
import '../services/firebase_config_service.dart';
import '../theme/app_theme.dart';

/// Protects signed-in app sessions with biometric / parent PIN lock on launch and after >60s in background.
class AppLockGate extends StatefulWidget {
  const AppLockGate({
    super.key,
    required this.child,
    this.backgroundLockThreshold = const Duration(seconds: 60),
  });

  final Widget child;
  final Duration backgroundLockThreshold;

  @override
  State<AppLockGate> createState() => _AppLockGateState();
}

class _AppLockGateState extends State<AppLockGate> with WidgetsBindingObserver {
  StreamSubscription<User?>? _authSub;
  DateTime? _backgroundedAt;
  bool _isSignedIn = false;
  bool _isLocked = false;
  bool _isAuthenticating = false;
  bool _autoPromptPending = false;
  String? _statusMessage;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    AppLockService.instance.isEnabledNotifier.addListener(_onLockSettingChanged);

    FirebaseConfigService.instance.appGenerationNotifier.addListener(
      _bindAppLockAuth,
    );
    _bindAppLockAuth();
  }

  void _bindAppLockAuth() {
    _authSub?.cancel();
    final auth = FirebaseConfigService.instance.activeAuth;
    _isSignedIn = auth.currentUser != null;
    if (_isSignedIn && AppLockService.instance.isEnabled) {
      _activateLock();
    }

    _authSub = auth.authStateChanges().listen((user) {
      final signedIn = user != null;
      if (!mounted) {
        return;
      }
      if (!signedIn) {
        setState(() {
          _isSignedIn = false;
          _isLocked = false;
          _backgroundedAt = null;
          _autoPromptPending = false;
          _statusMessage = null;
        });
      } else if (!_isSignedIn) {
        setState(() {
          _isSignedIn = true;
        });
      }
    });
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    AppLockService.instance.isEnabledNotifier.removeListener(_onLockSettingChanged);
    FirebaseConfigService.instance.appGenerationNotifier.removeListener(
      _bindAppLockAuth,
    );
    _authSub?.cancel();
    super.dispose();
  }

  void _onLockSettingChanged() {
    if (!mounted) {
      return;
    }
    if (!AppLockService.instance.isEnabled && _isLocked) {
      setState(() {
        _isLocked = false;
        _autoPromptPending = false;
        _statusMessage = null;
      });
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (!_isSignedIn || !AppLockService.instance.isEnabled) {
      _backgroundedAt = null;
      return;
    }

    if (state == AppLifecycleState.paused || state == AppLifecycleState.hidden) {
      if (!_isLocked && !_isAuthenticating) {
        _backgroundedAt ??= DateTime.now();
      }
      return;
    }

    if (state == AppLifecycleState.resumed) {
      final backgroundedAt = _backgroundedAt;
      _backgroundedAt = null;
      if (!_isLocked &&
          backgroundedAt != null &&
          DateTime.now().difference(backgroundedAt) >
              widget.backgroundLockThreshold) {
        _activateLock();
      }
    }
  }

  void _activateLock() {
    _isLocked = true;
    _statusMessage = null;
    if (!_autoPromptPending) {
      _autoPromptPending = true;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!mounted || !_isLocked) {
          return;
        }
        _triggerBiometricAuth(isAutoPrompt: true);
      });
    }
    if (mounted) {
      setState(() {});
    }
  }

  Future<void> _triggerBiometricAuth({bool isAutoPrompt = false}) async {
    if (_isAuthenticating || !_isLocked) {
      return;
    }

    setState(() {
      _isAuthenticating = true;
      if (!isAutoPrompt) {
        _statusMessage = null;
      }
    });

    final authenticated = await AppLockService.instance
        .authenticateWithBiometrics();

    if (!mounted) {
      return;
    }

    setState(() {
      _isAuthenticating = false;
      if (authenticated) {
        _isLocked = false;
        _autoPromptPending = false;
        _statusMessage = null;
      } else {
        _statusMessage =
            'Xác thực sinh trắc học chưa hoàn tất. Hãy thử lại hoặc nhập mã PIN phụ huynh.';
      }
    });
  }

  Future<void> _openPinDialog() async {
    final unlocked = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (_) => const _ParentPinUnlockDialog(),
    );

    if (unlocked == true && mounted) {
      setState(() {
        _isLocked = false;
        _autoPromptPending = false;
        _statusMessage = null;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final shouldShowLock =
        _isSignedIn && _isLocked && AppLockService.instance.isEnabled;

    return PopScope(
      canPop: !shouldShowLock,
      child: Stack(
        children: [
          widget.child,
          if (shouldShowLock)
            Positioned.fill(
              child: _AppLockOverlay(
                isAuthenticating: _isAuthenticating,
                statusMessage: _statusMessage,
                onBiometricPressed: () => _triggerBiometricAuth(),
                onPinPressed: _openPinDialog,
              ),
            ),
        ],
      ),
    );
  }
}

class _AppLockOverlay extends StatelessWidget {
  const _AppLockOverlay({
    required this.isAuthenticating,
    required this.statusMessage,
    required this.onBiometricPressed,
    required this.onPinPressed,
  });

  final bool isAuthenticating;
  final String? statusMessage;
  final VoidCallback onBiometricPressed;
  final VoidCallback onPinPressed;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;

    return Scaffold(
      backgroundColor: appColors.background,
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 400),
              child: Container(
                padding: const EdgeInsets.all(24),
                decoration: appColors.cardDecoration(),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: 84,
                      height: 84,
                      decoration: BoxDecoration(
                        gradient: const LinearGradient(
                          colors: <Color>[Color(0xFF4F46E5), Color(0xFF2563EB)],
                          begin: Alignment.topLeft,
                          end: Alignment.bottomRight,
                        ),
                        shape: BoxShape.circle,
                        boxShadow: <BoxShadow>[
                          BoxShadow(
                            color: const Color(0xFF4F46E5).withValues(
                              alpha: 0.25,
                            ),
                            blurRadius: 18,
                            offset: const Offset(0, 6),
                          ),
                        ],
                      ),
                      child: const Icon(
                        Icons.lock_rounded,
                        size: 40,
                        color: Colors.white,
                      ),
                    ),
                    const SizedBox(height: 20),
                    Text(
                      'KidGuard đang được khóa',
                      style: textTheme.headlineSmall?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      'Xác thực vân tay, sinh trắc học hoặc mã PIN phụ huynh để tiếp tục.',
                      style: textTheme.bodyMedium?.copyWith(
                        color: appColors.secondaryText,
                      ),
                      textAlign: TextAlign.center,
                    ),
                    if (statusMessage != null) ...[
                      const SizedBox(height: 16),
                      Container(
                        width: double.infinity,
                        padding: const EdgeInsets.all(12),
                        decoration: BoxDecoration(
                          color: colorScheme.errorContainer.withValues(alpha: 0.45),
                          borderRadius: BorderRadius.circular(14),
                        ),
                        child: Text(
                          statusMessage!,
                          style: textTheme.bodySmall?.copyWith(
                            color: colorScheme.onErrorContainer,
                          ),
                          textAlign: TextAlign.center,
                        ),
                      ),
                    ],
                    const SizedBox(height: 24),
                    FilledButton.icon(
                      onPressed: isAuthenticating ? null : onBiometricPressed,
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(50),
                      ),
                      icon: isAuthenticating
                          ? const SizedBox(
                              width: 18,
                              height: 18,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : const Icon(Icons.fingerprint_rounded),
                      label: Text(
                        isAuthenticating
                            ? 'Đang xác thực...'
                            : 'Mở khóa bằng vân tay / sinh trắc học',
                      ),
                    ),
                    const SizedBox(height: 12),
                    OutlinedButton.icon(
                      onPressed: isAuthenticating ? null : onPinPressed,
                      style: OutlinedButton.styleFrom(
                        minimumSize: const Size.fromHeight(50),
                      ),
                      icon: const Icon(Icons.pin_rounded),
                      label: const Text('Nhập mã PIN phụ huynh'),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _ParentPinUnlockDialog extends StatefulWidget {
  const _ParentPinUnlockDialog();

  @override
  State<_ParentPinUnlockDialog> createState() => _ParentPinUnlockDialogState();
}

class _ParentPinUnlockDialogState extends State<_ParentPinUnlockDialog> {
  final _pinController = TextEditingController();
  bool _isVerifying = false;
  bool _obscurePin = true;
  String? _errorText;

  @override
  void dispose() {
    _pinController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final pin = _pinController.text.trim();
    if (pin.isEmpty) {
      setState(() {
        _errorText = 'Vui lòng nhập mã PIN phụ huynh';
      });
      return;
    }

    setState(() {
      _isVerifying = true;
      _errorText = null;
    });

    final ok = await AppLockService.instance.verifyParentPin(pin);
    if (!mounted) {
      return;
    }

    if (ok) {
      Navigator.of(context).pop(true);
      return;
    }

    setState(() {
      _isVerifying = false;
      _errorText = 'Mã PIN phụ huynh không đúng';
    });
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Nhập mã PIN phụ huynh'),
      content: TextField(
        controller: _pinController,
        autofocus: true,
        obscureText: _obscurePin,
        keyboardType: TextInputType.number,
        textInputAction: TextInputAction.done,
        onSubmitted: (_) => _isVerifying ? null : _submit(),
        decoration: InputDecoration(
          labelText: 'Mã PIN phụ huynh',
          errorText: _errorText,
          border: const OutlineInputBorder(),
          suffixIcon: IconButton(
            onPressed: () {
              setState(() {
                _obscurePin = !_obscurePin;
              });
            },
            icon: Icon(
              _obscurePin
                  ? Icons.visibility_outlined
                  : Icons.visibility_off_outlined,
            ),
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _isVerifying
              ? null
              : () => Navigator.of(context).pop(false),
          child: const Text('Hủy'),
        ),
        FilledButton(
          onPressed: _isVerifying ? null : _submit,
          child: Text(_isVerifying ? 'Đang kiểm tra...' : 'Mở khóa'),
        ),
      ],
    );
  }
}
