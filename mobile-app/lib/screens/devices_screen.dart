import 'dart:async';

import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../models/blocked_log.dart';
import '../models/device_status.dart';
import '../models/global_config.dart';
import '../services/firestore_service.dart';
import '../services/shutdown_registry.dart';
import '../theme/app_theme.dart';
import '../utils/firebase_error_formatter.dart';
import '../widgets/device_command_sheets.dart';
import '../widgets/pro_ui_widgets.dart';
import 'device_detail_screen.dart';

/// Tab 1 — Realtime overview of child PCs with smart sorting, batch delete, time management, messaging, and remote shutdown.
class DevicesScreen extends StatefulWidget {
  const DevicesScreen({super.key, this.onSelectionChanged});

  final ValueChanged<int>? onSelectionChanged;

  @override
  State<DevicesScreen> createState() => DevicesScreenState();
}

class DevicesScreenState extends State<DevicesScreen> {
  final Set<String> _sendingDeviceIds = <String>{};
  final Set<String> _selectedDeviceIds = <String>{};

  List<DeviceStatus> _latestDevices = const <DeviceStatus>[];
  Timer? _uiTickTimer;

  bool get _isSelectionMode => _selectedDeviceIds.isNotEmpty;

  @override
  void initState() {
    super.initState();
    ShutdownRegistry.instance.addListener(_onShutdownRegistryChanged);
    // Refresh every second to keep the 90s online check and any active shutdown countdown accurate.
    _uiTickTimer = Timer.periodic(
      const Duration(seconds: 1),
      (_) => _handleUiTick(),
    );
  }

  @override
  void dispose() {
    ShutdownRegistry.instance.removeListener(_onShutdownRegistryChanged);
    _uiTickTimer?.cancel();
    super.dispose();
  }

  void _onShutdownRegistryChanged() {
    if (mounted) {
      setState(() {});
    }
  }

  void _handleUiTick() {
    final now = DateTime.now();
    unawaited(ShutdownRegistry.instance.pruneExpired());

    if (ShutdownRegistry.instance.hasAnyPending || now.second % 15 == 0) {
      if (mounted) {
        setState(() {});
      }
    }
  }

  void _notifySelectionCount() {
    widget.onSelectionChanged?.call(_selectedDeviceIds.length);
  }

  void exitSelectionMode() {
    if (_selectedDeviceIds.isEmpty) {
      return;
    }
    setState(() {
      _selectedDeviceIds.clear();
    });
    _notifySelectionCount();
  }

  void selectOfflineDevices() {
    final now = DateTime.now();
    final offlineIds = _latestDevices
        .where((device) => !device.isEffectivelyOnline(now))
        .map((device) => device.deviceId)
        .toList(growable: false);

    if (offlineIds.isEmpty) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Không có máy nào đang ngoại tuyến.')),
        );
      }
      return;
    }

    FirestoreService.instance.setSelectedDeviceFilter(null);
    setState(() {
      _selectedDeviceIds.addAll(offlineIds);
    });
    _notifySelectionCount();
  }

  Future<void> confirmAndDeleteOfflineDevices() async {
    final now = DateTime.now();
    final offlineTargets = _latestDevices
        .where((device) => !device.isEffectivelyOnline(now))
        .toList(growable: false);
    if (offlineTargets.isEmpty) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('Hiện không có máy cũ nào ngoại tuyến.'),
          ),
        );
      }
      return;
    }
    await _deleteDevices(offlineTargets);
  }

  Future<void> deleteSelectedDevices() async {
    if (_selectedDeviceIds.isEmpty) {
      return;
    }

    final targets = _latestDevices
        .where((d) => _selectedDeviceIds.contains(d.deviceId))
        .toList(growable: false);
    await _deleteDevices(targets);
  }

  void _toggleDeviceSelection(DeviceStatus device) {
    setState(() {
      if (_selectedDeviceIds.contains(device.deviceId)) {
        _selectedDeviceIds.remove(device.deviceId);
      } else {
        _selectedDeviceIds.add(device.deviceId);
      }
    });
    _notifySelectionCount();
  }

  void _enterSelectionModeWith(DeviceStatus device) {
    HapticFeedback.mediumImpact();
    setState(() {
      _selectedDeviceIds.add(device.deviceId);
    });
    _notifySelectionCount();
  }

  void _pruneDeletedSelections(List<DeviceStatus> devices) {
    if (_selectedDeviceIds.isEmpty) {
      return;
    }
    final activeIds = devices.map((d) => d.deviceId).toSet();
    final staleIds = _selectedDeviceIds
        .where((id) => !activeIds.contains(id))
        .toList(growable: false);
    if (staleIds.isEmpty) {
      return;
    }
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) {
        return;
      }
      setState(() {
        _selectedDeviceIds.removeAll(staleIds);
      });
      _notifySelectionCount();
    });
  }

  void _setDeviceSending(String deviceId, bool sending) {
    if (!mounted) {
      return;
    }
    setState(() {
      if (sending) {
        _sendingDeviceIds.add(deviceId);
      } else {
        _sendingDeviceIds.remove(deviceId);
      }
    });
  }

  Future<void> _handleRefresh() async {
    try {
      await FirestoreService.instance.refreshDevices();
      if (!mounted) {
        return;
      }
      setState(() {});
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Đã làm mới danh sách thiết bị')),
      );
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Không thể làm mới danh sách thiết bị: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    }
  }

  Future<void> _showRenameDialog(DeviceStatus device) {
    return DeviceCommandSheets.showRenameDialog(context, device);
  }

  Future<void> _deleteDevices(List<DeviceStatus> targets) async {
    if (targets.isEmpty) {
      return;
    }

    final colorScheme = Theme.of(context).colorScheme;
    final namesSummary = targets.map((d) => '• ${d.deviceName}').join('\n');

    var alsoDeleteLogs = true;
    final result = await showDialog<({bool confirmed, bool deleteLogs})>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            return AlertDialog(
              icon: Icon(
                Icons.warning_amber_rounded,
                color: colorScheme.error,
                size: 36,
              ),
              title: Text(
                targets.length == 1
                    ? 'Xóa thiết bị "${targets.first.deviceName}"?'
                    : 'Xóa ${targets.length} thiết bị đã chọn?',
              ),
              content: SingleChildScrollView(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Bạn sắp xóa ${targets.length} thiết bị:',
                      style: const TextStyle(fontWeight: FontWeight.w600),
                    ),
                    const SizedBox(height: 8),
                    Text(namesSummary),
                    const SizedBox(height: 12),
                    const Text(
                      'Dùng khi máy hỏng, đã bán hoặc không còn sử dụng. '
                      'Máy đang trực tuyến sẽ tự ngắt kết nối khỏi tài khoản này.',
                    ),
                    const SizedBox(height: 10),
                    CheckboxListTile(
                      value: alsoDeleteLogs,
                      onChanged: (value) {
                        setDialogState(() {
                          alsoDeleteLogs = value ?? true;
                        });
                      },
                      contentPadding: EdgeInsets.zero,
                      controlAffinity: ListTileControlAffinity.leading,
                      title: const Text(
                        'Xóa luôn lịch sử chặn web của các máy này',
                        style: TextStyle(fontSize: 13.5),
                      ),
                    ),
                  ],
                ),
              ),
              actions: [
                TextButton(
                  onPressed: () => Navigator.of(
                    dialogContext,
                  ).pop((confirmed: false, deleteLogs: false)),
                  child: const Text('Hủy'),
                ),
                FilledButton(
                  style: FilledButton.styleFrom(
                    backgroundColor: colorScheme.error,
                    foregroundColor: colorScheme.onError,
                  ),
                  onPressed: () => Navigator.of(
                    dialogContext,
                  ).pop((confirmed: true, deleteLogs: alsoDeleteLogs)),
                  child: Text(
                    targets.length == 1
                        ? 'Xóa thiết bị'
                        : 'Xóa ${targets.length} thiết bị',
                  ),
                ),
              ],
            );
          },
        );
      },
    );

    if (result == null || !result.confirmed || !mounted) {
      return;
    }

    final targetIds = targets.map((d) => d.deviceId).toList(growable: false);
    setState(() {
      _sendingDeviceIds.addAll(targetIds);
    });

    try {
      await FirestoreService.instance.deleteDevices(
        targets: targets,
        now: DateTime.now(),
        deleteBlockedLogs: result.deleteLogs,
      );
      if (!mounted) {
        return;
      }
      for (final id in targetIds) {
        await ShutdownRegistry.instance.clear(id);
      }
      if (!mounted) {
        return;
      }
      setState(() {
        for (final id in targetIds) {
          _selectedDeviceIds.remove(id);
        }
      });
      _notifySelectionCount();

      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text('Đã xóa ${targets.length} thiết bị')),
      );
    } catch (e) {
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Không thể xóa thiết bị: ${FirebaseErrorFormatter.format(e)}',
          ),
        ),
      );
    } finally {
      if (mounted) {
        setState(() {
          _sendingDeviceIds.removeAll(targetIds);
        });
      }
    }
  }

  Future<void> _showGrantTimeSheet(DeviceStatus device) {
    return DeviceCommandSheets.showGrantTimeSheet(
      context,
      device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _showDenyDialog(DeviceStatus device) {
    return DeviceCommandSheets.showDenyDialog(
      context,
      device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _showSendMessageSheet(DeviceStatus device) {
    return DeviceCommandSheets.showSendMessageSheet(
      context,
      device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _handleLockToggle(DeviceStatus device) {
    return DeviceCommandSheets.toggleLock(
      context,
      device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _handlePauseInternet(DeviceStatus device) {
    return DeviceCommandSheets.showPauseInternetSheet(
      context,
      device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _handleResolveApproval(
    DeviceStatus device,
    ApprovalRequest request,
    String decision,
  ) {
    return DeviceCommandSheets.resolveApprovalRequest(
      context,
      device: device,
      request: request,
      decision: decision,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  Future<void> _showShutdownDialog(DeviceStatus device) async {
    final result = await DeviceCommandSheets.showShutdownDialog(context, device);
    if (result == null || !mounted) {
      return;
    }

    if (result.cancel) {
      await _cancelShutdown(device);
      return;
    }

    await DeviceCommandSheets.sendShutdownCommand(
      context,
      device: device,
      delaySeconds: result.delaySeconds,
      message: result.message,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
      onCancelPressed: () => _cancelShutdown(device),
    );
  }

  Future<void> _cancelShutdown(DeviceStatus device) async {
    await DeviceCommandSheets.cancelShutdown(
      context,
      device: device,
      onSendingChanged: (sending) => _setDeviceSending(device.deviceId, sending),
    );
  }

  @override
  Widget build(BuildContext context) {
    return StreamBuilder<GlobalConfig>(
      stream: FirestoreService.instance.watchGlobalConfig(),
      builder: (context, configSnap) {
        final config = configSnap.data ?? GlobalConfig.defaults();

        return StreamBuilder<List<DeviceStatus>>(
          stream: FirestoreService.instance.watchDevices(),
          builder: (context, devicesSnap) {
            if (devicesSnap.connectionState == ConnectionState.waiting &&
                !devicesSnap.hasData) {
              return const DeviceSkeletonList();
            }

            if (devicesSnap.hasError) {
              return Center(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Text(
                    'Không thể tải danh sách thiết bị: ${FirebaseErrorFormatter.format(devicesSnap.error!)}',
                    textAlign: TextAlign.center,
                  ),
                ),
              );
            }

            final now = DateTime.now();
            final sortedDevices = List<DeviceStatus>.of(
              devicesSnap.data ?? const <DeviceStatus>[],
            )..sort(
                (a, b) => FirestoreService.compareDevicesByOnlineThenHeartbeat(
                  a,
                  b,
                  now,
                ),
              );

            _latestDevices = sortedDevices;
            _pruneDeletedSelections(sortedDevices);

            if (sortedDevices.isEmpty) {
              return RefreshIndicator(
                onRefresh: _handleRefresh,
                child: LayoutBuilder(
                  builder: (context, constraints) {
                    return SingleChildScrollView(
                      physics: const AlwaysScrollableScrollPhysics(),
                      child: ConstrainedBox(
                        constraints: BoxConstraints(
                          minHeight: constraints.maxHeight,
                        ),
                        child: const Center(
                          child: Padding(
                            padding: EdgeInsets.all(24),
                            child: Column(
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Icon(Icons.desktop_windows_outlined, size: 56),
                                SizedBox(height: 12),
                                Text(
                                  'Chưa có máy tính nào kết nối',
                                  style: TextStyle(
                                    fontSize: 16,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                                SizedBox(height: 6),
                                Text(
                                  'Hãy cài đặt và liên kết KidGuard trên máy tính của con.',
                                  textAlign: TextAlign.center,
                                ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    );
                  },
                ),
              );
            }

            return ValueListenableBuilder<DeviceStatus?>(
              valueListenable: FirestoreService.instance.selectedDeviceFilter,
              builder: (context, selectedFilter, _) {
                final matchedSelected = selectedFilter == null
                    ? null
                    : sortedDevices.cast<DeviceStatus?>().firstWhere(
                        (d) => d?.deviceId == selectedFilter.deviceId,
                        orElse: () => null,
                      );

                final visibleDevices = matchedSelected == null
                    ? sortedDevices
                    : <DeviceStatus>[matchedSelected];
                final onlineCount = sortedDevices
                    .where((d) => d.isEffectivelyOnline(now))
                    .length;

                return Column(
                  children: [
                    // Thanh chọn thiết bị nhanh ở phía trên cùng Tab 1
                    SingleChildScrollView(
                      scrollDirection: Axis.horizontal,
                      padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
                      child: Row(
                        children: [
                          Padding(
                            padding: const EdgeInsets.only(right: 8),
                            child: ChoiceChip(
                              label: const Text('Tất cả máy'),
                              selected: matchedSelected == null,
                              onSelected: (_) {
                                HapticFeedback.lightImpact();
                                FirestoreService.instance
                                    .setSelectedDeviceFilter(null);
                              },
                            ),
                          ),
                          ...sortedDevices.map((device) {
                            final chipOnline = device.isEffectivelyOnline(now);
                            return Padding(
                              padding: const EdgeInsets.only(right: 8),
                              child: ChoiceChip(
                                avatar: Container(
                                  width: 10,
                                  height: 10,
                                  decoration: BoxDecoration(
                                    color: chipOnline
                                        ? AppColors.emerald
                                        : Colors.grey.shade500,
                                    shape: BoxShape.circle,
                                  ),
                                ),
                                label: Text(device.deviceName),
                                selected:
                                    matchedSelected?.deviceId ==
                                    device.deviceId,
                                onSelected: (_) {
                                  HapticFeedback.lightImpact();
                                  FirestoreService.instance
                                      .setSelectedDeviceFilter(device);
                                },
                              ),
                            );
                          }),
                        ],
                      ),
                    ),
                    Expanded(
                      child: RefreshIndicator(
                        onRefresh: _handleRefresh,
                        child: ListView.separated(
                          physics: const AlwaysScrollableScrollPhysics(),
                          padding: const EdgeInsets.fromLTRB(16, 10, 16, 108),
                          itemCount: visibleDevices.length + 1,
                          separatorBuilder: (_, _) =>
                              const SizedBox(height: 12),
                          itemBuilder: (context, index) {
                            if (index == 0) {
                              return _HeroShieldBanner(
                                devices: sortedDevices,
                                onlineCount: onlineCount,
                                now: now,
                              );
                            }

                            final device = visibleDevices[index - 1];
                            final shutdownRemaining =
                                ShutdownRegistry.instance.isPending(
                                      device.deviceId,
                                    )
                                    ? ShutdownRegistry.instance
                                          .remainingSeconds(device.deviceId)
                                    : null;
                            final isSelected = _selectedDeviceIds.contains(
                              device.deviceId,
                            );

                            return _DeviceCard(
                              device: device,
                              config: config,
                              now: now,
                              isSendingCommand: _sendingDeviceIds.contains(
                                device.deviceId,
                              ),
                              isSelectionMode: _isSelectionMode,
                              isSelected: isSelected,
                              onLongPress: () => _enterSelectionModeWith(device),
                              onTap: _isSelectionMode
                                  ? () => _toggleDeviceSelection(device)
                                  : () {
                                      HapticFeedback.lightImpact();
                                      Navigator.of(context).push(
                                        MaterialPageRoute<void>(
                                          builder: (_) => DeviceDetailScreen(
                                            deviceId: device.deviceId,
                                          ),
                                        ),
                                      );
                                    },
                              shutdownRemainingSeconds: shutdownRemaining,
                              onRename: () => _showRenameDialog(device),
                              onDelete: () {
                                HapticFeedback.mediumImpact();
                                _deleteDevices(<DeviceStatus>[device]);
                              },
                              onGrantTime: () => _showGrantTimeSheet(device),
                              onDeny: () => _showDenyDialog(device),
                              onSendMessage: () => _showSendMessageSheet(device),
                              onTogglePauseInternet: () =>
                                  _handlePauseInternet(device),
                              onToggleLock: () => _handleLockToggle(device),
                              onShutdown: () => _showShutdownDialog(device),
                              onCancelShutdown: () => _cancelShutdown(device),
                              onResolveApproval: (req, decision) =>
                                  _handleResolveApproval(device, req, decision),
                            );
                          },
                        ),
                      ),
                    ),
                  ],
                );
              },
            );
          },
        );
      },
    );
  }
}

class _DeviceCard extends StatelessWidget {
  const _DeviceCard({
    required this.device,
    required this.config,
    required this.now,
    required this.isSendingCommand,
    required this.isSelectionMode,
    required this.isSelected,
    required this.onLongPress,
    required this.onTap,
    required this.shutdownRemainingSeconds,
    required this.onRename,
    required this.onDelete,
    required this.onGrantTime,
    required this.onDeny,
    required this.onSendMessage,
    required this.onTogglePauseInternet,
    required this.onToggleLock,
    required this.onShutdown,
    required this.onCancelShutdown,
    required this.onResolveApproval,
  });

  final DeviceStatus device;
  final GlobalConfig config;
  final DateTime now;
  final bool isSendingCommand;
  final bool isSelectionMode;
  final bool isSelected;
  final VoidCallback onLongPress;
  final VoidCallback? onTap;
  final int? shutdownRemainingSeconds;
  final VoidCallback onRename;
  final VoidCallback onDelete;
  final VoidCallback onGrantTime;
  final VoidCallback onDeny;
  final VoidCallback onSendMessage;
  final VoidCallback onTogglePauseInternet;
  final VoidCallback onToggleLock;
  final VoidCallback onShutdown;
  final VoidCallback onCancelShutdown;
  final void Function(ApprovalRequest request, String decision)
      onResolveApproval;

  @override
  Widget build(BuildContext context) {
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

    final borderColor = isSelected
        ? appColors.accent
        : isRequestingExtra
        ? AppColors.amber
        : isAlertHighlight
        ? AppColors.coral
        : appColors.cardBorder;
    final borderWidth = isSelected
        ? 2.5
        : (isAlertHighlight ? 2.0 : 1.0);

    final List<BoxShadow> shadows = isRequestingExtra && !isSelected
        ? <BoxShadow>[
            BoxShadow(
              color: AppColors.amber.withValues(alpha: 0.25),
              blurRadius: 18,
              offset: const Offset(0, 6),
            ),
          ]
        : appColors.cardShadows;

    return Opacity(
      opacity: online || isSelected ? 1.0 : 0.84,
      child: Container(
        decoration: appColors.cardDecoration(
          color: isSelected
              ? colorScheme.primaryContainer.withValues(alpha: 0.28)
              : appColors.cardSurface,
          borderColor: borderColor,
          borderWidth: borderWidth,
          customShadows: shadows,
        ),
        child: Material(
          color: Colors.transparent,
          borderRadius: BorderRadius.circular(20),
          clipBehavior: Clip.antiAlias,
          child: InkWell(
            onLongPress: onLongPress,
            onTap: onTap,
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      if (isSelectionMode) ...[
                        Checkbox(
                          value: isSelected,
                          onChanged: (_) => onTap?.call(),
                          visualDensity: VisualDensity.compact,
                        ),
                        const SizedBox(width: 4),
                      ],
                      PulsingStatusDot(isOnline: online, size: 10),
                      const SizedBox(width: 10),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              device.deviceName,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: textTheme.titleMedium?.copyWith(
                                fontWeight: FontWeight.bold,
                              ),
                            ),
                            const SizedBox(height: 2),
                            Text(
                              'Tín hiệu cuối: $heartbeatText',
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: AppTheme.tabular(
                                textTheme.bodySmall?.copyWith(
                                  color: appColors.secondaryText,
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(width: 8),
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
                      PopupMenuButton<String>(
                        tooltip: 'Quản lý thiết bị',
                        enabled: !isSendingCommand && !isSelectionMode,
                        onSelected: (value) {
                          if (value == 'rename') {
                            onRename();
                          } else if (value == 'delete') {
                            onDelete();
                          }
                        },
                        itemBuilder: (context) => [
                          const PopupMenuItem<String>(
                            value: 'rename',
                            child: Row(
                              children: [
                                Icon(Icons.edit_rounded, size: 20),
                                SizedBox(width: 10),
                                Text('Đổi tên máy'),
                              ],
                            ),
                          ),
                          PopupMenuItem<String>(
                            value: 'delete',
                            child: Row(
                              children: [
                                const Icon(
                                  Icons.delete_rounded,
                                  size: 20,
                                  color: AppColors.coral,
                                ),
                                const SizedBox(width: 10),
                                const Text(
                                  'Xóa thiết bị này',
                                  style: TextStyle(color: AppColors.coral),
                                ),
                              ],
                            ),
                          ),
                        ],
                      ),
                    ],
                  ),
                if (device.isInFocusMode(now) ||
                    device.isInParentMode(now) ||
                    device.isInternetPaused(now) ||
                    device.isInExamMode(now)) ...[
                  const SizedBox(height: 10),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      if (device.isInternetPaused(now))
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 12,
                            vertical: 7,
                          ),
                          decoration: BoxDecoration(
                            color: const Color(0xFFEA580C).withValues(
                              alpha: appColors.isDark ? 0.24 : 0.12,
                            ),
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(
                              color: const Color(0xFFEA580C).withValues(
                                alpha: 0.48,
                              ),
                            ),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.wifi_off_rounded,
                                size: 16,
                                color: Color(0xFFEA580C),
                              ),
                              const SizedBox(width: 8),
                              Flexible(
                                child: Text(
                                  device.pauseInternetUntilUtc != null
                                      ? 'Đang cắt mạng — Mở máy offline (đến ${DateFormat('HH:mm').format(device.pauseInternetUntilUtc!.toLocal())})'
                                      : 'Đang cắt mạng — Mở máy offline',
                                  style: AppTheme.tabular(
                                    const TextStyle(
                                      fontSize: 12.5,
                                      fontWeight: FontWeight.w700,
                                      color: Color(0xFFEA580C),
                                    ),
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      if (device.isInExamMode(now))
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 12,
                            vertical: 7,
                          ),
                          decoration: BoxDecoration(
                            color: const Color(0xFF0D9488).withValues(
                              alpha: appColors.isDark ? 0.24 : 0.12,
                            ),
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(
                              color: const Color(0xFF0D9488).withValues(
                                alpha: 0.48,
                              ),
                            ),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.workspace_premium_rounded,
                                size: 16,
                                color: Color(0xFF0D9488),
                              ),
                              const SizedBox(width: 8),
                              Flexible(
                                child: Text(
                                  device.examModeUntilUtc != null
                                      ? 'Đang ở Chế độ Mùa thi — còn ${device.remainingExamModeMinutes(now)} phút'
                                      : 'Đang ở Chế độ Mùa thi',
                                  style: AppTheme.tabular(
                                    const TextStyle(
                                      fontSize: 12.5,
                                      fontWeight: FontWeight.w700,
                                      color: Color(0xFF0D9488),
                                    ),
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      if (device.isInFocusMode(now))
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 12,
                            vertical: 7,
                          ),
                          decoration: BoxDecoration(
                            color: const Color(0xFF7C3AED).withValues(
                              alpha: appColors.isDark ? 0.22 : 0.12,
                            ),
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(
                              color: const Color(0xFF7C3AED).withValues(
                                alpha: 0.4,
                              ),
                            ),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.menu_book_rounded,
                                size: 16,
                                color: Color(0xFF7C3AED),
                              ),
                              const SizedBox(width: 8),
                              Flexible(
                                child: Text(
                                  'Đang trong giờ học bài — còn ${device.remainingFocusMinutes(now)} phút',
                                  style: AppTheme.tabular(
                                    const TextStyle(
                                      fontSize: 12.5,
                                      fontWeight: FontWeight.w700,
                                      color: Color(0xFF7C3AED),
                                    ),
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      if (device.isInParentMode(now))
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 12,
                            vertical: 7,
                          ),
                          decoration: BoxDecoration(
                            color: const Color(0xFF2563EB).withValues(
                              alpha: appColors.isDark ? 0.24 : 0.12,
                            ),
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(
                              color: const Color(0xFF2563EB).withValues(
                                alpha: 0.45,
                              ),
                            ),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.supervisor_account_rounded,
                                size: 16,
                                color: Color(0xFF2563EB),
                              ),
                              const SizedBox(width: 8),
                              Flexible(
                                child: Text(
                                  'Chế độ Bố/mẹ đến ${DateFormat('HH:mm').format(device.parentModeUntil!.toLocal())}',
                                  style: AppTheme.tabular(
                                    const TextStyle(
                                      fontSize: 12.5,
                                      fontWeight: FontWeight.w700,
                                      color: Color(0xFF2563EB),
                                    ),
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                    ],
                  ),
                ],
                if (device.lastActionSummary.isNotEmpty) ...[
                  const SizedBox(height: 8),
                  Row(
                    children: [
                      Icon(
                        Icons.history_rounded,
                        size: 14,
                        color: appColors.secondaryText,
                      ),
                      const SizedBox(width: 6),
                      Expanded(
                        child: Text(
                          device.lastActionSummary,
                          maxLines: 1,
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
                          maxLines: 2,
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
                        textTheme.bodyMedium?.copyWith(
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                    Text(
                      device.bonusSeconds > 0
                          ? 'Giới hạn: ${DeviceCommandSheets.formatDuration(limitSec)} (+${device.bonusSeconds ~/ 60}p)'
                          : 'Giới hạn: ${DeviceCommandSheets.formatDuration(limitSec)}',
                      style: AppTheme.tabular(
                        textTheme.bodySmall?.copyWith(
                          color: appColors.secondaryText,
                          fontWeight: FontWeight.w600,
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
                if (shutdownRemainingSeconds != null) ...[
                  const SizedBox(height: 14),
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
                            'Đang đếm ngược tắt máy (${shutdownRemainingSeconds}s)',
                            style: AppTheme.tabular(
                              textTheme.titleSmall?.copyWith(
                                color: AppColors.coral,
                                fontWeight: FontWeight.bold,
                              ),
                            ),
                          ),
                        ),
                        FilledButton(
                          onPressed: (isSendingCommand || isSelectionMode)
                              ? null
                              : onCancelShutdown,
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
                if (device.activePendingApprovalRequests.isNotEmpty) ...[
                  const SizedBox(height: 14),
                  ...device.activePendingApprovalRequests.map(
                    (req) => Padding(
                      padding: const EdgeInsets.only(bottom: 10),
                      child: ApprovalRequestCard(
                        request: req,
                        enabled: !isSendingCommand && !isSelectionMode,
                        onDecision: (decision) =>
                            onResolveApproval(req, decision),
                      ),
                    ),
                  ),
                ],
                if (isAlertHighlight) ...[
                  const SizedBox(height: 14),
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: (isRequestingExtra
                              ? AppColors.amber
                              : AppColors.coral)
                          .withValues(alpha: 0.13),
                      borderRadius: BorderRadius.circular(16),
                      border: Border.all(
                        color: (isRequestingExtra
                                ? AppColors.amber
                                : AppColors.coral)
                            .withValues(alpha: 0.45),
                      ),
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Icon(
                              Icons.notifications_active_rounded,
                              color: isRequestingExtra
                                  ? AppColors.amber
                                  : AppColors.coral,
                              size: 20,
                            ),
                            const SizedBox(width: 8),
                            Expanded(
                              child: Text(
                                device.extraTimeRequestedAt != null
                                    ? 'Bé đang xin thêm giờ giải trí!'
                                    : 'Máy đang hiển thị cảnh báo hết giờ',
                                style: textTheme.titleSmall?.copyWith(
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
                                onPressed: (isSendingCommand || isSelectionMode)
                                    ? null
                                    : onGrantTime,
                                icon: const Icon(
                                  Icons.more_time_rounded,
                                  size: 18,
                                ),
                                style: FilledButton.styleFrom(
                                  minimumSize: const Size.fromHeight(44),
                                ),
                                label: const Text('Cho thêm giờ'),
                              ),
                            ),
                            const SizedBox(width: 8),
                            Expanded(
                              child: OutlinedButton(
                                onPressed: (isSendingCommand || isSelectionMode)
                                    ? null
                                    : onDeny,
                                style: OutlinedButton.styleFrom(
                                  minimumSize: const Size.fromHeight(44),
                                  foregroundColor: AppColors.coral,
                                  side: const BorderSide(
                                    color: AppColors.coral,
                                  ),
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
                const SizedBox(height: 14),
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 4,
                    vertical: 6,
                  ),
                  decoration: BoxDecoration(
                    color: appColors.subtleSurface.withValues(alpha: 0.72),
                    borderRadius: BorderRadius.circular(16),
                    border: Border.all(
                      color: appColors.cardBorder.withValues(alpha: 0.8),
                    ),
                  ),
                  child: Row(
                    children: [
                      Expanded(
                        child: _QuickDockActionTile(
                          icon: Icons.more_time_rounded,
                          label: 'Thêm giờ',
                          accentColor: appColors.accent,
                          enabled: !isSendingCommand && !isSelectionMode,
                          onPressed: onGrantTime,
                        ),
                      ),
                      Expanded(
                        child: _QuickDockActionTile(
                          icon: Icons.chat_bubble_rounded,
                          label: 'Nhắn tin',
                          accentColor: const Color(0xFF2563EB),
                          enabled: !isSendingCommand && !isSelectionMode,
                          onPressed: onSendMessage,
                        ),
                      ),
                      Expanded(
                        child: _QuickDockActionTile(
                          icon: device.isInternetPaused(now)
                              ? Icons.wifi_rounded
                              : Icons.wifi_off_rounded,
                          label: device.isInternetPaused(now)
                              ? 'Mở mạng'
                              : 'Cắt mạng',
                          accentColor: device.isInternetPaused(now)
                              ? AppColors.emerald
                              : const Color(0xFFEA580C),
                          emphasized: device.isInternetPaused(now),
                          enabled: !isSendingCommand && !isSelectionMode,
                          onPressed: onTogglePauseInternet,
                        ),
                      ),
                      Expanded(
                        child: _QuickDockActionTile(
                          icon: device.isLockedByParent
                              ? Icons.lock_open_rounded
                              : Icons.lock_rounded,
                          label: device.isLockedByParent
                              ? 'Mở khóa'
                              : 'Khóa máy',
                          accentColor: device.isLockedByParent
                              ? AppColors.emerald
                              : const Color(0xFF7C3AED),
                          emphasized: device.isLockedByParent,
                          enabled: !isSendingCommand && !isSelectionMode,
                          onPressed: onToggleLock,
                        ),
                      ),
                      Expanded(
                        child: _QuickDockActionTile(
                          icon: Icons.power_settings_new_rounded,
                          label: 'Tắt máy',
                          accentColor: AppColors.coral,
                          enabled:
                              (online || shutdownRemainingSeconds != null) &&
                              !isSendingCommand &&
                              !isSelectionMode,
                          onPressed: onShutdown,
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
      ),
    );
  }
}

class _QuickDockActionTile extends StatelessWidget {
  const _QuickDockActionTile({
    required this.icon,
    required this.label,
    required this.accentColor,
    required this.enabled,
    required this.onPressed,
    this.emphasized = false,
  });

  final IconData icon;
  final String label;
  final Color accentColor;
  final bool enabled;
  final VoidCallback onPressed;
  final bool emphasized;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final circleColor = !enabled
        ? appColors.cardBorder.withValues(alpha: 0.45)
        : emphasized
        ? accentColor.withValues(alpha: appColors.isDark ? 0.34 : 0.22)
        : accentColor.withValues(alpha: appColors.isDark ? 0.22 : 0.13);
    final iconColor = !enabled
        ? appColors.secondaryText.withValues(alpha: 0.55)
        : accentColor;
    final labelColor = !enabled
        ? appColors.secondaryText.withValues(alpha: 0.65)
        : (emphasized ? accentColor : appColors.primaryText);

    return InkWell(
      onTap: enabled ? onPressed : null,
      borderRadius: BorderRadius.circular(12),
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 6, horizontal: 2),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 36,
              height: 36,
              decoration: BoxDecoration(
                color: circleColor,
                shape: BoxShape.circle,
                border: emphasized && enabled
                    ? Border.all(
                        color: accentColor.withValues(alpha: 0.7),
                        width: 1.4,
                      )
                    : null,
              ),
              child: Icon(icon, size: 18, color: iconColor),
            ),
            const SizedBox(height: 5),
            Text(
              label,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              textAlign: TextAlign.center,
              style: TextStyle(
                fontSize: 11.5,
                fontWeight: emphasized ? FontWeight.bold : FontWeight.w600,
                color: labelColor,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _HeroShieldBanner extends StatelessWidget {
  const _HeroShieldBanner({
    required this.devices,
    required this.onlineCount,
    required this.now,
  });

  final List<DeviceStatus> devices;
  final int onlineCount;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final todayPrefix = DateFormat('yyyy-MM-dd').format(now);
    var totalDailySec = 0;
    for (final d in devices) {
      if (d.dailyDate.isEmpty || d.dailyDate == todayPrefix) {
        totalDailySec += d.dailyTotalActiveSeconds < 0
            ? 0
            : d.dailyTotalActiveSeconds;
      }
    }
    final hours = totalDailySec ~/ 3600;
    final mins = (totalDailySec % 3600) ~/ 60;
    final totalScreenTimeLabel = hours > 0 ? '${hours}g ${mins}p' : '${mins}p';

    return Container(
      decoration: BoxDecoration(
        gradient: AppColors.heroGradient,
        borderRadius: BorderRadius.circular(24),
        boxShadow: <BoxShadow>[
          BoxShadow(
            color: const Color(0xFF4338CA).withValues(alpha: 0.28),
            blurRadius: 22,
            offset: const Offset(0, 10),
          ),
        ],
      ),
      child: ClipRRect(
        borderRadius: BorderRadius.circular(24),
        child: Stack(
          children: [
            Positioned(
              right: -28,
              top: -28,
              child: Container(
                width: 120,
                height: 120,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  color: Colors.white.withValues(alpha: 0.08),
                ),
              ),
            ),
            Positioned(
              left: -20,
              bottom: -34,
              child: Container(
                width: 96,
                height: 96,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  color: Colors.white.withValues(alpha: 0.06),
                ),
              ),
            ),
            Padding(
              padding: const EdgeInsets.all(18),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
          Row(
            children: [
              Container(
                width: 44,
                height: 44,
                decoration: BoxDecoration(
                  color: Colors.white.withValues(alpha: 0.18),
                  borderRadius: BorderRadius.circular(14),
                ),
                child: const Icon(
                  Icons.verified_user_rounded,
                  color: Colors.white,
                  size: 26,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Text(
                      'Gia đình đang được bảo vệ',
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: 17,
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      onlineCount > 0
                          ? '$onlineCount thiết bị đang kết nối trực tiếp'
                          : 'Các máy tính hiện đang ngoại tuyến',
                      style: TextStyle(
                        color: Colors.white.withValues(alpha: 0.86),
                        fontSize: 12.5,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 16),
          StreamBuilder<List<BlockedLog>>(
            stream: FirestoreService.instance.watchBlockedLogs(limit: 100),
            builder: (context, logSnap) {
              final logs = logSnap.data ?? const <BlockedLog>[];
              final blockedToday = logs.where((log) {
                if (log.timestamp == null) {
                  return false;
                }
                final local = log.timestamp!.toLocal();
                return local.year == now.year &&
                    local.month == now.month &&
                    local.day == now.day &&
                    !log.isSecurityAlert;
              }).length;

              return Row(
                children: [
                  Expanded(
                    child: _BannerBentoStat(
                      icon: Icons.devices_rounded,
                      label: 'Trực tuyến',
                      value: '$onlineCount/${devices.length} máy',
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: _BannerBentoStat(
                      icon: Icons.shield_rounded,
                      label: 'Chặn hôm nay',
                      value: '$blockedToday trang',
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    child: _BannerBentoStat(
                      icon: Icons.schedule_rounded,
                      label: 'Tổng giải trí',
                      value: totalScreenTimeLabel,
                    ),
                  ),
                ],
              );
            },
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

class _BannerBentoStat extends StatelessWidget {
  const _BannerBentoStat({
    required this.icon,
    required this.label,
    required this.value,
  });

  final IconData icon;
  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 10),
      decoration: BoxDecoration(
        color: Colors.white.withValues(alpha: 0.14),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: Colors.white.withValues(alpha: 0.16)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, color: Colors.white, size: 17),
          const SizedBox(height: 6),
          Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: AppTheme.tabular(
              const TextStyle(
                color: Colors.white,
                fontSize: 13.5,
                fontWeight: FontWeight.bold,
              ),
            ),
          ),
          const SizedBox(height: 2),
          Text(
            label,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: TextStyle(
              color: Colors.white.withValues(alpha: 0.8),
              fontSize: 11,
            ),
          ),
        ],
      ),
    );
  }
}
