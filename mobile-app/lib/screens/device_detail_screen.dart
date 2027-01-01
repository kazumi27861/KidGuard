import 'dart:async';

import 'package:fl_chart/fl_chart.dart';
import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../models/device_status.dart';
import '../models/global_config.dart';
import '../services/firestore_service.dart';
import '../services/parent_role_service.dart';
import '../services/shutdown_registry.dart';
import '../theme/app_theme.dart';
import '../widgets/device_command_sheets.dart';
import '../widgets/pro_ui_widgets.dart';

/// Detailed control, daily screen-time report, and per-device settings for one child PC.
class DeviceDetailScreen extends StatefulWidget {
  const DeviceDetailScreen({super.key, required this.deviceId});

  final String deviceId;

  @override
  State<DeviceDetailScreen> createState() => _DeviceDetailScreenState();
}

class _DeviceDetailScreenState extends State<DeviceDetailScreen>
    with WidgetsBindingObserver {
  final _settingsFormKey = GlobalKey<FormState>();
  final _customMaxMinutesController = TextEditingController();
  final _customBreakMinutesController = TextEditingController();
  final _weekdayDailyLimitController = TextEditingController();
  final _weekendDailyLimitController = TextEditingController();

  Timer? _uiTickTimer;
  bool _isSendingCommand = false;
  bool _isSavingSettings = false;
  bool _isSavingFocus = false;
  int _activeDetailTab = 0;
  String _historyRangePreset = '7d'; // 7d | 30d | prev_month | custom
  DateTime? _customHistoryDate;
  bool _loadingDurableRange = false;
  Map<String, DurableDailyStatRecord> _durableRangeMap =
      const <String, DurableDailyStatRecord>{};
  String _loadedRangeKey = '';
  bool _showAllAppsForSelectedDay = false;

  bool _settingsInitialized = false;
  bool _settingsDirty = false;
  bool _useCustomLimits = false;
  bool _dailyQuotaEnabled = true;
  bool _curfewEnabled = false;
  TimeOfDay _curfewStart = const TimeOfDay(hour: 22, minute: 0);
  TimeOfDay _curfewEnd = const TimeOfDay(hour: 6, minute: 0);
  TimeOfDay _weekendCurfewStart = const TimeOfDay(hour: 22, minute: 30);
  TimeOfDay _weekendCurfewEnd = const TimeOfDay(hour: 7, minute: 0);
  String _curfewAction = 'LOCK_SCREEN';

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    ShutdownRegistry.instance.addListener(_onShutdownRegistryChanged);
    _startUiTickTimer();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    ShutdownRegistry.instance.removeListener(_onShutdownRegistryChanged);
    _uiTickTimer?.cancel();
    _customMaxMinutesController.dispose();
    _customBreakMinutesController.dispose();
    _weekdayDailyLimitController.dispose();
    _weekendDailyLimitController.dispose();
    super.dispose();
  }

  void _startUiTickTimer() {
    _uiTickTimer?.cancel();
    _uiTickTimer = Timer.periodic(
      const Duration(seconds: 1),
      (_) => _handleUiTick(),
    );
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused ||
        state == AppLifecycleState.hidden ||
        state == AppLifecycleState.detached) {
      _uiTickTimer?.cancel();
      _uiTickTimer = null;
    } else if (state == AppLifecycleState.resumed) {
      _startUiTickTimer();
      if (mounted) {
        setState(() {});
      }
    }
  }

  void _onShutdownRegistryChanged() {
    if (mounted) {
      setState(() {});
    }
  }

  void _handleUiTick() {
    final now = DateTime.now();
    unawaited(ShutdownRegistry.instance.pruneExpired());

    if (ShutdownRegistry.instance.isPending(widget.deviceId) ||
        now.second % 15 == 0) {
      if (mounted) {
        setState(() {});
      }
    }
  }

  void _setSending(bool sending) {
    if (!mounted) {
      return;
    }
    setState(() {
      _isSendingCommand = sending;
    });
  }

  void _syncSettingsFromDevice(
    DeviceStatus device,
    GlobalConfig config, {
    bool force = false,
  }) {
    if (!force && (_settingsInitialized || _settingsDirty)) {
      return;
    }

    _useCustomLimits =
        device.customMaxContinuousMinutes != null ||
        device.customResetBreakMinutes != null;
    _customMaxMinutesController.text = device
        .effectiveMaxContinuousMinutes(config.maxContinuousMinutes)
        .toString();
    _customBreakMinutesController.text = device
        .effectiveResetBreakMinutes(config.resetBreakMinutes)
        .toString();
    _dailyQuotaEnabled = device.effectiveDailyQuotaEnabled(
      config.dailyQuotaEnabled,
    );
    _weekdayDailyLimitController.text = device
        .effectiveWeekdayDailyLimitMinutes(config.weekdayDailyQuotaMinutes)
        .toString();
    _weekendDailyLimitController.text = device
        .effectiveWeekendDailyLimitMinutes(config.weekendDailyQuotaMinutes)
        .toString();
    _curfewEnabled = device.curfewEnabled;
    _curfewStart = _parseTimeOfDay(
      device.curfewStart,
      fallback: const TimeOfDay(hour: 22, minute: 0),
    );
    _curfewEnd = _parseTimeOfDay(
      device.curfewEnd,
      fallback: const TimeOfDay(hour: 6, minute: 0),
    );
    _weekendCurfewStart = _parseTimeOfDay(
      device.weekendCurfewStart ?? '22:30',
      fallback: const TimeOfDay(hour: 22, minute: 30),
    );
    _weekendCurfewEnd = _parseTimeOfDay(
      device.weekendCurfewEnd ?? '07:00',
      fallback: const TimeOfDay(hour: 7, minute: 0),
    );
    _curfewAction = device.curfewAction.trim().toUpperCase() == 'SHUTDOWN'
        ? 'SHUTDOWN'
        : 'LOCK_SCREEN';
    _settingsInitialized = true;
    _settingsDirty = false;
  }

  Future<void> _confirmAndResetTimer(DeviceStatus device) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          icon: Icon(
            Icons.restart_alt_rounded,
            color: Theme.of(dialogContext).colorScheme.primary,
            size: 32,
          ),
          title: const Text('Đặt lại bộ đếm thời gian?'),
          content: Text(
            'Thời gian giải trí liên tục trên "${device.deviceName}" sẽ được đặt lại về 0.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Hủy'),
            ),
            FilledButton(
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: const Text('Đặt lại'),
            ),
          ],
        );
      },
    );

    if (confirmed != true || !mounted) {
      return;
    }

    final role = ParentRoleService.instance.role;
    final clock = DateFormat('HH:mm').format(DateTime.now());
    await DeviceCommandSheets.sendCommand(
      context,
      device: device,
      type: 'RESET_TIMER',
      lastActionSummary: '$role vừa đặt lại bộ đếm lúc $clock',
      successMessage: 'Đã gửi lệnh đặt lại bộ đếm tới ${device.deviceName}',
      onSendingChanged: _setSending,
    );
  }

  Future<void> _handleLockToggle(DeviceStatus device) async {
    await DeviceCommandSheets.toggleLock(
      context,
      device,
      onSendingChanged: _setSending,
    );
  }

  Future<void> _adjustRewardBank(
    DeviceStatus device, {
    required int deltaMinutes,
    required String reason,
  }) async {
    if (_isSendingCommand) {
      return;
    }
    HapticFeedback.lightImpact();
    _setSending(true);
    try {
      final newBalance = await FirestoreService.instance.adjustRewardBank(
        deviceId: device.deviceId,
        deltaMinutes: deltaMinutes,
        reason: reason,
        actedBy: ParentRoleService.instance.role,
      );
      if (!mounted) {
        return;
      }
      final verb = deltaMinutes > 0
          ? 'Đã cộng +$deltaMinutes phút'
          : 'Đã trừ ${deltaMinutes.abs()} phút';
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            '$verb ($reason). Số dư Ngân hàng thưởng: $newBalance phút.',
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật Ngân hàng thưởng: $e')),
        );
      }
    } finally {
      _setSending(false);
    }
  }

  Future<void> _showCustomRewardDialog(DeviceStatus device) async {
    final minutesController = TextEditingController(text: '15');
    final reasonController = TextEditingController();
    bool isAdding = true;
    String? errorText;

    final result = await showDialog<({int delta, String reason})>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return AlertDialog(
              icon: const Icon(
                Icons.savings_rounded,
                color: AppColors.amber,
                size: 34,
              ),
              title: Text('Điều chỉnh phút thưởng — ${device.deviceName}'),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Text(
                      'Số dư hiện tại: ${device.rewardBankMinutes} phút',
                      style: const TextStyle(fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 12),
                    SegmentedButton<bool>(
                      segments: const <ButtonSegment<bool>>[
                        ButtonSegment<bool>(
                          value: true,
                          icon: Icon(Icons.add_rounded, size: 18),
                          label: Text('Cộng thưởng'),
                        ),
                        ButtonSegment<bool>(
                          value: false,
                          icon: Icon(Icons.remove_rounded, size: 18),
                          label: Text('Trừ phút'),
                        ),
                      ],
                      selected: <bool>{isAdding},
                      onSelectionChanged: (sel) {
                        if (sel.isEmpty) {
                          return;
                        }
                        setDialogState(() {
                          isAdding = sel.first;
                          errorText = null;
                        });
                      },
                    ),
                    const SizedBox(height: 12),
                    TextField(
                      controller: minutesController,
                      keyboardType: TextInputType.number,
                      inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                      decoration: InputDecoration(
                        labelText: 'Số phút (1 - 240)',
                        suffixText: 'phút',
                        border: const OutlineInputBorder(),
                        errorText: errorText,
                      ),
                      onChanged: (_) {
                        if (errorText != null) {
                          setDialogState(() {
                            errorText = null;
                          });
                        }
                      },
                    ),
                    const SizedBox(height: 12),
                    TextField(
                      controller: reasonController,
                      decoration: const InputDecoration(
                        labelText: 'Lý do (không bắt buộc)',
                        hintText: 'Ví dụ: Giúp mẹ rửa bát, đạt điểm 10...',
                        border: OutlineInputBorder(),
                      ),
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
                    final parsed = int.tryParse(minutesController.text.trim());
                    if (parsed == null || parsed < 1 || parsed > 240) {
                      setDialogState(() {
                        errorText = 'Nhập số phút từ 1 đến 240.';
                      });
                      return;
                    }
                    if (!isAdding && parsed > device.rewardBankMinutes) {
                      setDialogState(() {
                        errorText =
                            'Không thể trừ quá số dư (${device.rewardBankMinutes} phút).';
                      });
                      return;
                    }
                    final reason = reasonController.text.trim();
                    Navigator.of(dialogContext).pop((
                      delta: isAdding ? parsed : -parsed,
                      reason: reason.isEmpty
                          ? (isAdding ? 'Thưởng tùy chỉnh' : 'Trừ tùy chỉnh')
                          : reason,
                    ));
                  },
                  child: Text(isAdding ? 'Cộng phút' : 'Trừ phút'),
                ),
              ],
            );
          },
        );
      },
    );

    minutesController.dispose();
    reasonController.dispose();

    if (result == null || !mounted) {
      return;
    }

    await _adjustRewardBank(
      device,
      deltaMinutes: result.delta,
      reason: result.reason,
    );
  }

  Future<void> _handleFocusModeTap(DeviceStatus device, DateTime now) async {
    final manualFocusActive =
        device.focusModeUntil != null && device.focusModeUntil!.isAfter(now);
    if (manualFocusActive) {
      HapticFeedback.mediumImpact();
      _setSending(true);
      try {
        await FirestoreService.instance.setFocusMode(
          deviceId: device.deviceId,
          until: null,
          actedBy: ParentRoleService.instance.role,
        );
        if (!mounted) {
          return;
        }
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text('Đã kết thúc Giờ học bài trên ${device.deviceName}'),
          ),
        );
      } catch (e) {
        if (mounted) {
          ScaffoldMessenger.of(
            context,
          ).showSnackBar(SnackBar(content: Text('Thao tác thất bại: $e')));
        }
      } finally {
        _setSending(false);
      }
      return;
    }

    const focusDurations = <int>[30, 45, 60, 90];
    final selectedMinutes = await showModalBottomSheet<int>(
      context: context,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (sheetContext) {
        final appColors = AppColors.of(sheetContext);
        return Padding(
          padding: const EdgeInsets.fromLTRB(20, 4, 20, 24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                'Bật Giờ học bài — ${device.deviceName}',
                style: Theme.of(sheetContext).textTheme.titleLarge?.copyWith(
                  fontWeight: FontWeight.bold,
                ),
              ),
              const SizedBox(height: 6),
              Text(
                'Tạm chặn YouTube, TikTok, Roblox, trang chơi game web và nhắc nhở nếu con mở game trên máy.',
                style: Theme.of(sheetContext).textTheme.bodyMedium?.copyWith(
                  color: appColors.secondaryText,
                ),
              ),
              const SizedBox(height: 16),
              Wrap(
                spacing: 10,
                runSpacing: 10,
                children: focusDurations
                    .map((mins) {
                      return SizedBox(
                        width: (MediaQuery.of(sheetContext).size.width - 50) / 2,
                        child: FilledButton.tonalIcon(
                          onPressed: () {
                            HapticFeedback.lightImpact();
                            Navigator.of(sheetContext).pop(mins);
                          },
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(50),
                            backgroundColor: const Color(0xFF7C3AED).withValues(
                              alpha: appColors.isDark ? 0.26 : 0.12,
                            ),
                            foregroundColor: const Color(0xFF7C3AED),
                          ),
                          icon: const Icon(Icons.menu_book_rounded, size: 18),
                          label: Text(
                            '$mins phút',
                            style: AppTheme.tabular(
                              const TextStyle(
                                fontSize: 15,
                                fontWeight: FontWeight.bold,
                              ),
                            ),
                          ),
                        ),
                      );
                    })
                    .toList(growable: false),
              ),
            ],
          ),
        );
      },
    );

    if (selectedMinutes == null || !mounted) {
      return;
    }

    HapticFeedback.lightImpact();
    _setSending(true);
    try {
      final until = DateTime.now().add(Duration(minutes: selectedMinutes));
      await FirestoreService.instance.setFocusMode(
        deviceId: device.deviceId,
        until: until,
        actedBy: ParentRoleService.instance.role,
      );
      if (!mounted) {
        return;
      }
      final endLabel = DateFormat('HH:mm').format(until);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Đã bật Giờ học bài $selectedMinutes phút (đến $endLabel) trên ${device.deviceName}',
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể bật Giờ học bài: $e')),
        );
      }
    } finally {
      _setSending(false);
    }
  }

  Future<void> _handleShutdown(DeviceStatus device) async {
    final result = await DeviceCommandSheets.showShutdownDialog(context, device);
    if (result == null || !mounted) {
      return;
    }

    if (result.cancel) {
      await _handleCancelShutdown(device);
      return;
    }

    await DeviceCommandSheets.sendShutdownCommand(
      context,
      device: device,
      delaySeconds: result.delaySeconds,
      message: result.message,
      onSendingChanged: _setSending,
      onCancelPressed: () => _handleCancelShutdown(device),
    );
  }

  Future<void> _handleCancelShutdown(DeviceStatus device) async {
    await DeviceCommandSheets.cancelShutdown(
      context,
      device: device,
      onSendingChanged: _setSending,
    );
  }

  Future<void> _applyTodayOverride(
    DeviceStatus device, {
    int addExtraQuotaMinutes = 0,
    int addBedtimeExtensionMinutes = 0,
    bool? disableBedtimeToday,
    bool resetAll = false,
  }) async {
    if (_isSendingCommand) {
      return;
    }
    HapticFeedback.lightImpact();
    _setSending(true);
    try {
      final now = DateTime.now();
      final todayStr = DateFormat('yyyy-MM-dd').format(now);
      final role = ParentRoleService.instance.role;
      final existing = device.activeTodayOverride(now);

      final TodayOverride? nextOverride;
      if (resetAll) {
        nextOverride = null;
      } else {
        final nextExtra = ((existing?.extraQuotaMinutes ?? 0) + addExtraQuotaMinutes)
            .clamp(0, 720);
        final nextBedtimeExt =
            ((existing?.bedtimeExtensionMinutes ?? 0) + addBedtimeExtensionMinutes)
                .clamp(0, 360);
        final nextDisableBedtime =
            disableBedtimeToday ?? (existing?.disableBedtimeToday ?? false);
        nextOverride = TodayOverride(
          date: todayStr,
          extraQuotaMinutes: nextExtra,
          bedtimeExtensionMinutes: nextBedtimeExt,
          disableBedtimeToday: nextDisableBedtime,
          updatedBy: role,
        );
      }

      await FirestoreService.instance.setTodayOverride(
        deviceId: device.deviceId,
        override: nextOverride,
        actedBy: role,
      );
      if (!mounted) {
        return;
      }
      final msg = resetAll
          ? 'Đã đặt lại lịch gốc cho ${device.deviceName}.'
          : 'Đã áp dụng ngoại lệ "Chỉ hôm nay thôi" cho ${device.deviceName}.';
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật ngoại lệ hôm nay: $e')),
        );
      }
    } finally {
      _setSending(false);
    }
  }

  Future<void> _showPerAppLimitDialog(
    DeviceStatus device, {
    String? initialAppName,
    int? initialMinutes,
  }) async {
    final appController = TextEditingController(text: initialAppName ?? '');
    final minutesController = TextEditingController(
      text: (initialMinutes ?? 30).toString(),
    );
    String? errorText;

    final usedTodayApps = device.dailyAppUsage.entries.toList()
      ..sort((a, b) => b.value.compareTo(a.value));

    final result = await showDialog<({String appName, int minutes})>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return AlertDialog(
              icon: Icon(
                Icons.app_blocking_rounded,
                color: Theme.of(context).colorScheme.primary,
                size: 32,
              ),
              title: Text(
                initialAppName == null
                    ? 'Thêm hạn mức ứng dụng'
                    : 'Sửa hạn mức — $initialAppName',
              ),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    if (initialAppName == null && usedTodayApps.isNotEmpty) ...[
                      const Text(
                        'Chọn nhanh ứng dụng dùng hôm nay:',
                        style: TextStyle(
                          fontWeight: FontWeight.w600,
                          fontSize: 13,
                        ),
                      ),
                      const SizedBox(height: 8),
                      Wrap(
                        spacing: 6,
                        runSpacing: 6,
                        children: usedTodayApps
                            .take(8)
                            .map((entry) {
                              final normalized = entry.key
                                  .trim()
                                  .toLowerCase()
                                  .replaceAll(RegExp(r'\.exe$'), '');
                              return ActionChip(
                                label: Text(
                                  '$normalized (${entry.value ~/ 60}p)',
                                  style: const TextStyle(fontSize: 12),
                                ),
                                onPressed: () {
                                  setDialogState(() {
                                    appController.text = normalized;
                                    errorText = null;
                                  });
                                },
                              );
                            })
                            .toList(growable: false),
                      ),
                      const SizedBox(height: 12),
                    ],
                    TextField(
                      controller: appController,
                      readOnly: initialAppName != null,
                      decoration: const InputDecoration(
                        labelText: 'Tên tiến trình ứng dụng',
                        hintText: 'VD: robloxplayerbeta, chrome, minecraft',
                        border: OutlineInputBorder(),
                      ),
                      onChanged: (_) {
                        if (errorText != null) {
                          setDialogState(() => errorText = null);
                        }
                      },
                    ),
                    const SizedBox(height: 12),
                    TextField(
                      controller: minutesController,
                      keyboardType: TextInputType.number,
                      inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                      decoration: InputDecoration(
                        labelText: 'Giới hạn tối đa mỗi ngày (phút)',
                        suffixText: 'phút/ngày',
                        border: const OutlineInputBorder(),
                        errorText: errorText,
                      ),
                      onChanged: (_) {
                        if (errorText != null) {
                          setDialogState(() => errorText = null);
                        }
                      },
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 6,
                      children: const <int>[15, 30, 45, 60, 90]
                          .map(
                            (preset) => ActionChip(
                              label: Text('${preset}p'),
                              onPressed: () {
                                setDialogState(() {
                                  minutesController.text = preset.toString();
                                  errorText = null;
                                });
                              },
                            ),
                          )
                          .toList(growable: false),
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
                    var appName = appController.text.trim().toLowerCase();
                    if (appName.endsWith('.exe')) {
                      appName = appName.substring(0, appName.length - 4).trim();
                    }
                    final mins = int.tryParse(minutesController.text.trim());
                    if (appName.isEmpty) {
                      setDialogState(() {
                        errorText = 'Vui lòng nhập tên tiến trình ứng dụng.';
                      });
                      return;
                    }
                    if (mins == null || mins < 1 || mins > 1440) {
                      setDialogState(() {
                        errorText = 'Nhập số phút từ 1 đến 1440.';
                      });
                      return;
                    }
                    Navigator.of(dialogContext).pop((
                      appName: appName,
                      minutes: mins,
                    ));
                  },
                  child: const Text('Lưu hạn mức'),
                ),
              ],
            );
          },
        );
      },
    );

    appController.dispose();
    minutesController.dispose();

    if (result == null || !mounted) {
      return;
    }

    final updated = Map<String, int>.from(device.perAppLimits)
      ..[result.appName] = result.minutes;
    await _savePerAppLimits(
      device,
      updated,
      'Đã đặt hạn mức ${result.appName}: ${result.minutes} phút/ngày.',
    );
  }

  Future<void> _savePerAppLimits(
    DeviceStatus device,
    Map<String, int> nextLimits,
    String successMessage,
  ) async {
    if (_isSendingCommand) {
      return;
    }
    HapticFeedback.lightImpact();
    _setSending(true);
    try {
      await FirestoreService.instance.setPerAppLimits(
        deviceId: device.deviceId,
        perAppLimits: nextLimits,
        actedBy: ParentRoleService.instance.role,
      );
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(successMessage)));
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể lưu hạn mức ứng dụng: $e')),
        );
      }
    } finally {
      _setSending(false);
    }
  }

  Future<void> _pickCurfewTime({
    required bool isStart,
    bool isWeekend = false,
  }) async {
    final initial = isWeekend
        ? (isStart ? _weekendCurfewStart : _weekendCurfewEnd)
        : (isStart ? _curfewStart : _curfewEnd);
    final picked = await showTimePicker(
      context: context,
      initialTime: initial,
      builder: (pickerContext, child) {
        return MediaQuery(
          data: MediaQuery.of(pickerContext).copyWith(
            alwaysUse24HourFormat: true,
          ),
          child: child!,
        );
      },
    );

    if (picked == null || !mounted) {
      return;
    }

    setState(() {
      _settingsDirty = true;
      if (isWeekend) {
        if (isStart) {
          _weekendCurfewStart = picked;
        } else {
          _weekendCurfewEnd = picked;
        }
      } else {
        if (isStart) {
          _curfewStart = picked;
        } else {
          _curfewEnd = picked;
        }
      }
    });
  }

  Future<void> _saveDeviceSettings(DeviceStatus device) async {
    if ((_useCustomLimits || _dailyQuotaEnabled) &&
        !(_settingsFormKey.currentState?.validate() ?? false)) {
      return;
    }

    final customMax = _useCustomLimits
        ? int.tryParse(_customMaxMinutesController.text.trim())
        : null;
    final customBreak = _useCustomLimits
        ? int.tryParse(_customBreakMinutesController.text.trim())
        : null;
    final weekdayDailyLimit = int.tryParse(
      _weekdayDailyLimitController.text.trim(),
    );
    final weekendDailyLimit = int.tryParse(
      _weekendDailyLimitController.text.trim(),
    );

    setState(() {
      _isSavingSettings = true;
    });

    try {
      await FirestoreService.instance.updateDeviceSettings(
        deviceId: device.deviceId,
        customMaxContinuousMinutes: customMax,
        customResetBreakMinutes: customBreak,
        dailyQuotaEnabled: _dailyQuotaEnabled,
        weekdayDailyLimitMinutes: weekdayDailyLimit,
        weekendDailyLimitMinutes: weekendDailyLimit,
        customWeekdayQuotaMinutes: weekdayDailyLimit,
        customWeekendQuotaMinutes: weekendDailyLimit,
        curfewEnabled: _curfewEnabled,
        curfewStart: _formatTimeOfDay(_curfewStart),
        curfewEnd: _formatTimeOfDay(_curfewEnd),
        weekendCurfewStart: _formatTimeOfDay(_weekendCurfewStart),
        weekendCurfewEnd: _formatTimeOfDay(_weekendCurfewEnd),
        curfewAction: _curfewAction,
      );
      if (!mounted) {
        return;
      }
      setState(() {
        _settingsDirty = false;
        _settingsInitialized = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Đã lưu cấu hình riêng cho ${device.deviceName}.'),
        ),
      );
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text('Lưu cấu hình thất bại: $e')));
    } finally {
      if (mounted) {
        setState(() {
          _isSavingSettings = false;
        });
      }
    }
  }

  Widget _buildDetailSegmentedTabs(BuildContext context) {
    final appColors = AppColors.of(context);
    const tabs = <({IconData icon, String label})>[
      (icon: Icons.bar_chart_rounded, label: 'Thống kê'),
      (icon: Icons.event_note_rounded, label: 'Lịch trình'),
    ];

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 10),
      child: Container(
        padding: const EdgeInsets.all(4),
        decoration: BoxDecoration(
          color: appColors.subtleSurface,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: appColors.cardBorder),
        ),
        child: Row(
          children: tabs.asMap().entries.map((entry) {
            final index = entry.key;
            final tab = entry.value;
            final selected = index == _activeDetailTab;

            return Expanded(
              child: GestureDetector(
                behavior: HitTestBehavior.opaque,
                onTap: () {
                  if (_activeDetailTab != index) {
                    HapticFeedback.selectionClick();
                    setState(() {
                      _activeDetailTab = index;
                    });
                  }
                },
                child: AnimatedContainer(
                  duration: const Duration(milliseconds: 200),
                  curve: Curves.easeOutCubic,
                  padding: const EdgeInsets.symmetric(
                    horizontal: 6,
                    vertical: 9,
                  ),
                  decoration: BoxDecoration(
                    color: selected ? appColors.cardSurface : Colors.transparent,
                    borderRadius: BorderRadius.circular(12),
                    boxShadow: selected && !appColors.isDark
                        ? <BoxShadow>[
                            BoxShadow(
                              color: Colors.black.withValues(alpha: 0.06),
                              blurRadius: 8,
                              offset: const Offset(0, 2),
                            ),
                          ]
                        : null,
                  ),
                  child: Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Icon(
                        tab.icon,
                        size: 16,
                        color: selected
                            ? appColors.accent
                            : appColors.secondaryText,
                      ),
                      const SizedBox(width: 5),
                      Flexible(
                        child: Text(
                          tab.label,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: TextStyle(
                            fontSize: 12.5,
                            fontWeight: selected
                                ? FontWeight.bold
                                : FontWeight.w600,
                            color: selected
                                ? appColors.primaryText
                                : appColors.secondaryText,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            );
          }).toList(growable: false),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return StreamBuilder<GlobalConfig>(
      stream: FirestoreService.instance.watchGlobalConfig(),
      builder: (context, configSnap) {
        final config = configSnap.data ?? GlobalConfig.defaults();

        return StreamBuilder<DeviceStatus?>(
          stream: FirestoreService.instance.watchDevice(widget.deviceId),
          builder: (context, deviceSnap) {
            final device = deviceSnap.data;

            if (deviceSnap.connectionState == ConnectionState.waiting &&
                !deviceSnap.hasData) {
              return Scaffold(
                appBar: AppBar(title: const Text('Chi tiết thiết bị')),
                body: const DeviceSkeletonList(),
              );
            }

            if (deviceSnap.hasError) {
              return Scaffold(
                appBar: AppBar(title: const Text('Chi tiết thiết bị')),
                body: Center(
                  child: Padding(
                    padding: const EdgeInsets.all(24),
                    child: Text(
                      'Không thể tải thông tin thiết bị: ${deviceSnap.error}',
                      textAlign: TextAlign.center,
                    ),
                  ),
                ),
              );
            }

            if (device == null) {
              return Scaffold(
                appBar: AppBar(title: const Text('Chi tiết thiết bị')),
                body: Center(
                  child: Padding(
                    padding: const EdgeInsets.all(24),
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Icon(
                          Icons.desktop_access_disabled_rounded,
                          size: 56,
                          color: Theme.of(context).colorScheme.onSurfaceVariant,
                        ),
                        const SizedBox(height: 12),
                        const Text(
                          'Thiết bị không còn tồn tại',
                          style: TextStyle(
                            fontSize: 17,
                            fontWeight: FontWeight.bold,
                          ),
                          textAlign: TextAlign.center,
                        ),
                        const SizedBox(height: 6),
                        Text(
                          'Máy tính này đã bị xóa hoặc ngắt liên kết khỏi tài khoản.',
                          textAlign: TextAlign.center,
                          style: Theme.of(context).textTheme.bodyMedium
                              ?.copyWith(
                                color: Theme.of(
                                  context,
                                ).colorScheme.onSurfaceVariant,
                              ),
                        ),
                        const SizedBox(height: 16),
                        FilledButton.icon(
                          onPressed: () => Navigator.of(context).maybePop(),
                          icon: const Icon(Icons.arrow_back_rounded),
                          label: const Text('Quay lại'),
                        ),
                      ],
                    ),
                  ),
                ),
              );
            }

            _syncSettingsFromDevice(device, config);

            final now = DateTime.now();
            _ensureDurableRangeLoaded(device, now);

            return Scaffold(
              resizeToAvoidBottomInset: false,
              appBar: AppBar(
                title: Text(device.deviceName),
                actions: [
                  IconButton(
                    icon: const Icon(Icons.more_vert_rounded),
                    tooltip: 'Thao tác nhanh & Quản lý thiết bị',
                    onPressed: () {
                      HapticFeedback.lightImpact();
                      DeviceCommandSheets.showDeviceActionsAccordionSheet(
                        context,
                        device: device,
                        config: config,
                        onRename: () => DeviceCommandSheets.showRenameDialog(
                          context,
                          device,
                        ),
                        onDelete: () => Navigator.of(context).maybePop(),
                        onSendingChanged: _setSending,
                      );
                    },
                  ),
                ],
              ),
              body: Column(
                children: [
                  _buildDetailSegmentedTabs(context),
                  Expanded(
                    child: IndexedStack(
                      index: _activeDetailTab.clamp(0, 1),
                      children: [
                        ListView(
                          padding: const EdgeInsets.fromLTRB(14, 4, 14, 20),
                          children: [
                            if (device.latestWeeklyDigest != null) ...[
                              _buildWeeklyDigestBlock(
                                context: context,
                                digest: device.latestWeeklyDigest!,
                              ),
                              const SizedBox(height: 10),
                            ],
                            _buildDurableHistoryRangeBlock(
                              context: context,
                              device: device,
                              now: now,
                            ),
                            const SizedBox(height: 10),
                            _buildDailyScreenTimeBlock(
                              context: context,
                              device: device,
                              now: now,
                            ),
                          ],
                        ),
                        ListView(
                          padding: const EdgeInsets.fromLTRB(14, 4, 14, 20),
                          children: [
                            _buildScheduleInheritanceCard(
                              context: context,
                              device: device,
                              config: config,
                            ),
                            const SizedBox(height: 10),
                            _buildPerAppLimitsBlock(
                              context: context,
                              device: device,
                            ),
                            const SizedBox(height: 10),
                            _buildFocusSchedulesBlock(
                              context: context,
                              device: device,
                              config: config,
                              now: now,
                            ),
                            const SizedBox(height: 10),
                            _buildDeviceSettingsBlock(
                              context: context,
                              device: device,
                              config: config,
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            );
          },
        );
      },
    );
  }

  ({String fromDate, String toDate, List<String> expectedDates})
  _resolveHistoryRange(DateTime now) {
    final fmt = DateFormat('yyyy-MM-dd');
    final today = DateTime(now.year, now.month, now.day);
    if (_historyRangePreset == 'custom' && _customHistoryDate != null) {
      final key = fmt.format(_customHistoryDate!);
      return (fromDate: key, toDate: key, expectedDates: <String>[key]);
    }
    if (_historyRangePreset == 'prev_month') {
      final firstOfThisMonth = DateTime(today.year, today.month, 1);
      final lastOfPrev = firstOfThisMonth.subtract(const Duration(days: 1));
      final firstOfPrev = DateTime(lastOfPrev.year, lastOfPrev.month, 1);
      final dates = <String>[];
      for (var d = firstOfPrev;
          !d.isAfter(lastOfPrev);
          d = d.add(const Duration(days: 1))) {
        dates.add(fmt.format(d));
      }
      return (
        fromDate: fmt.format(firstOfPrev),
        toDate: fmt.format(lastOfPrev),
        expectedDates: dates,
      );
    }
    final count = _historyRangePreset == '30d' ? 30 : 7;
    final start = today.subtract(Duration(days: count - 1));
    final dates = <String>[];
    for (var i = 0; i < count; i++) {
      dates.add(fmt.format(start.add(Duration(days: i))));
    }
    return (
      fromDate: dates.first,
      toDate: dates.last,
      expectedDates: dates,
    );
  }

  void _ensureDurableRangeLoaded(DeviceStatus device, DateTime now) {
    final range = _resolveHistoryRange(now);
    final key = '${device.deviceId}|${range.fromDate}|${range.toDate}';
    if (_loadedRangeKey == key || _loadingDurableRange) {
      return;
    }
    _loadedRangeKey = key;
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      if (!mounted) return;
      setState(() => _loadingDurableRange = true);
      try {
        final data = await FirestoreService.instance.getDailyStatsRange(
          device,
          fromDate: range.fromDate,
          toDate: range.toDate,
        );
        if (!mounted) return;
        setState(() {
          _durableRangeMap = data;
          _loadingDurableRange = false;
        });
      } catch (_) {
        if (mounted) {
          setState(() => _loadingDurableRange = false);
        }
      }
    });
  }

  Widget _buildDurableHistoryRangeBlock({
    required BuildContext context,
    required DeviceStatus device,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final range = _resolveHistoryRange(now);
    final totalSec = _durableRangeMap.values.fold<int>(
      0,
      (sum, r) => sum + r.activeSeconds,
    );
    final totalBlocked = _durableRangeMap.values.fold<int>(
      0,
      (sum, r) => sum + r.blockedCount,
    );
    final totalMins = (totalSec / 60).round();
    final hasLegacyOnly =
        _durableRangeMap.values.any((r) => r.isFromLegacyWeeklyHistory);

    // Aggregate apps across the selected range
    final appTotals = <String, int>{};
    for (final rec in _durableRangeMap.values) {
      rec.appUsage.forEach((app, sec) {
        if (sec > 0) appTotals[app] = (appTotals[app] ?? 0) + sec;
      });
    }
    final sortedApps = appTotals.entries.toList()
      ..sort((a, b) => b.value.compareTo(a.value));
    final displayedApps = _showAllAppsForSelectedDay
        ? sortedApps
        : sortedApps.take(5).toList();

    final isOnline = device.isEffectivelyOnline(now);
    final singleCustomDate =
        _historyRangePreset == 'custom' && _customHistoryDate != null
        ? DateFormat('yyyy-MM-dd').format(_customHistoryDate!)
        : null;
    final customRec =
        singleCustomDate != null ? _durableRangeMap[singleCustomDate] : null;
    String emptyOrStateLabel() {
      if (singleCustomDate != null) {
        if (customRec != null) {
          return customRec.activeSeconds == 0
              ? '0 phút (đã xác nhận)'
              : '${(customRec.activeSeconds / 60).round()} phút • ${customRec.blockedCount} lượt chặn';
        }
        final isRecent =
            now.difference(_customHistoryDate!).inDays.abs() <= 2;
        return (!isOnline && isRecent) ? 'Chưa đồng bộ' : 'Không có dữ liệu';
      }
      if (_durableRangeMap.isEmpty) {
        return !isOnline ? 'Chưa đồng bộ' : 'Không có dữ liệu';
      }
      return '${_durableRangeMap.length}/${range.expectedDates.length} ngày có dữ liệu • Tổng ${totalMins}p • $totalBlocked lượt chặn';
    }

    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: appColors.cardSurface,
        borderRadius: BorderRadius.circular(18),
        border: Border.all(color: appColors.cardBorder),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.history_rounded, color: appColors.accent, size: 20),
              const SizedBox(width: 8),
              const Expanded(
                child: Text(
                  'Lịch sử sử dụng bền vững',
                  style: TextStyle(fontWeight: FontWeight.bold, fontSize: 15),
                ),
              ),
              if (_loadingDurableRange)
                const SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
            ],
          ),
          const SizedBox(height: 10),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                for (final item in const [
                  ('7d', '7 ngày'),
                  ('30d', '30 ngày'),
                  ('prev_month', 'Tháng trước'),
                  ('custom', 'Chọn ngày'),
                ])
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: ChoiceChip(
                      label: Text(
                        item.$1 == 'custom' && _customHistoryDate != null
                            ? DateFormat('dd/MM/yyyy')
                                  .format(_customHistoryDate!)
                            : item.$2,
                      ),
                      selected: _historyRangePreset == item.$1,
                      onSelected: (_) async {
                        if (item.$1 == 'custom') {
                          final picked = await showDatePicker(
                            context: context,
                            initialDate: _customHistoryDate ?? now,
                            firstDate: DateTime(2024, 1, 1),
                            lastDate: now,
                          );
                          if (picked == null || !mounted) return;
                          setState(() {
                            _historyRangePreset = 'custom';
                            _customHistoryDate = picked;
                            _loadedRangeKey = '';
                            _showAllAppsForSelectedDay = false;
                          });
                        } else {
                          setState(() {
                            _historyRangePreset = item.$1;
                            _loadedRangeKey = '';
                            _showAllAppsForSelectedDay = false;
                          });
                        }
                      },
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(height: 10),
          Text(
            emptyOrStateLabel(),
            style: TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w600,
              color: appColors.primaryText,
            ),
          ),
          if (hasLegacyOnly) ...[
            const SizedBox(height: 4),
            Text(
              'Lưu ý: Dữ liệu từ bản PC cũ chỉ lưu tối đa 12 ứng dụng/ngày.',
              style: TextStyle(fontSize: 11.5, color: appColors.secondaryText),
            ),
          ],
          if (displayedApps.isNotEmpty) ...[
            const SizedBox(height: 10),
            for (final app in displayedApps)
              Padding(
                padding: const EdgeInsets.only(bottom: 6),
                child: Row(
                  children: [
                    Expanded(
                      child: Text(
                        app.key,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(fontSize: 13),
                      ),
                    ),
                    Text(
                      '${(app.value / 60).round()}p (${totalSec > 0 ? ((app.value * 100) / totalSec).round() : 0}% / ${totalMins}p)',
                      style: AppTheme.tabular(
                        TextStyle(
                          fontSize: 12.5,
                          color: appColors.secondaryText,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            if (sortedApps.length > 5)
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton(
                  onPressed: () => setState(
                    () => _showAllAppsForSelectedDay =
                        !_showAllAppsForSelectedDay,
                  ),
                  child: Text(
                    _showAllAppsForSelectedDay
                        ? 'Thu gọn'
                        : 'Xem thêm (${sortedApps.length - 5} ứng dụng)',
                  ),
                ),
              ),
          ],
        ],
      ),
    );
  }

  Widget _buildScheduleInheritanceCard({
    required BuildContext context,
    required DeviceStatus device,
    required GlobalConfig config,
  }) {
    final appColors = AppColors.of(context);
    final hasCustom = device.hasCustomScheduleOverrides;
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: appColors.cardSurface,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: appColors.cardBorder),
      ),
      child: Row(
        children: [
          Icon(
            hasCustom ? Icons.tune_rounded : Icons.sync_rounded,
            color: hasCustom ? AppColors.amber : AppColors.emerald,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  hasCustom
                      ? 'Đang dùng cấu hình riêng cho máy này'
                      : 'Kế thừa quy định chung của gia đình',
                  style: const TextStyle(
                    fontWeight: FontWeight.bold,
                    fontSize: 13.5,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  hasCustom
                      ? 'Chỉnh quy định chung ở tab Bảo vệ sẽ không tự ghi đè cấu hình riêng của máy này.'
                      : 'Mặc định dùng hạn mức phiên ${config.maxContinuousMinutes}p / nghỉ ${config.resetBreakMinutes}p từ tab Bảo vệ.',
                  style: TextStyle(
                    fontSize: 12,
                    color: appColors.secondaryText,
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  // ignore: unused_element
  Widget _buildLiveStatusBlock({
    required BuildContext context,
    required DeviceStatus device,
    required GlobalConfig config,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;
    final online = device.isEffectivelyOnline(now);
    final needsAttention = device.needsAttention;
    final isRequestingExtra = online && device.extraTimeRequestedAt != null;
    final isAlertHighlight = online && needsAttention;
    final effectiveMaxMinutes = device.effectiveMaxContinuousMinutes(
      config.maxContinuousMinutes,
    );
    final effectiveBreakMinutes = device.effectiveResetBreakMinutes(
      config.resetBreakMinutes,
    );
    final limitSec = device.limitSeconds(effectiveMaxMinutes);
    final progress = device.progress(effectiveMaxMinutes);

    final heartbeatText = device.lastHeartbeat != null
        ? DateFormat('HH:mm:ss dd/MM').format(device.lastHeartbeat!.toLocal())
        : 'Chưa có tín hiệu';
    final usedMinutes = (device.activeSeconds < 0 ? 0 : device.activeSeconds) ~/ 60;
    final offlineTimeLabel = device.lastHeartbeat != null
        ? DateFormat('HH:mm dd/MM').format(device.lastHeartbeat!.toLocal())
        : 'Không rõ';

    final appLabel = device.currentApp.isEmpty
        ? 'Không có ứng dụng giải trí'
        : (device.currentWindowTitle.isEmpty
              ? device.currentApp
              : '${device.currentApp} — ${device.currentWindowTitle}');

    return Container(
      decoration: appColors.cardDecoration(
        borderColor: isRequestingExtra
            ? AppColors.amber
            : isAlertHighlight
            ? AppColors.coral
            : appColors.cardBorder,
        borderWidth: isAlertHighlight ? 2.0 : 1.0,
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                PulsingStatusDot(isOnline: online, size: 10),
                const SizedBox(width: 10),
                Expanded(
                  child: Text(
                    device.deviceName,
                    style: textTheme.titleLarge?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                ),
                IconButton(
                  tooltip: 'Đổi tên máy',
                  onPressed: _isSendingCommand
                      ? null
                      : () => DeviceCommandSheets.showRenameDialog(
                          context,
                          device,
                        ),
                  icon: const Icon(Icons.edit_rounded),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  decoration: BoxDecoration(
                    color: online
                        ? AppColors.emerald.withValues(alpha: 0.14)
                        : appColors.subtleSurface,
                    borderRadius: BorderRadius.circular(999),
                  ),
                  child: Text(
                    online ? 'Trực tuyến' : 'Ngoại tuyến',
                    style: TextStyle(
                      fontSize: 12,
                      fontWeight: FontWeight.w700,
                      color: online
                          ? (appColors.isDark
                                ? const Color(0xFF34D399)
                                : const Color(0xFF047857))
                          : appColors.secondaryText,
                    ),
                  ),
                ),
              ],
            ),
            if (device.isLockedByParent) ...[
              const SizedBox(height: 8),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 10,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: colorScheme.secondaryContainer,
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Icon(
                      Icons.lock_rounded,
                      size: 16,
                      color: colorScheme.onSecondaryContainer,
                    ),
                    const SizedBox(width: 6),
                    Text(
                      'Đang khóa tạm thời bởi phụ huynh',
                      style: textTheme.labelMedium?.copyWith(
                        color: colorScheme.onSecondaryContainer,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
            ],
            if (device.isInExamMode(now)) ...[
              const SizedBox(height: 8),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: const Color(0xFF0D9488).withValues(
                    alpha: appColors.isDark ? 0.24 : 0.12,
                  ),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.workspace_premium_rounded,
                      size: 16,
                      color: Color(0xFF0D9488),
                    ),
                    const SizedBox(width: 6),
                    Flexible(
                      child: Text(
                        device.examModeUntilUtc != null
                            ? 'Đang ở Chế độ Mùa thi — còn ${device.remainingExamModeMinutes(now)} phút'
                            : 'Đang ở Chế độ Mùa thi (không giới hạn)',
                        style: AppTheme.tabular(
                          textTheme.labelMedium?.copyWith(
                            color: const Color(0xFF0D9488),
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
            if (device.isInFocusMode(now)) ...[
              const SizedBox(height: 8),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: const Color(0xFF7C3AED).withValues(
                    alpha: appColors.isDark ? 0.24 : 0.12,
                  ),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.menu_book_rounded,
                      size: 16,
                      color: Color(0xFF7C3AED),
                    ),
                    const SizedBox(width: 6),
                    Text(
                      device.remainingFocusMinutes(now) > 0
                          ? 'Đang trong giờ học bài — còn ${device.remainingFocusMinutes(now)} phút'
                          : 'Đang trong giờ học bài theo lịch tuần',
                      style: AppTheme.tabular(
                        textTheme.labelMedium?.copyWith(
                          color: const Color(0xFF7C3AED),
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
            if (device.isInParentMode(now)) ...[
              const SizedBox(height: 8),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: const Color(0xFF2563EB).withValues(
                    alpha: appColors.isDark ? 0.24 : 0.12,
                  ),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.supervisor_account_rounded,
                      size: 16,
                      color: Color(0xFF2563EB),
                    ),
                    const SizedBox(width: 6),
                    Text(
                      'Chế độ Bố/mẹ đến ${DateFormat('HH:mm').format(device.parentModeUntil!.toLocal())}',
                      style: AppTheme.tabular(
                        textTheme.labelMedium?.copyWith(
                          color: const Color(0xFF2563EB),
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
            if (device.lastActionSummary.isNotEmpty) ...[
              const SizedBox(height: 8),
              Row(
                children: [
                  Icon(
                    Icons.history_rounded,
                    size: 15,
                    color: appColors.secondaryText,
                  ),
                  const SizedBox(width: 6),
                  Expanded(
                    child: Text(
                      device.lastActionSummary,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                        fontStyle: FontStyle.italic,
                      ),
                    ),
                  ),
                ],
              ),
            ],
            const SizedBox(height: 6),
            Text(
              'Tín hiệu cuối: $heartbeatText',
              style: AppTheme.tabular(
                textTheme.bodySmall?.copyWith(color: appColors.secondaryText),
              ),
            ),
            const SizedBox(height: 12),
            Container(
              width: double.infinity,
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: appColors.subtleSurface.withValues(alpha: 0.65),
                borderRadius: BorderRadius.circular(16),
              ),
              child: Row(
                children: [
                  AppContextBadge(
                    appName: device.currentApp,
                    windowTitle: device.currentWindowTitle,
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Text(
                      appLabel,
                      maxLines: 3,
                      overflow: TextOverflow.ellipsis,
                      style: textTheme.bodyMedium?.copyWith(
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Text(
                  'Đã dùng: ${DeviceCommandSheets.formatDuration(device.activeSeconds)}',
                  style: AppTheme.tabular(
                    textTheme.bodyMedium?.copyWith(fontWeight: FontWeight.bold),
                  ),
                ),
                Flexible(
                  child: Text(
                    device.bonusSeconds > 0
                        ? 'Giới hạn: ${DeviceCommandSheets.formatDuration(limitSec)} (+${device.bonusSeconds ~/ 60}p)'
                        : 'Giới hạn: ${DeviceCommandSheets.formatDuration(limitSec)}',
                    textAlign: TextAlign.end,
                    style: AppTheme.tabular(
                      textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 8),
            GradientProgressBar(value: progress, isOnline: online),
            const SizedBox(height: 8),
            Text(
              online
                  ? 'Thời gian đang nghỉ: ${DeviceCommandSheets.formatDuration(device.breakSeconds)} / $effectiveBreakMinutes phút để đặt lại'
                  : 'Phiên cuối: $usedMinutes phút — Đã tắt lúc $offlineTimeLabel',
              style: AppTheme.tabular(
                textTheme.bodySmall?.copyWith(color: appColors.secondaryText),
              ),
            ),
            if (device.activePendingApprovalRequests.isNotEmpty) ...[
              const SizedBox(height: 14),
              ...device.activePendingApprovalRequests.map(
                (req) => Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: ApprovalRequestCard(
                    request: req,
                    enabled: !_isSendingCommand,
                    onDecision: (decision) =>
                        DeviceCommandSheets.resolveApprovalRequest(
                          context,
                          device: device,
                          request: req,
                          decision: decision,
                          onSendingChanged: _setSending,
                        ),
                  ),
                ),
              ),
            ],
            if (online && needsAttention) ...[
              const SizedBox(height: 14),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(
                  color: colorScheme.errorContainer,
                  borderRadius: BorderRadius.circular(14),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Icon(
                          Icons.notifications_active_rounded,
                          color: colorScheme.onErrorContainer,
                          size: 20,
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                            device.extraTimeRequestedAt != null
                                ? 'Bé đang xin thêm giờ giải trí!'
                                : 'Máy đang hiển thị cảnh báo hết giờ',
                            style: textTheme.titleSmall?.copyWith(
                              color: colorScheme.onErrorContainer,
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        Expanded(
                          child: FilledButton.icon(
                            onPressed: _isSendingCommand
                                ? null
                                : () => DeviceCommandSheets.showGrantTimeSheet(
                                    context,
                                    device,
                                    onSendingChanged: _setSending,
                                  ),
                            icon: const Icon(Icons.more_time_rounded, size: 18),
                            style: FilledButton.styleFrom(
                              minimumSize: const Size.fromHeight(44),
                            ),
                            label: const Text('Cho thêm giờ'),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: OutlinedButton(
                            onPressed: _isSendingCommand
                                ? null
                                : () => DeviceCommandSheets.showDenyDialog(
                                    context,
                                    device,
                                    onSendingChanged: _setSending,
                                  ),
                            style: OutlinedButton.styleFrom(
                              minimumSize: const Size.fromHeight(44),
                              foregroundColor: colorScheme.error,
                              side: BorderSide(color: colorScheme.error),
                            ),
                            child: const Text('Từ chối'),
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }

  // ignore: unused_element
  Widget _buildQuickControlsBlock({
    required BuildContext context,
    required DeviceStatus device,
    required GlobalConfig config,
    required DateTime now,
    required int? remainingShutdownSeconds,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final online = device.isEffectivelyOnline(now);
    final isLocked = device.isLockedByParent;
    final isExamMode = device.isInExamMode(now);

    return Container(
      decoration: appColors.cardDecoration(),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Điều khiển nhanh',
              style: textTheme.titleMedium?.copyWith(fontWeight: FontWeight.bold),
            ),
            if (remainingShutdownSeconds != null) ...[
              const SizedBox(height: 12),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(
                  color: AppColors.coral.withValues(alpha: 0.14),
                  borderRadius: BorderRadius.circular(16),
                  border: Border.all(
                    color: AppColors.coral.withValues(alpha: 0.4),
                  ),
                ),
                child: Row(
                  children: [
                    const Icon(Icons.timer_rounded, color: AppColors.coral),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Text(
                        'Đang đếm ngược tắt máy (${remainingShutdownSeconds}s)',
                        style: AppTheme.tabular(
                          textTheme.titleSmall?.copyWith(
                            color: AppColors.coral,
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                      ),
                    ),
                    FilledButton(
                      onPressed: _isSendingCommand
                          ? null
                          : () => _handleCancelShutdown(device),
                      style: FilledButton.styleFrom(
                        backgroundColor: AppColors.coral,
                        foregroundColor: Colors.white,
                      ),
                      child: const Text('Hủy tắt máy'),
                    ),
                  ],
                ),
              ),
            ],
            const SizedBox(height: 14),
            _BentoControlTile(
              icon: (device.focusModeUntil != null &&
                      device.focusModeUntil!.isAfter(now))
                  ? Icons.stop_circle_rounded
                  : Icons.menu_book_rounded,
              label: (device.focusModeUntil != null &&
                      device.focusModeUntil!.isAfter(now))
                  ? 'Kết thúc Giờ học bài ngay'
                  : 'Giờ học bài (Focus Mode)',
              subtitle: (device.focusModeUntil != null &&
                      device.focusModeUntil!.isAfter(now))
                  ? 'Đang bật — còn ${device.remainingFocusMinutes(now)} phút (chạm để tắt)'
                  : device.isAutoFocusScheduleActive(now)
                  ? 'Đang chạy theo lịch tuần (chạm để bật thêm thủ công)'
                  : 'Chọn nhanh 30p / 45p / 60p / 90p chặn giải trí',
              accentColor: const Color(0xFF7C3AED),
              enabled: !_isSendingCommand,
              fullWidth: true,
              onTap: () => _handleFocusModeTap(device, now),
            ),
            const SizedBox(height: 10),
            Container(
              decoration: BoxDecoration(
                color: const Color(0xFF0D9488).withValues(
                  alpha: appColors.isDark ? 0.16 : 0.08,
                ),
                borderRadius: BorderRadius.circular(18),
                border: Border.all(
                  color: const Color(0xFF0D9488).withValues(
                    alpha: isExamMode ? 0.65 : 0.28,
                  ),
                  width: isExamMode ? 1.5 : 1.0,
                ),
              ),
              child: Column(
                children: [
                  _BentoControlTile(
                    icon: isExamMode
                        ? Icons.stop_circle_rounded
                        : Icons.workspace_premium_rounded,
                    label: isExamMode
                        ? 'Mùa thi — Đang bật (chạm để chỉnh / tắt)'
                        : 'Mùa thi — Chỉ cho phép',
                    subtitle: isExamMode
                        ? (device.examModeUntilUtc != null
                              ? 'Chỉ mở ${config.examAllowedDomains.length} trang học tập — còn ${device.remainingExamModeMinutes(now)} phút'
                              : 'Chỉ mở ${config.examAllowedDomains.length} trang học tập (không giới hạn)')
                        : 'Chặn toàn bộ web khác, chỉ mở ${config.examAllowedDomains.length} trang thi/học',
                    accentColor: const Color(0xFF0D9488),
                    enabled: !_isSendingCommand,
                    fullWidth: true,
                    onTap: () => DeviceCommandSheets.showExamModeSheet(
                      context,
                      device,
                      config,
                      onSendingChanged: _setSending,
                    ),
                  ),
                  Padding(
                    padding: const EdgeInsets.fromLTRB(12, 0, 12, 10),
                    child: Row(
                      children: [
                        Expanded(
                          child: Text(
                            config.examAllowedDomains.take(3).join(', ') +
                                (config.examAllowedDomains.length > 3
                                    ? ' +${config.examAllowedDomains.length - 3}'
                                    : ''),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: textTheme.labelSmall?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          ),
                        ),
                        TextButton.icon(
                          onPressed: _isSendingCommand
                              ? null
                              : () => DeviceCommandSheets
                                    .showExamAllowedDomainsSheet(
                                      context,
                                      config,
                                    ),
                          style: TextButton.styleFrom(
                            visualDensity: VisualDensity.compact,
                            foregroundColor: const Color(0xFF0D9488),
                          ),
                          icon: const Icon(Icons.edit_note_rounded, size: 18),
                          label: const Text('Trang cho phép'),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 10),
            _BentoControlTile(
              icon: Icons.supervisor_account_rounded,
              label: 'Bố/mẹ dùng máy',
              subtitle: device.isInParentMode(now)
                  ? 'Đang bật đến ${DateFormat('HH:mm').format(device.parentModeUntil!.toLocal())} (chạm để gia hạn hoặc tắt)'
                  : 'Tạm bỏ giới hạn 30p / 60p / 120p khi bố/mẹ dùng PC',
              accentColor: const Color(0xFF2563EB),
              enabled: !_isSendingCommand,
              fullWidth: true,
              onTap: () => DeviceCommandSheets.showParentModeSheet(
                context,
                device,
                onSendingChanged: _setSending,
              ),
            ),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: _BentoControlTile(
                    icon: Icons.more_time_rounded,
                    label: 'Cho thêm giờ',
                    subtitle: 'Gia hạn nhanh',
                    accentColor: appColors.accent,
                    enabled: !_isSendingCommand,
                    onTap: () => DeviceCommandSheets.showGrantTimeSheet(
                      context,
                      device,
                      onSendingChanged: _setSending,
                    ),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: _BentoControlTile(
                    icon: Icons.chat_bubble_rounded,
                    label: 'Gửi lời nhắn',
                    subtitle: 'Hiện lên màn hình',
                    accentColor: const Color(0xFF2563EB),
                    enabled: !_isSendingCommand,
                    onTap: () => DeviceCommandSheets.showSendMessageSheet(
                      context,
                      device,
                      onSendingChanged: _setSending,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: _BentoControlTile(
                    icon: Icons.restart_alt_rounded,
                    label: 'Đặt lại bộ đếm',
                    subtitle: 'Về 0 phút chơi',
                    accentColor: AppColors.amber,
                    enabled: !_isSendingCommand,
                    onTap: () => _confirmAndResetTimer(device),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: _BentoControlTile(
                    icon: isLocked
                        ? Icons.lock_open_rounded
                        : Icons.lock_rounded,
                    label: isLocked ? 'Mở khóa máy' : 'Khóa tạm thời',
                    subtitle: isLocked ? 'Cho phép dùng lại' : 'Khóa ngay lập tức',
                    accentColor: isLocked ? AppColors.emerald : const Color(0xFF7C3AED),
                    enabled: !_isSendingCommand,
                    onTap: () => _handleLockToggle(device),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            _BentoControlTile(
              icon: Icons.power_settings_new_rounded,
              label: remainingShutdownSeconds != null
                  ? 'Tắt máy từ xa (Đang đếm ngược ${remainingShutdownSeconds}s)'
                  : 'Tắt máy từ xa',
              subtitle: remainingShutdownSeconds != null
                  ? 'Chạm để hủy hẹn tắt máy hoặc đặt lại thời gian'
                  : (online
                        ? 'Đếm ngược 60s / 10s rồi tự động tắt máy'
                        : 'Chỉ khả dụng khi máy đang Trực tuyến'),
              accentColor: AppColors.coral,
              enabled: (online || remainingShutdownSeconds != null) &&
                  !_isSendingCommand,
              fullWidth: true,
              onTap: () => _handleShutdown(device),
            ),
          ],
        ),
      ),
    );
  }

  // ignore: unused_element
  Widget _buildTodayOnlyBlock({
    required BuildContext context,
    required DeviceStatus device,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final active = device.activeTodayOverride(now);
    const todayBlue = Color(0xFF0284C7);

    final activeSummaryParts = <String>[];
    if (active != null) {
      if (active.extraQuotaMinutes > 0) {
        activeSummaryParts.add('+${active.extraQuotaMinutes}p hạn mức ngày');
      }
      if (active.disableBedtimeToday) {
        activeSummaryParts.add('Miễn giờ ngủ tối nay');
      } else if (active.bedtimeExtensionMinutes > 0) {
        activeSummaryParts.add('Nới giờ ngủ +${active.bedtimeExtensionMinutes}p');
      }
    }

    return Container(
      decoration: appColors.cardDecoration(
        borderColor: active != null
            ? todayBlue.withValues(alpha: 0.55)
            : appColors.cardBorder,
        borderWidth: active != null ? 1.5 : 1.0,
      ),
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 40,
                height: 40,
                decoration: BoxDecoration(
                  color: todayBlue.withValues(alpha: 0.14),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: const Icon(
                  Icons.today_rounded,
                  color: todayBlue,
                  size: 22,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Chỉ hôm nay thôi',
                      style: textTheme.titleMedium?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    Text(
                      'Tự hết hạn sau 00:00 — không làm thay đổi lịch gốc.',
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          if (activeSummaryParts.isNotEmpty) ...[
            const SizedBox(height: 10),
            Container(
              width: double.infinity,
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              decoration: BoxDecoration(
                color: todayBlue.withValues(
                  alpha: appColors.isDark ? 0.22 : 0.10,
                ),
                borderRadius: BorderRadius.circular(12),
              ),
              child: Text(
                'Đang áp dụng hôm nay: ${activeSummaryParts.join(' • ')}',
                style: textTheme.labelMedium?.copyWith(
                  color: todayBlue,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
          ],
          const SizedBox(height: 12),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              ActionChip(
                avatar: const Icon(Icons.add_alarm_rounded, size: 17),
                label: const Text('+30p hôm nay'),
                onPressed: _isSendingCommand
                    ? null
                    : () => _applyTodayOverride(
                        device,
                        addExtraQuotaMinutes: 30,
                      ),
              ),
              ActionChip(
                avatar: const Icon(Icons.more_time_rounded, size: 17),
                label: const Text('+60p hôm nay'),
                onPressed: _isSendingCommand
                    ? null
                    : () => _applyTodayOverride(
                        device,
                        addExtraQuotaMinutes: 60,
                      ),
              ),
              ActionChip(
                avatar: const Icon(Icons.bedtime_rounded, size: 17),
                label: const Text('Nới giờ ngủ +30p'),
                onPressed: _isSendingCommand
                    ? null
                    : () => _applyTodayOverride(
                        device,
                        addBedtimeExtensionMinutes: 30,
                        disableBedtimeToday: false,
                      ),
              ),
              FilterChip(
                avatar: const Icon(Icons.nights_stay_outlined, size: 17),
                label: const Text('Miễn giờ ngủ tối nay'),
                selected: active?.disableBedtimeToday == true,
                onSelected: _isSendingCommand
                    ? null
                    : (val) => _applyTodayOverride(
                        device,
                        disableBedtimeToday: val,
                      ),
              ),
              if (active != null)
                ActionChip(
                  avatar: const Icon(
                    Icons.restart_alt_rounded,
                    size: 17,
                    color: AppColors.coral,
                  ),
                  label: const Text(
                    'Đặt lại về lịch gốc',
                    style: TextStyle(color: AppColors.coral),
                  ),
                  onPressed: _isSendingCommand
                      ? null
                      : () => _applyTodayOverride(device, resetAll: true),
                ),
            ],
          ),
        ],
      ),
    );
  }

  Widget _buildPerAppLimitsBlock({
    required BuildContext context,
    required DeviceStatus device,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final limits = device.perAppLimits.entries.toList()
      ..sort((a, b) => a.key.compareTo(b.key));

    // Case-insensitive lookup for today's app usage seconds.
    final usageLower = <String, int>{};
    device.dailyAppUsage.forEach((rawKey, seconds) {
      final norm = rawKey
          .trim()
          .toLowerCase()
          .replaceAll(RegExp(r'\.exe$'), '');
      usageLower[norm] = (usageLower[norm] ?? 0) + seconds;
    });

    return Container(
      decoration: appColors.cardDecoration(),
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 40,
                height: 40,
                decoration: BoxDecoration(
                  color: appColors.accent.withValues(alpha: 0.14),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Icon(
                  Icons.app_blocking_rounded,
                  color: appColors.accent,
                  size: 22,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Hạn mức riêng từng ứng dụng',
                      style: textTheme.titleMedium?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    Text(
                      'Đặt giới hạn phút/ngày riêng cho game hoặc app (VD: Roblox 30p).',
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                  ],
                ),
              ),
              FilledButton.tonalIcon(
                onPressed: _isSendingCommand
                    ? null
                    : () => _showPerAppLimitDialog(device),
                icon: const Icon(Icons.add_rounded, size: 18),
                label: const Text('Thêm'),
              ),
            ],
          ),
          const SizedBox(height: 12),
          if (limits.isEmpty)
            Container(
              width: double.infinity,
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: appColors.subtleSurface.withValues(alpha: 0.55),
                borderRadius: BorderRadius.circular(14),
              ),
              child: Text(
                'Chưa có hạn mức riêng cho ứng dụng nào. Nhấn "Thêm" để chọn ứng dụng từ danh sách hôm nay hoặc nhập tên tiến trình.',
                style: textTheme.bodySmall?.copyWith(
                  color: appColors.secondaryText,
                ),
              ),
            )
          else
            Column(
              children: limits
                  .map((entry) {
                    final appKey = entry.key;
                    final limitMinutes = entry.value;
                    final usedSec = usageLower[appKey.toLowerCase()] ?? 0;
                    final usedMins = usedSec ~/ 60;
                    final ratio = limitMinutes > 0
                        ? (usedSec / (limitMinutes * 60)).clamp(0.0, 1.0)
                        : 0.0;
                    final barColor = ratio >= 1.0
                        ? AppColors.coral
                        : ratio >= 0.8
                        ? AppColors.amber
                        : AppColors.emerald;

                    return Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: Container(
                        padding: const EdgeInsets.all(12),
                        decoration: BoxDecoration(
                          color: appColors.subtleSurface.withValues(alpha: 0.6),
                          borderRadius: BorderRadius.circular(14),
                          border: Border.all(color: appColors.cardBorder),
                        ),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              children: [
                                Expanded(
                                  child: Text(
                                    appKey,
                                    maxLines: 1,
                                    overflow: TextOverflow.ellipsis,
                                    style: textTheme.titleSmall?.copyWith(
                                      fontWeight: FontWeight.bold,
                                    ),
                                  ),
                                ),
                                Text(
                                  '$usedMins / $limitMinutes phút',
                                  style: AppTheme.tabular(
                                    textTheme.labelMedium?.copyWith(
                                      color: barColor,
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                ),
                                IconButton(
                                  tooltip: 'Sửa hạn mức',
                                  visualDensity: VisualDensity.compact,
                                  icon: const Icon(Icons.edit_rounded, size: 18),
                                  onPressed: _isSendingCommand
                                      ? null
                                      : () => _showPerAppLimitDialog(
                                          device,
                                          initialAppName: appKey,
                                          initialMinutes: limitMinutes,
                                        ),
                                ),
                                IconButton(
                                  tooltip: 'Xóa hạn mức',
                                  visualDensity: VisualDensity.compact,
                                  icon: const Icon(
                                    Icons.delete_outline_rounded,
                                    size: 18,
                                    color: AppColors.coral,
                                  ),
                                  onPressed: _isSendingCommand
                                      ? null
                                      : () {
                                          final next = Map<String, int>.from(
                                            device.perAppLimits,
                                          )..remove(appKey);
                                          _savePerAppLimits(
                                            device,
                                            next,
                                            'Đã xóa hạn mức riêng của "$appKey".',
                                          );
                                        },
                                ),
                              ],
                            ),
                            const SizedBox(height: 6),
                            ClipRRect(
                              borderRadius: BorderRadius.circular(999),
                              child: LinearProgressIndicator(
                                value: ratio,
                                minHeight: 7,
                                backgroundColor: appColors.cardBorder,
                                valueColor: AlwaysStoppedAnimation<Color>(
                                  barColor,
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                    );
                  })
                  .toList(growable: false),
            ),
        ],
      ),
    );
  }

  // ignore: unused_element
  Widget _buildRewardBankBlock({
    required BuildContext context,
    required DeviceStatus device,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;

    return Container(
      decoration: BoxDecoration(
        gradient: LinearGradient(
          colors: appColors.isDark
              ? const <Color>[Color(0xFF78350F), Color(0xFF92400E)]
              : const <Color>[Color(0xFFFEF3C7), Color(0xFFFDE68A)],
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
        ),
        borderRadius: BorderRadius.circular(20),
        border: Border.all(
          color: AppColors.amber.withValues(alpha: appColors.isDark ? 0.5 : 0.6),
        ),
        boxShadow: appColors.isDark
            ? const <BoxShadow>[]
            : <BoxShadow>[
                BoxShadow(
                  color: AppColors.amber.withValues(alpha: 0.18),
                  blurRadius: 16,
                  offset: const Offset(0, 6),
                ),
              ],
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(
                    color: AppColors.amber.withValues(
                      alpha: appColors.isDark ? 0.28 : 0.22,
                    ),
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: Icon(
                    Icons.savings_rounded,
                    color: appColors.isDark
                        ? const Color(0xFFFCD34D)
                        : const Color(0xFFB45309),
                    size: 24,
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Ngân hàng phút thưởng',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                          color: appColors.isDark
                              ? const Color(0xFFFEF3C7)
                              : const Color(0xFF78350F),
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        'Tích lũy phút thưởng để con đổi khi cần thêm giờ',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.isDark
                              ? const Color(0xFFFDE68A)
                              : const Color(0xFF92400E),
                        ),
                      ),
                    ],
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 12,
                    vertical: 6,
                  ),
                  decoration: BoxDecoration(
                    color: appColors.isDark
                        ? Colors.black.withValues(alpha: 0.26)
                        : Colors.white.withValues(alpha: 0.78),
                    borderRadius: BorderRadius.circular(999),
                  ),
                  child: Text(
                    '${device.rewardBankMinutes} phút',
                    style: AppTheme.tabular(
                      TextStyle(
                        fontSize: 15,
                        fontWeight: FontWeight.w800,
                        color: appColors.isDark
                            ? const Color(0xFFFCD34D)
                            : const Color(0xFFB45309),
                      ),
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 14),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                _RewardQuickChip(
                  icon: Icons.edit_note_rounded,
                  label: '+15p Xong bài tập',
                  enabled: !_isSendingCommand,
                  onTap: () => _adjustRewardBank(
                    device,
                    deltaMinutes: 15,
                    reason: 'Xong bài tập',
                  ),
                ),
                _RewardQuickChip(
                  icon: Icons.auto_stories_rounded,
                  label: '+15p Đọc sách',
                  enabled: !_isSendingCommand,
                  onTap: () => _adjustRewardBank(
                    device,
                    deltaMinutes: 15,
                    reason: 'Đọc sách',
                  ),
                ),
                _RewardQuickChip(
                  icon: Icons.cleaning_services_rounded,
                  label: '+10p Việc nhà',
                  enabled: !_isSendingCommand,
                  onTap: () => _adjustRewardBank(
                    device,
                    deltaMinutes: 10,
                    reason: 'Việc nhà',
                  ),
                ),
                _RewardQuickChip(
                  icon: Icons.tune_rounded,
                  label: '+/- Tùy chỉnh',
                  enabled: !_isSendingCommand,
                  onTap: () => _showCustomRewardDialog(device),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildWeeklyDigestBlock({
    required BuildContext context,
    required WeeklyDigest digest,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;

    final totalMins =
        digest.totalActiveMinutes < 0 ? 0 : digest.totalActiveMinutes;
    final hours = totalMins ~/ 60;
    final mins = totalMins % 60;

    final diff = digest.diffPercent;
    final Color diffColor;
    final IconData diffIcon;
    final String diffText;
    final String diffCaption;
    if (diff > 0) {
      diffColor = AppColors.coral;
      diffIcon = Icons.trending_up_rounded;
      diffText = '+$diff%';
      diffCaption = 'Tăng $diff% so với tuần trước';
    } else if (diff < 0) {
      diffColor = AppColors.emerald;
      diffIcon = Icons.trending_down_rounded;
      diffText = '$diff%';
      diffCaption = 'Giảm ${diff.abs()}% so với tuần trước';
    } else {
      diffColor = appColors.secondaryText;
      diffIcon = Icons.trending_flat_rounded;
      diffText = '0%';
      diffCaption = 'Không đổi so với tuần trước';
    }

    return Container(
      decoration: appColors.cardDecoration(),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  width: 42,
                  height: 42,
                  decoration: BoxDecoration(
                    color: appColors.accent.withValues(alpha: 0.14),
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: Icon(
                    Icons.insights_rounded,
                    color: appColors.accent,
                    size: 22,
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Tổng kết tuần ${digest.weekLabel}',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                      if (digest.generatedAt != null) ...[
                        const SizedBox(height: 2),
                        Text(
                          'Cập nhật ${DateFormat('dd/MM HH:mm').format(digest.generatedAt!.toLocal())}',
                          style: AppTheme.tabular(
                            textTheme.bodySmall?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 5,
                  ),
                  decoration: BoxDecoration(
                    color: diffColor.withValues(
                      alpha: appColors.isDark ? 0.22 : 0.12,
                    ),
                    borderRadius: BorderRadius.circular(999),
                    border: Border.all(
                      color: diffColor.withValues(alpha: 0.35),
                    ),
                  ),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(diffIcon, size: 15, color: diffColor),
                      const SizedBox(width: 4),
                      Text(
                        diffText,
                        style: AppTheme.tabular(
                          TextStyle(
                            fontSize: 12.5,
                            fontWeight: FontWeight.w800,
                            color: diffColor,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 14),
            Container(
              width: double.infinity,
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: appColors.subtleSurface.withValues(alpha: 0.65),
                borderRadius: BorderRadius.circular(16),
                border: Border.all(color: appColors.cardBorder),
              ),
              child: Row(
                children: [
                  Container(
                    width: 40,
                    height: 40,
                    decoration: BoxDecoration(
                      color: appColors.accent.withValues(alpha: 0.14),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Icon(
                      Icons.schedule_rounded,
                      color: appColors.accent,
                      size: 22,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          '$hours giờ $mins phút',
                          style: AppTheme.tabular(
                            textTheme.titleLarge?.copyWith(
                              fontWeight: FontWeight.bold,
                              color: appColors.accent,
                            ),
                          ),
                        ),
                        const SizedBox(height: 2),
                        Text(
                          diffCaption,
                          style: textTheme.bodySmall?.copyWith(
                            color: appColors.secondaryText,
                            fontWeight: FontWeight.w500,
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: _DigestBentoStatTile(
                    icon: Icons.savings_rounded,
                    color: AppColors.amber,
                    value: '${digest.rewardBankMinutes}p',
                    label: 'Phút thưởng',
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: _DigestBentoStatTile(
                    icon: Icons.gpp_good_rounded,
                    color: appColors.accent,
                    value: '${digest.blockedCount}',
                    label: 'Lượt chặn',
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: _DigestBentoStatTile(
                    icon: Icons.gpp_maybe_rounded,
                    color: digest.securityAlertCount > 0
                        ? AppColors.coral
                        : AppColors.emerald,
                    value: '${digest.securityAlertCount}',
                    label: 'Cảnh báo',
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildFocusSchedulesBlock({
    required BuildContext context,
    required DeviceStatus device,
    required GlobalConfig config,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    const focusPurple = Color(0xFF7C3AED);
    final isAutoActive = device.isAutoFocusScheduleActive(now);

    return Container(
      decoration: appColors.cardDecoration(),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Container(
                  width: 42,
                  height: 42,
                  decoration: BoxDecoration(
                    color: focusPurple.withValues(alpha: 0.14),
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: const Icon(
                    Icons.event_repeat_rounded,
                    color: focusPurple,
                    size: 22,
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Lịch "Giờ học bài" lặp theo tuần',
                        style: textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        'Tự động chặn giải trí theo khung giờ cố định',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton.tonal(
                  onPressed: _isSavingFocus
                      ? null
                      : () => _showFocusScheduleSheet(device),
                  style: FilledButton.styleFrom(
                    backgroundColor: focusPurple.withValues(
                      alpha: appColors.isDark ? 0.28 : 0.12,
                    ),
                    foregroundColor: focusPurple,
                    padding: const EdgeInsets.symmetric(
                      horizontal: 12,
                      vertical: 8,
                    ),
                    minimumSize: const Size(0, 38),
                  ),
                  child: const Text(
                    '+ Thêm lịch',
                    style: TextStyle(fontWeight: FontWeight.w700),
                  ),
                ),
              ],
            ),
            if (isAutoActive) ...[
              const SizedBox(height: 10),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                decoration: BoxDecoration(
                  color: focusPurple.withValues(
                    alpha: appColors.isDark ? 0.24 : 0.12,
                  ),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.play_circle_filled_rounded,
                      size: 16,
                      color: focusPurple,
                    ),
                    const SizedBox(width: 6),
                    Text(
                      'Đang áp dụng lịch Giờ học bài tự động',
                      style: textTheme.labelMedium?.copyWith(
                        color: focusPurple,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ],
                ),
              ),
            ],
            const SizedBox(height: 14),
            if (device.focusSchedules.isEmpty)
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: appColors.subtleSurface.withValues(alpha: 0.55),
                  borderRadius: BorderRadius.circular(16),
                  border: Border.all(color: appColors.cardBorder),
                ),
                child: Row(
                  children: [
                    Icon(
                      Icons.calendar_month_rounded,
                      size: 20,
                      color: appColors.secondaryText,
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Text(
                        'Chưa có lịch Giờ học bài tự động. Nhấn "+ Thêm lịch" để tạo lịch lặp theo tuần.',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                    ),
                  ],
                ),
              )
            else
              Column(
                children: device.focusSchedules
                    .asMap()
                    .entries
                    .map((entry) {
                      final index = entry.key;
                      final schedule = entry.value;
                      final isScheduleActive = schedule.isActiveAt(now);
                      final sortedDays = List<int>.from(schedule.daysOfWeek)
                        ..sort();

                      return Padding(
                        padding: EdgeInsets.only(
                          bottom:
                              index == device.focusSchedules.length - 1 ? 0 : 10,
                        ),
                        child: InkWell(
                          onTap: _isSavingFocus
                              ? null
                              : () => _showFocusScheduleSheet(
                                  device,
                                  existingIndex: index,
                                  existingItem: schedule,
                                ),
                          borderRadius: BorderRadius.circular(16),
                          child: Container(
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: appColors.subtleSurface.withValues(
                                alpha: 0.55,
                              ),
                              borderRadius: BorderRadius.circular(16),
                              border: Border.all(
                                color: isScheduleActive
                                    ? focusPurple
                                    : schedule.enabled
                                    ? focusPurple.withValues(alpha: 0.28)
                                    : appColors.cardBorder,
                                width: isScheduleActive ? 1.5 : 1.0,
                              ),
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  children: [
                                    Expanded(
                                      child: Row(
                                        children: [
                                          Flexible(
                                            child: Text(
                                              schedule.name,
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: textTheme.titleSmall
                                                  ?.copyWith(
                                                    fontWeight: FontWeight.bold,
                                                    color: schedule.enabled
                                                        ? null
                                                        : appColors
                                                              .secondaryText,
                                                  ),
                                            ),
                                          ),
                                          if (isScheduleActive) ...[
                                            const SizedBox(width: 8),
                                            Container(
                                              padding:
                                                  const EdgeInsets.symmetric(
                                                    horizontal: 8,
                                                    vertical: 2,
                                                  ),
                                              decoration: BoxDecoration(
                                                color: focusPurple,
                                                borderRadius:
                                                    BorderRadius.circular(999),
                                              ),
                                              child: const Text(
                                                'Đang chạy',
                                                style: TextStyle(
                                                  fontSize: 10.5,
                                                  fontWeight: FontWeight.w700,
                                                  color: Colors.white,
                                                ),
                                              ),
                                            ),
                                          ],
                                        ],
                                      ),
                                    ),
                                    Switch(
                                      value: schedule.enabled,
                                      onChanged: _isSavingFocus
                                          ? null
                                          : (val) => _toggleFocusSchedule(
                                              device,
                                              index,
                                              schedule,
                                              val,
                                            ),
                                    ),
                                    IconButton(
                                      tooltip: 'Xóa lịch',
                                      onPressed: _isSavingFocus
                                          ? null
                                          : () => _deleteFocusSchedule(
                                              device,
                                              index,
                                              schedule,
                                            ),
                                      icon: const Icon(
                                        Icons.delete_outline_rounded,
                                        color: AppColors.coral,
                                      ),
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 4),
                                Row(
                                  children: [
                                    Icon(
                                      Icons.schedule_rounded,
                                      size: 15,
                                      color: schedule.enabled
                                          ? focusPurple
                                          : appColors.secondaryText,
                                    ),
                                    const SizedBox(width: 6),
                                    Text(
                                      '${schedule.startTime} - ${schedule.endTime}',
                                      style: AppTheme.tabular(
                                        textTheme.bodyMedium?.copyWith(
                                          fontWeight: FontWeight.w700,
                                          color: schedule.enabled
                                              ? null
                                              : appColors.secondaryText,
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 8),
                                Wrap(
                                  spacing: 6,
                                  runSpacing: 6,
                                  children: sortedDays
                                      .map((day) {
                                        final label = _weekdayShortLabel(day);
                                        if (label.isEmpty) {
                                          return const SizedBox.shrink();
                                        }
                                        return Container(
                                          padding: const EdgeInsets.symmetric(
                                            horizontal: 9,
                                            vertical: 4,
                                          ),
                                          decoration: BoxDecoration(
                                            color: schedule.enabled
                                                ? focusPurple.withValues(
                                                    alpha: appColors.isDark
                                                        ? 0.25
                                                        : 0.12,
                                                  )
                                                : appColors.cardBorder
                                                      .withValues(alpha: 0.45),
                                            borderRadius: BorderRadius.circular(
                                              999,
                                            ),
                                          ),
                                          child: Text(
                                            label,
                                            style: TextStyle(
                                              fontSize: 11.5,
                                              fontWeight: FontWeight.w700,
                                              color: schedule.enabled
                                                  ? focusPurple
                                                  : appColors.secondaryText,
                                            ),
                                          ),
                                        );
                                      })
                                      .toList(growable: false),
                                ),
                              ],
                            ),
                          ),
                        ),
                      );
                    })
                    .toList(growable: false),
              ),
            const Divider(height: 24),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              secondary: Container(
                width: 40,
                height: 40,
                decoration: BoxDecoration(
                  color: AppColors.coral.withValues(alpha: 0.14),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: const Icon(
                  Icons.ondemand_video_rounded,
                  color: AppColors.coral,
                  size: 22,
                ),
              ),
              title: const Text(
                'YouTube học tập trong Giờ học bài',
                style: TextStyle(fontWeight: FontWeight.w600),
              ),
              subtitle: const Text(
                'Cho phép mở video YouTube có tiêu đề chứa từ khóa học tập khi Giờ học bài đang bật.',
              ),
              value: device.allowEducationalYoutubeInFocus,
              onChanged: _isSavingFocus
                  ? null
                  : (val) => _toggleAllowEducationalYoutube(device, val),
            ),
            const SizedBox(height: 6),
            Row(
              children: [
                OutlinedButton.icon(
                  onPressed: () =>
                      _showEducationalYoutubeKeywordsSheet(config),
                  icon: const Icon(Icons.menu_book_rounded, size: 18),
                  label: const Text('Quản lý từ khóa học tập'),
                ),
                const SizedBox(width: 10),
                Text(
                  '${config.educationalYoutubeKeywords.length} từ khóa',
                  style: AppTheme.tabular(
                    textTheme.bodySmall?.copyWith(
                      color: appColors.secondaryText,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _saveFocusSchedules(
    DeviceStatus device,
    List<FocusScheduleItem> schedules, {
    required String successMessage,
  }) async {
    setState(() {
      _isSavingFocus = true;
    });
    try {
      await FirestoreService.instance.updateFocusSchedules(
        deviceId: device.deviceId,
        schedules: schedules,
      );
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(successMessage)));
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật lịch Giờ học bài: $e')),
        );
      }
    } finally {
      if (mounted) {
        setState(() {
          _isSavingFocus = false;
        });
      }
    }
  }

  Future<void> _toggleFocusSchedule(
    DeviceStatus device,
    int index,
    FocusScheduleItem item,
    bool enabled,
  ) async {
    HapticFeedback.selectionClick();
    final updated = List<FocusScheduleItem>.from(device.focusSchedules);
    if (index < 0 || index >= updated.length) {
      return;
    }
    updated[index] = FocusScheduleItem(
      id: item.id,
      name: item.name,
      daysOfWeek: item.daysOfWeek,
      startTime: item.startTime,
      endTime: item.endTime,
      enabled: enabled,
    );
    await _saveFocusSchedules(
      device,
      updated,
      successMessage: enabled
          ? 'Đã bật lịch "${item.name}".'
          : 'Đã tạm tắt lịch "${item.name}".',
    );
  }

  Future<void> _deleteFocusSchedule(
    DeviceStatus device,
    int index,
    FocusScheduleItem item,
  ) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          icon: const Icon(
            Icons.delete_outline_rounded,
            color: AppColors.coral,
            size: 32,
          ),
          title: const Text('Xóa lịch Giờ học bài?'),
          content: Text(
            'Xóa lịch "${item.name}" (${item.startTime} - ${item.endTime})?',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Hủy'),
            ),
            FilledButton(
              onPressed: () => Navigator.of(dialogContext).pop(true),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.coral,
                foregroundColor: Colors.white,
              ),
              child: const Text('Xóa'),
            ),
          ],
        );
      },
    );

    if (confirmed != true || !mounted) {
      return;
    }

    HapticFeedback.lightImpact();
    final updated = List<FocusScheduleItem>.from(device.focusSchedules);
    if (index >= 0 && index < updated.length) {
      updated.removeAt(index);
    } else {
      updated.removeWhere((e) => e.id == item.id);
    }
    await _saveFocusSchedules(
      device,
      updated,
      successMessage: 'Đã xóa lịch "${item.name}".',
    );
  }

  Future<void> _showFocusScheduleSheet(
    DeviceStatus device, {
    int? existingIndex,
    FocusScheduleItem? existingItem,
  }) async {
    final result = await showModalBottomSheet<FocusScheduleItem>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      builder: (sheetContext) {
        return _FocusScheduleEditorSheet(existing: existingItem);
      },
    );

    if (result == null || !mounted) {
      return;
    }

    final updated = List<FocusScheduleItem>.from(device.focusSchedules);
    if (existingIndex != null &&
        existingIndex >= 0 &&
        existingIndex < updated.length) {
      updated[existingIndex] = result;
    } else {
      updated.add(result);
    }

    await _saveFocusSchedules(
      device,
      updated,
      successMessage: existingItem == null
          ? 'Đã thêm lịch "${result.name}".'
          : 'Đã cập nhật lịch "${result.name}".',
    );
  }

  Future<void> _toggleAllowEducationalYoutube(
    DeviceStatus device,
    bool allow,
  ) async {
    HapticFeedback.lightImpact();
    setState(() {
      _isSavingFocus = true;
    });
    try {
      await FirestoreService.instance.updateAllowEducationalYoutubeInFocus(
        deviceId: device.deviceId,
        allow: allow,
      );
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            allow
                ? 'Đã bật cho phép YouTube học tập trong Giờ học bài.'
                : 'Đã tắt YouTube học tập trong Giờ học bài.',
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật tùy chọn YouTube: $e')),
        );
      }
    } finally {
      if (mounted) {
        setState(() {
          _isSavingFocus = false;
        });
      }
    }
  }

  Future<void> _showEducationalYoutubeKeywordsSheet(
    GlobalConfig initialConfig,
  ) async {
    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      builder: (sheetContext) {
        return _EducationalYoutubeKeywordsSheet(initialConfig: initialConfig);
      },
    );
  }

  Widget _buildDailyScreenTimeBlock({
    required BuildContext context,
    required DeviceStatus device,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final formattedDate = _formatDailyDate(device.dailyDate, now);
    final totalActive = device.dailyTotalActiveSeconds < 0
        ? 0
        : device.dailyTotalActiveSeconds;
    final totalHours = totalActive ~/ 3600;
    final totalMinutes = (totalActive % 3600) ~/ 60;

    final sortedApps =
        device.dailyAppUsage.entries
            .where((entry) => entry.value > 0)
            .toList(growable: false)
          ..sort((a, b) => b.value.compareTo(a.value));
    final topApps = sortedApps.take(5).toList(growable: false);
    final appsSum = topApps.fold<int>(0, (sum, e) => sum + e.value);
    final denominator = totalActive > 0 ? totalActive : appsSum;

    const palette = <Color>[
      Color(0xFF4F46E5),
      Color(0xFF10B981),
      Color(0xFFF59E0B),
      Color(0xFFEC4899),
      Color(0xFF06B6D4),
    ];

    return Container(
      decoration: appColors.cardDecoration(),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              mainAxisAlignment: MainAxisAlignment.spaceBetween,
              children: [
                Text(
                  'Thống kê hôm nay',
                  style: textTheme.titleMedium?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  decoration: BoxDecoration(
                    color: appColors.subtleSurface,
                    borderRadius: BorderRadius.circular(999),
                  ),
                  child: Text(
                    formattedDate,
                    style: AppTheme.tabular(
                      textTheme.labelMedium?.copyWith(
                        color: appColors.secondaryText,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            Container(
              width: double.infinity,
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: appColors.accent.withValues(alpha: 0.10),
                borderRadius: BorderRadius.circular(16),
              ),
              child: Row(
                children: [
                  Container(
                    width: 42,
                    height: 42,
                    decoration: BoxDecoration(
                      color: appColors.accent.withValues(alpha: 0.15),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Icon(
                      Icons.bar_chart_rounded,
                      color: appColors.accent,
                      size: 24,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Tổng thời gian giải trí trong ngày',
                        style: textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        '$totalHours giờ $totalMinutes phút',
                        style: AppTheme.tabular(
                          textTheme.titleLarge?.copyWith(
                            fontWeight: FontWeight.bold,
                            color: appColors.accent,
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            const SizedBox(height: 16),
            Text(
              'Top ứng dụng sử dụng nhiều nhất',
              style: textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 12),
            if (topApps.isEmpty)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 8),
                child: Text(
                  'Chưa có dữ liệu sử dụng ứng dụng hôm nay.',
                  style: textTheme.bodyMedium?.copyWith(
                    color: appColors.secondaryText,
                  ),
                ),
              )
            else ...[
              SizedBox(
                height: 184,
                child: PieChart(
                  PieChartData(
                    sectionsSpace: 3,
                    centerSpaceRadius: 46,
                    sections: topApps.asMap().entries.map((item) {
                      final idx = item.key;
                      final entry = item.value;
                      final color = palette[idx % palette.length];
                      final ratio = denominator > 0
                          ? (entry.value / denominator).clamp(0.0, 1.0)
                          : 0.0;
                      final percent = (ratio * 100).round();
                      return PieChartSectionData(
                        color: color,
                        value: entry.value.toDouble(),
                        radius: 40,
                        title: percent >= 8 ? '$percent%' : '',
                        titleStyle: AppTheme.tabular(
                          const TextStyle(
                            fontSize: 11,
                            fontWeight: FontWeight.bold,
                            color: Colors.white,
                          ),
                        ),
                      );
                    }).toList(growable: false),
                  ),
                ),
              ),
              const SizedBox(height: 14),
              ...topApps.asMap().entries.map((item) {
                final index = item.key;
                final entry = item.value;
                final color = palette[index % palette.length];
                final ratio = denominator > 0
                    ? (entry.value / denominator).clamp(0.0, 1.0)
                    : 0.0;
                final percent = (ratio * 100).round();

                return Padding(
                  padding: EdgeInsets.only(
                    bottom: index == topApps.length - 1 ? 0 : 10,
                  ),
                  child: Row(
                    children: [
                      Container(
                        width: 10,
                        height: 10,
                        decoration: BoxDecoration(
                          color: color,
                          shape: BoxShape.circle,
                        ),
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Text(
                          entry.key,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: textTheme.bodyMedium?.copyWith(
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Text(
                        '${_formatAppDuration(entry.value)} • $percent%',
                        style: AppTheme.tabular(
                          textTheme.bodySmall?.copyWith(
                            color: appColors.secondaryText,
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                    ],
                  ),
                );
              }),
            ],
            const Divider(height: 28),
            _buildWeeklyScreenTimeSection(
              context: context,
              device: device,
              now: now,
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildWeeklyScreenTimeSection({
    required BuildContext context,
    required DeviceStatus device,
    required DateTime now,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final todayDate = DateTime(now.year, now.month, now.day);
    final keyFormatter = DateFormat('yyyy-MM-dd');
    final tooltipDateFormatter = DateFormat('dd/MM');

    final days = List<DateTime>.generate(
      7,
      (index) => todayDate.subtract(Duration(days: 6 - index)),
      growable: false,
    );

    final dailyMinutes = List<int>.generate(7, (index) {
      final dateKey = keyFormatter.format(days[index]);
      final historyEntry = device.weeklyHistory[dateKey];
      var seconds =
          historyEntry?.activeSeconds ?? device.weeklyUsage[dateKey] ?? 0;
      if (index == 6 && seconds <= 0 && device.dailyTotalActiveSeconds > 0) {
        seconds = device.dailyTotalActiveSeconds;
      }
      return seconds > 0 ? (seconds / 60).round() : 0;
    }, growable: false);

    var totalBlocked7Days = 0;
    for (final day in days) {
      final dateKey = keyFormatter.format(day);
      totalBlocked7Days += device.weeklyHistory[dateKey]?.blockedCount ?? 0;
    }

    final totalWeekMinutes = dailyMinutes.fold<int>(0, (sum, m) => sum + m);
    final avgMinutes = (totalWeekMinutes / 7).round();
    final todayMinutes = dailyMinutes.last;
    final diffMinutes = todayMinutes - avgMinutes;
    final comparisonText = diffMinutes > 0
        ? 'cao hơn TB +${diffMinutes}p'
        : diffMinutes < 0
        ? 'thấp hơn TB ${diffMinutes.abs()}p'
        : 'bằng TB 7 ngày';

    final maxMinutes = dailyMinutes.fold<int>(0, (m, v) => v > m ? v : m);
    final rawMaxY = maxMinutes <= 0
        ? 60.0
        : ((maxMinutes * 1.25) / 10).ceil() * 10.0;
    final chartMaxY = rawMaxY < 60.0 ? 60.0 : rawMaxY;
    final yInterval = (chartMaxY / 4).clamp(15.0, 240.0);

    final avgLabel = avgMinutes >= 60
        ? '${avgMinutes ~/ 60}g ${avgMinutes % 60}p/ngày'
        : '$avgMinutes phút/ngày';

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Expanded(
              child: Text(
                'Biểu đồ 7 ngày qua',
                style: textTheme.titleSmall?.copyWith(
                  fontWeight: FontWeight.w700,
                ),
              ),
            ),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
              decoration: BoxDecoration(
                color: appColors.accent.withValues(alpha: 0.12),
                borderRadius: BorderRadius.circular(999),
              ),
              child: Text(
                'TB: $avgLabel',
                style: AppTheme.tabular(
                  textTheme.labelMedium?.copyWith(
                    color: appColors.accent,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ),
          ],
        ),
        const SizedBox(height: 8),
        Container(
          width: double.infinity,
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
          decoration: BoxDecoration(
            color: appColors.subtleSurface.withValues(alpha: 0.7),
            borderRadius: BorderRadius.circular(12),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                '7 ngày qua: chặn $totalBlocked7Days trang • Hôm nay ${todayMinutes}p ($comparisonText)',
                style: AppTheme.tabular(
                  textTheme.bodySmall?.copyWith(
                    color: appColors.secondaryText,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
              const SizedBox(height: 2),
              Text(
                'Chạm vào cột hoặc ngày bên dưới để xem chi tiết ứng dụng giải trí đã dùng',
                style: textTheme.labelSmall?.copyWith(
                  color: appColors.accent,
                  fontWeight: FontWeight.w500,
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 14),
        SizedBox(
          height: 184,
          child: BarChart(
            BarChartData(
              maxY: chartMaxY,
              alignment: BarChartAlignment.spaceAround,
              gridData: FlGridData(
                show: true,
                drawVerticalLine: false,
                horizontalInterval: yInterval,
                getDrawingHorizontalLine: (value) => FlLine(
                  color: appColors.cardBorder.withValues(alpha: 0.7),
                  strokeWidth: 1,
                ),
              ),
              borderData: FlBorderData(show: false),
              barTouchData: BarTouchData(
                enabled: true,
                touchCallback: (event, response) {
                  if (event is FlTapUpEvent &&
                      response?.spot != null) {
                    final idx = response!.spot!.touchedBarGroupIndex;
                    if (idx >= 0 && idx < days.length) {
                      HapticFeedback.selectionClick();
                      final day = days[idx];
                      final dateKey = keyFormatter.format(day);
                      _showDayEntertainmentAppsSheet(
                        context: context,
                        day: day,
                        dateKey: dateKey,
                        totalMinutes: dailyMinutes[idx],
                        historyEntry: device.weeklyHistory[dateKey],
                        isToday: idx == 6,
                        device: device,
                      );
                    }
                  }
                },
                touchTooltipData: BarTouchTooltipData(
                  tooltipBorderRadius: BorderRadius.circular(10),
                  getTooltipColor: (_) => appColors.isDark
                      ? const Color(0xFF1E293B)
                      : const Color(0xFF0F172A),
                  getTooltipItem: (group, groupIndex, rod, rodIndex) {
                    final day = days[group.x];
                    final mins = dailyMinutes[group.x];
                    final label = mins >= 60
                        ? '${mins ~/ 60}g ${mins % 60}p'
                        : '$mins phút';
                    return BarTooltipItem(
                      '${_weekdayShortLabel(day.weekday)} (${tooltipDateFormatter.format(day)})\n$label',
                      AppTheme.tabular(
                        const TextStyle(
                          color: Colors.white,
                          fontSize: 12,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    );
                  },
                ),
              ),
              titlesData: FlTitlesData(
                topTitles: const AxisTitles(
                  sideTitles: SideTitles(showTitles: false),
                ),
                rightTitles: const AxisTitles(
                  sideTitles: SideTitles(showTitles: false),
                ),
                leftTitles: AxisTitles(
                  sideTitles: SideTitles(
                    showTitles: true,
                    reservedSize: 38,
                    interval: yInterval,
                    getTitlesWidget: (value, meta) {
                      if (value == meta.max && value % yInterval != 0) {
                        return const SizedBox.shrink();
                      }
                      return SideTitleWidget(
                        meta: meta,
                        child: Text(
                          '${value.toInt()}p',
                          style: AppTheme.tabular(
                            TextStyle(
                              fontSize: 10,
                              color: appColors.secondaryText,
                            ),
                          ),
                        ),
                      );
                    },
                  ),
                ),
                bottomTitles: AxisTitles(
                  sideTitles: SideTitles(
                    showTitles: true,
                    reservedSize: 28,
                    getTitlesWidget: (value, meta) {
                      final index = value.toInt();
                      if (index < 0 || index >= days.length) {
                        return const SizedBox.shrink();
                      }
                      final isToday = index == 6;
                      return SideTitleWidget(
                        meta: meta,
                        space: 6,
                        child: Text(
                          _weekdayShortLabel(days[index].weekday),
                          style: TextStyle(
                            fontSize: 11,
                            fontWeight: isToday
                                ? FontWeight.bold
                                : FontWeight.w500,
                            color: isToday
                                ? appColors.accent
                                : appColors.secondaryText,
                          ),
                        ),
                      );
                    },
                  ),
                ),
              ),
              barGroups: List<BarChartGroupData>.generate(7, (index) {
                final isToday = index == 6;
                final mins = dailyMinutes[index];
                return BarChartGroupData(
                  x: index,
                  barRods: <BarChartRodData>[
                    BarChartRodData(
                      toY: mins.toDouble(),
                      width: 18,
                      borderRadius: const BorderRadius.vertical(
                        top: Radius.circular(6),
                      ),
                      color: isToday
                          ? appColors.accent
                          : appColors.accent.withValues(
                              alpha: appColors.isDark ? 0.50 : 0.36,
                            ),
                      backDrawRodData: BackgroundBarChartRodData(
                        show: true,
                        toY: chartMaxY,
                        color: appColors.subtleSurface.withValues(alpha: 0.5),
                      ),
                    ),
                  ],
                );
              }),
            ),
          ),
        ),
        const SizedBox(height: 10),
        SizedBox(
          height: 36,
          child: ListView.separated(
            scrollDirection: Axis.horizontal,
            itemCount: days.length,
            separatorBuilder: (_, _) => const SizedBox(width: 6),
            itemBuilder: (context, index) {
              final day = days[index];
              final dateKey = keyFormatter.format(day);
              final isToday = index == 6;
              final mins = dailyMinutes[index];
              final label = isToday
                  ? 'Hôm nay (${mins}p)'
                  : '${_weekdayShortLabel(day.weekday)} ${tooltipDateFormatter.format(day)} (${mins}p)';
              return ActionChip(
                visualDensity: VisualDensity.compact,
                label: Text(
                  label,
                  style: AppTheme.tabular(
                    TextStyle(
                      fontSize: 11.5,
                      fontWeight: isToday ? FontWeight.w700 : FontWeight.w500,
                      color: isToday ? appColors.accent : appColors.primaryText,
                    ),
                  ),
                ),
                onPressed: () {
                  HapticFeedback.selectionClick();
                  _showDayEntertainmentAppsSheet(
                    context: context,
                    day: day,
                    dateKey: dateKey,
                    totalMinutes: mins,
                    historyEntry: device.weeklyHistory[dateKey],
                    isToday: isToday,
                    device: device,
                  );
                },
              );
            },
          ),
        ),
      ],
    );
  }

  void _showDayEntertainmentAppsSheet({
    required BuildContext context,
    required DateTime day,
    required String dateKey,
    required int totalMinutes,
    required DailyHistoryEntry? historyEntry,
    required bool isToday,
    required DeviceStatus device,
  }) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final dateLabel = DateFormat('dd/MM/yyyy').format(day);
    final weekdayLabel = _weekdayShortLabel(day.weekday);

    final rawAppUsage = <String, int>{};
    if (historyEntry != null && historyEntry.appUsage.isNotEmpty) {
      rawAppUsage.addAll(historyEntry.appUsage);
    }
    if (isToday && device.dailyAppUsage.isNotEmpty && rawAppUsage.isEmpty) {
      rawAppUsage.addAll(device.dailyAppUsage);
    }

    final sortedApps = rawAppUsage.entries
        .where((e) => e.value > 0 && e.key.trim().isNotEmpty)
        .toList()
      ..sort((a, b) => b.value.compareTo(a.value));

    final totalSeconds = sortedApps.fold<int>(0, (sum, e) => sum + e.value);
    final blockedCount = historyEntry?.blockedCount ?? 0;
    final totalDurationLabel = totalMinutes >= 60
        ? '${totalMinutes ~/ 60}g ${totalMinutes % 60}p'
        : '$totalMinutes phút';

    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (sheetCtx) {
        return SafeArea(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(20, 4, 20, 20),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Icon(Icons.sports_esports_rounded, color: appColors.accent),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            isToday
                                ? 'Chi tiết giải trí hôm nay ($dateLabel)'
                                : 'Chi tiết giải trí $weekdayLabel ($dateLabel)',
                            style: textTheme.titleMedium?.copyWith(
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                          Text(
                            'Chỉ tính game & web giải trí • Tỷ lệ % tính trong nhóm ứng dụng hiển thị (tối đa 12 app nhiều nhất)',
                            style: textTheme.bodySmall?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                Wrap(
                  spacing: 8,
                  runSpacing: 6,
                  children: [
                    Chip(
                      visualDensity: VisualDensity.compact,
                      avatar: Icon(Icons.timer_outlined, size: 16, color: appColors.accent),
                      label: Text('Tổng giải trí: $totalDurationLabel'),
                    ),
                    if (blockedCount > 0)
                      Chip(
                        visualDensity: VisualDensity.compact,
                        avatar: const Icon(Icons.shield_outlined, size: 16, color: AppColors.coral),
                        label: Text('Chặn web: $blockedCount lần'),
                      ),
                  ],
                ),
                const SizedBox(height: 12),
                if (sortedApps.isEmpty)
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.all(16),
                    decoration: BoxDecoration(
                      color: appColors.subtleSurface,
                      borderRadius: BorderRadius.circular(14),
                    ),
                    child: Text(
                      totalMinutes <= 0
                          ? 'Trong ngày này không ghi nhận thời gian dùng ứng dụng giải trí nào.'
                          : 'Chưa có dữ liệu chi tiết từng ứng dụng cho ngày này (máy tính tự lưu chi tiết theo từng ngày từ bản PC v3.2.6).',
                      style: textTheme.bodyMedium?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                  )
                else
                  ConstrainedBox(
                    constraints: BoxConstraints(
                      maxHeight: MediaQuery.of(sheetCtx).size.height * 0.45,
                    ),
                    child: ListView.separated(
                      shrinkWrap: true,
                      itemCount: sortedApps.length,
                      separatorBuilder: (_, _) => const SizedBox(height: 10),
                      itemBuilder: (_, idx) {
                        final entry = sortedApps[idx];
                        final secs = entry.value;
                        final mins = secs ~/ 60;
                        final remSecs = secs % 60;
                        final durLabel = mins >= 60
                            ? '${mins ~/ 60}g ${mins % 60}p'
                            : (mins > 0
                                  ? '${mins}p ${remSecs}s'
                                  : '${remSecs}s');
                        final ratio = totalSeconds > 0
                            ? (secs / totalSeconds).clamp(0.0, 1.0)
                            : 0.0;
                        final pct = (ratio * 100).round();

                        return Container(
                          padding: const EdgeInsets.all(12),
                          decoration: BoxDecoration(
                            color: appColors.subtleSurface.withValues(alpha: 0.7),
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      entry.key,
                                      maxLines: 1,
                                      overflow: TextOverflow.ellipsis,
                                      style: textTheme.bodyMedium?.copyWith(
                                        fontWeight: FontWeight.w700,
                                      ),
                                    ),
                                  ),
                                  const SizedBox(width: 8),
                                  Text(
                                    '$durLabel ($pct%)',
                                    style: AppTheme.tabular(
                                      textTheme.bodySmall?.copyWith(
                                        color: appColors.accent,
                                        fontWeight: FontWeight.w700,
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                              const SizedBox(height: 6),
                              ClipRRect(
                                borderRadius: BorderRadius.circular(999),
                                child: LinearProgressIndicator(
                                  value: ratio,
                                  minHeight: 6,
                                  backgroundColor: appColors.cardBorder,
                                  valueColor: AlwaysStoppedAnimation<Color>(
                                    appColors.accent,
                                  ),
                                ),
                              ),
                            ],
                          ),
                        );
                      },
                    ),
                  ),
              ],
            ),
          ),
        );
      },
    );
  }

  static String _weekdayShortLabel(int weekday) {
    switch (weekday) {
      case DateTime.monday:
        return 'T2';
      case DateTime.tuesday:
        return 'T3';
      case DateTime.wednesday:
        return 'T4';
      case DateTime.thursday:
        return 'T5';
      case DateTime.friday:
        return 'T6';
      case DateTime.saturday:
        return 'T7';
      case DateTime.sunday:
        return 'CN';
      default:
        return '';
    }
  }

  Widget _buildDeviceSettingsBlock({
    required BuildContext context,
    required DeviceStatus device,
    required GlobalConfig config,
  }) {
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;

    return Card(
      elevation: 0,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(18),
        side: BorderSide(color: colorScheme.outlineVariant),
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Form(
          key: _settingsFormKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Cấu hình riêng cho máy này',
                style: textTheme.titleMedium?.copyWith(
                  fontWeight: FontWeight.bold,
                ),
              ),
              const SizedBox(height: 4),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text(
                  'Dùng giới hạn riêng cho máy này',
                  style: TextStyle(fontWeight: FontWeight.w600),
                ),
                subtitle: Text(
                  _useCustomLimits
                      ? 'Ưu tiên áp dụng thông số riêng bên dưới thay cho cấu hình chung.'
                      : 'Đang dùng cấu hình chung (${config.maxContinuousMinutes} phút dùng / ${config.resetBreakMinutes} phút nghỉ).',
                ),
                value: _useCustomLimits,
                onChanged: (value) {
                  setState(() {
                    _settingsDirty = true;
                    _useCustomLimits = value;
                    if (value) {
                      if (_customMaxMinutesController.text.trim().isEmpty) {
                        _customMaxMinutesController.text = device
                            .effectiveMaxContinuousMinutes(
                              config.maxContinuousMinutes,
                            )
                            .toString();
                      }
                      if (_customBreakMinutesController.text.trim().isEmpty) {
                        _customBreakMinutesController.text = device
                            .effectiveResetBreakMinutes(
                              config.resetBreakMinutes,
                            )
                            .toString();
                      }
                    }
                  });
                },
              ),
              if (_useCustomLimits) ...[
                const SizedBox(height: 10),
                TextFormField(
                  controller: _customMaxMinutesController,
                  keyboardType: TextInputType.number,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: const InputDecoration(
                    labelText: 'Số phút chơi/xem liên tục (riêng)',
                    suffixText: 'phút',
                    border: OutlineInputBorder(),
                  ),
                  onChanged: (_) => _settingsDirty = true,
                  validator: (value) {
                    if (!_useCustomLimits) {
                      return null;
                    }
                    final parsed = int.tryParse(value?.trim() ?? '');
                    if (parsed == null || parsed < 1 || parsed > 600) {
                      return 'Nhập số phút từ 1 đến 600';
                    }
                    return null;
                  },
                ),
                const SizedBox(height: 12),
                TextFormField(
                  controller: _customBreakMinutesController,
                  keyboardType: TextInputType.number,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: const InputDecoration(
                    labelText: 'Số phút nghỉ để đặt lại bộ đếm (riêng)',
                    suffixText: 'phút',
                    border: OutlineInputBorder(),
                  ),
                  onChanged: (_) => _settingsDirty = true,
                  validator: (value) {
                    if (!_useCustomLimits) {
                      return null;
                    }
                    final parsed = int.tryParse(value?.trim() ?? '');
                    if (parsed == null || parsed < 1 || parsed > 240) {
                      return 'Nhập số phút từ 1 đến 240';
                    }
                    return null;
                  },
                ),
              ],
              const Divider(height: 24),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text(
                  'Bật hạn mức tổng thời gian trong ngày',
                  style: TextStyle(fontWeight: FontWeight.w600),
                ),
                subtitle: Text(
                  _dailyQuotaEnabled
                      ? 'Giới hạn tổng số phút giải trí mỗi ngày (phân biệt ngày thường và cuối tuần).'
                      : 'Không giới hạn tổng thời gian trong ngày cho máy này.',
                ),
                value: _dailyQuotaEnabled,
                onChanged: (value) {
                  setState(() {
                    _settingsDirty = true;
                    _dailyQuotaEnabled = value;
                    if (value) {
                      if (_weekdayDailyLimitController.text.trim().isEmpty) {
                        _weekdayDailyLimitController.text = device
                            .effectiveWeekdayDailyLimitMinutes(
                              config.weekdayDailyQuotaMinutes,
                            )
                            .toString();
                      }
                      if (_weekendDailyLimitController.text.trim().isEmpty) {
                        _weekendDailyLimitController.text = device
                            .effectiveWeekendDailyLimitMinutes(
                              config.weekendDailyQuotaMinutes,
                            )
                            .toString();
                      }
                    }
                  });
                },
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text(
                  'Bật giờ giới nghiêm (Curfew)',
                  style: TextStyle(fontWeight: FontWeight.w600),
                ),
                subtitle: const Text(
                  'Tự động áp dụng biện pháp bảo vệ trong khung giờ đi ngủ.',
                ),
                value: _curfewEnabled,
                onChanged: (value) {
                  setState(() {
                    _settingsDirty = true;
                    _curfewEnabled = value;
                  });
                },
              ),
              if (_dailyQuotaEnabled || _curfewEnabled) ...[
                const SizedBox(height: 10),
                // Nhóm 1: Ngày thường (Thứ 2 – Thứ 6)
                Container(
                  width: double.infinity,
                  padding: const EdgeInsets.all(14),
                  decoration: BoxDecoration(
                    color: colorScheme.surfaceContainerLow,
                    borderRadius: BorderRadius.circular(16),
                    border: Border.all(color: colorScheme.outlineVariant),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          Icon(
                            Icons.calendar_today_rounded,
                            size: 18,
                            color: colorScheme.primary,
                          ),
                          const SizedBox(width: 8),
                          Text(
                            'Ngày thường (Thứ 2 – Thứ 6)',
                            style: textTheme.titleSmall?.copyWith(
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                        ],
                      ),
                      if (_dailyQuotaEnabled) ...[
                        const SizedBox(height: 10),
                        TextFormField(
                          controller: _weekdayDailyLimitController,
                          keyboardType: TextInputType.number,
                          inputFormatters: [
                            FilteringTextInputFormatter.digitsOnly,
                          ],
                          style: AppTheme.tabular(null),
                          decoration: InputDecoration(
                            labelText: 'Hạn mức giải trí ngày thường',
                            helperText:
                                'Mặc định hệ thống: ${config.weekdayDailyQuotaMinutes} phút/ngày',
                            suffixText: 'phút',
                            border: const OutlineInputBorder(),
                          ),
                          onChanged: (_) => _settingsDirty = true,
                          validator: (value) {
                            if (!_dailyQuotaEnabled) {
                              return null;
                            }
                            final parsed = int.tryParse(value?.trim() ?? '');
                            if (parsed == null || parsed < 1 || parsed > 1440) {
                              return '1 – 1440 phút';
                            }
                            return null;
                          },
                        ),
                      ],
                      if (_curfewEnabled) ...[
                        const SizedBox(height: 12),
                        Text(
                          'Giờ giới nghiêm ngày thường:',
                          style: textTheme.bodySmall?.copyWith(
                            fontWeight: FontWeight.w600,
                            color: colorScheme.onSurfaceVariant,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Row(
                          children: [
                            Expanded(
                              child: _TimePickerBox(
                                label: 'Bắt đầu từ',
                                timeLabel: _formatTimeOfDay(_curfewStart),
                                onTap: () => _pickCurfewTime(isStart: true),
                              ),
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: _TimePickerBox(
                                label: 'Kết thúc lúc',
                                timeLabel: _formatTimeOfDay(_curfewEnd),
                                onTap: () => _pickCurfewTime(isStart: false),
                              ),
                            ),
                          ],
                        ),
                      ],
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                // Nhóm 2: Cuối tuần (Thứ 7 – Chủ nhật)
                Container(
                  width: double.infinity,
                  padding: const EdgeInsets.all(14),
                  decoration: BoxDecoration(
                    color: colorScheme.surfaceContainerLow,
                    borderRadius: BorderRadius.circular(16),
                    border: Border.all(color: colorScheme.outlineVariant),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        children: [
                          const Icon(
                            Icons.weekend_rounded,
                            size: 18,
                            color: AppColors.emerald,
                          ),
                          const SizedBox(width: 8),
                          Text(
                            'Cuối tuần (Thứ 7 – Chủ nhật)',
                            style: textTheme.titleSmall?.copyWith(
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                        ],
                      ),
                      if (_dailyQuotaEnabled) ...[
                        const SizedBox(height: 10),
                        TextFormField(
                          controller: _weekendDailyLimitController,
                          keyboardType: TextInputType.number,
                          inputFormatters: [
                            FilteringTextInputFormatter.digitsOnly,
                          ],
                          style: AppTheme.tabular(null),
                          decoration: InputDecoration(
                            labelText: 'Hạn mức giải trí cuối tuần',
                            helperText:
                                'Mặc định hệ thống: ${config.weekendDailyQuotaMinutes} phút/ngày',
                            suffixText: 'phút',
                            border: const OutlineInputBorder(),
                          ),
                          onChanged: (_) => _settingsDirty = true,
                          validator: (value) {
                            if (!_dailyQuotaEnabled) {
                              return null;
                            }
                            final parsed = int.tryParse(value?.trim() ?? '');
                            if (parsed == null || parsed < 1 || parsed > 1440) {
                              return '1 – 1440 phút';
                            }
                            return null;
                          },
                        ),
                      ],
                      if (_curfewEnabled) ...[
                        const SizedBox(height: 12),
                        Text(
                          'Giờ giới nghiêm cuối tuần (mặc định 22:30 – 07:00):',
                          style: textTheme.bodySmall?.copyWith(
                            fontWeight: FontWeight.w600,
                            color: colorScheme.onSurfaceVariant,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Row(
                          children: [
                            Expanded(
                              child: _TimePickerBox(
                                label: 'Bắt đầu từ',
                                timeLabel: _formatTimeOfDay(
                                  _weekendCurfewStart,
                                ),
                                onTap: () => _pickCurfewTime(
                                  isStart: true,
                                  isWeekend: true,
                                ),
                              ),
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: _TimePickerBox(
                                label: 'Kết thúc lúc',
                                timeLabel: _formatTimeOfDay(_weekendCurfewEnd),
                                onTap: () => _pickCurfewTime(
                                  isStart: false,
                                  isWeekend: true,
                                ),
                              ),
                            ),
                          ],
                        ),
                      ],
                    ],
                  ),
                ),
              ],
              if (_curfewEnabled) ...[
                const SizedBox(height: 12),
                Text(
                  'Hành động khi đến giờ giới nghiêm:',
                  style: textTheme.bodyMedium?.copyWith(
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 8),
                _CurfewActionOption(
                  label: 'Khóa màn hình nhắc đi ngủ',
                  subtitle: 'Hiển thị màn hình khóa cho đến hết giờ giới nghiêm',
                  selected: _curfewAction == 'LOCK_SCREEN',
                  onTap: () {
                    setState(() {
                      _settingsDirty = true;
                      _curfewAction = 'LOCK_SCREEN';
                    });
                  },
                ),
                const SizedBox(height: 8),
                _CurfewActionOption(
                  label: 'Tự đếm ngược tắt máy',
                  subtitle: 'Đếm ngược thông báo rồi tự động tắt máy tính',
                  selected: _curfewAction == 'SHUTDOWN',
                  onTap: () {
                    setState(() {
                      _settingsDirty = true;
                      _curfewAction = 'SHUTDOWN';
                    });
                  },
                ),
              ],
              const SizedBox(height: 16),
              FilledButton.icon(
                onPressed: _isSavingSettings
                    ? null
                    : () => _saveDeviceSettings(device),
                style: FilledButton.styleFrom(
                  minimumSize: const Size.fromHeight(48),
                ),
                icon: const Icon(Icons.save_rounded),
                label: Text(
                  _isSavingSettings ? 'Đang lưu...' : 'Lưu cấu hình máy này',
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  static TimeOfDay _parseTimeOfDay(
    String raw, {
    required TimeOfDay fallback,
  }) {
    final parts = raw.trim().split(':');
    if (parts.length != 2) {
      return fallback;
    }
    final hour = int.tryParse(parts[0]);
    final minute = int.tryParse(parts[1]);
    if (hour == null ||
        minute == null ||
        hour < 0 ||
        hour > 23 ||
        minute < 0 ||
        minute > 59) {
      return fallback;
    }
    return TimeOfDay(hour: hour, minute: minute);
  }

  static String _formatTimeOfDay(TimeOfDay time) {
    final h = time.hour.toString().padLeft(2, '0');
    final m = time.minute.toString().padLeft(2, '0');
    return '$h:$m';
  }

  static String _formatDailyDate(String rawDate, DateTime now) {
    final trimmed = rawDate.trim();
    if (trimmed.isNotEmpty) {
      final parsed = DateTime.tryParse(trimmed);
      if (parsed != null) {
        return DateFormat('dd/MM/yyyy').format(parsed);
      }
      return trimmed;
    }
    return DateFormat('dd/MM/yyyy').format(now);
  }

  static String _formatAppDuration(int totalSeconds) {
    final safe = totalSeconds < 0 ? 0 : totalSeconds;
    final hours = safe ~/ 3600;
    final mins = (safe % 3600) ~/ 60;
    final secs = safe % 60;
    if (hours > 0) {
      return mins > 0 ? '${hours}g ${mins}p' : '${hours}g';
    }
    if (mins > 0) {
      return '$mins phút';
    }
    return '${secs}s';
  }
}

class _TimePickerBox extends StatelessWidget {
  const _TimePickerBox({
    required this.label,
    required this.timeLabel,
    required this.onTap,
  });

  final String label;
  final String timeLabel;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;

    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(12),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
        decoration: BoxDecoration(
          border: Border.all(color: colorScheme.outline),
          borderRadius: BorderRadius.circular(12),
        ),
        child: Row(
          children: [
            Icon(Icons.schedule_rounded, size: 20, color: colorScheme.primary),
            const SizedBox(width: 8),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    label,
                    style: textTheme.labelSmall?.copyWith(
                      color: colorScheme.onSurfaceVariant,
                    ),
                  ),
                  Text(
                    timeLabel,
                    style: textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.bold,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _CurfewActionOption extends StatelessWidget {
  const _CurfewActionOption({
    required this.label,
    required this.subtitle,
    required this.selected,
    required this.onTap,
  });

  final String label;
  final String subtitle;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final colorScheme = Theme.of(context).colorScheme;
    final textTheme = Theme.of(context).textTheme;

    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(12),
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
        decoration: BoxDecoration(
          color: selected
              ? colorScheme.primaryContainer.withValues(alpha: 0.35)
              : null,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(
            color: selected ? colorScheme.primary : colorScheme.outlineVariant,
            width: selected ? 1.5 : 1.0,
          ),
        ),
        child: Row(
          children: [
            Icon(
              selected
                  ? Icons.radio_button_checked_rounded
                  : Icons.radio_button_off_rounded,
              color: selected
                  ? colorScheme.primary
                  : colorScheme.onSurfaceVariant,
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    label,
                    style: textTheme.bodyMedium?.copyWith(
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  Text(
                    subtitle,
                    style: textTheme.bodySmall?.copyWith(
                      color: colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _RewardQuickChip extends StatelessWidget {
  const _RewardQuickChip({
    required this.icon,
    required this.label,
    required this.enabled,
    required this.onTap,
  });

  final IconData icon;
  final String label;
  final bool enabled;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final bgColor = appColors.isDark
        ? Colors.black.withValues(alpha: 0.25)
        : Colors.white.withValues(alpha: 0.85);
    final fgColor = appColors.isDark
        ? const Color(0xFFFEF3C7)
        : const Color(0xFF78350F);

    return Opacity(
      opacity: enabled ? 1.0 : 0.5,
      child: Material(
        color: bgColor,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(999),
          side: BorderSide(
            color: AppColors.amber.withValues(alpha: 0.45),
          ),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: enabled ? onTap : null,
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(icon, size: 16, color: fgColor),
                const SizedBox(width: 6),
                Text(
                  label,
                  style: TextStyle(
                    fontSize: 12.5,
                    fontWeight: FontWeight.w700,
                    color: fgColor,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _BentoControlTile extends StatelessWidget {
  const _BentoControlTile({
    required this.icon,
    required this.label,
    required this.subtitle,
    required this.accentColor,
    required this.enabled,
    required this.onTap,
    this.fullWidth = false,
  });

  final IconData icon;
  final String label;
  final String subtitle;
  final Color accentColor;
  final bool enabled;
  final VoidCallback onTap;
  final bool fullWidth;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;

    return Opacity(
      opacity: enabled ? 1.0 : 0.45,
      child: InkWell(
        onTap: enabled ? onTap : null,
        borderRadius: BorderRadius.circular(18),
        child: Container(
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(
            color: appColors.subtleSurface.withValues(alpha: 0.55),
            borderRadius: BorderRadius.circular(18),
            border: Border.all(
              color: enabled
                  ? accentColor.withValues(alpha: 0.25)
                  : appColors.cardBorder,
            ),
          ),
          child: fullWidth
              ? Row(
                  children: [
                    Container(
                      width: 44,
                      height: 44,
                      decoration: BoxDecoration(
                        color: accentColor.withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(14),
                      ),
                      child: Icon(icon, color: accentColor, size: 24),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            label,
                            style: textTheme.titleSmall?.copyWith(
                              fontWeight: FontWeight.bold,
                            ),
                          ),
                          const SizedBox(height: 2),
                          Text(
                            subtitle,
                            style: textTheme.bodySmall?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          ),
                        ],
                      ),
                    ),
                    Icon(
                      Icons.chevron_right_rounded,
                      color: appColors.secondaryText,
                    ),
                  ],
                )
              : Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Container(
                      width: 44,
                      height: 44,
                      decoration: BoxDecoration(
                        color: accentColor.withValues(alpha: 0.14),
                        borderRadius: BorderRadius.circular(14),
                      ),
                      child: Icon(icon, color: accentColor, size: 24),
                    ),
                    const SizedBox(height: 12),
                    Text(
                      label,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: textTheme.titleSmall?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      subtitle,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: textTheme.bodySmall?.copyWith(
                        color: appColors.secondaryText,
                      ),
                    ),
                  ],
                ),
        ),
      ),
    );
  }
}

class _DigestBentoStatTile extends StatelessWidget {
  const _DigestBentoStatTile({
    required this.icon,
    required this.color,
    required this.value,
    required this.label,
  });

  final IconData icon;
  final Color color;
  final String value;
  final String label;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 12),
      decoration: BoxDecoration(
        color: appColors.subtleSurface.withValues(alpha: 0.55),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: color.withValues(alpha: 0.25)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Container(
            width: 32,
            height: 32,
            decoration: BoxDecoration(
              color: color.withValues(alpha: 0.14),
              borderRadius: BorderRadius.circular(10),
            ),
            child: Icon(icon, color: color, size: 18),
          ),
          const SizedBox(height: 8),
          Text(
            value,
            style: AppTheme.tabular(
              textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w800),
            ),
          ),
          const SizedBox(height: 2),
          Text(
            label,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: textTheme.labelSmall?.copyWith(
              color: appColors.secondaryText,
              fontWeight: FontWeight.w600,
            ),
          ),
        ],
      ),
    );
  }
}

class _FocusScheduleEditorSheet extends StatefulWidget {
  const _FocusScheduleEditorSheet({this.existing});

  final FocusScheduleItem? existing;

  @override
  State<_FocusScheduleEditorSheet> createState() =>
      _FocusScheduleEditorSheetState();
}

class _FocusScheduleEditorSheetState extends State<_FocusScheduleEditorSheet> {
  late final TextEditingController _nameController;
  late final Set<int> _selectedDays;
  late TimeOfDay _startTime;
  late TimeOfDay _endTime;
  String? _errorText;

  static const List<({int day, String label})> _dayOptions =
      <({int day, String label})>[
        (day: 1, label: 'T2'),
        (day: 2, label: 'T3'),
        (day: 3, label: 'T4'),
        (day: 4, label: 'T5'),
        (day: 5, label: 'T6'),
        (day: 6, label: 'T7'),
        (day: 7, label: 'CN'),
      ];

  @override
  void initState() {
    super.initState();
    final existing = widget.existing;
    _nameController = TextEditingController(text: existing?.name ?? '');
    _selectedDays = existing != null && existing.daysOfWeek.isNotEmpty
        ? existing.daysOfWeek.toSet()
        : <int>{1, 2, 3, 4, 5};
    _startTime = existing != null
        ? _DeviceDetailScreenState._parseTimeOfDay(
            existing.startTime,
            fallback: const TimeOfDay(hour: 19, minute: 30),
          )
        : const TimeOfDay(hour: 19, minute: 30);
    _endTime = existing != null
        ? _DeviceDetailScreenState._parseTimeOfDay(
            existing.endTime,
            fallback: const TimeOfDay(hour: 21, minute: 0),
          )
        : const TimeOfDay(hour: 21, minute: 0);
  }

  @override
  void dispose() {
    _nameController.dispose();
    super.dispose();
  }

  Future<void> _pickTime({required bool isStart}) async {
    final picked = await showTimePicker(
      context: context,
      initialTime: isStart ? _startTime : _endTime,
      builder: (pickerContext, child) {
        return MediaQuery(
          data: MediaQuery.of(pickerContext).copyWith(
            alwaysUse24HourFormat: true,
          ),
          child: child!,
        );
      },
    );
    if (picked == null || !mounted) {
      return;
    }
    setState(() {
      _errorText = null;
      if (isStart) {
        _startTime = picked;
      } else {
        _endTime = picked;
      }
    });
  }

  void _submit() {
    final name = _nameController.text.trim();
    if (name.isEmpty) {
      setState(() {
        _errorText = 'Vui lòng nhập tên lịch Giờ học bài.';
      });
      return;
    }
    if (_selectedDays.isEmpty) {
      setState(() {
        _errorText = 'Vui lòng chọn ít nhất một ngày trong tuần.';
      });
      return;
    }
    final startStr = _DeviceDetailScreenState._formatTimeOfDay(_startTime);
    final endStr = _DeviceDetailScreenState._formatTimeOfDay(_endTime);
    if (startStr == endStr) {
      setState(() {
        _errorText = 'Giờ bắt đầu và kết thúc không được trùng nhau.';
      });
      return;
    }

    final sortedDays = _selectedDays.toList(growable: false)..sort();
    final existing = widget.existing;
    Navigator.of(context).pop(
      FocusScheduleItem(
        id: existing?.id.isNotEmpty == true
            ? existing!.id
            : DateTime.now().millisecondsSinceEpoch.toString(),
        name: name,
        daysOfWeek: sortedDays,
        startTime: startStr,
        endTime: endStr,
        enabled: existing?.enabled ?? true,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    const focusPurple = Color(0xFF7C3AED);
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;

    return Padding(
      padding: EdgeInsets.fromLTRB(20, 4, 20, 24 + bottomInset),
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              widget.existing == null
                  ? 'Thêm lịch Giờ học bài'
                  : 'Chỉnh sửa lịch Giờ học bài',
              style: textTheme.titleLarge?.copyWith(
                fontWeight: FontWeight.bold,
              ),
            ),
            const SizedBox(height: 6),
            Text(
              'Máy tính sẽ tự động kích hoạt Giờ học bài đúng khung giờ và các ngày đã chọn.',
              style: textTheme.bodyMedium?.copyWith(
                color: appColors.secondaryText,
              ),
            ),
            const SizedBox(height: 16),
            TextField(
              controller: _nameController,
              textCapitalization: TextCapitalization.sentences,
              decoration: const InputDecoration(
                labelText: 'Tên lịch',
                hintText: 'VD: Học bài buổi tối',
                prefixIcon: Icon(Icons.menu_book_rounded),
              ),
              onChanged: (_) {
                if (_errorText != null) {
                  setState(() {
                    _errorText = null;
                  });
                }
              },
            ),
            const SizedBox(height: 16),
            Text(
              'Lặp lại vào các ngày',
              style: textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: _dayOptions
                  .map((option) {
                    final selected = _selectedDays.contains(option.day);
                    return FilterChip(
                      label: Text(
                        option.label,
                        style: TextStyle(
                          fontWeight: FontWeight.w700,
                          color: selected ? focusPurple : null,
                        ),
                      ),
                      selected: selected,
                      selectedColor: focusPurple.withValues(
                        alpha: appColors.isDark ? 0.28 : 0.14,
                      ),
                      checkmarkColor: focusPurple,
                      side: BorderSide(
                        color: selected ? focusPurple : appColors.cardBorder,
                      ),
                      onSelected: (isSelected) {
                        setState(() {
                          _errorText = null;
                          if (isSelected) {
                            _selectedDays.add(option.day);
                          } else {
                            _selectedDays.remove(option.day);
                          }
                        });
                      },
                    );
                  })
                  .toList(growable: false),
            ),
            const SizedBox(height: 16),
            Text(
              'Khung giờ áp dụng',
              style: textTheme.titleSmall?.copyWith(fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            Row(
              children: [
                Expanded(
                  child: _TimePickerBox(
                    label: 'Bắt đầu từ',
                    timeLabel: _DeviceDetailScreenState._formatTimeOfDay(
                      _startTime,
                    ),
                    onTap: () => _pickTime(isStart: true),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: _TimePickerBox(
                    label: 'Kết thúc lúc',
                    timeLabel: _DeviceDetailScreenState._formatTimeOfDay(
                      _endTime,
                    ),
                    onTap: () => _pickTime(isStart: false),
                  ),
                ),
              ],
            ),
            if (_errorText != null) ...[
              const SizedBox(height: 12),
              Text(
                _errorText!,
                style: textTheme.bodySmall?.copyWith(
                  color: AppColors.coral,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ],
            const SizedBox(height: 18),
            FilledButton.icon(
              onPressed: _submit,
              style: FilledButton.styleFrom(
                minimumSize: const Size.fromHeight(48),
                backgroundColor: focusPurple,
                foregroundColor: Colors.white,
              ),
              icon: const Icon(Icons.save_rounded),
              label: Text(
                widget.existing == null ? 'Lưu lịch mới' : 'Cập nhật lịch',
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _EducationalYoutubeKeywordsSheet extends StatefulWidget {
  const _EducationalYoutubeKeywordsSheet({required this.initialConfig});

  final GlobalConfig initialConfig;

  @override
  State<_EducationalYoutubeKeywordsSheet> createState() =>
      _EducationalYoutubeKeywordsSheetState();
}

class _EducationalYoutubeKeywordsSheetState
    extends State<_EducationalYoutubeKeywordsSheet> {
  final _keywordController = TextEditingController();
  bool _isMutating = false;
  String? _errorText;
  String? _statusMessage;

  @override
  void dispose() {
    _keywordController.dispose();
    super.dispose();
  }

  Future<void> _addKeyword() async {
    final raw = _keywordController.text;
    setState(() {
      _isMutating = true;
      _errorText = null;
      _statusMessage = null;
    });

    try {
      HapticFeedback.lightImpact();
      await FirestoreService.instance.addEducationalYoutubeKeyword(raw);
      _keywordController.clear();
      if (!mounted) {
        return;
      }
      setState(() {
        _statusMessage = 'Đã thêm từ khóa học tập.';
      });
    } on FormatException catch (e) {
      if (mounted) {
        setState(() {
          _errorText = e.message;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorText = 'Không thể thêm từ khóa: $e';
        });
      }
    } finally {
      if (mounted) {
        setState(() {
          _isMutating = false;
        });
      }
    }
  }

  Future<void> _removeKeyword(String keyword) async {
    setState(() {
      _isMutating = true;
      _errorText = null;
      _statusMessage = null;
    });

    try {
      HapticFeedback.lightImpact();
      await FirestoreService.instance.removeEducationalYoutubeKeyword(keyword);
      if (!mounted) {
        return;
      }
      setState(() {
        _statusMessage = 'Đã xóa từ khóa "$keyword".';
      });
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorText = 'Không thể xóa từ khóa: $e';
        });
      }
    } finally {
      if (mounted) {
        setState(() {
          _isMutating = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;

    return StreamBuilder<GlobalConfig>(
      stream: FirestoreService.instance.watchGlobalConfig(),
      initialData: widget.initialConfig,
      builder: (context, snapshot) {
        final config = snapshot.data ?? widget.initialConfig;
        final keywords = config.educationalYoutubeKeywords;

        return Padding(
          padding: EdgeInsets.fromLTRB(20, 4, 20, 24 + bottomInset),
          child: ConstrainedBox(
            constraints: BoxConstraints(
              maxHeight: MediaQuery.of(context).size.height * 0.72,
            ),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(
                  'Từ khóa YouTube học tập',
                  style: textTheme.titleLarge?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                const SizedBox(height: 6),
                Text(
                  'Áp dụng chung cho thiết bị khi bật "YouTube học tập trong Giờ học bài".',
                  style: textTheme.bodyMedium?.copyWith(
                    color: appColors.secondaryText,
                  ),
                ),
                const SizedBox(height: 14),
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _keywordController,
                        textInputAction: TextInputAction.done,
                        onSubmitted: (_) => _isMutating ? null : _addKeyword(),
                        onChanged: (_) {
                          if (_errorText != null || _statusMessage != null) {
                            setState(() {
                              _errorText = null;
                              _statusMessage = null;
                            });
                          }
                        },
                        decoration: InputDecoration(
                          hintText: 'VD: toán, english, scratch...',
                          isDense: true,
                          errorText: _errorText,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    FilledButton(
                      onPressed: _isMutating ? null : _addKeyword,
                      style: FilledButton.styleFrom(
                        minimumSize: const Size(84, 48),
                      ),
                      child: const Text('Thêm'),
                    ),
                  ],
                ),
                if (_statusMessage != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    _statusMessage!,
                    style: textTheme.bodySmall?.copyWith(
                      color: AppColors.emerald,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
                const SizedBox(height: 14),
                Flexible(
                  child: SingleChildScrollView(
                    child: keywords.isEmpty
                        ? Text(
                            'Chưa có từ khóa YouTube học tập nào.',
                            style: textTheme.bodyMedium?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          )
                        : Wrap(
                            spacing: 8,
                            runSpacing: 8,
                            children: keywords
                                .map(
                                  (kw) => InputChip(
                                    label: Text(
                                      kw,
                                      style: const TextStyle(
                                        fontSize: 12.5,
                                        fontWeight: FontWeight.w500,
                                      ),
                                    ),
                                    materialTapTargetSize:
                                        MaterialTapTargetSize.shrinkWrap,
                                    visualDensity: VisualDensity.compact,
                                    onDeleted: _isMutating
                                        ? null
                                        : () => _removeKeyword(kw),
                                  ),
                                )
                                .toList(growable: false),
                          ),
                  ),
                ),
              ],
            ),
          ),
        );
      },
    );
  }
}
