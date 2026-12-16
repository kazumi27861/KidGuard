import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../models/device_status.dart';
import '../services/firestore_service.dart';
import '../services/parent_role_service.dart';
import '../theme/app_theme.dart';

/// Shared dialogs, bottom sheets, and command senders for controlling a child PC.
class DeviceCommandSheets {
  DeviceCommandSheets._();

  static String _currentRole() => ParentRoleService.instance.role;

  static String _clockNow() => DateFormat('HH:mm').format(DateTime.now());

  static Future<bool> sendCommand(
    BuildContext context, {
    required DeviceStatus device,
    required String type,
    required String successMessage,
    Map<String, dynamic>? extraData,
    String? lastActionSummary,
    ValueChanged<bool>? onSendingChanged,
  }) async {
    onSendingChanged?.call(true);
    try {
      await FirestoreService.instance.sendDeviceCommand(
        deviceId: device.deviceId,
        type: type,
        actedBy: _currentRole(),
        extraData: extraData,
        lastActionSummary: lastActionSummary,
      );
      if (!context.mounted) {
        return true;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(successMessage)));
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text('Không thể gửi lệnh: $e')));
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  static Future<bool> showRenameDialog(
    BuildContext context,
    DeviceStatus device,
  ) async {
    final controller = TextEditingController(text: device.deviceName);
    String? errorText;

    final confirmedName = await showDialog<String>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return AlertDialog(
              title: const Text('Đổi tên máy tính'),
              content: TextField(
                controller: controller,
                autofocus: true,
                decoration: InputDecoration(
                  labelText: 'Tên máy hiển thị',
                  border: const OutlineInputBorder(),
                  errorText: errorText,
                ),
              ),
              actions: [
                TextButton(
                  onPressed: () => Navigator.of(dialogContext).pop(),
                  child: const Text('Hủy'),
                ),
                FilledButton(
                  onPressed: () {
                    final trimmed = controller.text.trim();
                    if (trimmed.isEmpty) {
                      setDialogState(() {
                        errorText = 'Tên máy không được để trống.';
                      });
                      return;
                    }
                    Navigator.of(dialogContext).pop(trimmed);
                  },
                  child: const Text('Lưu'),
                ),
              ],
            );
          },
        );
      },
    );

    controller.dispose();
    if (confirmedName == null || confirmedName == device.deviceName) {
      return false;
    }

    try {
      await FirestoreService.instance.renameDevice(
        deviceId: device.deviceId,
        newName: confirmedName,
      );
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Đã đổi tên máy thành "$confirmedName"')),
        );
      }
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text('Không thể đổi tên máy: $e')));
      }
      return false;
    }
  }

  static Future<bool> showGrantTimeSheet(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    const presets = <int>[5, 10, 15, 20, 30, 45, 60];
    final minutesController = TextEditingController(text: '15');
    final messageController = TextEditingController();
    int? parsedMinutes = 15;
    String? minutesError;
    bool useRewardBank = false;
    final hasRewardBank = device.rewardBankMinutes > 0;

    final result =
        await showModalBottomSheet<
          ({int minutes, String message, bool useRewardBank})
        >(
          context: context,
          isScrollControlled: true,
          useSafeArea: true,
          showDragHandle: true,
          shape: const RoundedRectangleBorder(
            borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
          ),
          builder: (sheetContext) {
            return StatefulBuilder(
              builder: (context, setSheetState) {
                final viewInsets = MediaQuery.of(context).viewInsets.bottom;
                final hasEnoughBank =
                    !useRewardBank ||
                    (parsedMinutes != null &&
                        parsedMinutes! <= device.rewardBankMinutes);
                final isValid =
                    parsedMinutes != null &&
                    parsedMinutes! >= 1 &&
                    parsedMinutes! <= 180 &&
                    hasEnoughBank;

                return Padding(
                  padding: EdgeInsets.fromLTRB(20, 4, 20, 20 + viewInsets),
                  child: SingleChildScrollView(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          'Cho thêm giờ — ${device.deviceName}',
                          style: Theme.of(context).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        const SizedBox(height: 12),
                        const Text(
                          'Chọn nhanh số phút:',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                        const SizedBox(height: 8),
                        Wrap(
                          spacing: 8,
                          runSpacing: 8,
                          children: presets
                              .map((preset) {
                                return ChoiceChip(
                                  label: Text('$preset phút'),
                                  selected: parsedMinutes == preset,
                                  onSelected: (_) {
                                    setSheetState(() {
                                      parsedMinutes = preset;
                                      minutesError = null;
                                      minutesController
                                          .value = TextEditingValue(
                                        text: preset.toString(),
                                        selection: TextSelection.collapsed(
                                          offset: preset.toString().length,
                                        ),
                                      );
                                    });
                                  },
                                );
                              })
                              .toList(growable: false),
                        ),
                        const SizedBox(height: 14),
                        TextField(
                          controller: minutesController,
                          keyboardType: TextInputType.number,
                          inputFormatters: [
                            FilteringTextInputFormatter.digitsOnly,
                          ],
                          decoration: InputDecoration(
                            labelText: 'Số phút tùy chỉnh (1 - 180)',
                            suffixText: 'phút',
                            border: const OutlineInputBorder(),
                            errorText:
                                minutesError ??
                                (!hasEnoughBank
                                    ? 'Ngân hàng phút thưởng chỉ còn ${device.rewardBankMinutes} phút.'
                                    : null),
                          ),
                          onChanged: (value) {
                            setSheetState(() {
                              final val = int.tryParse(value.trim());
                              parsedMinutes = val;
                              if (val == null || val < 1 || val > 180) {
                                minutesError = 'Nhập số phút từ 1 đến 180.';
                              } else {
                                minutesError = null;
                              }
                            });
                          },
                        ),
                        if (hasRewardBank) ...[
                          const SizedBox(height: 10),
                          Container(
                            decoration: BoxDecoration(
                              color: AppColors.amber.withValues(alpha: 0.12),
                              borderRadius: BorderRadius.circular(14),
                              border: Border.all(
                                color: AppColors.amber.withValues(alpha: 0.4),
                              ),
                            ),
                            child: SwitchListTile(
                              contentPadding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 2,
                              ),
                              secondary: const Icon(
                                Icons.savings_rounded,
                                color: AppColors.amber,
                              ),
                              title: Text(
                                'Trừ vào Ngân hàng phút thưởng (đang có ${device.rewardBankMinutes} phút)',
                                style: const TextStyle(
                                  fontSize: 13.5,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                              value: useRewardBank,
                              onChanged: (val) {
                                setSheetState(() {
                                  useRewardBank = val;
                                });
                              },
                            ),
                          ),
                        ],
                        const SizedBox(height: 12),
                        TextField(
                          controller: messageController,
                          maxLines: 2,
                          decoration: const InputDecoration(
                            labelText: 'Lời nhắn kèm theo (không bắt buộc)',
                            hintText:
                                'Ví dụ: Xem thêm 20 phút rồi đi tắm nhé con!',
                            border: OutlineInputBorder(),
                          ),
                        ),
                        const SizedBox(height: 16),
                        FilledButton.icon(
                          onPressed: isValid
                              ? () {
                                  Navigator.of(sheetContext).pop((
                                    minutes: parsedMinutes!,
                                    message: messageController.text.trim(),
                                    useRewardBank: useRewardBank,
                                  ));
                                }
                              : null,
                          icon: const Icon(Icons.check_circle_outline_rounded),
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(48),
                          ),
                          label: Text(
                            isValid
                                ? (useRewardBank
                                      ? 'Đổi $parsedMinutes phút từ Ngân hàng thưởng'
                                      : 'Xác nhận cho thêm $parsedMinutes phút')
                                : 'Xác nhận cho thêm giờ',
                          ),
                        ),
                      ],
                    ),
                  ),
                );
              },
            );
          },
        );

    minutesController.dispose();
    messageController.dispose();

    if (result == null || !context.mounted) {
      return false;
    }

    HapticFeedback.lightImpact();
    onSendingChanged?.call(true);
    try {
      await FirestoreService.instance.grantTimeCommand(
        deviceId: device.deviceId,
        minutes: result.minutes,
        message: result.message,
        actedBy: _currentRole(),
        useRewardBank: result.useRewardBank,
      );
      if (!context.mounted) {
        return true;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            result.useRewardBank
                ? 'Đã đổi ${result.minutes} phút từ Ngân hàng thưởng cho ${device.deviceName}'
                : 'Đã cho ${device.deviceName} thêm ${result.minutes} phút',
          ),
        ),
      );
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cho thêm giờ: $e')),
        );
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  static Future<bool> showDenyDialog(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    const quickMessages = <String>[
      'Hết giờ rồi, con nghỉ mắt nhé!',
      'Làm bài tập xong mới được xem tiếp',
    ];
    final messageController = TextEditingController(text: quickMessages.first);

    final message = await showDialog<String>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return AlertDialog(
              title: Text('Từ chối xin thêm giờ — ${device.deviceName}'),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Text(
                      'Chọn nhanh câu nhắn:',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: quickMessages
                          .map((preset) {
                            return ActionChip(
                              label: Text(preset),
                              onPressed: () {
                                setDialogState(() {
                                  messageController.text = preset;
                                });
                              },
                            );
                          })
                          .toList(growable: false),
                    ),
                    const SizedBox(height: 12),
                    TextField(
                      controller: messageController,
                      maxLines: 3,
                      decoration: const InputDecoration(
                        labelText: 'Lời nhắn gửi con',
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
                  style: FilledButton.styleFrom(
                    backgroundColor: Theme.of(context).colorScheme.error,
                    foregroundColor: Theme.of(context).colorScheme.onError,
                  ),
                  onPressed: () {
                    final text = messageController.text.trim();
                    Navigator.of(dialogContext).pop(
                      text.isEmpty ? quickMessages.first : text,
                    );
                  },
                  child: const Text('Gửi từ chối'),
                ),
              ],
            );
          },
        );
      },
    );

    messageController.dispose();

    if (message == null || !context.mounted) {
      return false;
    }

    final role = _currentRole();
    return sendCommand(
      context,
      device: device,
      type: 'DENY',
      extraData: <String, dynamic>{'message': message},
      lastActionSummary: '$role vừa từ chối xin thêm giờ lúc ${_clockNow()}',
      successMessage: 'Đã gửi phản hồi từ chối tới ${device.deviceName}',
      onSendingChanged: onSendingChanged,
    );
  }

  static Future<bool> showSendMessageSheet(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    const quickTemplates = <String>[
      'Tắt máy đi ăn cơm nhé con!',
      'Đến giờ học bài rồi con ơi!',
      'Con nghỉ mắt 15 phút đi nhé!',
      'Tắt máy đi ngủ thôi con!',
    ];

    final messageController = TextEditingController();
    bool requireClose = false;
    String? errorText;

    final result =
        await showModalBottomSheet<({String message, bool requireClose})>(
          context: context,
          isScrollControlled: true,
          useSafeArea: true,
          showDragHandle: true,
          shape: const RoundedRectangleBorder(
            borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
          ),
          builder: (sheetContext) {
            return StatefulBuilder(
              builder: (context, setSheetState) {
                final viewInsets = MediaQuery.of(context).viewInsets.bottom;

                return Padding(
                  padding: EdgeInsets.fromLTRB(20, 4, 20, 20 + viewInsets),
                  child: SingleChildScrollView(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          'Gửi lời nhắn — ${device.deviceName}',
                          style: Theme.of(context).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        const SizedBox(height: 12),
                        const Text(
                          'Mẫu nhắn nhanh 1 chạm:',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                        const SizedBox(height: 8),
                        Wrap(
                          spacing: 8,
                          runSpacing: 8,
                          children: quickTemplates
                              .map((tpl) {
                                return ActionChip(
                                  label: Text(tpl),
                                  onPressed: () {
                                    setSheetState(() {
                                      errorText = null;
                                      messageController.text = tpl;
                                    });
                                  },
                                );
                              })
                              .toList(growable: false),
                        ),
                        const SizedBox(height: 14),
                        TextField(
                          controller: messageController,
                          maxLines: 3,
                          autofocus: true,
                          decoration: InputDecoration(
                            labelText: 'Nội dung lời nhắn gửi lên màn hình PC',
                            hintText: 'Nhập lời nhắn cho con...',
                            border: const OutlineInputBorder(),
                            errorText: errorText,
                          ),
                          onChanged: (_) {
                            if (errorText != null) {
                              setSheetState(() {
                                errorText = null;
                              });
                            }
                          },
                        ),
                        const SizedBox(height: 8),
                        SwitchListTile(
                          contentPadding: EdgeInsets.zero,
                          title: const Text(
                            'Yêu cầu bắt buộc dừng/tắt (khóa bảng nhắc cho đến khi tắt app)',
                          ),
                          value: requireClose,
                          onChanged: (val) {
                            setSheetState(() {
                              requireClose = val;
                            });
                          },
                        ),
                        const SizedBox(height: 12),
                        FilledButton.icon(
                          onPressed: () {
                            final msg = messageController.text.trim();
                            if (msg.isEmpty) {
                              setSheetState(() {
                                errorText = 'Vui lòng nhập nội dung lời nhắn.';
                              });
                              return;
                            }
                            Navigator.of(sheetContext).pop((
                              message: msg,
                              requireClose: requireClose,
                            ));
                          },
                          icon: const Icon(Icons.send_rounded),
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(48),
                          ),
                          label: const Text('Gửi lên màn hình'),
                        ),
                      ],
                    ),
                  ),
                );
              },
            );
          },
        );

    messageController.dispose();

    if (result == null || !context.mounted) {
      return false;
    }

    HapticFeedback.lightImpact();
    final role = _currentRole();
    return sendCommand(
      context,
      device: device,
      type: 'SEND_MESSAGE',
      extraData: <String, dynamic>{
        'message': result.message,
        'requireClose': result.requireClose,
      },
      lastActionSummary: '$role vừa gửi lời nhắn lúc ${_clockNow()}',
      successMessage: 'Đã gửi lời nhắn lên màn hình ${device.deviceName}',
      onSendingChanged: onSendingChanged,
    );
  }

  static Future<({int delaySeconds, String message})?> showShutdownDialog(
    BuildContext context,
    DeviceStatus device,
  ) async {
    int delaySeconds = 60;
    const defaultMessage = 'Bố/mẹ đã hẹn tắt máy. Con hãy lưu bài ngay nhé!';
    final messageController = TextEditingController(text: defaultMessage);

    final result = await showDialog<({int delaySeconds, String message})>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            final colorScheme = Theme.of(context).colorScheme;
            return AlertDialog(
              icon: Icon(
                Icons.power_settings_new_rounded,
                color: colorScheme.error,
                size: 36,
              ),
              title: Text('Tắt máy từ xa — ${device.deviceName}'),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Text(
                      'Chọn thời gian đếm ngược trên màn hình PC:',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        ChoiceChip(
                          label: const Text('Đếm ngược 60 giây (để con lưu bài)'),
                          selected: delaySeconds == 60,
                          onSelected: (_) {
                            setDialogState(() {
                              delaySeconds = 60;
                            });
                          },
                        ),
                        ChoiceChip(
                          label: const Text('Đếm ngược 10 giây (tắt nhanh)'),
                          selected: delaySeconds == 10,
                          onSelected: (_) {
                            setDialogState(() {
                              delaySeconds = 10;
                            });
                          },
                        ),
                      ],
                    ),
                    const SizedBox(height: 14),
                    TextField(
                      controller: messageController,
                      maxLines: 3,
                      decoration: const InputDecoration(
                        labelText: 'Lời nhắn hiển thị lúc đếm ngược',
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
                  style: FilledButton.styleFrom(
                    backgroundColor: colorScheme.error,
                    foregroundColor: colorScheme.onError,
                  ),
                  onPressed: () {
                    final text = messageController.text.trim();
                    Navigator.of(dialogContext).pop((
                      delaySeconds: delaySeconds,
                      message: text.isEmpty ? defaultMessage : text,
                    ));
                  },
                  child: const Text('Tắt máy ngay'),
                ),
              ],
            );
          },
        );
      },
    );

    messageController.dispose();
    return result;
  }

  static Future<DateTime?> sendShutdownCommand(
    BuildContext context, {
    required DeviceStatus device,
    required int delaySeconds,
    required String message,
    ValueChanged<bool>? onSendingChanged,
    VoidCallback? onCancelPressed,
  }) async {
    HapticFeedback.mediumImpact();
    onSendingChanged?.call(true);
    try {
      final role = _currentRole();
      await FirestoreService.instance.sendDeviceCommand(
        deviceId: device.deviceId,
        type: 'SHUTDOWN',
        actedBy: role,
        extraData: <String, dynamic>{
          'delaySeconds': delaySeconds,
          'message': message,
        },
        lastActionSummary:
            '$role vừa hẹn tắt máy (${delaySeconds}s) lúc ${_clockNow()}',
      );
      final deadline = DateTime.now().add(Duration(seconds: delaySeconds));
      if (context.mounted) {
        ScaffoldMessenger.of(context)
          ..hideCurrentSnackBar()
          ..showSnackBar(
            SnackBar(
              duration: Duration(seconds: delaySeconds),
              content: Text(
                'Đã gửi lệnh tắt ${device.deviceName} sau $delaySeconds giây',
              ),
              action: SnackBarAction(
                label: 'Hủy tắt máy',
                onPressed:
                    onCancelPressed ??
                    () => cancelShutdown(
                      context,
                      device: device,
                      onSendingChanged: onSendingChanged,
                    ),
              ),
            ),
          );
      }
      return deadline;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể gửi lệnh tắt máy: $e')),
        );
      }
      return null;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  static Future<bool> cancelShutdown(
    BuildContext context, {
    required DeviceStatus device,
    ValueChanged<bool>? onSendingChanged,
  }) {
    final role = _currentRole();
    return sendCommand(
      context,
      device: device,
      type: 'CANCEL_SHUTDOWN',
      lastActionSummary: '$role vừa hủy tắt máy lúc ${_clockNow()}',
      successMessage: 'Đã gửi lệnh hủy tắt máy tới ${device.deviceName}',
      onSendingChanged: onSendingChanged,
    );
  }

  static Future<bool> showLockNowDialog(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    final messageController = TextEditingController();

    final confirmedMessage = await showDialog<String>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          icon: Icon(
            Icons.lock_clock_rounded,
            color: Theme.of(dialogContext).colorScheme.primary,
            size: 34,
          ),
          title: Text('Khóa tạm thời — ${device.deviceName}'),
          content: SingleChildScrollView(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  'Màn hình máy tính của con sẽ bị khóa ngay lập tức cho đến khi bạn bấm Mở khóa máy.',
                ),
                const SizedBox(height: 12),
                TextField(
                  controller: messageController,
                  maxLines: 2,
                  decoration: const InputDecoration(
                    labelText: 'Lời nhắn hiển thị (không bắt buộc)',
                    hintText: 'Ví dụ: Tạm dừng để làm việc nhà nhé con!',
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
              onPressed: () =>
                  Navigator.of(dialogContext).pop(messageController.text.trim()),
              child: const Text('Khóa ngay'),
            ),
          ],
        );
      },
    );

    messageController.dispose();

    if (confirmedMessage == null || !context.mounted) {
      return false;
    }

    HapticFeedback.mediumImpact();
    final role = _currentRole();
    return sendCommand(
      context,
      device: device,
      type: 'LOCK_NOW',
      extraData: <String, dynamic>{'message': confirmedMessage},
      lastActionSummary: '$role vừa khóa màn hình máy lúc ${_clockNow()}',
      successMessage: 'Đã gửi lệnh khóa tạm thời tới ${device.deviceName}',
      onSendingChanged: onSendingChanged,
    );
  }

  static Future<bool> toggleLock(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) {
    if (device.isLockedByParent) {
      HapticFeedback.mediumImpact();
      final role = _currentRole();
      return sendCommand(
        context,
        device: device,
        type: 'UNLOCK_NOW',
        lastActionSummary: '$role vừa mở khóa máy lúc ${_clockNow()}',
        successMessage: 'Đã gửi lệnh mở khóa tới ${device.deviceName}',
        onSendingChanged: onSendingChanged,
      );
    }

    return showLockNowDialog(
      context,
      device,
      onSendingChanged: onSendingChanged,
    );
  }

  static Future<bool> showParentModeSheet(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    final now = DateTime.now();
    final isActive = device.isInParentMode(now);
    final untilText = device.parentModeUntil != null
        ? DateFormat('HH:mm').format(device.parentModeUntil!.toLocal())
        : '';
    const durations = <int>[30, 60, 120];

    final selectedMinutes = await showModalBottomSheet<int>(
      context: context,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (sheetContext) {
        final appColors = AppColors.of(sheetContext);
        const parentBlue = Color(0xFF2563EB);

        return Padding(
          padding: const EdgeInsets.fromLTRB(20, 4, 20, 24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Container(
                    width: 40,
                    height: 40,
                    decoration: BoxDecoration(
                      color: parentBlue.withValues(alpha: 0.14),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: const Icon(
                      Icons.supervisor_account_rounded,
                      color: parentBlue,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Chế độ Bố/mẹ dùng máy',
                          style: Theme.of(sheetContext).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        Text(
                          device.deviceName,
                          style: Theme.of(sheetContext).textTheme.bodySmall
                              ?.copyWith(color: appColors.secondaryText),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Text(
                isActive
                    ? 'Đang bật Chế độ Bố/mẹ đến $untilText. Tạm dừng tính giờ, không khóa màn hình và bỏ lọc hạn chế trong thời gian này.'
                    : 'Tạm dừng bộ đếm thời gian, bỏ giới hạn YouTube Restricted & VPN để bố/mẹ sử dụng máy tính thoải mái.',
                style: Theme.of(sheetContext).textTheme.bodyMedium?.copyWith(
                  color: appColors.secondaryText,
                ),
              ),
              const SizedBox(height: 16),
              if (isActive) ...[
                FilledButton.icon(
                  onPressed: () {
                    HapticFeedback.mediumImpact();
                    Navigator.of(sheetContext).pop(0);
                  },
                  style: FilledButton.styleFrom(
                    minimumSize: const Size.fromHeight(48),
                    backgroundColor: AppColors.coral,
                    foregroundColor: Colors.white,
                  ),
                  icon: const Icon(Icons.stop_circle_rounded),
                  label: const Text('Tắt chế độ Bố/mẹ ngay'),
                ),
                const SizedBox(height: 12),
                Text(
                  'Hoặc gia hạn lại thời gian:',
                  style: Theme.of(sheetContext).textTheme.labelLarge?.copyWith(
                    color: appColors.secondaryText,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 8),
              ],
              Row(
                children: durations
                    .asMap()
                    .entries
                    .map((entry) {
                      final idx = entry.key;
                      final mins = entry.value;
                      return Expanded(
                        child: Padding(
                          padding: EdgeInsets.only(
                            right: idx == durations.length - 1 ? 0 : 8,
                          ),
                          child: FilledButton.tonal(
                            onPressed: () {
                              HapticFeedback.lightImpact();
                              Navigator.of(sheetContext).pop(mins);
                            },
                            style: FilledButton.styleFrom(
                              minimumSize: const Size.fromHeight(50),
                              backgroundColor: parentBlue.withValues(
                                alpha: appColors.isDark ? 0.25 : 0.12,
                              ),
                              foregroundColor: parentBlue,
                            ),
                            child: Text(
                              '${mins}p',
                              style: AppTheme.tabular(
                                const TextStyle(
                                  fontSize: 16,
                                  fontWeight: FontWeight.bold,
                                ),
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

    if (selectedMinutes == null || !context.mounted) {
      return false;
    }

    HapticFeedback.lightImpact();
    onSendingChanged?.call(true);
    try {
      await FirestoreService.instance.setParentMode(
        deviceId: device.deviceId,
        minutes: selectedMinutes,
        actedBy: _currentRole(),
      );
      if (!context.mounted) {
        return true;
      }
      final msg = selectedMinutes > 0
          ? 'Đã bật Chế độ Bố/mẹ $selectedMinutes phút trên ${device.deviceName}'
          : 'Đã tắt Chế độ Bố/mẹ trên ${device.deviceName}';
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật Chế độ Bố/mẹ: $e')),
        );
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  static String formatDuration(int totalSeconds) {
    final safe = totalSeconds < 0 ? 0 : totalSeconds;
    final mins = safe ~/ 60;
    final secs = safe % 60;
    if (mins == 0) {
      return '${secs}s';
    }
    if (secs == 0) {
      return '$mins phút';
    }
    return '$mins phút ${secs}s';
  }
}
