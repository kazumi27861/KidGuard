import 'package:firebase_auth/firebase_auth.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../services/fcm_service.dart';
import '../services/firebase_config_service.dart';
import '../services/firestore_service.dart';
import '../theme/app_theme.dart';
import '../utils/firebase_error_formatter.dart';
import 'firebase_setup_screen.dart';

enum _AuthMode { signIn, signUp }

/// Parent authentication screen supporting both Sign-In and New Account Creation
/// in Cloud Shared Mode (0-JSON) and Self-Hosted Mode.
class LoginScreen extends StatefulWidget {
  const LoginScreen({super.key});

  @override
  State<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends State<LoginScreen> {
  final _formKey = GlobalKey<FormState>();
  final _emailController = TextEditingController();
  final _passwordController = TextEditingController();
  final _confirmPasswordController = TextEditingController();

  _AuthMode _authMode = _AuthMode.signIn;
  bool _obscurePassword = true;
  bool _obscureConfirmPassword = true;
  bool _isLoading = false;
  String? _errorMessage;

  @override
  void dispose() {
    _emailController.dispose();
    _passwordController.dispose();
    _confirmPasswordController.dispose();
    super.dispose();
  }

  void _setAuthMode(_AuthMode mode) {
    if (_authMode == mode || _isLoading) {
      return;
    }
    HapticFeedback.selectionClick();
    setState(() {
      _authMode = mode;
      _errorMessage = null;
    });
  }

  Future<void> _initializeCloudFamilyBestEffort() async {
    try {
      await FirestoreService.instance.ensureGlobalConfigForNewFamily();
    } catch (_) {
      // Best-effort; _AuthGate also reconciles defaults once signed in.
    }
    try {
      await FcmService.instance.syncFcmToken();
    } catch (_) {
      // Best-effort; HomeShell also syncs the FCM token after mount.
    }
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) {
      return;
    }

    setState(() {
      _isLoading = true;
      _errorMessage = null;
    });

    final email = _emailController.text.trim();
    final password = _passwordController.text;

    try {
      final UserCredential credential;
      final auth = FirebaseConfigService.instance.activeAuth;
      if (_authMode == _AuthMode.signUp) {
        credential = await auth
            .createUserWithEmailAndPassword(
              email: email,
              password: password,
            )
            .timeout(const Duration(seconds: 25));
      } else {
        credential = await auth
            .signInWithEmailAndPassword(
              email: email,
              password: password,
            )
            .timeout(const Duration(seconds: 25));
      }

      FirebaseConfigService.instance.syncCloudFamilyUid(credential.user?.uid);
      if (FirebaseConfigService.instance.isCloudSharedMode) {
        await _initializeCloudFamilyBestEffort();
      }
    } on FirebaseAuthException catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(e);
      });
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: _authMode == _AuthMode.signUp
              ? 'Tạo tài khoản thất bại. Vui lòng thử lại.'
              : 'Đăng nhập thất bại. Vui lòng thử lại.',
        );
      });
    } finally {
      if (mounted) {
        setState(() {
          _isLoading = false;
        });
      }
    }
  }

  Future<void> _showForgotPasswordDialog() async {
    final resetEmailController = TextEditingController(
      text: _emailController.text.trim(),
    );
    final dialogFormKey = GlobalKey<FormState>();

    final submittedEmail = await showDialog<String>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          title: const Text('Quên mật khẩu?'),
          content: Form(
            key: dialogFormKey,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                const Text(
                  'Nhập email tài khoản phụ huynh để nhận liên kết đặt lại mật khẩu mới.',
                ),
                const SizedBox(height: 12),
                TextFormField(
                  controller: resetEmailController,
                  keyboardType: TextInputType.emailAddress,
                  autofocus: true,
                  decoration: const InputDecoration(
                    labelText: 'Email phụ huynh',
                    prefixIcon: Icon(Icons.email_rounded),
                  ),
                  validator: (value) {
                    final text = value?.trim() ?? '';
                    if (text.isEmpty || !text.contains('@')) {
                      return 'Vui lòng nhập email hợp lệ';
                    }
                    return null;
                  },
                ),
              ],
            ),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(),
              child: const Text('Hủy'),
            ),
            FilledButton(
              onPressed: () {
                if (dialogFormKey.currentState?.validate() == true) {
                  Navigator.of(
                    dialogContext,
                  ).pop(resetEmailController.text.trim());
                }
              },
              child: const Text('Gửi email'),
            ),
          ],
        );
      },
    );

    resetEmailController.dispose();
    if (submittedEmail == null || submittedEmail.isEmpty || !mounted) {
      return;
    }

    setState(() {
      _isLoading = true;
      _errorMessage = null;
    });

    try {
      await FirebaseConfigService.instance.activeAuth
          .sendPasswordResetEmail(email: submittedEmail)
          .timeout(const Duration(seconds: 25));
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Đã gửi email đặt lại mật khẩu tới $submittedEmail. Hãy kiểm tra cả Hộp thư rác (Spam).',
          ),
        ),
      );
    } on FirebaseAuthException catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(e);
      });
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: 'Không thể gửi email đặt lại mật khẩu. Vui lòng thử lại.',
        );
      });
    } finally {
      if (mounted) {
        setState(() {
          _isLoading = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;
    final isSignUp = _authMode == _AuthMode.signUp;

    return Scaffold(
      body: Stack(
        children: [
          Positioned(
            top: 0,
            left: 0,
            right: 0,
            height: 260,
            child: IgnorePointer(
              child: DecoratedBox(
                decoration: BoxDecoration(
                  gradient: LinearGradient(
                    colors: <Color>[
                      const Color(0xFF4338CA).withValues(
                        alpha: appColors.isDark ? 0.30 : 0.14,
                      ),
                      const Color(0xFF2563EB).withValues(
                        alpha: appColors.isDark ? 0.12 : 0.06,
                      ),
                      Colors.transparent,
                    ],
                    begin: Alignment.topCenter,
                    end: Alignment.bottomCenter,
                  ),
                ),
              ),
            ),
          ),
          SafeArea(
            child: Center(
              child: SingleChildScrollView(
                padding: const EdgeInsets.all(24),
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxWidth: 420),
                  child: Container(
                    decoration: appColors.cardDecoration(),
                    child: Padding(
                      padding: const EdgeInsets.all(24),
                      child: Form(
                        key: _formKey,
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Center(
                              child: Container(
                                width: 68,
                                height: 68,
                                decoration: BoxDecoration(
                                  gradient: AppColors.heroGradient,
                                  borderRadius: BorderRadius.circular(22),
                                  boxShadow: <BoxShadow>[
                                    BoxShadow(
                                      color: const Color(0xFF4338CA).withValues(
                                        alpha: 0.28,
                                      ),
                                      blurRadius: 18,
                                      offset: const Offset(0, 8),
                                    ),
                                  ],
                                ),
                                child: const Icon(
                                  Icons.shield_rounded,
                                  size: 36,
                                  color: Colors.white,
                                ),
                              ),
                            ),
                        const SizedBox(height: 16),
                        Text(
                          'KidGuard Phụ Huynh',
                          textAlign: TextAlign.center,
                          style: textTheme.headlineSmall?.copyWith(
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          isSignUp
                              ? 'Tạo tài khoản gia đình mới để kết nối và bảo vệ máy tính của con'
                              : 'Đăng nhập để theo dõi và điều khiển máy tính của con',
                          textAlign: TextAlign.center,
                          style: textTheme.bodyMedium?.copyWith(
                            color: appColors.secondaryText,
                          ),
                        ),
                        const SizedBox(height: 12),
                        ValueListenableBuilder<String>(
                          valueListenable: FirebaseConfigService
                              .instance
                              .connectionModeNotifier,
                          builder: (context, mode, _) {
                            final isCloudShared =
                                mode == FirebaseConfigService.modeCloudShared;
                            final pillColor = isCloudShared
                                ? AppColors.emerald
                                : appColors.accent;
                            return Center(
                              child: Container(
                                padding: const EdgeInsets.symmetric(
                                  horizontal: 12,
                                  vertical: 6,
                                ),
                                decoration: BoxDecoration(
                                  color: pillColor.withValues(
                                    alpha: appColors.isDark ? 0.18 : 0.10,
                                  ),
                                  borderRadius: BorderRadius.circular(999),
                                  border: Border.all(
                                    color: pillColor.withValues(alpha: 0.35),
                                  ),
                                ),
                                child: Row(
                                  mainAxisSize: MainAxisSize.min,
                                  children: [
                                    Icon(
                                      isCloudShared
                                          ? Icons.cloud_done_rounded
                                          : Icons.verified_user_rounded,
                                      size: 15,
                                      color: pillColor,
                                    ),
                                    const SizedBox(width: 6),
                                    Flexible(
                                      child: Text(
                                        isCloudShared
                                            ? 'Cloud gia đình (0 file JSON)'
                                            : 'Tự chủ Firebase riêng',
                                        overflow: TextOverflow.ellipsis,
                                        style: textTheme.labelMedium?.copyWith(
                                          color: pillColor,
                                          fontWeight: FontWeight.w600,
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            );
                          },
                        ),
                        const SizedBox(height: 18),
                        SegmentedButton<_AuthMode>(
                          segments: const <ButtonSegment<_AuthMode>>[
                            ButtonSegment<_AuthMode>(
                              value: _AuthMode.signIn,
                              icon: Icon(Icons.login_rounded, size: 17),
                              label: Text('Đăng nhập'),
                            ),
                            ButtonSegment<_AuthMode>(
                              value: _AuthMode.signUp,
                              icon: Icon(Icons.person_add_rounded, size: 17),
                              label: Text('Tạo tài khoản mới'),
                            ),
                          ],
                          selected: <_AuthMode>{_authMode},
                          onSelectionChanged: (selection) {
                            if (selection.isNotEmpty) {
                              _setAuthMode(selection.first);
                            }
                          },
                        ),
                        const SizedBox(height: 18),
                        TextFormField(
                          controller: _emailController,
                          keyboardType: TextInputType.emailAddress,
                          textInputAction: TextInputAction.next,
                          autofillHints: const <String>[AutofillHints.email],
                          decoration: const InputDecoration(
                            labelText: 'Email phụ huynh',
                            prefixIcon: Icon(Icons.email_rounded),
                          ),
                          validator: (value) {
                            final text = value?.trim() ?? '';
                            if (text.isEmpty || !text.contains('@')) {
                              return 'Vui lòng nhập email hợp lệ';
                            }
                            return null;
                          },
                        ),
                        const SizedBox(height: 16),
                        TextFormField(
                          controller: _passwordController,
                          obscureText: _obscurePassword,
                          textInputAction: isSignUp
                              ? TextInputAction.next
                              : TextInputAction.done,
                          autofillHints: isSignUp
                              ? const <String>[AutofillHints.newPassword]
                              : const <String>[AutofillHints.password],
                          onFieldSubmitted: (_) =>
                              (!isSignUp && !_isLoading) ? _submit() : null,
                          decoration: InputDecoration(
                            labelText: 'Mật khẩu',
                            prefixIcon: const Icon(Icons.lock_rounded),
                            suffixIcon: IconButton(
                              tooltip: _obscurePassword
                                  ? 'Hiện mật khẩu'
                                  : 'Ẩn mật khẩu',
                              onPressed: () {
                                setState(() {
                                  _obscurePassword = !_obscurePassword;
                                });
                              },
                              icon: Icon(
                                _obscurePassword
                                    ? Icons.visibility_rounded
                                    : Icons.visibility_off_rounded,
                              ),
                            ),
                          ),
                          validator: (value) {
                            if (value == null || value.isEmpty) {
                              return 'Vui lòng nhập mật khẩu';
                            }
                            if (_authMode == _AuthMode.signUp &&
                                value.length < 6) {
                              return 'Mật khẩu phải có ít nhất 6 ký tự';
                            }
                            return null;
                          },
                        ),
                        AnimatedSize(
                          duration: const Duration(milliseconds: 220),
                          curve: Curves.easeOutCubic,
                          child: isSignUp
                              ? Padding(
                                  padding: const EdgeInsets.only(top: 16),
                                  child: TextFormField(
                                    controller: _confirmPasswordController,
                                    obscureText: _obscureConfirmPassword,
                                    textInputAction: TextInputAction.done,
                                    autofillHints: const <String>[
                                      AutofillHints.newPassword,
                                    ],
                                    onFieldSubmitted: (_) =>
                                        _isLoading ? null : _submit(),
                                    decoration: InputDecoration(
                                      labelText: 'Xác nhận mật khẩu',
                                      prefixIcon: const Icon(
                                        Icons.lock_outline_rounded,
                                      ),
                                      suffixIcon: IconButton(
                                        tooltip: _obscureConfirmPassword
                                            ? 'Hiện mật khẩu'
                                            : 'Ẩn mật khẩu',
                                        onPressed: () {
                                          setState(() {
                                            _obscureConfirmPassword =
                                                !_obscureConfirmPassword;
                                          });
                                        },
                                        icon: Icon(
                                          _obscureConfirmPassword
                                              ? Icons.visibility_rounded
                                              : Icons.visibility_off_rounded,
                                        ),
                                      ),
                                    ),
                                    validator: (value) {
                                      if (_authMode != _AuthMode.signUp) {
                                        return null;
                                      }
                                      if (value == null || value.isEmpty) {
                                        return 'Vui lòng nhập lại mật khẩu xác nhận';
                                      }
                                      if (value != _passwordController.text) {
                                        return 'Mật khẩu xác nhận không khớp';
                                      }
                                      return null;
                                    },
                                  ),
                                )
                              : Align(
                                  alignment: Alignment.centerRight,
                                  child: TextButton(
                                    onPressed: _isLoading
                                        ? null
                                        : _showForgotPasswordDialog,
                                    style: TextButton.styleFrom(
                                      padding: const EdgeInsets.symmetric(
                                        horizontal: 6,
                                        vertical: 4,
                                      ),
                                      visualDensity: VisualDensity.compact,
                                    ),
                                    child: const Text('Quên mật khẩu?'),
                                  ),
                                ),
                        ),
                        if (_errorMessage != null) ...[
                          const SizedBox(height: 14),
                          Container(
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: colorScheme.errorContainer,
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Text(
                              _errorMessage!,
                              style: TextStyle(
                                color: colorScheme.onErrorContainer,
                                fontWeight: FontWeight.w500,
                              ),
                            ),
                          ),
                        ],
                        const SizedBox(height: 20),
                        FilledButton(
                          onPressed: _isLoading ? null : _submit,
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(50),
                          ),
                          child: _isLoading
                              ? const SizedBox(
                                  width: 22,
                                  height: 22,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2.5,
                                  ),
                                )
                              : Text(
                                  isSignUp
                                      ? 'Tạo tài khoản'
                                      : 'Đăng nhập ngay',
                                  style: const TextStyle(
                                    fontSize: 16,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                        ),
                        const SizedBox(height: 14),
                        ValueListenableBuilder<String>(
                          valueListenable: FirebaseConfigService
                              .instance
                              .connectionModeNotifier,
                          builder: (context, mode, _) {
                            final projectId =
                                FirebaseConfigService.instance.activeProjectId ??
                                '';
                            if (mode ==
                                    FirebaseConfigService.modeCloudShared ||
                                projectId.isEmpty) {
                              return const SizedBox.shrink();
                            }
                            return Padding(
                              padding: const EdgeInsets.only(bottom: 4),
                              child: Text(
                                'Dự án Firebase: $projectId',
                                textAlign: TextAlign.center,
                                style: AppTheme.tabular(
                                  textTheme.bodySmall?.copyWith(
                                    color: appColors.secondaryText,
                                  ),
                                ),
                              ),
                            );
                          },
                        ),
                        if (!FirebaseConfigService.internalSelfHostedOnly)
                          TextButton.icon(
                            onPressed: _isLoading
                                ? null
                                : () async {
                                    await Navigator.of(context).push<bool>(
                                      MaterialPageRoute<bool>(
                                        builder: (_) =>
                                            const FirebaseSetupScreen(
                                              allowBack: true,
                                            ),
                                      ),
                                    );
                                    if (mounted) {
                                      setState(() {});
                                    }
                                  },
                            icon: const Icon(Icons.tune_rounded, size: 18),
                            label: const Text(
                              'Chế độ nâng cao: Dùng Firebase riêng (QR / JSON)',
                              textAlign: TextAlign.center,
                            ),
                          ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
        ),
          ),
        ],
      ),
    );
  }
}
