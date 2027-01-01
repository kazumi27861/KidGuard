import 'dart:async';

import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../models/device_status.dart';
import '../models/global_config.dart';
import '../services/firestore_service.dart';
import '../services/parent_role_service.dart';
import '../services/shutdown_registry.dart';
import '../services/totp_generator.dart';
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

  /// Single Plan B accordion menu (`⋮`) for one PC:
  /// 1. Chế độ sử dụng (Học tập / Mùa thi / Bố mẹ dùng máy / Tạm ngắt Internet)
  /// 2. Ngoại lệ hôm nay (Giờ ngủ / Miễn tối nay / Hủy ngoại lệ / Tăng hạn mức)
  /// 3. Phút thưởng (1 dòng số dư + cộng/trừ/đổi)
  /// 4. Đặt lại bộ đếm (không xóa lịch sử ngày)
  /// 5. Quản lý thiết bị (Đổi tên / Gỡ liên kết — mặc định giữ lịch sử)
  static Future<void> showDeviceActionsAccordionSheet(
    BuildContext context, {
    required DeviceStatus device,
    required GlobalConfig config,
    required VoidCallback onRename,
    required VoidCallback onDelete,
    ValueChanged<bool>? onSendingChanged,
  }) async {
    final now = DateTime.now();
    String? expandedGroup;

    String modeStatus() {
      if (device.isInParentMode(now)) {
        return 'Bố mẹ dùng máy (${device.remainingParentModeMinutes(now)}p)';
      }
      if (device.isInExamMode(now)) {
        return 'Mùa thi (${device.remainingExamModeMinutes(now)}p)';
      }
      if (device.isInFocusMode(now)) {
        return 'Học tập (${device.remainingFocusMinutes(now)}p)';
      }
      if (device.isInternetPaused(now)) {
        return 'Ngắt Internet';
      }
      return 'Bình thường';
    }

    final activeOverride = device.activeTodayOverride(now);
    final overrideStatus = activeOverride == null
        ? 'Không có'
        : (activeOverride.disableBedtimeToday
              ? 'Miễn giờ ngủ tối nay'
              : (activeOverride.bedtimeExtensionMinutes > 0
                    ? 'Lùi giờ ngủ +${activeOverride.bedtimeExtensionMinutes}p'
                    : 'Tăng hạn mức +${activeOverride.extraQuotaMinutes}p'));

    await showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (sheetContext) {
        return StatefulBuilder(
          builder: (ctx, setSheetState) {
            Widget buildAccordionItem({
              required String id,
              required IconData icon,
              required String title,
              required String statusText,
              required Widget body,
            }) {
              final isOpen = expandedGroup == id;
              return Column(
                children: [
                  ListTile(
                    leading: Icon(icon),
                    title: Text(
                      title,
                      style: const TextStyle(fontWeight: FontWeight.w600),
                    ),
                    subtitle: Text(
                      statusText,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                    trailing: Icon(
                      isOpen
                          ? Icons.expand_less_rounded
                          : Icons.expand_more_rounded,
                    ),
                    onTap: () {
                      setSheetState(() {
                        expandedGroup = isOpen ? null : id;
                      });
                    },
                  ),
                  if (isOpen)
                    Padding(
                      padding: const EdgeInsets.fromLTRB(16, 0, 16, 12),
                      child: body,
                    ),
                  const Divider(height: 1),
                ],
              );
            }

            return SafeArea(
              child: SingleChildScrollView(
                padding: const EdgeInsets.fromLTRB(12, 0, 12, 20),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Padding(
                      padding: const EdgeInsets.fromLTRB(12, 4, 12, 10),
                      child: Text(
                        'Thao tác nhanh — ${device.deviceName}',
                        style: Theme.of(ctx).textTheme.titleMedium?.copyWith(
                          fontWeight: FontWeight.bold,
                        ),
                      ),
                    ),
                    buildAccordionItem(
                      id: 'modes',
                      icon: Icons.school_rounded,
                      title: 'Chế độ sử dụng',
                      statusText: modeStatus(),
                      body: Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          ActionChip(
                            avatar: const Icon(Icons.menu_book_rounded, size: 18),
                            label: Text(
                              device.isInFocusMode(now)
                                  ? 'Tắt Học tập'
                                  : 'Học tập 60p',
                            ),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setFocusMode(
                                deviceId: device.deviceId,
                                until: device.isInFocusMode(now)
                                    ? null
                                    : now.add(const Duration(minutes: 60)),
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            avatar: const Icon(Icons.quiz_rounded, size: 18),
                            label: Text(
                              device.isInExamMode(now)
                                  ? 'Tắt Mùa thi'
                                  : 'Mùa thi 60p',
                            ),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setExamAllowlistMode(
                                deviceId: device.deviceId,
                                enabled: !device.isInExamMode(now),
                                untilUtc: device.isInExamMode(now)
                                    ? null
                                    : now.toUtc().add(const Duration(minutes: 60)),
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            avatar: const Icon(
                              Icons.supervisor_account_rounded,
                              size: 18,
                            ),
                            label: Text(
                              device.isInParentMode(now)
                                  ? 'Tắt Bố mẹ dùng'
                                  : 'Bố mẹ dùng 60p',
                            ),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setParentMode(
                                deviceId: device.deviceId,
                                minutes: device.isInParentMode(now) ? 0 : 60,
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            avatar: const Icon(Icons.wifi_off_rounded, size: 18),
                            label: Text(
                              device.isInternetPaused(now)
                                  ? 'Mở lại Internet'
                                  : 'Ngắt Internet 30p',
                            ),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setPauseInternet(
                                deviceId: device.deviceId,
                                paused: !device.isInternetPaused(now),
                                untilUtc: device.isInternetPaused(now)
                                    ? null
                                    : now.toUtc().add(const Duration(minutes: 30)),
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                        ],
                      ),
                    ),
                    buildAccordionItem(
                      id: 'override',
                      icon: Icons.nightlight_round,
                      title: 'Ngoại lệ hôm nay',
                      statusText: overrideStatus,
                      body: Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          ActionChip(
                            label: const Text('Lùi giờ ngủ +30p'),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setTodayOverride(
                                deviceId: device.deviceId,
                                override: TodayOverride(
                                  date: DateFormat('yyyy-MM-dd').format(now),
                                  extraQuotaMinutes:
                                      activeOverride?.extraQuotaMinutes ?? 0,
                                  bedtimeExtensionMinutes: 30,
                                  disableBedtimeToday: false,
                                  updatedBy: _currentRole(),
                                ),
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            label: const Text('Miễn giờ ngủ tối nay'),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.setTodayOverride(
                                deviceId: device.deviceId,
                                override: TodayOverride(
                                  date: DateFormat('yyyy-MM-dd').format(now),
                                  extraQuotaMinutes:
                                      activeOverride?.extraQuotaMinutes ?? 0,
                                  bedtimeExtensionMinutes: 0,
                                  disableBedtimeToday: true,
                                  updatedBy: _currentRole(),
                                ),
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            label: const Text('Tăng hạn mức hôm nay'),
                            onPressed: () {
                              Navigator.of(sheetContext).pop();
                              showGrantTimeSheet(
                                context,
                                device,
                                initialTarget: 'today_quota',
                                onSendingChanged: onSendingChanged,
                              );
                            },
                          ),
                          if (activeOverride != null)
                            ActionChip(
                              label: const Text('Hủy ngoại lệ'),
                              onPressed: () async {
                                Navigator.of(sheetContext).pop();
                                await FirestoreService.instance.setTodayOverride(
                                  deviceId: device.deviceId,
                                  override: null,
                                  actedBy: _currentRole(),
                                );
                              },
                            ),
                        ],
                      ),
                    ),
                    buildAccordionItem(
                      id: 'rewards',
                      icon: Icons.stars_rounded,
                      title: 'Phút thưởng',
                      statusText: 'Số dư hiện có: ${device.rewardBankMinutes} phút',
                      body: Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          ActionChip(
                            label: const Text('+5 phút'),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.adjustRewardBank(
                                deviceId: device.deviceId,
                                deltaMinutes: 5,
                                reason: 'Thưởng thêm',
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          ActionChip(
                            label: const Text('+15 phút'),
                            onPressed: () async {
                              Navigator.of(sheetContext).pop();
                              await FirestoreService.instance.adjustRewardBank(
                                deviceId: device.deviceId,
                                deltaMinutes: 15,
                                reason: 'Thưởng thêm',
                                actedBy: _currentRole(),
                              );
                            },
                          ),
                          if (device.rewardBankMinutes >= 5)
                            ActionChip(
                              label: const Text('-5 phút'),
                              onPressed: () async {
                                Navigator.of(sheetContext).pop();
                                await FirestoreService.instance.adjustRewardBank(
                                  deviceId: device.deviceId,
                                  deltaMinutes: -5,
                                  reason: 'Điều chỉnh',
                                  actedBy: _currentRole(),
                                );
                              },
                            ),
                          if (device.rewardBankMinutes > 0)
                            ActionChip(
                              label: const Text('Đổi sang giờ chơi'),
                              onPressed: () {
                                Navigator.of(sheetContext).pop();
                                showGrantTimeSheet(
                                  context,
                                  device,
                                  onSendingChanged: onSendingChanged,
                                );
                              },
                            ),
                        ],
                      ),
                    ),
                    buildAccordionItem(
                      id: 'reset',
                      icon: Icons.restart_alt_rounded,
                      title: 'Đặt lại bộ đếm phiên',
                      statusText: 'Đưa bộ đếm phiên về 0 (giữ nguyên lịch sử ngày)',
                      body: Align(
                        alignment: Alignment.centerLeft,
                        child: FilledButton.tonalIcon(
                          icon: const Icon(Icons.restart_alt_rounded),
                          label: const Text('Xác nhận đặt lại bộ đếm'),
                          onPressed: () async {
                            Navigator.of(sheetContext).pop();
                            await sendCommand(
                              context,
                              device: device,
                              type: 'RESET_TIMER',
                              lastActionSummary:
                                  '${_currentRole()} vừa đặt lại bộ đếm lúc ${_clockNow()}',
                              successMessage:
                                  'Đã gửi lệnh đặt lại bộ đếm tới ${device.deviceName}',
                              onSendingChanged: onSendingChanged,
                            );
                          },
                        ),
                      ),
                    ),
                    buildAccordionItem(
                      id: 'manage',
                      icon: Icons.settings_applications_rounded,
                      title: 'Quản lý thiết bị',
                      statusText:
                          'ID: ${device.deviceId}${device.pcVersion != null ? ' • PC v${device.pcVersion}' : ''}',
                      body: Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          OutlinedButton.icon(
                            icon: const Icon(Icons.edit_rounded, size: 18),
                            label: const Text('Đổi tên máy'),
                            onPressed: () {
                              Navigator.of(sheetContext).pop();
                              onRename();
                            },
                          ),
                          OutlinedButton.icon(
                            style: OutlinedButton.styleFrom(
                              foregroundColor: AppColors.coral,
                            ),
                            icon: const Icon(Icons.link_off_rounded, size: 18),
                            label: const Text('Gỡ liên kết (giữ lịch sử)'),
                            onPressed: () {
                              Navigator.of(sheetContext).pop();
                              onDelete();
                            },
                          ),
                        ],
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
    String initialTarget = 'use_now',
  }) async {
    const presets = <int>[5, 15, 30, 60];
    final minutesController = TextEditingController(text: '15');
    final messageController = TextEditingController();
    int? parsedMinutes = 15;
    String? minutesError;
    bool useRewardBank = false;
    String grantTarget =
        initialTarget == 'today_quota' ? 'today_quota' : 'use_now';
    final hasRewardBank = device.rewardBankMinutes > 0;
    final currentUsedMin = (device.dailyTotalActiveSeconds / 60).floor();
    final currentBonusMin = (device.bonusSeconds / 60).floor();

    final result =
        await showModalBottomSheet<
          ({
            int minutes,
            String message,
            bool useRewardBank,
            String grantTarget,
          })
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
                final previewAdd = parsedMinutes ?? 0;

                return Padding(
                  padding: EdgeInsets.fromLTRB(20, 4, 20, 20 + viewInsets),
                  child: SingleChildScrollView(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Text(
                          'Thêm giờ — ${device.deviceName}',
                          style: Theme.of(context).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        const SizedBox(height: 12),
                        const Text(
                          'Mục đích thêm giờ:',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                        const SizedBox(height: 8),
                        SegmentedButton<String>(
                          segments: const [
                            ButtonSegment<String>(
                              value: 'use_now',
                              icon: Icon(Icons.play_arrow_rounded, size: 18),
                              label: Text('Dùng ngay'),
                            ),
                            ButtonSegment<String>(
                              value: 'today_quota',
                              icon: Icon(Icons.today_rounded, size: 18),
                              label: Text('Tăng hạn mức hôm nay'),
                            ),
                          ],
                          selected: <String>{grantTarget},
                          onSelectionChanged: (selection) {
                            if (selection.isNotEmpty) {
                              setSheetState(() {
                                grantTarget = selection.first;
                              });
                            }
                          },
                        ),
                        const SizedBox(height: 10),
                        Container(
                          padding: const EdgeInsets.all(10),
                          decoration: BoxDecoration(
                            color: Theme.of(context)
                                .colorScheme
                                .surfaceContainerHighest
                                .withValues(alpha: 0.55),
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: Text(
                            grantTarget == 'today_quota'
                                ? 'Đã dùng hôm nay: $currentUsedMin phút • Thưởng hiện tại: +$currentBonusMin phút → Sau khi lưu: +${currentBonusMin + previewAdd} phút.\nLưu ý: Không tự động dời giờ đi ngủ.'
                                : 'Thêm ngay $previewAdd phút vào phiên đang dùng (và tổng hôm nay +$previewAdd phút).\nLưu ý: Không tự động dời giờ đi ngủ.',
                            style: const TextStyle(fontSize: 12.5, height: 1.35),
                          ),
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
                                'Trừ vào Phút thưởng (đang có ${device.rewardBankMinutes} phút, chỉ trừ 1 lần)',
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
                                'Ví dụ: Xem thêm 15 phút rồi đi ngủ nhé con!',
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
                                    grantTarget: grantTarget,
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
                                      ? 'Đổi $parsedMinutes phút thưởng'
                                      : (grantTarget == 'today_quota'
                                            ? 'Tăng hạn mức hôm nay +$parsedMinutes phút'
                                            : 'Xác nhận cho thêm $parsedMinutes phút'))
                                : 'Xác nhận thêm giờ',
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
        grantTarget: result.grantTarget,
      );
      if (!context.mounted) {
        return true;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            result.useRewardBank
                ? 'Đã đổi ${result.minutes} phút từ Phút thưởng cho ${device.deviceName}'
                : (result.grantTarget == 'today_quota'
                      ? 'Đã tăng hạn mức hôm nay +${result.minutes} phút cho ${device.deviceName}'
                      : 'Đã cho ${device.deviceName} thêm ${result.minutes} phút dùng ngay'),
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

  static Future<({bool cancel, int delaySeconds, String message})?>
  showShutdownDialog(
    BuildContext context,
    DeviceStatus device,
  ) async {
    int delaySeconds = 60;
    const defaultMessage = 'Bố/mẹ đã hẹn tắt máy. Con hãy lưu bài ngay nhé!';
    final messageController = TextEditingController(text: defaultMessage);
    final isAlreadyPending = ShutdownRegistry.instance.isPending(device.deviceId);
    final pendingRemaining = ShutdownRegistry.instance.remainingSeconds(
      device.deviceId,
    );

    final result =
        await showDialog<({bool cancel, int delaySeconds, String message})>(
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
                    if (isAlreadyPending) ...[
                      Container(
                        width: double.infinity,
                        padding: const EdgeInsets.all(12),
                        decoration: BoxDecoration(
                          color: AppColors.coral.withValues(alpha: 0.14),
                          borderRadius: BorderRadius.circular(14),
                          border: Border.all(
                            color: AppColors.coral.withValues(alpha: 0.45),
                          ),
                        ),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Row(
                              children: [
                                const Icon(
                                  Icons.timer_rounded,
                                  color: AppColors.coral,
                                  size: 20,
                                ),
                                const SizedBox(width: 8),
                                Expanded(
                                  child: Text(
                                    'Máy đang đếm ngược tắt máy (${pendingRemaining}s).',
                                    style: AppTheme.tabular(
                                      const TextStyle(
                                        fontWeight: FontWeight.bold,
                                        color: AppColors.coral,
                                      ),
                                    ),
                                  ),
                                ),
                              ],
                            ),
                            const SizedBox(height: 10),
                            FilledButton.icon(
                              onPressed: () {
                                Navigator.of(dialogContext).pop((
                                  cancel: true,
                                  delaySeconds: 0,
                                  message: '',
                                ));
                              },
                              style: FilledButton.styleFrom(
                                backgroundColor: AppColors.coral,
                                foregroundColor: Colors.white,
                                minimumSize: const Size.fromHeight(44),
                              ),
                              icon: const Icon(Icons.cancel_rounded),
                              label: const Text('Hủy hẹn tắt máy'),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 14),
                    ],
                    const Text(
                      'Chọn thời gian đếm ngược trên màn hình PC:',
                      style: TextStyle(fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 8),
                    Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        for (final option in const <({int seconds, String label})>[
                          (
                            seconds: 60,
                            label: 'Đếm ngược 60 giây (để con lưu bài)',
                          ),
                          (seconds: 10, label: 'Đếm ngược 10 giây (tắt nhanh)'),
                        ]) ...[
                          if (option.seconds == 10) const SizedBox(height: 8),
                          InkWell(
                            borderRadius: BorderRadius.circular(12),
                            onTap: () {
                              setDialogState(() {
                                delaySeconds = option.seconds;
                              });
                            },
                            child: Container(
                              width: double.infinity,
                              padding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 10,
                              ),
                              decoration: BoxDecoration(
                                color: delaySeconds == option.seconds
                                    ? colorScheme.primaryContainer.withValues(
                                        alpha: 0.45,
                                      )
                                    : colorScheme.surfaceContainerHighest
                                        .withValues(alpha: 0.35),
                                borderRadius: BorderRadius.circular(12),
                                border: Border.all(
                                  color: delaySeconds == option.seconds
                                      ? colorScheme.primary
                                      : colorScheme.outlineVariant,
                                  width: delaySeconds == option.seconds ? 1.5 : 1,
                                ),
                              ),
                              child: Row(
                                children: [
                                  Icon(
                                    delaySeconds == option.seconds
                                        ? Icons.check_circle_rounded
                                        : Icons.radio_button_unchecked_rounded,
                                    size: 20,
                                    color: delaySeconds == option.seconds
                                        ? colorScheme.primary
                                        : colorScheme.onSurfaceVariant,
                                  ),
                                  const SizedBox(width: 10),
                                  Expanded(
                                    child: Text(
                                      option.label,
                                      softWrap: true,
                                      style: TextStyle(
                                        fontWeight:
                                            delaySeconds == option.seconds
                                                ? FontWeight.w700
                                                : FontWeight.w500,
                                      ),
                                    ),
                                  ),
                                ],
                              ),
                            ),
                          ),
                        ],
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
                  child: const Text('Đóng'),
                ),
                FilledButton(
                  style: FilledButton.styleFrom(
                    backgroundColor: colorScheme.error,
                    foregroundColor: colorScheme.onError,
                  ),
                  onPressed: () {
                    final text = messageController.text.trim();
                    Navigator.of(dialogContext).pop((
                      cancel: false,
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
      await ShutdownRegistry.instance.set(device.deviceId, deadline);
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
  }) async {
    await ShutdownRegistry.instance.clear(device.deviceId);
    if (!context.mounted) {
      return false;
    }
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

  static Future<bool> resolveApprovalRequest(
    BuildContext context, {
    required DeviceStatus device,
    required ApprovalRequest request,
    required String decision,
    ValueChanged<bool>? onSendingChanged,
  }) async {
    HapticFeedback.lightImpact();
    onSendingChanged?.call(true);
    try {
      await FirestoreService.instance.resolveApprovalRequest(
        device: device,
        request: request,
        decision: decision,
        actedBy: _currentRole(),
      );
      if (!context.mounted) {
        return true;
      }
      final msg = switch (decision.trim().toUpperCase()) {
        'APPROVED_ONCE' => 'Đã cho phép 1 lần: ${request.target}',
        'APPROVED_ALWAYS' => request.isWebDomain
            ? 'Đã mở khóa trang: ${request.target}'
            : 'Đã luôn cho phép tệp: ${request.target}',
        _ => 'Đã từ chối yêu cầu: ${request.target}',
      };
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể xử lý yêu cầu: $e')),
        );
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  /// Opens the "Cắt mạng" (Pause Internet) bottom sheet: 30p / 60p / Cho đến khi bật lại / Mở lại mạng.
  static Future<bool> showPauseInternetSheet(
    BuildContext context,
    DeviceStatus device, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    final now = DateTime.now();
    final isPaused = device.isInternetPaused(now);
    final untilText = device.pauseInternetUntilUtc != null
        ? DateFormat('HH:mm').format(device.pauseInternetUntilUtc!.toLocal())
        : null;

    // -1 = resume, 0 = indefinite, >0 = minutes
    final choice = await showModalBottomSheet<int>(
      context: context,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (sheetContext) {
        final appColors = AppColors.of(sheetContext);
        const accentOrange = Color(0xFFEA580C);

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
                      color: accentOrange.withValues(alpha: 0.14),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: Icon(
                      isPaused ? Icons.wifi_off_rounded : Icons.wifi_tethering_off_rounded,
                      color: accentOrange,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Cắt mạng — ${device.deviceName}',
                          style: Theme.of(sheetContext).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        Text(
                          isPaused
                              ? (untilText != null
                                    ? 'Đang cắt mạng đến $untilText'
                                    : 'Đang cắt mạng cho đến khi bật lại')
                              : 'Chặn toàn bộ Internet nhưng vẫn mở máy học offline (Word, Excel...)',
                          style: Theme.of(sheetContext).textTheme.bodySmall
                              ?.copyWith(color: appColors.secondaryText),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              if (isPaused) ...[
                FilledButton.icon(
                  onPressed: () {
                    HapticFeedback.mediumImpact();
                    Navigator.of(sheetContext).pop(-1);
                  },
                  style: FilledButton.styleFrom(
                    minimumSize: const Size.fromHeight(48),
                    backgroundColor: AppColors.emerald,
                    foregroundColor: Colors.white,
                  ),
                  icon: const Icon(Icons.wifi_rounded),
                  label: const Text('Mở lại mạng ngay'),
                ),
                const SizedBox(height: 12),
                Text(
                  'Hoặc đặt lại thời gian cắt mạng:',
                  style: Theme.of(sheetContext).textTheme.labelLarge?.copyWith(
                    color: appColors.secondaryText,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 8),
              ],
              Row(
                children: [
                  Expanded(
                    child: FilledButton.tonal(
                      onPressed: () {
                        HapticFeedback.lightImpact();
                        Navigator.of(sheetContext).pop(30);
                      },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(50),
                        backgroundColor: accentOrange.withValues(
                          alpha: appColors.isDark ? 0.25 : 0.12,
                        ),
                        foregroundColor: accentOrange,
                      ),
                      child: const Text(
                        '30 phút',
                        style: TextStyle(fontWeight: FontWeight.bold),
                      ),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: FilledButton.tonal(
                      onPressed: () {
                        HapticFeedback.lightImpact();
                        Navigator.of(sheetContext).pop(60);
                      },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(50),
                        backgroundColor: accentOrange.withValues(
                          alpha: appColors.isDark ? 0.25 : 0.12,
                        ),
                        foregroundColor: accentOrange,
                      ),
                      child: const Text(
                        '60 phút',
                        style: TextStyle(fontWeight: FontWeight.bold),
                      ),
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              OutlinedButton.icon(
                onPressed: () {
                  HapticFeedback.mediumImpact();
                  Navigator.of(sheetContext).pop(0);
                },
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(48),
                  foregroundColor: accentOrange,
                  side: BorderSide(color: accentOrange.withValues(alpha: 0.6)),
                ),
                icon: const Icon(Icons.wifi_off_rounded, size: 18),
                label: const Text('Cho đến khi bật lại'),
              ),
            ],
          ),
        );
      },
    );

    if (choice == null || !context.mounted) {
      return false;
    }

    onSendingChanged?.call(true);
    try {
      final paused = choice >= 0;
      final untilUtc = choice > 0
          ? DateTime.now().toUtc().add(Duration(minutes: choice))
          : null;
      await FirestoreService.instance.setPauseInternet(
        deviceId: device.deviceId,
        paused: paused,
        untilUtc: untilUtc,
        actedBy: _currentRole(),
      );
      if (!context.mounted) {
        return true;
      }
      final msg = !paused
          ? 'Đã mở lại mạng Internet trên ${device.deviceName}'
          : (choice == 0
                ? 'Đã cắt mạng ${device.deviceName} cho đến khi bật lại'
                : 'Đã cắt mạng ${device.deviceName} trong $choice phút');
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật trạng thái mạng: $e')),
        );
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  /// Opens the "Mùa thi — Chỉ cho phép" bottom sheet: 30p / 60p / 90p / Không giới hạn / Tắt.
  static Future<bool> showExamModeSheet(
    BuildContext context,
    DeviceStatus device,
    GlobalConfig config, {
    ValueChanged<bool>? onSendingChanged,
  }) async {
    final now = DateTime.now();
    final isExam = device.isInExamMode(now);
    final untilText = device.examModeUntilUtc != null
        ? DateFormat('HH:mm').format(device.examModeUntilUtc!.toLocal())
        : null;

    // -2 = manage domains, -1 = disable, 0 = unlimited, >0 = minutes
    final choice = await showModalBottomSheet<int>(
      context: context,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (sheetContext) {
        final appColors = AppColors.of(sheetContext);
        const examTeal = Color(0xFF0D9488);
        const durations = <int>[30, 60, 90];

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
                      color: examTeal.withValues(alpha: 0.14),
                      borderRadius: BorderRadius.circular(12),
                    ),
                    child: const Icon(
                      Icons.workspace_premium_rounded,
                      color: examTeal,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Mùa thi — Chỉ cho phép',
                          style: Theme.of(sheetContext).textTheme.titleLarge
                              ?.copyWith(fontWeight: FontWeight.bold),
                        ),
                        Text(
                          isExam
                              ? (untilText != null
                                    ? 'Đang bật đến $untilText'
                                    : 'Đang bật (không giới hạn thời gian)')
                              : 'Chặn mọi web khác, chỉ mở ${config.examAllowedDomains.length} trang học tập đã duyệt.',
                          style: Theme.of(sheetContext).textTheme.bodySmall
                              ?.copyWith(color: appColors.secondaryText),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              if (isExam) ...[
                FilledButton.icon(
                  onPressed: () {
                    HapticFeedback.mediumImpact();
                    Navigator.of(sheetContext).pop(-1);
                  },
                  style: FilledButton.styleFrom(
                    minimumSize: const Size.fromHeight(48),
                    backgroundColor: AppColors.coral,
                    foregroundColor: Colors.white,
                  ),
                  icon: const Icon(Icons.stop_circle_rounded),
                  label: const Text('Tắt Chế độ Mùa thi'),
                ),
                const SizedBox(height: 12),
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
                              backgroundColor: examTeal.withValues(
                                alpha: appColors.isDark ? 0.25 : 0.12,
                              ),
                              foregroundColor: examTeal,
                            ),
                            child: Text(
                              '${mins}p',
                              style: AppTheme.tabular(
                                const TextStyle(
                                  fontSize: 15,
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
              const SizedBox(height: 10),
              OutlinedButton.icon(
                onPressed: () {
                  HapticFeedback.lightImpact();
                  Navigator.of(sheetContext).pop(0);
                },
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(46),
                  foregroundColor: examTeal,
                  side: BorderSide(color: examTeal.withValues(alpha: 0.6)),
                ),
                icon: const Icon(Icons.all_inclusive_rounded, size: 18),
                label: const Text('Không giới hạn (đến khi tắt)'),
              ),
              const SizedBox(height: 6),
              TextButton.icon(
                onPressed: () => Navigator.of(sheetContext).pop(-2),
                icon: const Icon(Icons.language_rounded, size: 18),
                label: Text(
                  'Xem / sửa danh sách trang Mùa thi (${config.examAllowedDomains.length})',
                ),
              ),
            ],
          ),
        );
      },
    );

    if (choice == null || !context.mounted) {
      return false;
    }
    if (choice == -2) {
      await showExamAllowedDomainsSheet(context, config);
      return false;
    }

    onSendingChanged?.call(true);
    try {
      final enabled = choice >= 0;
      final untilUtc = choice > 0
          ? DateTime.now().toUtc().add(Duration(minutes: choice))
          : null;
      await FirestoreService.instance.setExamAllowlistMode(
        deviceId: device.deviceId,
        enabled: enabled,
        untilUtc: untilUtc,
        actedBy: _currentRole(),
      );
      if (!context.mounted) {
        return true;
      }
      final msg = !enabled
          ? 'Đã tắt Chế độ Mùa thi trên ${device.deviceName}'
          : (choice == 0
                ? 'Đã bật Chế độ Mùa thi (không giới hạn) trên ${device.deviceName}'
                : 'Đã bật Chế độ Mùa thi $choice phút trên ${device.deviceName}');
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      return true;
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể cập nhật Chế độ Mùa thi: $e')),
        );
      }
      return false;
    } finally {
      onSendingChanged?.call(false);
    }
  }

  /// Opens a modal bottom sheet to view, add, remove, or restore `examAllowedDomains`.
  static Future<void> showExamAllowedDomainsSheet(
    BuildContext context,
    GlobalConfig initialConfig,
  ) {
    return showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (_) => _ExamAllowedDomainsSheet(initialConfig: initialConfig),
    );
  }

  /// Opens the offline-capable 6-digit One-Time Access Code bottom sheet.
  static Future<void> showOneTimeCodeSheet(BuildContext context) {
    return showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(28)),
      ),
      builder: (_) => const _OneTimeCodeSheet(),
    );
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

class _ExamAllowedDomainsSheet extends StatefulWidget {
  const _ExamAllowedDomainsSheet({required this.initialConfig});

  final GlobalConfig initialConfig;

  @override
  State<_ExamAllowedDomainsSheet> createState() =>
      _ExamAllowedDomainsSheetState();
}

class _ExamAllowedDomainsSheetState extends State<_ExamAllowedDomainsSheet> {
  final _domainController = TextEditingController();
  bool _isMutating = false;
  String? _errorText;
  String? _statusMessage;

  @override
  void dispose() {
    _domainController.dispose();
    super.dispose();
  }

  Future<void> _addDomain() async {
    final raw = _domainController.text;
    setState(() {
      _isMutating = true;
      _errorText = null;
      _statusMessage = null;
    });
    try {
      HapticFeedback.lightImpact();
      await FirestoreService.instance.addExamAllowedDomain(raw);
      _domainController.clear();
      if (mounted) {
        setState(() {
          _statusMessage = 'Đã thêm trang học tập cho Chế độ Mùa thi.';
        });
      }
    } on FormatException catch (e) {
      if (mounted) {
        setState(() {
          _errorText = e.message;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorText = 'Không thể thêm tên miền: $e';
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

  Future<void> _removeDomain(String domain) async {
    setState(() {
      _isMutating = true;
      _errorText = null;
      _statusMessage = null;
    });
    try {
      HapticFeedback.lightImpact();
      await FirestoreService.instance.removeExamAllowedDomain(domain);
      if (mounted) {
        setState(() {
          _statusMessage = 'Đã xóa "$domain".';
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorText = 'Không thể xóa tên miền: $e';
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

  Future<void> _restoreDefaults() async {
    setState(() {
      _isMutating = true;
      _errorText = null;
      _statusMessage = null;
    });
    try {
      HapticFeedback.lightImpact();
      await FirestoreService.instance.restoreDefaultExamAllowedDomains();
      if (mounted) {
        setState(() {
          _statusMessage = 'Đã nạp lại danh sách trang Mùa thi mặc định.';
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _errorText = 'Không thể nạp mặc định: $e';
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
        final domains = config.examAllowedDomains;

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
                  'Trang học tập Chế độ Mùa thi',
                  style: textTheme.titleLarge?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                const SizedBox(height: 4),
                Text(
                  'Khi bật Mùa thi, PC chỉ mở được các tên miền trong danh sách này.',
                  style: textTheme.bodySmall?.copyWith(
                    color: appColors.secondaryText,
                  ),
                ),
                const SizedBox(height: 14),
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _domainController,
                        textInputAction: TextInputAction.done,
                        onSubmitted: (_) => _isMutating ? null : _addDomain(),
                        decoration: InputDecoration(
                          hintText: 'VD: olm.vn, azota.vn...',
                          isDense: true,
                          errorText: _errorText,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    FilledButton(
                      onPressed: _isMutating ? null : _addDomain,
                      style: FilledButton.styleFrom(
                        minimumSize: const Size(84, 48),
                      ),
                      child: const Text('Thêm'),
                    ),
                  ],
                ),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating ? null : _restoreDefaults,
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp mặc định'),
                  ),
                ),
                if (_statusMessage != null) ...[
                  Text(
                    _statusMessage!,
                    style: textTheme.bodySmall?.copyWith(
                      color: AppColors.emerald,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  const SizedBox(height: 8),
                ],
                Flexible(
                  child: SingleChildScrollView(
                    child: domains.isEmpty
                        ? Text(
                            'Chưa có tên miền học tập nào.',
                            style: textTheme.bodyMedium?.copyWith(
                              color: appColors.secondaryText,
                            ),
                          )
                        : Wrap(
                            spacing: 8,
                            runSpacing: 8,
                            children: domains
                                .map(
                                  (d) => InputChip(
                                    label: Text(
                                      d,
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
                                        : () => _removeDomain(d),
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

/// Prominent 1-tap approval request card for child `FILE_EXEC` or `WEB_DOMAIN` requests.
class ApprovalRequestCard extends StatelessWidget {
  const ApprovalRequestCard({
    super.key,
    required this.request,
    required this.enabled,
    required this.onDecision,
  });

  final ApprovalRequest request;
  final bool enabled;
  final ValueChanged<String> onDecision;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final isFile = request.isFileExec;
    final accent = isFile ? AppColors.amber : const Color(0xFF2563EB);
    final createdLabel = request.createdAtUtc != null
        ? DateFormat('HH:mm').format(request.createdAtUtc!.toLocal())
        : null;
    final shaShort =
        (request.fileSha256 != null && request.fileSha256!.length >= 12)
        ? '${request.fileSha256!.substring(0, 12)}…'
        : request.fileSha256;

    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: accent.withValues(alpha: appColors.isDark ? 0.16 : 0.10),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: accent.withValues(alpha: 0.45), width: 1.3),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 34,
                height: 34,
                decoration: BoxDecoration(
                  color: accent.withValues(alpha: 0.18),
                  borderRadius: BorderRadius.circular(10),
                ),
                child: Icon(
                  isFile
                      ? Icons.install_desktop_rounded
                      : Icons.public_rounded,
                  color: accent,
                  size: 19,
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      isFile
                          ? 'Con xin phép mở tệp cài đặt'
                          : 'Con xin phép mở trang web',
                      style: textTheme.titleSmall?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    if (createdLabel != null)
                      Text(
                        'Gửi lúc $createdLabel',
                        style: textTheme.labelSmall?.copyWith(
                          color: appColors.secondaryText,
                        ),
                      ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Container(
            width: double.infinity,
            padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
            decoration: BoxDecoration(
              color: appColors.cardSurface.withValues(alpha: 0.85),
              borderRadius: BorderRadius.circular(10),
              border: Border.all(color: appColors.cardBorder),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  request.target,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: textTheme.bodyMedium?.copyWith(
                    fontWeight: FontWeight.w700,
                  ),
                ),
                if (request.reason.isNotEmpty) ...[
                  const SizedBox(height: 3),
                  Text(
                    request.reason,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: textTheme.bodySmall?.copyWith(
                      color: appColors.secondaryText,
                    ),
                  ),
                ],
                if (isFile && shaShort != null && shaShort.isNotEmpty) ...[
                  const SizedBox(height: 3),
                  Text(
                    'SHA-256: $shaShort',
                    style: AppTheme.tabular(
                      textTheme.labelSmall?.copyWith(
                        color: appColors.secondaryText,
                        fontFamily: 'monospace',
                      ),
                    ),
                  ),
                ],
              ],
            ),
          ),
          const SizedBox(height: 10),
          if (isFile) ...[
            Row(
              children: [
                Expanded(
                  child: FilledButton(
                    onPressed: enabled
                        ? () => onDecision('APPROVED_ONCE')
                        : null,
                    style: FilledButton.styleFrom(
                      minimumSize: const Size.fromHeight(42),
                      padding: const EdgeInsets.symmetric(horizontal: 8),
                    ),
                    child: const Text(
                      'Cho phép 1 lần',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: FilledButton.tonal(
                    onPressed: enabled
                        ? () => onDecision('APPROVED_ALWAYS')
                        : null,
                    style: FilledButton.styleFrom(
                      minimumSize: const Size.fromHeight(42),
                      padding: const EdgeInsets.symmetric(horizontal: 8),
                      backgroundColor: AppColors.emerald.withValues(
                        alpha: appColors.isDark ? 0.28 : 0.16,
                      ),
                      foregroundColor: appColors.isDark
                          ? const Color(0xFF34D399)
                          : const Color(0xFF047857),
                    ),
                    child: const Text(
                      'Luôn cho phép tệp này',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 8),
            SizedBox(
              width: double.infinity,
              child: OutlinedButton(
                onPressed: enabled ? () => onDecision('DENIED') : null,
                style: OutlinedButton.styleFrom(
                  minimumSize: const Size.fromHeight(40),
                  foregroundColor: AppColors.coral,
                  side: const BorderSide(color: AppColors.coral),
                ),
                child: const Text('Từ chối'),
              ),
            ),
          ] else ...[
            Row(
              children: [
                Expanded(
                  child: FilledButton.icon(
                    onPressed: enabled
                        ? () => onDecision('APPROVED_ALWAYS')
                        : null,
                    style: FilledButton.styleFrom(
                      minimumSize: const Size.fromHeight(42),
                      backgroundColor: AppColors.emerald,
                      foregroundColor: Colors.white,
                    ),
                    icon: const Icon(Icons.check_rounded, size: 18),
                    label: const Text('Cho phép trang này'),
                  ),
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: OutlinedButton(
                    onPressed: enabled ? () => onDecision('DENIED') : null,
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size.fromHeight(42),
                      foregroundColor: AppColors.coral,
                      side: const BorderSide(color: AppColors.coral),
                    ),
                    child: const Text('Từ chối'),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

class _OneTimeCodeSheet extends StatefulWidget {
  const _OneTimeCodeSheet();

  @override
  State<_OneTimeCodeSheet> createState() => _OneTimeCodeSheetState();
}

class _OneTimeCodeSheetState extends State<_OneTimeCodeSheet> {
  Timer? _tick;
  bool _isInitializing = false;
  String? _initError;

  @override
  void initState() {
    super.initState();
    _tick = Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted) {
        setState(() {});
      }
    });
    _ensureSecretReady();
  }

  @override
  void dispose() {
    _tick?.cancel();
    super.dispose();
  }

  Future<void> _ensureSecretReady() async {
    final cached = await TotpGenerator.loadCachedSecret();
    if (cached != null && cached.isNotEmpty) {
      return;
    }
    if (!mounted) {
      return;
    }
    setState(() {
      _isInitializing = true;
      _initError = null;
    });
    try {
      await FirestoreService.instance.ensureTotpSecretIfMissing();
    } catch (e) {
      if (mounted) {
        setState(() {
          _initError =
              'Cần kết nối mạng lần đầu để đồng bộ khóa bí mật với PC ($e).';
        });
      }
    } finally {
      if (mounted) {
        setState(() {
          _isInitializing = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final utcNow = DateTime.now().toUtc();
    final remainingSec = TotpGenerator.remainingSecondsInStep(utcNow);
    final mins = (remainingSec ~/ 60).toString().padLeft(2, '0');
    final secs = (remainingSec % 60).toString().padLeft(2, '0');
    final progress = (remainingSec / TotpGenerator.defaultStepSeconds).clamp(
      0.0,
      1.0,
    );

    return ValueListenableBuilder<String?>(
      valueListenable: TotpGenerator.cachedSecretNotifier,
      builder: (context, cachedSecret, _) {
        String? rawCode;
        if (cachedSecret != null && cachedSecret.isNotEmpty) {
          try {
            rawCode = TotpGenerator.generateCode(cachedSecret, utcNow);
          } catch (_) {
            rawCode = null;
          }
        }
        final formattedCode = rawCode != null
            ? TotpGenerator.formatDisplayCode(rawCode)
            : '--- ---';

        return Padding(
          padding: const EdgeInsets.fromLTRB(20, 4, 20, 28),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Container(
                    width: 44,
                    height: 44,
                    decoration: BoxDecoration(
                      gradient: AppColors.heroGradient,
                      borderRadius: BorderRadius.circular(14),
                    ),
                    child: const Icon(
                      Icons.vpn_key_rounded,
                      color: Colors.white,
                      size: 22,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Mã truy cập 1 lần',
                          style: textTheme.titleLarge?.copyWith(
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                        Text(
                          'Chống nhìn trộm PIN — đổi tự động mỗi 15 phút (hoạt động offline)',
                          style: textTheme.bodySmall?.copyWith(
                            color: appColors.secondaryText,
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 18),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: 20,
                  vertical: 20,
                ),
                decoration: BoxDecoration(
                  color: appColors.subtleSurface,
                  borderRadius: BorderRadius.circular(20),
                  border: Border.all(
                    color: appColors.accent.withValues(alpha: 0.35),
                    width: 1.5,
                  ),
                ),
                child: Column(
                  children: [
                    if (_isInitializing && rawCode == null)
                      const Padding(
                        padding: EdgeInsets.symmetric(vertical: 12),
                        child: CircularProgressIndicator(),
                      )
                    else
                      SelectableText(
                        formattedCode,
                        textAlign: TextAlign.center,
                        style: AppTheme.tabular(
                          textTheme.displaySmall?.copyWith(
                            fontWeight: FontWeight.w800,
                            letterSpacing: 4,
                            color: appColors.accent,
                          ),
                        ),
                      ),
                    const SizedBox(height: 12),
                    ClipRRect(
                      borderRadius: BorderRadius.circular(999),
                      child: LinearProgressIndicator(
                        value: progress,
                        minHeight: 7,
                        backgroundColor: appColors.cardBorder,
                      ),
                    ),
                    const SizedBox(height: 8),
                    Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Icon(
                              Icons.offline_pin_rounded,
                              size: 16,
                              color: rawCode != null
                                  ? AppColors.emerald
                                  : appColors.secondaryText,
                            ),
                            const SizedBox(width: 6),
                            Text(
                              rawCode != null
                                  ? 'Hoạt động 100% offline'
                                  : 'Chưa có khóa bí mật',
                              style: textTheme.labelMedium?.copyWith(
                                color: rawCode != null
                                    ? AppColors.emerald
                                    : appColors.secondaryText,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ],
                        ),
                        Text(
                          'Đổi mã sau $mins:$secs',
                          style: AppTheme.tabular(
                            textTheme.labelMedium?.copyWith(
                              color: appColors.secondaryText,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
              if (_initError != null && rawCode == null) ...[
                const SizedBox(height: 12),
                Text(
                  _initError!,
                  style: textTheme.bodySmall?.copyWith(color: AppColors.coral),
                ),
              ],
              const SizedBox(height: 14),
              Row(
                children: [
                  Expanded(
                    child: FilledButton.icon(
                      onPressed: rawCode == null
                          ? null
                          : () async {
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
                                    'Đã sao chép mã $formattedCode vào bộ nhớ tạm',
                                  ),
                                ),
                              );
                            },
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(48),
                      ),
                      icon: const Icon(Icons.copy_rounded, size: 18),
                      label: const Text('Sao chép mã'),
                    ),
                  ),
                ],
              ),
            ],
          ),
        );
      },
    );
  }
}
