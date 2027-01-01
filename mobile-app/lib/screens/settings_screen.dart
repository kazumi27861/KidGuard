import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';
import 'package:share_plus/share_plus.dart';

import '../widgets/compact_settings_widgets.dart';
import '../models/global_config.dart';
import '../services/app_lock_service.dart';
import '../services/fcm_service.dart';
import '../services/firebase_config_service.dart';
import '../services/firestore_service.dart';
import '../services/parent_role_service.dart';
import '../services/theme_service.dart';
import '../services/totp_generator.dart';
import '../services/update_check_service.dart';
import '../theme/app_theme.dart';
import '../utils/firebase_error_formatter.dart';

/// Tab 4 — Time limit configuration, PC parent PIN update (SHA-256), and sign out.
class SettingsScreen extends StatefulWidget {
  const SettingsScreen({super.key});

  @override
  State<SettingsScreen> createState() => _SettingsScreenState();
}

class _SettingsScreenState extends State<SettingsScreen>
    with WidgetsBindingObserver {
  final _limitsFormKey = GlobalKey<FormState>();
  final _pinFormKey = GlobalKey<FormState>();

  final _maxMinutesController = TextEditingController();
  final _breakMinutesController = TextEditingController();
  final _weekdayDailyLimitController = TextEditingController();
  final _weekendDailyLimitController = TextEditingController();
  final _newPinController = TextEditingController();
  final _confirmPinController = TextEditingController();
  final _customRoleController = TextEditingController();

  bool _initializedLimits = false;
  bool _dailyQuotaEnabled = true;
  bool _isSavingLimits = false;
  bool _isUpdatingAntiBypass = false;
  bool _isCheckingUpdate = false;
  bool _isResyncingFcm = false;
  bool _isSavingPin = false;
  bool _isUpdatingAppLock = false;
  bool _isBackingUpOrRestoring = false;
  bool _isSigningOut = false;
  bool _isUpdatingOneTimeCode = false;
  bool _totpAutoInitAttempted = false;
  bool _obscurePin = true;
  String _activeSheet = 'account';
  Timer? _totpTickTimer;
  bool _isInForeground = true;
  Stream<GlobalConfig>? _configStream;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _customRoleController.text = ParentRoleService.instance.role;
    unawaited(TotpGenerator.loadCachedSecret());
    FcmService.instance.selectedTabIndex.addListener(_onSelectedTabChanged);
    FirebaseConfigService.instance.appGenerationNotifier.addListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.connectionModeNotifier.addListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.cloudFamilyUidNotifier.addListener(
      _rebindConfigStream,
    );
    _rebindConfigStream(notifyState: false);
    _syncTotpTimer();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    FcmService.instance.selectedTabIndex.removeListener(_onSelectedTabChanged);
    FirebaseConfigService.instance.appGenerationNotifier.removeListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.connectionModeNotifier.removeListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.cloudFamilyUidNotifier.removeListener(
      _rebindConfigStream,
    );
    _totpTickTimer?.cancel();
    _maxMinutesController.dispose();
    _breakMinutesController.dispose();
    _weekdayDailyLimitController.dispose();
    _weekendDailyLimitController.dispose();
    _newPinController.dispose();
    _confirmPinController.dispose();
    _customRoleController.dispose();
    super.dispose();
  }

  void _rebindConfigStream({bool notifyState = true}) {
    _configStream = FirestoreService.instance.watchGlobalConfig();
    if (notifyState && mounted) {
      setState(() {});
    }
  }

  void _onSelectedTabChanged() {
    _syncTotpTimer();
    if (FcmService.instance.selectedTabIndex.value == 2 &&
        _activeSheet == 'security' &&
        mounted) {
      setState(() {});
    }
  }

  void _syncTotpTimer() {
    final shouldRun =
        _isInForeground &&
        FcmService.instance.selectedTabIndex.value == 2 &&
        _activeSheet == 'security';
    if (!shouldRun) {
      _totpTickTimer?.cancel();
      _totpTickTimer = null;
      return;
    }
    if (_totpTickTimer != null) {
      return;
    }
    _totpTickTimer = Timer.periodic(const Duration(seconds: 5), (_) {
      if (mounted &&
          FcmService.instance.selectedTabIndex.value == 2 &&
          _activeSheet == 'security') {
        setState(() {});
      }
    });
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused ||
        state == AppLifecycleState.hidden ||
        state == AppLifecycleState.detached) {
      _isInForeground = false;
      _syncTotpTimer();
    } else if (state == AppLifecycleState.resumed) {
      _isInForeground = true;
      _syncTotpTimer();
      if (mounted &&
          FcmService.instance.selectedTabIndex.value == 2 &&
          _activeSheet == 'security') {
        setState(() {});
      }
    }
  }

  Future<void> _openRoleSelectionSheet(String currentRole) async {
    final presets = ParentRoleService.presetRoles;
    final currentKey = presets.contains(currentRole) ? currentRole : '__custom__';
    final picked = await showSettingsSelectionSheet<String>(
      context: context,
      title: 'Tên hiển thị',
      subtitle: 'Dùng cho thông báo và nhật ký trên thiết bị này',
      currentValue: currentKey,
      options: const [
        SettingsSelectionOption(value: 'Bố', label: 'Bố'),
        SettingsSelectionOption(value: 'Mẹ', label: 'Mẹ'),
        SettingsSelectionOption(value: 'Ông', label: 'Ông'),
        SettingsSelectionOption(value: 'Bà', label: 'Bà'),
        SettingsSelectionOption(value: '__custom__', label: 'Tùy chỉnh...'),
      ],
    );
    if (picked == null || !mounted) return;
    if (picked != '__custom__') {
      await _saveParentRole(picked);
      return;
    }

    _customRoleController.text = currentRole;
    final custom = await showDialog<String>(
      context: context,
      builder: (ctx) {
        return AlertDialog(
          title: const Text('Tên hiển thị tùy chỉnh'),
          content: TextField(
            controller: _customRoleController,
            autofocus: true,
            maxLength: 32,
            decoration: const InputDecoration(hintText: 'VD: Ông nội, Cô giáo...'),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(),
              child: const Text('Hủy'),
            ),
            FilledButton(
              onPressed: () {
                final val = _customRoleController.text.trim();
                if (val.isNotEmpty) Navigator.of(ctx).pop(val);
              },
              child: const Text('Lưu'),
            ),
          ],
        );
      },
    );
    if (custom != null && custom.trim().isNotEmpty && mounted) {
      await _saveParentRole(custom.trim());
    }
  }

  Future<void> _openThemeSelectionSheet(ThemeMode currentMode) async {
    final picked = await showSettingsSelectionSheet<ThemeMode>(
      context: context,
      title: 'Giao diện',
      currentValue: currentMode,
      options: const [
        SettingsSelectionOption(value: ThemeMode.light, label: 'Sáng'),
        SettingsSelectionOption(value: ThemeMode.dark, label: 'Tối'),
        SettingsSelectionOption(value: ThemeMode.system, label: 'Theo hệ thống'),
      ],
    );
    if (picked != null && mounted) {
      await ThemeService.instance.setThemeMode(picked);
    }
  }

  Future<void> _confirmAndSignOut() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Đăng xuất tài khoản?'),
        content: const Text(
          'Thiết bị này sẽ ngừng nhận thông báo đẩy cho tới khi bạn đăng nhập lại.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Đăng xuất'),
          ),
        ],
      ),
    );
    if (confirmed == true && mounted) {
      await _signOut();
    }
  }

  Future<void> _saveParentRole(String role) async {
    final trimmed = role.trim();
    if (trimmed.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Vui lòng nhập tên vai trò hợp lệ.')),
      );
      return;
    }
    HapticFeedback.lightImpact();
    await ParentRoleService.instance.setRole(trimmed);
    _customRoleController.text = ParentRoleService.instance.role;
    if (!mounted) {
      return;
    }
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          'Đã lưu vai trò thiết bị: "${ParentRoleService.instance.role}".',
        ),
      ),
    );
  }

  Future<void> _saveLimits() async {
    if (!_limitsFormKey.currentState!.validate()) {
      return;
    }

    final maxMinutes = int.parse(_maxMinutesController.text.trim());
    final breakMinutes = int.parse(_breakMinutesController.text.trim());
    final weekdayDailyMinutes =
        int.tryParse(_weekdayDailyLimitController.text.trim()) ?? 60;
    final weekendDailyMinutes =
        int.tryParse(_weekendDailyLimitController.text.trim()) ?? 120;

    setState(() {
      _isSavingLimits = true;
    });

    try {
      await FirestoreService.instance.updateTimeLimits(
        maxContinuousMinutes: maxMinutes,
        resetBreakMinutes: breakMinutes,
        dailyQuotaEnabled: _dailyQuotaEnabled,
        weekdayDailyLimitMinutes: weekdayDailyMinutes,
        weekendDailyLimitMinutes: weekendDailyMinutes,
        weekdayDailyQuotaMinutes: weekdayDailyMinutes,
        weekendDailyQuotaMinutes: weekendDailyMinutes,
      );
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Đã lưu cài đặt thời gian.')),
      );
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Lưu thất bại: ${FirebaseErrorFormatter.format(e)}'),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSavingLimits = false;
        });
      }
    }
  }

  Future<void> _toggleProtectionSetting({
    bool? enforceSafeSearch,
    bool? enforceYoutubeRestrictedMode,
    bool? blockIncognito,
    bool? blockVpnAndProxy,
    bool? eyeCareEnabled,
    bool? blockExtraBrowsers,
    bool? blockUntrustedDownloadsExe,
    bool? autoUpdatePc,
    bool? experimentalAuditOnlyMode,
    bool? experimentalAgreementMode,
  }) async {
    if (_isUpdatingAntiBypass) {
      return;
    }

    setState(() {
      _isUpdatingAntiBypass = true;
    });

    try {
      await FirestoreService.instance.updateGlobalProtectionSettings(
        enforceSafeSearch: enforceSafeSearch,
        enforceYoutubeRestrictedMode: enforceYoutubeRestrictedMode,
        blockIncognito: blockIncognito,
        blockVpnAndProxy: blockVpnAndProxy,
        eyeCareEnabled: eyeCareEnabled,
        blockExtraBrowsers: blockExtraBrowsers,
        blockUntrustedDownloadsExe: blockUntrustedDownloadsExe,
        autoUpdatePc: autoUpdatePc,
        experimentalAuditOnlyMode: experimentalAuditOnlyMode,
        experimentalAgreementMode: experimentalAgreementMode,
      );
      if (!mounted) {
        return;
      }
      String label;
      if (enforceSafeSearch != null) {
        label = enforceSafeSearch
            ? 'Đã bật ép tìm kiếm an toàn (SafeSearch — Google/Bing/DuckDuckGo).'
            : 'Đã tắt ép tìm kiếm an toàn (SafeSearch).';
      } else if (enforceYoutubeRestrictedMode != null) {
        label = enforceYoutubeRestrictedMode
            ? 'Đã bật ép YouTube Restricted Mode (Ẩn video 18+) trên PC.'
            : 'Đã tắt ép YouTube Restricted Mode trên PC.';
      } else if (blockIncognito != null) {
        label = blockIncognito
            ? 'Đã bật chặn chế độ Ẩn danh (Incognito/InPrivate) trên PC.'
            : 'Đã tắt chặn chế độ Ẩn danh trên PC.';
      } else if (blockVpnAndProxy != null) {
        label = blockVpnAndProxy
            ? 'Đã bật chặn phần mềm VPN & Proxy vượt rào trên PC.'
            : 'Đã tắt chặn phần mềm VPN & Proxy trên PC.';
      } else if (blockExtraBrowsers != null) {
        label = blockExtraBrowsers
            ? 'Đã bật chặn trình duyệt VPN (Opera / Opera GX) trên PC.'
            : 'Đã tắt chặn trình duyệt VPN (Opera / Opera GX).';
      } else if (blockUntrustedDownloadsExe != null) {
        label = blockUntrustedDownloadsExe
            ? 'Đã bật chặn file .exe/.msi lạ từ Downloads & USB trên PC.'
            : 'Đã tắt chặn file .exe/.msi lạ từ Downloads & USB.';
      } else if (autoUpdatePc != null) {
        label = autoUpdatePc
            ? 'Đã bật tự động cập nhật KidGuard PC âm thầm (kiểm tra SHA256).'
            : 'Đã tắt tự động cập nhật KidGuard PC âm thầm.';
      } else if (experimentalAuditOnlyMode != null) {
        label = experimentalAuditOnlyMode
            ? 'Đã bật Chế độ đồng hành mềm (chỉ ghi log & cảnh báo).'
            : 'Đã tắt Chế độ đồng hành mềm.';
      } else if (experimentalAgreementMode != null) {
        label = experimentalAgreementMode
            ? 'Đã bật Agreement Mode (Thỏa thuận với con).'
            : 'Đã tắt Agreement Mode.';
      } else {
        label = eyeCareEnabled == true
            ? 'Đã bật nhắc nghỉ mắt 20-20-20 khi dùng máy.'
            : 'Đã tắt nhắc nghỉ mắt 20-20-20.';
      }
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(label)));
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Cập nhật thất bại: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isUpdatingAntiBypass = false;
        });
      }
    }
  }

  Future<void> _exportBackupJson() async {
    if (_isBackingUpOrRestoring) {
      return;
    }

    setState(() {
      _isBackingUpOrRestoring = true;
    });

    String? formattedJson;
    try {
      final payload = await FirestoreService.instance.exportBackupConfigJson();
      formattedJson = const JsonEncoder.withIndent('  ').convert(payload);
      final now = DateTime.now();
      final dateStamp =
          '${now.year.toString().padLeft(4, '0')}'
          '${now.month.toString().padLeft(2, '0')}'
          '${now.day.toString().padLeft(2, '0')}';
      final tempFile = File(
        '${Directory.systemTemp.path}${Platform.pathSeparator}'
        'kidguard_backup_$dateStamp.json',
      );
      await tempFile.writeAsString(formattedJson, flush: true);

      final shareResult = await SharePlus.instance.share(
        ShareParams(
          files: <XFile>[XFile(tempFile.path)],
          text: 'Sao lưu cấu hình KidGuard v${UpdateCheckService.currentVersion}',
        ),
      );

      if (!mounted) {
        return;
      }
      if (shareResult.status == ShareResultStatus.unavailable) {
        await Clipboard.setData(ClipboardData(text: formattedJson));
        if (!mounted) {
          return;
        }
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text(
              'Không mở được hộp thoại chia sẻ; đã sao chép JSON sao lưu vào bộ nhớ tạm.',
            ),
          ),
        );
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text('Đã xuất tệp sao lưu kidguard_backup_$dateStamp.json.'),
          ),
        );
      }
    } catch (e) {
      if (formattedJson != null) {
        await Clipboard.setData(ClipboardData(text: formattedJson));
        if (!mounted) {
          return;
        }
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text(
              'Không thể chia sẻ tệp; đã sao chép nội dung JSON sao lưu vào bộ nhớ tạm.',
            ),
          ),
        );
      } else {
        if (!mounted) {
          return;
        }
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              'Xuất cấu hình thất bại: ${FirebaseErrorFormatter.format(e)}',
            ),
          ),
        );
      }
    } finally {
      if (mounted) {
        setState(() {
          _isBackingUpOrRestoring = false;
        });
      }
    }
  }

  Future<void> _restoreBackupFromFile() async {
    if (_isBackingUpOrRestoring) {
      return;
    }

    setState(() {
      _isBackingUpOrRestoring = true;
    });

    try {
      final picked = await FilePicker.pickFile(type: FileType.any);
      if (picked == null) {
        return;
      }

      var bytes = await picked.readAsBytes();
      if (bytes.isEmpty && picked.path != null) {
        bytes = await File(picked.path!).readAsBytes();
      }
      if (bytes.isEmpty) {
        throw const FormatException(
          'Tệp đã chọn trống hoặc không thể đọc nội dung.',
        );
      }

      final rawJson = utf8.decode(bytes, allowMalformed: false);
      await _validateConfirmAndImportBackup(rawJson);
    } on FormatException catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(e.message)));
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Khôi phục thất bại: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isBackingUpOrRestoring = false;
        });
      }
    }
  }

  Future<void> _restoreBackupFromPasteDialog() async {
    if (_isBackingUpOrRestoring) {
      return;
    }

    final pastedText = await showDialog<String>(
      context: context,
      builder: (_) => const _PasteBackupJsonDialog(),
    );

    if (pastedText == null || pastedText.isEmpty || !mounted) {
      return;
    }

    setState(() {
      _isBackingUpOrRestoring = true;
    });

    try {
      await _validateConfirmAndImportBackup(pastedText);
    } on FormatException catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(e.message)));
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Khôi phục thất bại: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isBackingUpOrRestoring = false;
        });
      }
    }
  }

  Future<void> _validateConfirmAndImportBackup(String rawJson) async {
    final Object? decodedRaw;
    try {
      decodedRaw = jsonDecode(rawJson);
    } on FormatException {
      throw const FormatException(
        'Nội dung không phải định dạng JSON hợp lệ.',
      );
    }

    if (decodedRaw is! Map) {
      throw const FormatException(
        'Tệp sao lưu JSON phải là một đối tượng cấu hình hợp lệ.',
      );
    }

    final decoded = Map<String, dynamic>.from(decodedRaw);
    final schemaVersion = decoded['schemaVersion'];
    final globalConfig = decoded['globalConfig'];
    if (schemaVersion is! String ||
        schemaVersion.trim().isEmpty ||
        globalConfig is! Map) {
      throw const FormatException(
        'JSON sao lưu thiếu trường schemaVersion hoặc globalConfig hợp lệ.',
      );
    }

    if (!mounted) {
      return;
    }

    final deviceCount = decoded['devices'] is Map
        ? (decoded['devices'] as Map).length
        : 0;
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogCtx) => AlertDialog(
        icon: Icon(
          Icons.restore_page_rounded,
          color: Theme.of(dialogCtx).colorScheme.primary,
          size: 32,
        ),
        title: const Text('Xác nhận khôi phục cấu hình'),
        content: Text(
          'Khôi phục quy tắc bảo vệ từ bản sao lưu (schema v$schemaVersion'
          '${deviceCount > 0 ? ', $deviceCount thiết bị' : ''})?\n\n'
          'Mã PIN phụ huynh và token thông báo hiện tại sẽ được giữ nguyên.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogCtx).pop(false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(dialogCtx).pop(true),
            child: const Text('Khôi phục'),
          ),
        ],
      ),
    );

    if (confirmed != true) {
      return;
    }

    final restoredDevices = await FirestoreService.instance
        .importBackupConfigJson(decoded);
    if (!mounted) {
      return;
    }
    HapticFeedback.mediumImpact();
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          'Đã khôi phục cấu hình thành công (cập nhật $restoredDevices thiết bị).',
        ),
      ),
    );
  }

  Future<void> _resyncFcmToken() async {
    if (_isResyncingFcm) {
      return;
    }
    setState(() {
      _isResyncingFcm = true;
    });
    try {
      final ok = await FcmService.instance.syncFcmToken();
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            ok
                ? 'Đã đồng bộ thông báo đẩy thành công!'
                : FcmService.instance.lastSyncStatus,
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isResyncingFcm = false;
        });
      }
    }
  }

  Future<void> _checkForUpdates() async {
    if (_isCheckingUpdate) {
      return;
    }

    setState(() {
      _isCheckingUpdate = true;
    });

    try {
      final result = await UpdateCheckService.checkForUpdate();
      if (!mounted) {
        return;
      }

      if (result.hasUpdate) {
        await showDialog<void>(
          context: context,
          barrierDismissible: false,
          builder: (_) => _UpdateAvailableDialog(result: result),
        );
      } else {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(result.message)));
      }
    } finally {
      if (mounted) {
        setState(() {
          _isCheckingUpdate = false;
        });
      }
    }
  }

  Future<void> _saveNewPin() async {
    if (!_pinFormKey.currentState!.validate()) {
      return;
    }

    setState(() {
      _isSavingPin = true;
    });

    try {
      final newPin = _newPinController.text.trim();
      final validationError = AppLockService.validateNewParentPin(newPin);
      if (validationError != null) {
        setState(() {
          _isSavingPin = false;
        });
        if (!mounted) {
          return;
        }
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(validationError)),
        );
        return;
      }
      await FirestoreService.instance.updateParentPin(newPin);
      await AppLockService.instance.cacheParentPinHash(
        AppLockService.hashPin(newPin),
      );
      _newPinController.clear();
      _confirmPinController.clear();
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Đã cập nhật mã PIN phụ huynh trên PC.')),
      );
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Đổi mã PIN thất bại: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isSavingPin = false;
        });
      }
    }
  }

  Future<void> _switchFirebaseProject() async {
    final configService = FirebaseConfigService.instance;
    final currentProject = configService.activeProjectId ?? 'chưa rõ';
    final modeSummary = configService.isCloudSharedMode
        ? 'Cloud miễn phí (0 file JSON)'
        : 'Tự chủ Firebase riêng ($currentProject)';
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Chuyển chế độ Cloud / Tự chủ'),
        content: Text(
          'Hiện đang dùng chế độ: $modeSummary.\n\n'
          'Bạn có muốn đăng xuất và mở màn hình chọn Cloud miễn phí hoặc Tự chủ Firebase riêng (QR / google-services.json) không?',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Chuyển chế độ'),
          ),
        ],
      ),
    );

    if (confirmed != true) {
      return;
    }

    setState(() {
      _isSigningOut = true;
    });

    try {
      await FcmService.instance.unregisterCurrentToken();
      await TotpGenerator.clearCachedSecret();
      await FirebaseConfigService.instance.activeAuth.signOut();
      await FirebaseConfigService.instance.clearRuntimeConfig();
    } finally {
      if (mounted) {
        setState(() {
          _isSigningOut = false;
        });
      }
    }
  }

  Future<void> _signOut() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Đăng xuất'),
        content: const Text('Bạn có chắc muốn đăng xuất khỏi KidGuard?'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Đăng xuất'),
          ),
        ],
      ),
    );

    if (confirmed != true) {
      return;
    }

    setState(() {
      _isSigningOut = true;
    });

    try {
      await FcmService.instance.unregisterCurrentToken();
      await TotpGenerator.clearCachedSecret();
      await FirebaseConfigService.instance.activeAuth.signOut();
    } finally {
      if (mounted) {
        setState(() {
          _isSigningOut = false;
        });
      }
    }
  }

  Future<void> _toggleRequireOneTimeCodeOnPc(bool enabled) async {
    if (_isUpdatingOneTimeCode) {
      return;
    }
    setState(() {
      _isUpdatingOneTimeCode = true;
    });
    try {
      await FirestoreService.instance.updateRequireOneTimeCodeOnPc(enabled);
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            enabled
                ? 'Đã bật chỉ dùng Mã truy cập 1 lần trên PC (tắt PIN tĩnh).'
                : 'Đã cho phép dùng lại cả PIN tĩnh và Mã truy cập 1 lần trên PC.',
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              'Cập nhật thất bại: ${FirebaseErrorFormatter.format(e)}',
            ),
          ),
        );
      }
    } finally {
      if (mounted) {
        setState(() {
          _isUpdatingOneTimeCode = false;
        });
      }
    }
  }

  Future<void> _initializeTotpSecret() async {
    if (_isUpdatingOneTimeCode) {
      return;
    }
    setState(() {
      _isUpdatingOneTimeCode = true;
    });
    try {
      await FirestoreService.instance.ensureTotpSecretIfMissing();
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Đã khởi tạo và đồng bộ khóa Mã truy cập 1 lần.'),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              'Không thể khởi tạo mã 1 lần: ${FirebaseErrorFormatter.format(e)}',
            ),
          ),
        );
      }
    } finally {
      if (mounted) {
        setState(() {
          _isUpdatingOneTimeCode = false;
        });
      }
    }
  }

  Future<void> _toggleAppLock(bool enabled) async {
    if (_isUpdatingAppLock) {
      return;
    }

    setState(() {
      _isUpdatingAppLock = true;
    });

    try {
      await AppLockService.instance.setEnabled(enabled);
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            enabled
                ? 'Đã bật khóa ứng dụng bằng vân tay / mã PIN.'
                : 'Đã tắt khóa ứng dụng.',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _isUpdatingAppLock = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;
    final currentUser = FirebaseConfigService.instance.activeAuth.currentUser;
    final userEmail = currentUser?.email ?? 'Phụ huynh';
    final displayName = currentUser?.displayName?.trim().isNotEmpty == true
        ? currentUser!.displayName!.trim()
        : 'Tài khoản phụ huynh';
    final photoUrl = currentUser?.photoURL;
    final avatarInitial = (displayName.isNotEmpty ? displayName : userEmail)
        .characters
        .first
        .toUpperCase();

    return StreamBuilder<GlobalConfig>(
      stream: _configStream,
      builder: (context, snapshot) {
        final config = snapshot.data;
        if (config != null) {
          if (!_initializedLimits) {
            _maxMinutesController.text = config.maxContinuousMinutes.toString();
            _breakMinutesController.text = config.resetBreakMinutes.toString();
            _dailyQuotaEnabled = config.dailyQuotaEnabled;
            _weekdayDailyLimitController.text =
                config.weekdayDailyQuotaMinutes.toString();
            _weekendDailyLimitController.text =
                config.weekendDailyQuotaMinutes.toString();
            _initializedLimits = true;
          }
          if (config.parentPinHash.isNotEmpty) {
            AppLockService.instance.cacheParentPinHash(config.parentPinHash);
          }
          if ((config.parentTotpSecret == null ||
                  config.parentTotpSecret!.isEmpty) &&
              !_totpAutoInitAttempted) {
            _totpAutoInitAttempted = true;
            unawaited(
              FirestoreService.instance.ensureTotpSecretIfMissing().catchError(
                (_) => '',
              ),
            );
          }
        }
        final activeConfig = config ?? GlobalConfig.defaults();

        return ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 108),
          children: [
            AdaptiveFourTabBar(
              items: const <AdaptiveTabItem>[
                AdaptiveTabItem(
                  key: 'account',
                  label: 'Tài khoản',
                  icon: Icons.person_outline_rounded,
                ),
                AdaptiveTabItem(
                  key: 'security',
                  label: 'Bảo mật',
                  icon: Icons.shield_outlined,
                ),
                AdaptiveTabItem(
                  key: 'limits',
                  label: 'Dữ liệu',
                  icon: Icons.storage_outlined,
                ),
                AdaptiveTabItem(
                  key: 'system',
                  label: 'Hệ thống',
                  icon: Icons.tune_rounded,
                ),
              ],
              selectedKey: _activeSheet,
              onSelected: (key) {
                HapticFeedback.selectionClick();
                setState(() {
                  _activeSheet = key;
                });
                _syncTotpTimer();
              },
            ),
            const SizedBox(height: 14),

            if (_activeSheet == 'account') ...[
              SettingsGroup(
                children: [
                  SettingsRow(
                    icon: Icons.mail_outline_rounded,
                    title: 'Tài khoản',
                    subtitle: userEmail,
                    showChevron: false,
                  ),
                  ValueListenableBuilder<String>(
                    valueListenable: ParentRoleService.instance.roleNotifier,
                    builder: (context, currentRole, _) {
                      return SettingsRow(
                        icon: Icons.badge_outlined,
                        title: 'Tên hiển thị',
                        value: currentRole,
                        onTap: () => _openRoleSelectionSheet(currentRole),
                      );
                    },
                  ),
                  ValueListenableBuilder<ThemeMode>(
                    valueListenable: ThemeService.instance.themeModeNotifier,
                    builder: (context, mode, _) {
                      final label = switch (mode) {
                        ThemeMode.light => 'Sáng',
                        ThemeMode.dark => 'Tối',
                        ThemeMode.system => 'Theo hệ thống',
                      };
                      final icon = switch (mode) {
                        ThemeMode.light => Icons.light_mode_outlined,
                        ThemeMode.dark => Icons.dark_mode_outlined,
                        ThemeMode.system => Icons.brightness_auto_outlined,
                      };
                      return SettingsRow(
                        icon: icon,
                        title: 'Giao diện',
                        value: label,
                        onTap: () => _openThemeSelectionSheet(mode),
                      );
                    },
                  ),
                ],
              ),
              SettingsGroup(
                children: [
                  SettingsRow(
                    icon: Icons.logout_rounded,
                    iconColor: AppColors.coral,
                    title: 'Đăng xuất',
                    titleColor: AppColors.coral,
                    onTap: _isSigningOut ? null : _confirmAndSignOut,
                  ),
                ],
              ),
            ],
            if (false) ...[
            // Khối 1: Tài khoản phụ huynh (Google Avatar + Đăng xuất)
            Container(
              decoration: appColors.cardDecoration(),
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      CircleAvatar(
                        radius: 26,
                        backgroundColor: appColors.accent.withValues(alpha: 0.14),
                        backgroundImage:
                            (photoUrl != null && photoUrl.trim().isNotEmpty)
                            ? NetworkImage(photoUrl)
                            : null,
                        child: (photoUrl == null || photoUrl.trim().isEmpty)
                            ? Text(
                                avatarInitial,
                                style: TextStyle(
                                  fontSize: 20,
                                  fontWeight: FontWeight.bold,
                                  color: appColors.accent,
                                ),
                              )
                            : null,
                      ),
                      const SizedBox(width: 14),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              displayName,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: textTheme.titleMedium?.copyWith(
                                fontWeight: FontWeight.bold,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              userEmail,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: textTheme.bodySmall?.copyWith(
                                color: appColors.secondaryText,
                              ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 14),
                  OutlinedButton.icon(
                    onPressed: _isSigningOut
                        ? null
                        : () {
                            HapticFeedback.mediumImpact();
                            _signOut();
                          },
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size.fromHeight(46),
                      foregroundColor: AppColors.coral,
                      side: BorderSide(
                        color: AppColors.coral.withValues(alpha: 0.6),
                      ),
                    ),
                    icon: const Icon(Icons.logout_rounded),
                    label: Text(
                      _isSigningOut ? 'Đang đăng xuất...' : 'Đăng xuất',
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),

            // Khối 1.5: Vai trò thiết bị này (Bố / Mẹ / Phụ huynh / Tùy chỉnh)
            Container(
              decoration: appColors.cardDecoration(),
              padding: const EdgeInsets.all(16),
              child: ValueListenableBuilder<String>(
                valueListenable: ParentRoleService.instance.roleNotifier,
                builder: (context, currentRole, _) {
                  return Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          Icon(
                            Icons.badge_rounded,
                            color: appColors.accent,
                            size: 20,
                          ),
                          const SizedBox(width: 8),
                          Text(
                            'Vai trò thiết bị này',
                            style: textTheme.titleMedium?.copyWith(
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 4),
                      Text(
                        'Hiển thị tên người thao tác (ví dụ: "$currentRole vừa cho thêm 15 phút") khi gửi lệnh tới PC.',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                      const SizedBox(height: 12),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: ParentRoleService.presetRoles
                            .map((preset) {
                              return ChoiceChip(
                                label: Text(preset),
                                selected: currentRole == preset,
                                onSelected: (_) => _saveParentRole(preset),
                              );
                            })
                            .toList(growable: false),
                      ),
                      const SizedBox(height: 12),
                      Row(
                        children: [
                          Expanded(
                            child: TextField(
                              controller: _customRoleController,
                              decoration: const InputDecoration(
                                labelText: 'Tên vai trò tùy chỉnh',
                                hintText: 'Ví dụ: Ông nội, Bà ngoại, Anh hai...',
                              ),
                              onSubmitted: _saveParentRole,
                            ),
                          ),
                          const SizedBox(width: 10),
                          FilledButton(
                            onPressed: () =>
                                _saveParentRole(_customRoleController.text),
                            style: FilledButton.styleFrom(
                              minimumSize: const Size(76, 50),
                            ),
                            child: const Text('Lưu'),
                          ),
                        ],
                      ),
                    ],
                  );
                },
              ),
            ),
            const SizedBox(height: 14),

            // Khối 2: Giao diện Sáng / Tối / Hệ thống
            _SettingsAccordionCard(
              icon: Icons.palette_rounded,
              title: 'Giao diện hiển thị',
              subtitle: 'Sáng / Tối / Theo hệ thống',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Icon(
                        Icons.palette_rounded,
                        color: appColors.accent,
                        size: 20,
                      ),
                      const SizedBox(width: 8),
                      Text(
                        'Giao diện hiển thị',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  ValueListenableBuilder<ThemeMode>(
                    valueListenable: ThemeService.instance.themeModeNotifier,
                    builder: (context, currentMode, _) {
                      return SizedBox(
                        width: double.infinity,
                        child: SegmentedButton<ThemeMode>(
                          segments: const <ButtonSegment<ThemeMode>>[
                            ButtonSegment<ThemeMode>(
                              value: ThemeMode.light,
                              icon: Icon(Icons.light_mode_rounded, size: 18),
                              label: Text('Sáng'),
                            ),
                            ButtonSegment<ThemeMode>(
                              value: ThemeMode.dark,
                              icon: Icon(Icons.dark_mode_rounded, size: 18),
                              label: Text('Tối'),
                            ),
                            ButtonSegment<ThemeMode>(
                              value: ThemeMode.system,
                              icon: Icon(Icons.brightness_auto_rounded, size: 18),
                              label: Text('Hệ thống'),
                            ),
                          ],
                          selected: <ThemeMode>{currentMode},
                          onSelectionChanged: (selection) {
                            if (selection.isEmpty) {
                              return;
                            }
                            HapticFeedback.lightImpact();
                            ThemeService.instance.setThemeMode(selection.first);
                          },
                        ),
                      );
                    },
                  ),
                ],
              ),
            ),
            ),
            ],

            if (_activeSheet == 'security') ...[
            // Khối 3: Mã truy cập 1 lần (Chống nhìn trộm PIN)
            _SettingsAccordionCard(
              icon: Icons.pin_rounded,
              title: 'Mã truy cập 1 lần (Chống nhìn trộm PIN)',
              subtitle: 'Mã 6 số TOTP ngoại tuyến đổi mỗi 15 phút',
              child: ValueListenableBuilder<String?>(
              valueListenable: TotpGenerator.cachedSecretNotifier,
              builder: (context, cachedSecret, _) {
                final effectiveSecret =
                    (activeConfig.parentTotpSecret != null &&
                        activeConfig.parentTotpSecret!.isNotEmpty)
                    ? activeConfig.parentTotpSecret!
                    : cachedSecret;
                final utcNow = DateTime.now().toUtc();
                final remainingSec = TotpGenerator.remainingSecondsInStep(
                  utcNow,
                );
                final mins = (remainingSec ~/ 60).toString().padLeft(2, '0');
                final secs = (remainingSec % 60).toString().padLeft(2, '0');
                final progress =
                    (remainingSec / TotpGenerator.defaultStepSeconds).clamp(
                      0.0,
                      1.0,
                    );
                String? rawCode;
                if (effectiveSecret != null && effectiveSecret.isNotEmpty) {
                  try {
                    rawCode = TotpGenerator.generateCode(
                      effectiveSecret,
                      utcNow,
                    );
                  } catch (_) {
                    rawCode = null;
                  }
                }
                final displayCode = rawCode != null
                    ? TotpGenerator.formatDisplayCode(rawCode)
                    : '--- ---';

                return Container(
                  decoration: appColors.cardDecoration(),
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          Icon(
                            Icons.vpn_key_rounded,
                            color: appColors.accent,
                            size: 20,
                          ),
                          const SizedBox(width: 8),
                          Expanded(
                            child: Text(
                              'Mã truy cập 1 lần (Chống nhìn trộm PIN)',
                              style: textTheme.titleMedium?.copyWith(
                                fontWeight: FontWeight.bold,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 4),
                      Text(
                        'Mã 6 số tự đổi mỗi 15 phút (hoạt động ngay cả khi điện thoại offline). Dùng để mở khóa/thoát KidGuard trên PC mà không sợ con nhìn trộm PIN.',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                      const SizedBox(height: 12),
                      Container(
                        width: double.infinity,
                        padding: const EdgeInsets.all(16),
                        decoration: BoxDecoration(
                          color: appColors.subtleSurface,
                          borderRadius: BorderRadius.circular(16),
                          border: Border.all(
                            color: appColors.accent.withValues(alpha: 0.35),
                          ),
                        ),
                        child: Column(
                          children: [
                            Row(
                              mainAxisAlignment: MainAxisAlignment.center,
                              children: [
                                SelectableText(
                                  displayCode,
                                  style: AppTheme.tabular(
                                    textTheme.headlineMedium?.copyWith(
                                      fontWeight: FontWeight.w800,
                                      letterSpacing: 3,
                                      color: appColors.accent,
                                    ),
                                  ),
                                ),
                                if (rawCode != null) ...[
                                  const SizedBox(width: 8),
                                  IconButton(
                                    tooltip: 'Sao chép mã',
                                    icon: Icon(
                                      Icons.copy_rounded,
                                      color: appColors.accent,
                                    ),
                                    onPressed: () async {
                                      await Clipboard.setData(
                                        ClipboardData(text: rawCode!),
                                      );
                                      if (!context.mounted) {
                                        return;
                                      }
                                      HapticFeedback.lightImpact();
                                      ScaffoldMessenger.of(context).showSnackBar(
                                        SnackBar(
                                          content: Text(
                                            'Đã sao chép mã $displayCode',
                                          ),
                                        ),
                                      );
                                    },
                                  ),
                                ],
                              ],
                            ),
                            const SizedBox(height: 10),
                            ClipRRect(
                              borderRadius: BorderRadius.circular(999),
                              child: LinearProgressIndicator(
                                value: progress,
                                minHeight: 6,
                                backgroundColor: appColors.cardBorder,
                              ),
                            ),
                            const SizedBox(height: 8),
                            Row(
                              mainAxisAlignment: MainAxisAlignment.spaceBetween,
                              children: [
                                Text(
                                  rawCode != null
                                      ? 'Sẵn sàng offline'
                                      : 'Chưa đồng bộ khóa bí mật',
                                  style: textTheme.labelSmall?.copyWith(
                                    color: rawCode != null
                                        ? AppColors.emerald
                                        : appColors.secondaryText,
                                    fontWeight: FontWeight.w700,
                                  ),
                                ),
                                Text(
                                  'Đổi mã sau $mins:$secs',
                                  style: AppTheme.tabular(
                                    textTheme.labelSmall?.copyWith(
                                      color: appColors.secondaryText,
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                ),
                              ],
                            ),
                            if (rawCode == null) ...[
                              const SizedBox(height: 10),
                              FilledButton.tonalIcon(
                                onPressed: _isUpdatingOneTimeCode
                                    ? null
                                    : _initializeTotpSecret,
                                icon: const Icon(Icons.sync_rounded, size: 18),
                                label: const Text('Khởi tạo mã truy cập 1 lần'),
                              ),
                            ],
                          ],
                        ),
                      ),
                      const SizedBox(height: 8),
                      SwitchListTile(
                        contentPadding: EdgeInsets.zero,
                        secondary: Icon(
                          Icons.phonelink_lock_rounded,
                          color: colorScheme.primary,
                        ),
                        title: const Text(
                          'Chỉ dùng mã 1 lần trên PC (Tắt PIN tĩnh)',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                        subtitle: const Text(
                          'Khi bật, PC chỉ chấp nhận mã 6 số thay đổi mỗi 15 phút và từ chối PIN cố định.',
                        ),
                        value: activeConfig.requireOneTimeCodeOnPc,
                        onChanged: _isUpdatingOneTimeCode
                            ? null
                            : (val) {
                                HapticFeedback.lightImpact();
                                _toggleRequireOneTimeCodeOnPc(val);
                              },
                      ),
                    ],
                  ),
                );
              },
            ),
            ),
            const SizedBox(height: 14),

            // Khối 3.5: Bảo mật Vân tay / PIN & Đổi PIN PC
            _SettingsAccordionCard(
              icon: Icons.security_rounded,
              title: 'Bảo mật (Vân tay & Mã PIN)',
              subtitle: 'Khóa ứng dụng điện thoại & đổi mã PIN trên PC',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Form(
                key: _pinFormKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Icon(
                          Icons.security_rounded,
                          color: appColors.accent,
                          size: 20,
                        ),
                        const SizedBox(width: 8),
                        Text(
                          'Bảo mật',
                          style: textTheme.titleMedium?.copyWith(
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 6),
                    ValueListenableBuilder<bool>(
                      valueListenable: AppLockService.instance.isEnabledNotifier,
                      builder: (context, isAppLockEnabled, _) {
                        return SwitchListTile(
                          contentPadding: EdgeInsets.zero,
                          secondary: Icon(
                            Icons.fingerprint_rounded,
                            color: colorScheme.primary,
                          ),
                          title: const Text(
                            'Khóa ứng dụng bằng Vân tay / Mã PIN',
                            style: TextStyle(fontWeight: FontWeight.w600),
                          ),
                          subtitle: const Text(
                            'Yêu cầu xác thực khi mở ứng dụng hoặc quay lại sau hơn 60 giây.',
                          ),
                          value: isAppLockEnabled,
                          onChanged: _isUpdatingAppLock
                              ? null
                              : (val) {
                                  HapticFeedback.lightImpact();
                                  _toggleAppLock(val);
                                },
                        );
                      },
                    ),
                    const Divider(height: 24),
                    Text(
                      'Đổi mã PIN phụ huynh trên PC',
                      style: textTheme.titleSmall?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      'Dùng để thoát ứng dụng KidGuard trên máy tính của con.',
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _newPinController,
                      obscureText: _obscurePin,
                      keyboardType: TextInputType.number,
                      style: AppTheme.tabular(null),
                      decoration: InputDecoration(
                        labelText: 'Mã PIN mới',
                        suffixIcon: IconButton(
                          onPressed: () {
                            setState(() {
                              _obscurePin = !_obscurePin;
                            });
                          },
                          icon: Icon(
                            _obscurePin
                                ? Icons.visibility_rounded
                                : Icons.visibility_off_rounded,
                          ),
                        ),
                      ),
                      validator: (value) {
                        final text = value ?? '';
                        if (text.length < 4) {
                          return 'Mã PIN phải có ít nhất 4 ký tự';
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _confirmPinController,
                      obscureText: _obscurePin,
                      keyboardType: TextInputType.number,
                      style: AppTheme.tabular(null),
                      decoration: const InputDecoration(
                        labelText: 'Nhập lại mã PIN mới',
                      ),
                      validator: (value) {
                        if (value != _newPinController.text) {
                          return 'Mã PIN xác nhận không khớp';
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 16),
                    FilledButton.tonalIcon(
                      onPressed: _isSavingPin
                          ? null
                          : () {
                              HapticFeedback.lightImpact();
                              _saveNewPin();
                            },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(48),
                      ),
                      icon: const Icon(Icons.pin_rounded),
                      label: Text(
                        _isSavingPin ? 'Đang cập nhật...' : 'Cập nhật mã PIN',
                      ),
                    ),
                  ],
                ),
              ),
            ),
            ),
            const SizedBox(height: 14),

            // Khối 4: Chống lách luật & Bảo vệ nâng cao PC
            _SettingsAccordionCard(
              icon: Icons.shield_rounded,
              title: 'Bảo vệ nâng cao trên PC',
              subtitle: 'SafeSearch, YouTube Restricted, VPN, DownloadGuard, mắt 20-20-20',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Icon(
                        Icons.shield_rounded,
                        color: appColors.accent,
                        size: 20,
                      ),
                      const SizedBox(width: 8),
                      Text(
                        'Bảo vệ nâng cao trên PC',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 6),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.search_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Ép tìm kiếm an toàn (SafeSearch — Google/Bing/DuckDuckGo)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Tự động lọc hình ảnh và kết quả tìm kiếm nhạy cảm trên Google, Bing và DuckDuckGo ở tầng DNS.',
                    ),
                    value: activeConfig.enforceSafeSearch,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(enforceSafeSearch: val);
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.ondemand_video_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Ép bật YouTube Restricted Mode (Ẩn video 18+)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Tự động lọc video người lớn và bình luận không phù hợp trên YouTube qua DNS.',
                    ),
                    value: activeConfig.enforceYoutubeRestrictedMode,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(
                              enforceYoutubeRestrictedMode: val,
                            );
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.vpn_lock_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Chặn phần mềm VPN & Proxy vượt rào',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Tự động phát hiện, đóng ứng dụng VPN/Proxy và chặn trang tải VPN trên PC.',
                    ),
                    value: activeConfig.blockVpnAndProxy,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(blockVpnAndProxy: val);
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.remove_red_eye_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Nhắc nghỉ mắt 20-20-20 khi dùng máy',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Mỗi 20 phút nhắc con nhìn xa 6m trong 20 giây để bảo vệ thị lực.',
                    ),
                    value: activeConfig.eyeCareEnabled,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(eyeCareEnabled: val);
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.visibility_off_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Chặn chế độ Ẩn danh (Incognito/InPrivate)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Vô hiệu hóa tab ẩn danh trên Chrome, Edge, Cốc Cốc và Firefox.',
                    ),
                    value: activeConfig.blockIncognito,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(blockIncognito: val);
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.public_off_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Chặn trình duyệt VPN (Opera / Opera GX)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Ngăn dùng trình duyệt tích hợp VPN miễn phí để vượt qua bộ lọc web.',
                    ),
                    value: activeConfig.blockExtraBrowsers,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(blockExtraBrowsers: val);
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.gpp_maybe_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Chặn file .exe/.msi lạ từ Downloads & USB',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Ngăn con tự ý chạy bộ cài phần mềm hoặc game tải từ mạng và USB.',
                    ),
                    value: activeConfig.blockUntrustedDownloadsExe,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(
                              blockUntrustedDownloadsExe: val,
                            );
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.system_update_alt_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Tự động cập nhật PC âm thầm (kiểm tra SHA256)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Máy tính tự kiểm tra GitHub Releases, xác thực chữ ký SHA256 và cập nhật nền an toàn.',
                    ),
                    value: activeConfig.autoUpdatePc,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(autoUpdatePc: val);
                          },
                  ),
                ],
              ),
            ),
            ),
            const SizedBox(height: 14),

            // Tính năng thử nghiệm (Mặc định tắt) — Phase C1 & C2
            _SettingsAccordionCard(
              icon: Icons.science_rounded,
              title: 'Tính năng thử nghiệm (Mặc định tắt)',
              subtitle: 'Chế độ đồng hành mềm & Thỏa thuận với con',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Icon(
                        Icons.science_rounded,
                        color: appColors.accent,
                        size: 20,
                      ),
                      const SizedBox(width: 8),
                      const Expanded(
                        child: Text(
                          'Tính năng thử nghiệm (Mặc định tắt)',
                          style: TextStyle(
                            fontSize: 15,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.fact_check_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Chế độ đồng hành mềm (Audit-only)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Chỉ ghi log bypass_events.jsonl cục bộ và gửi cảnh báo thay vì chặn cứng.',
                    ),
                    value: activeConfig.experimentalAuditOnlyMode,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(
                              experimentalAuditOnlyMode: val,
                            );
                          },
                  ),
                  const Divider(height: 16),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    secondary: Icon(
                      Icons.handshake_rounded,
                      color: colorScheme.primary,
                    ),
                    title: const Text(
                      'Agreement Mode (Thỏa thuận với con)',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: const Text(
                      'Cho phép con xem quy định và gửi đề xuất điều chỉnh (chống spam 15 phút).',
                    ),
                    value: activeConfig.experimentalAgreementMode,
                    onChanged: _isUpdatingAntiBypass
                        ? null
                        : (val) {
                            HapticFeedback.lightImpact();
                            _toggleProtectionSetting(
                              experimentalAgreementMode: val,
                            );
                          },
                  ),
                ],
              ),
            ),
            ),
            ],

            if (_activeSheet == 'limits') ...[
            // Khối 5: Giới hạn chung toàn hệ thống
            _SettingsAccordionCard(
              icon: Icons.timer_rounded,
              title: 'Giới hạn chung',
              subtitle: 'Thời gian chơi liên tục, nghỉ & hạn mức ngày',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Form(
                key: _limitsFormKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Icon(
                          Icons.timer_rounded,
                          color: appColors.accent,
                          size: 20,
                        ),
                        const SizedBox(width: 8),
                        Text(
                          'Giới hạn chung',
                          style: textTheme.titleMedium?.copyWith(
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _maxMinutesController,
                      keyboardType: TextInputType.number,
                      inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                      style: AppTheme.tabular(null),
                      decoration: const InputDecoration(
                        labelText: 'Số phút chơi/xem liên tục',
                        suffixText: 'phút',
                      ),
                      validator: (value) {
                        final parsed = int.tryParse(value?.trim() ?? '');
                        if (parsed == null || parsed < 1 || parsed > 600) {
                          return 'Nhập số phút từ 1 đến 600';
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      controller: _breakMinutesController,
                      keyboardType: TextInputType.number,
                      inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                      style: AppTheme.tabular(null),
                      decoration: const InputDecoration(
                        labelText: 'Số phút nghỉ để đặt lại bộ đếm',
                        suffixText: 'phút',
                      ),
                      validator: (value) {
                        final parsed = int.tryParse(value?.trim() ?? '');
                        if (parsed == null || parsed < 1 || parsed > 240) {
                          return 'Nhập số phút từ 1 đến 240';
                        }
                        return null;
                      },
                    ),
                    const Divider(height: 24),
                    SwitchListTile(
                      contentPadding: EdgeInsets.zero,
                      title: const Text(
                        'Hạn mức tổng ngày mặc định',
                        style: TextStyle(fontWeight: FontWeight.w600),
                      ),
                      subtitle: const Text(
                        'Áp dụng cho các máy chưa thiết lập hạn mức ngày riêng.',
                      ),
                      value: _dailyQuotaEnabled,
                      onChanged: (val) {
                        HapticFeedback.lightImpact();
                        setState(() {
                          _dailyQuotaEnabled = val;
                        });
                      },
                    ),
                    if (_dailyQuotaEnabled) ...[
                      const SizedBox(height: 8),
                      Row(
                        children: [
                          Expanded(
                            child: TextFormField(
                              controller: _weekdayDailyLimitController,
                              keyboardType: TextInputType.number,
                              inputFormatters: [
                                FilteringTextInputFormatter.digitsOnly,
                              ],
                              style: AppTheme.tabular(null),
                              decoration: const InputDecoration(
                                labelText: 'Thứ 2 – Thứ 6',
                                suffixText: 'phút',
                              ),
                              validator: (value) {
                                if (!_dailyQuotaEnabled) {
                                  return null;
                                }
                                final parsed = int.tryParse(value?.trim() ?? '');
                                if (parsed == null ||
                                    parsed < 1 ||
                                    parsed > 1440) {
                                  return '1 – 1440 phút';
                                }
                                return null;
                              },
                            ),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: TextFormField(
                              controller: _weekendDailyLimitController,
                              keyboardType: TextInputType.number,
                              inputFormatters: [
                                FilteringTextInputFormatter.digitsOnly,
                              ],
                              style: AppTheme.tabular(null),
                              decoration: const InputDecoration(
                                labelText: 'Thứ 7 – Chủ nhật',
                                suffixText: 'phút',
                              ),
                              validator: (value) {
                                if (!_dailyQuotaEnabled) {
                                  return null;
                                }
                                final parsed = int.tryParse(value?.trim() ?? '');
                                if (parsed == null ||
                                    parsed < 1 ||
                                    parsed > 1440) {
                                  return '1 – 1440 phút';
                                }
                                return null;
                              },
                            ),
                          ),
                        ],
                      ),
                    ],
                    const SizedBox(height: 16),
                    FilledButton.icon(
                      onPressed: _isSavingLimits
                          ? null
                          : () {
                              HapticFeedback.lightImpact();
                              _saveLimits();
                            },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(48),
                      ),
                      icon: const Icon(Icons.save_rounded),
                      label: Text(
                        _isSavingLimits ? 'Đang lưu...' : 'Lưu cài đặt',
                      ),
                    ),
                  ],
                ),
              ),
            ),
            ),
            const SizedBox(height: 14),

            // Khối 5.5: Sao lưu & Khôi phục cấu hình (.json)
            _SettingsAccordionCard(
              icon: Icons.settings_backup_restore_rounded,
              title: 'Sao lưu & Khôi phục cấu hình (.json)',
              subtitle: 'Xuất hoặc nhập bộ lọc, hạn mức & lịch học',
              child: Container(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Icon(
                        Icons.settings_backup_restore_rounded,
                        color: appColors.accent,
                        size: 20,
                      ),
                      const SizedBox(width: 8),
                      Text(
                        'Sao lưu & Khôi phục cấu hình (.json)',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 4),
                  Text(
                    'Xuất toàn bộ bộ lọc từ khóa, hạn mức và lịch Giờ học bài ra tệp .json để dự phòng. Khôi phục cấu hình KHÔNG ghi đè kho lịch sử sử dụng.',
                    style: textTheme.bodySmall?.copyWith(
                      color: appColors.secondaryText,
                    ),
                  ),
                  const SizedBox(height: 12),
                  FilledButton.tonalIcon(
                    onPressed: _isBackingUpOrRestoring
                        ? null
                        : () {
                            HapticFeedback.lightImpact();
                            _exportBackupJson();
                          },
                    style: FilledButton.styleFrom(
                      minimumSize: const Size.fromHeight(46),
                    ),
                    icon: _isBackingUpOrRestoring
                        ? const SizedBox(
                            width: 18,
                            height: 18,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : const Icon(Icons.ios_share_rounded),
                    label: const Text('Xuất cấu hình (.json)'),
                  ),
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    onPressed: _isBackingUpOrRestoring
                        ? null
                        : () {
                            HapticFeedback.lightImpact();
                            _restoreBackupFromFile();
                          },
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size.fromHeight(46),
                    ),
                    icon: const Icon(Icons.restore_page_rounded),
                    label: const Text('Khôi phục từ tệp (.json)'),
                  ),
                  const SizedBox(height: 4),
                  Center(
                    child: TextButton.icon(
                      onPressed: _isBackingUpOrRestoring
                          ? null
                          : () {
                              HapticFeedback.lightImpact();
                              _restoreBackupFromPasteDialog();
                            },
                      icon: const Icon(Icons.content_paste_rounded, size: 18),
                      label: const Text('Hoặc dán nội dung JSON để khôi phục'),
                    ),
                  ),
                ],
              ),
            ),
            ),
            const SizedBox(height: 12),
            // Khối 5.6: Sao lưu & Khôi phục lịch sử sử dụng (.json) — tách biệt hoàn toàn khỏi sao lưu cấu hình
            _SettingsAccordionCard(
              icon: Icons.history_rounded,
              title: 'Sao lưu & Khôi phục lịch sử (.json)',
              subtitle: 'Xuất hoặc khôi phục lịch sử theo từng máy, không ảnh hưởng quy định',
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Tách riêng khỏi sao lưu cấu hình. Kiểm tra đúng gia đình, thiết bị, phạm vi ngày và bản ghi trùng trước khi khôi phục.',
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                    const SizedBox(height: 10),
                    FilledButton.tonalIcon(
                      onPressed: () async {
                        final devices = await FirestoreService.instance
                            .watchDevices()
                            .first;
                        if (!context.mounted) return;
                        if (devices.isEmpty) {
                          ScaffoldMessenger.of(context).showSnackBar(
                            const SnackBar(
                              content: Text(
                                'Chưa có máy tính nào để xuất lịch sử.',
                              ),
                            ),
                          );
                          return;
                        }
                        final target = devices.first;
                        final payload = await FirestoreService.instance
                            .exportHistoryBackupJson(target);
                        final encoded = const JsonEncoder.withIndent(
                          '  ',
                        ).convert(payload);
                        await Clipboard.setData(ClipboardData(text: encoded));
                        if (!context.mounted) return;
                        ScaffoldMessenger.of(context).showSnackBar(
                          SnackBar(
                            content: Text(
                              'Đã sao chép bản sao lưu lịch sử ${target.deviceName} (${payload['recordCount']} ngày) vào bộ nhớ tạm.',
                            ),
                          ),
                        );
                      },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(44),
                      ),
                      icon: const Icon(Icons.download_rounded),
                      label: const Text('Xuất lịch sử máy tính (.json)'),
                    ),
                  ],
                ),
              ),
            ),
            ],

            if (_activeSheet == 'system') ...[
            // Khối 6: Cập nhật & Giới thiệu (đơn giản cho phụ huynh phổ thông)
            _SettingsAccordionCard(
              icon: Icons.system_update_rounded,
              title: 'Cập nhật & Giới thiệu',
              subtitle: 'Phiên bản v${UpdateCheckService.currentBuildVersion}',
              initiallyExpanded: true,
              child: Material(
                type: MaterialType.transparency,
                borderRadius: BorderRadius.circular(20),
                clipBehavior: Clip.antiAlias,
                child: Padding(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 16,
                    vertical: 8,
                  ),
                  child: ListTile(
                    contentPadding: EdgeInsets.zero,
                    leading: Container(
                      width: 40,
                      height: 40,
                      decoration: BoxDecoration(
                        color: appColors.accent.withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Icon(
                        Icons.system_update_rounded,
                        color: appColors.accent,
                        size: 22,
                      ),
                    ),
                    title: const Text(
                      'Kiểm tra bản cập nhật mới',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: Text(
                      _isCheckingUpdate
                          ? 'Đang kiểm tra phiên bản mới từ GitHub...'
                          : 'Phiên bản hiện tại: v${UpdateCheckService.currentBuildVersion}',
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                    trailing: _isCheckingUpdate
                        ? const SizedBox(
                            width: 20,
                            height: 20,
                            child: CircularProgressIndicator(strokeWidth: 2.2),
                          )
                        : Icon(
                            Icons.chevron_right_rounded,
                            color: appColors.secondaryText,
                          ),
                    onTap: _isCheckingUpdate
                        ? null
                        : () {
                            HapticFeedback.lightImpact();
                            _checkForUpdates();
                          },
                  ),
                ),
              ),
            ),
            const SizedBox(height: 12),
            // Khối 7: Cài đặt nâng cao / Chẩn đoán kỹ thuật (ẩn mặc định)
            _SettingsAccordionCard(
              icon: Icons.tune_rounded,
              title: 'Cài đặt nâng cao & Chẩn đoán kỹ thuật',
              subtitle: 'Cấu hình Firebase, chuyển chế độ Cloud / Tự chủ, chẩn đoán FCM',
              initiallyExpanded: false,
              child: Material(
                type: MaterialType.transparency,
                borderRadius: BorderRadius.circular(20),
                clipBehavior: Clip.antiAlias,
                child: Padding(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 16,
                    vertical: 8,
                  ),
                  child: Column(
                children: [
                  ValueListenableBuilder<String>(
                    valueListenable:
                        FirebaseConfigService.instance.connectionModeNotifier,
                    builder: (context, mode, _) {
                      final isCloudShared =
                          mode == FirebaseConfigService.modeCloudShared;
                      final activeProject =
                          FirebaseConfigService.instance.activeProjectId ??
                          'chưa rõ';
                      final modeTitle = isCloudShared
                          ? 'Cloud miễn phí (0 file JSON)'
                          : 'Tự chủ Firebase riêng ($activeProject)';
                      final modeSubtitle = isCloudShared
                          ? 'Đồng bộ riêng theo tài khoản gia đình — không cần tệp cấu hình'
                          : 'Đang kết nối dự án Firebase riêng của gia đình';
                      return Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          ListTile(
                            contentPadding: EdgeInsets.zero,
                            leading: Container(
                              width: 40,
                              height: 40,
                              decoration: BoxDecoration(
                                color: AppColors.emerald.withValues(alpha: 0.14),
                                borderRadius: BorderRadius.circular(12),
                              ),
                              child: Icon(
                                isCloudShared
                                    ? Icons.cloud_done_rounded
                                    : Icons.verified_user_rounded,
                                color: AppColors.emerald,
                                size: 22,
                              ),
                            ),
                            title: Text(
                              modeTitle,
                              style: const TextStyle(
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                            subtitle: Text(
                              modeSubtitle,
                              style: textTheme.bodySmall?.copyWith(
                                color: appColors.secondaryText,
                              ),
                            ),
                          ),
                          if (!FirebaseConfigService.internalSelfHostedOnly) ...[
                            const SizedBox(height: 4),
                            OutlinedButton.icon(
                              onPressed: _isSigningOut
                                  ? null
                                  : () {
                                      HapticFeedback.lightImpact();
                                      _switchFirebaseProject();
                                    },
                              style: OutlinedButton.styleFrom(
                                minimumSize: const Size.fromHeight(44),
                              ),
                              icon: const Icon(Icons.swap_horiz_rounded),
                              label: const Text('Chuyển chế độ Cloud / Tự chủ'),
                            ),
                          ],
                          const SizedBox(height: 6),
                        ],
                      );
                    },
                  ),
                  const Divider(height: 8),
                  ValueListenableBuilder<String>(
                    valueListenable: FcmService.instance.syncStatusNotifier,
                    builder: (context, syncStatus, _) {
                      final isSynced = FcmService.instance.isSynced;
                      final badgeColor = isSynced
                          ? AppColors.emerald
                          : AppColors.amber;
                      return ListTile(
                        contentPadding: EdgeInsets.zero,
                        leading: Container(
                          width: 40,
                          height: 40,
                          decoration: BoxDecoration(
                            color: badgeColor.withValues(alpha: 0.14),
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: Icon(
                            isSynced
                                ? Icons.notifications_active_rounded
                                : Icons.notifications_off_rounded,
                            color: badgeColor,
                            size: 22,
                          ),
                        ),
                        title: const Text(
                          'Trạng thái thông báo đẩy (FCM)',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                        subtitle: Text(
                          _isResyncingFcm
                              ? 'Đang đồng bộ lại mã thông báo đẩy...'
                              : '$syncStatus\nChạm để đồng bộ lại nếu chưa nhận được cảnh báo',
                          style: textTheme.bodySmall?.copyWith(
                            color: isSynced
                                ? appColors.secondaryText
                                : AppColors.amber,
                          ),
                        ),
                        trailing: _isResyncingFcm
                            ? const SizedBox(
                                width: 20,
                                height: 20,
                                child: CircularProgressIndicator(
                                  strokeWidth: 2.2,
                                ),
                              )
                            : Icon(
                                Icons.sync_rounded,
                                color: appColors.secondaryText,
                              ),
                        onTap: _isResyncingFcm
                            ? null
                            : () {
                                HapticFeedback.lightImpact();
                                _resyncFcmToken();
                              },
                      );
                    },
                  ),
                ],
              ),
                ),
              ),
            ),
            const SizedBox(height: 16),
            Center(
              child: Text(
                'KidGuard Phụ Huynh • v${UpdateCheckService.currentBuildVersion}',
                style: AppTheme.tabular(
                  textTheme.bodySmall?.copyWith(color: appColors.secondaryText),
                ),
              ),
            ),
            ],
          ],
        );
      },
    );
  }
}

class _UpdateAvailableDialog extends StatefulWidget {
  const _UpdateAvailableDialog({required this.result});

  final UpdateCheckResult result;

  @override
  State<_UpdateAvailableDialog> createState() => _UpdateAvailableDialogState();
}

class _UpdateAvailableDialogState extends State<_UpdateAvailableDialog> {
  bool _isDownloading = false;
  double _progress = 0.0;
  String _stageText = '';
  String? _errorMessage;

  Future<void> _downloadAndInstall() async {
    if (_isDownloading) {
      return;
    }

    setState(() {
      _isDownloading = true;
      _progress = 0.0;
      _stageText = 'Đang kết nối máy chủ tải xuống...';
      _errorMessage = null;
    });

    try {
      await UpdateCheckService.downloadAndVerifyApk(
        widget.result,
        onProgress: (value) {
          if (!mounted) {
            return;
          }
          setState(() {
            _progress = value.clamp(0.0, 1.0);
          });
        },
        onStageChanged: (stage) {
          if (!mounted) {
            return;
          }
          setState(() {
            _stageText = stage;
          });
        },
      );
      if (!mounted) {
        return;
      }
      Navigator.of(context).pop();
    } catch (e) {
      if (!mounted) {
        return;
      }
      setState(() {
        _isDownloading = false;
        _errorMessage = FirebaseErrorFormatter.format(
          e,
          fallback: 'Không thể tải hoặc cài đặt bản cập nhật.',
        );
      });
    }
  }

  Future<void> _openInBrowser() async {
    final url = widget.result.releaseUrl.trim();
    if (url.isEmpty) {
      return;
    }
    final opened = await UpdateCheckService.openUrlInBrowser(url);
    if (!mounted) {
      return;
    }
    if (!opened) {
      await Clipboard.setData(ClipboardData(text: url));
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Không mở được trình duyệt; đã sao chép đường dẫn bản cập nhật.',
          ),
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;
    final result = widget.result;
    final percentLabel = '${(_progress * 100).round()}%';

    return AlertDialog(
      icon: Icon(
        Icons.system_update_rounded,
        color: colorScheme.primary,
        size: 32,
      ),
      title: Text('Có phiên bản mới v${result.latestVersion}'),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(result.message),
          if (result.apkAssetName != null &&
              result.apkAssetName!.isNotEmpty) ...[
            const SizedBox(height: 8),
            Text(
              'Gói cài đặt: ${result.apkAssetName}'
              '${result.expectedSha256 != null ? ' • Có xác thực SHA-256' : ''}',
              style: textTheme.bodySmall?.copyWith(
                color: AppColors.of(context).secondaryText,
              ),
            ),
          ],
          if (_isDownloading) ...[
            const SizedBox(height: 16),
            LinearProgressIndicator(
              value: _progress > 0 ? _progress : null,
              borderRadius: BorderRadius.circular(8),
            ),
            const SizedBox(height: 8),
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Expanded(
                  child: Text(
                    _stageText,
                    style: textTheme.bodySmall,
                    overflow: TextOverflow.ellipsis,
                  ),
                ),
                const SizedBox(width: 8),
                Text(
                  percentLabel,
                  style: AppTheme.tabular(
                    textTheme.labelMedium?.copyWith(
                      fontWeight: FontWeight.bold,
                      color: colorScheme.primary,
                    ),
                  ),
                ),
              ],
            ),
          ],
          if (_errorMessage != null) ...[
            const SizedBox(height: 12),
            Container(
              padding: const EdgeInsets.all(10),
              decoration: BoxDecoration(
                color: colorScheme.errorContainer,
                borderRadius: BorderRadius.circular(10),
              ),
              child: Text(
                _errorMessage!,
                style: textTheme.bodySmall?.copyWith(
                  color: colorScheme.onErrorContainer,
                ),
              ),
            ),
          ],
          if (result.releaseUrl.isNotEmpty && !_isDownloading) ...[
            const SizedBox(height: 10),
            SelectableText(
              result.releaseUrl,
              style: textTheme.bodySmall?.copyWith(
                color: AppColors.of(context).secondaryText,
              ),
            ),
          ],
        ],
      ),
      actions: [
        if (!_isDownloading)
          TextButton(
            onPressed: () => Navigator.of(context).pop(),
            child: const Text('Để sau'),
          ),
        if (result.releaseUrl.isNotEmpty && !_isDownloading)
          OutlinedButton.icon(
            onPressed: _openInBrowser,
            icon: const Icon(Icons.open_in_browser_rounded, size: 18),
            label: const Text('Mở trên trình duyệt'),
          ),
        if (result.canDirectInstall)
          FilledButton.icon(
            onPressed: _isDownloading ? null : _downloadAndInstall,
            icon: _isDownloading
                ? const SizedBox(
                    width: 16,
                    height: 16,
                    child: CircularProgressIndicator(
                      strokeWidth: 2,
                      color: Colors.white,
                    ),
                  )
                : const Icon(Icons.download_rounded, size: 18),
            label: Text(
              _isDownloading ? 'Đang tải ($percentLabel)' : 'Tải & Cài đặt ngay',
            ),
          ),
      ],
    );
  }
}

class _PasteBackupJsonDialog extends StatefulWidget {
  const _PasteBackupJsonDialog();

  @override
  State<_PasteBackupJsonDialog> createState() => _PasteBackupJsonDialogState();
}

class _PasteBackupJsonDialogState extends State<_PasteBackupJsonDialog> {
  final _controller = TextEditingController();

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _pasteFromClipboard() async {
    final data = await Clipboard.getData(Clipboard.kTextPlain);
    final clipText = data?.text ?? '';
    if (!mounted || clipText.trim().isEmpty) {
      return;
    }
    _controller.text = clipText;
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Dán JSON sao lưu'),
      content: SizedBox(
        width: 420,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            TextField(
              controller: _controller,
              maxLines: 7,
              minLines: 4,
              style: Theme.of(
                context,
              ).textTheme.bodySmall?.copyWith(fontFamily: 'monospace'),
              decoration: const InputDecoration(
                labelText: 'Nội dung JSON sao lưu',
                hintText: '{"schemaVersion": "2.1", "globalConfig": {...}}',
                alignLabelWithHint: true,
              ),
            ),
            const SizedBox(height: 8),
            Align(
              alignment: Alignment.centerLeft,
              child: TextButton.icon(
                onPressed: _pasteFromClipboard,
                icon: const Icon(Icons.content_paste_go_rounded, size: 18),
                label: const Text('Dán từ bộ nhớ tạm'),
              ),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Hủy'),
        ),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(_controller.text.trim()),
          child: const Text('Tiếp tục'),
        ),
      ],
    );
  }
}

class _SettingsAccordionCard extends StatelessWidget {
  const _SettingsAccordionCard({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.child,
    this.initiallyExpanded = false,
  });

  final IconData icon;
  final String title;
  final String subtitle;
  final Widget child;
  final bool initiallyExpanded;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    return Container(
      decoration: appColors.cardDecoration(),
      clipBehavior: Clip.antiAlias,
      child: Theme(
        data: Theme.of(context).copyWith(dividerColor: Colors.transparent),
        child: ExpansionTile(
          initiallyExpanded: initiallyExpanded,
          leading: Icon(icon, color: appColors.accent, size: 22),
          title: Text(
            title,
            style: textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
          ),
          subtitle: Text(
            subtitle,
            style: textTheme.bodySmall?.copyWith(color: appColors.secondaryText),
          ),
          childrenPadding: EdgeInsets.zero,
          children: [child],
        ),
      ),
    );
  }
}
