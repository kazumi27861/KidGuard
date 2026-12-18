import 'dart:ui';

import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../services/fcm_service.dart';
import '../theme/app_theme.dart';
import '../widgets/device_command_sheets.dart';
import 'blocked_logs_screen.dart';
import 'device_detail_screen.dart';
import 'devices_screen.dart';
import 'rules_screen.dart';
import 'settings_screen.dart';

/// Main 4-tab Material 3 navigation shell with floating pill navigation bar.
class HomeShell extends StatefulWidget {
  const HomeShell({super.key});

  @override
  State<HomeShell> createState() => _HomeShellState();
}

class _HomeShellState extends State<HomeShell> {
  static const List<String> _titles = <String>[
    'Tổng quan thiết bị',
    'Lịch sử chặn web',
    'Game & Web theo dõi',
    'Cài đặt hệ thống',
  ];

  static const List<_NavDestinationData> _navItems = <_NavDestinationData>[
    _NavDestinationData(
      label: 'Tổng quan',
      icon: Icons.devices_outlined,
      selectedIcon: Icons.devices_rounded,
    ),
    _NavDestinationData(
      label: 'Lịch sử',
      icon: Icons.shield_outlined,
      selectedIcon: Icons.shield_rounded,
    ),
    _NavDestinationData(
      label: 'Quy tắc',
      icon: Icons.tune_outlined,
      selectedIcon: Icons.tune_rounded,
    ),
    _NavDestinationData(
      label: 'Cài đặt',
      icon: Icons.settings_outlined,
      selectedIcon: Icons.settings_rounded,
    ),
  ];

  final GlobalKey<DevicesScreenState> _devicesKey =
      GlobalKey<DevicesScreenState>();
  final GlobalKey<BlockedLogsScreenState> _logsKey =
      GlobalKey<BlockedLogsScreenState>();
  late final List<Widget> _pages;
  int _selectedDeviceCount = 0;

  @override
  void initState() {
    super.initState();
    _pages = <Widget>[
      DevicesScreen(
        key: _devicesKey,
        onSelectionChanged: (count) {
          if (_selectedDeviceCount != count && mounted) {
            setState(() {
              _selectedDeviceCount = count;
            });
          }
        },
      ),
      BlockedLogsScreen(key: _logsKey),
      const RulesScreen(),
      const SettingsScreen(),
    ];
    FcmService.instance.syncFcmToken();
    FcmService.instance.requestedDeviceDetailId.addListener(
      _handleRequestedDeviceDetail,
    );
    WidgetsBinding.instance.addPostFrameCallback(
      (_) => _handleRequestedDeviceDetail(),
    );
  }

  @override
  void dispose() {
    FcmService.instance.requestedDeviceDetailId.removeListener(
      _handleRequestedDeviceDetail,
    );
    super.dispose();
  }

  void _handleRequestedDeviceDetail() {
    if (!mounted) {
      return;
    }
    final deviceId = FcmService.instance.requestedDeviceDetailId.value?.trim();
    if (deviceId == null || deviceId.isEmpty) {
      return;
    }
    FcmService.instance.requestedDeviceDetailId.value = null;
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => DeviceDetailScreen(deviceId: deviceId),
      ),
    );
  }

  Widget _buildBrandedTitle(int safeIndex) {
    return Row(
      children: [
        Container(
          width: 32,
          height: 32,
          decoration: BoxDecoration(
            gradient: AppColors.heroGradient,
            borderRadius: BorderRadius.circular(10),
          ),
          child: const Icon(
            Icons.shield_rounded,
            size: 18,
            color: Colors.white,
          ),
        ),
        const SizedBox(width: 10),
        Flexible(
          child: Text(
            _titles[safeIndex],
            overflow: TextOverflow.ellipsis,
          ),
        ),
      ],
    );
  }

  PreferredSizeWidget _buildAppBar(BuildContext context, int safeIndex) {
    final colorScheme = Theme.of(context).colorScheme;
    if (safeIndex == 0 && _selectedDeviceCount > 0) {
      return AppBar(
        backgroundColor: colorScheme.primaryContainer,
        foregroundColor: colorScheme.onPrimaryContainer,
        titleSpacing: 0,
        leading: IconButton(
          icon: const Icon(Icons.close_rounded),
          tooltip: 'Thoát chế độ chọn',
          onPressed: () => _devicesKey.currentState?.exitSelectionMode(),
        ),
        title: Text(
          'Đã chọn $_selectedDeviceCount máy',
          overflow: TextOverflow.ellipsis,
          style: AppTheme.tabular(
            TextStyle(
              fontSize: 16,
              fontWeight: FontWeight.w700,
              color: colorScheme.onPrimaryContainer,
            ),
          ),
        ),
        actions: [
          TextButton(
            onPressed: () => _devicesKey.currentState?.selectOfflineDevices(),
            style: TextButton.styleFrom(
              padding: const EdgeInsets.symmetric(horizontal: 8),
              visualDensity: VisualDensity.compact,
              foregroundColor: colorScheme.onPrimaryContainer,
            ),
            child: const Text(
              'Chọn máy ngoại tuyến',
              style: TextStyle(fontSize: 13, fontWeight: FontWeight.w600),
            ),
          ),
          IconButton(
            icon: const Icon(
              Icons.delete_rounded,
              color: AppColors.coral,
            ),
            tooltip: 'Xóa các máy đã chọn',
            onPressed: () => _devicesKey.currentState?.deleteSelectedDevices(),
          ),
        ],
      );
    }

    if (safeIndex == 0) {
      return AppBar(
        title: _buildBrandedTitle(safeIndex),
        actions: [
          IconButton(
            icon: const Icon(Icons.vpn_key_rounded),
            tooltip: 'Mã truy cập 1 lần',
            onPressed: () {
              HapticFeedback.lightImpact();
              DeviceCommandSheets.showOneTimeCodeSheet(context);
            },
          ),
          PopupMenuButton<String>(
            tooltip: 'Quản lý thiết bị',
            onSelected: (value) {
              if (value == 'delete_offline') {
                _devicesKey.currentState?.confirmAndDeleteOfflineDevices();
              } else if (value == 'select_offline') {
                _devicesKey.currentState?.selectOfflineDevices();
              }
            },
            itemBuilder: (context) => [
              const PopupMenuItem<String>(
                value: 'delete_offline',
                child: Row(
                  children: [
                    Icon(
                      Icons.cleaning_services_rounded,
                      size: 20,
                      color: AppColors.coral,
                    ),
                    SizedBox(width: 10),
                    Text(
                      'Xóa các máy cũ không còn kết nối',
                      style: TextStyle(color: AppColors.coral),
                    ),
                  ],
                ),
              ),
              const PopupMenuItem<String>(
                value: 'select_offline',
                child: Row(
                  children: [
                    Icon(Icons.checklist_rounded, size: 20),
                    SizedBox(width: 10),
                    Text('Chọn nhiều máy để xóa'),
                  ],
                ),
              ),
            ],
          ),
        ],
      );
    }

    if (safeIndex == 1) {
      return AppBar(
        title: _buildBrandedTitle(safeIndex),
        actions: [
          PopupMenuButton<String>(
            tooltip: 'Dọn dẹp lịch sử',
            onSelected: (value) {
              if (value == 'delete_disconnected_devices') {
                _logsKey.currentState
                    ?.confirmAndDeleteDisconnectedDeviceLogs();
              } else if (value == 'delete_old_30') {
                _logsKey.currentState?.confirmAndDeleteOlderThan30Days();
              } else if (value == 'delete_filtered') {
                _logsKey.currentState?.confirmAndDeleteFiltered();
              }
            },
            itemBuilder: (context) => [
              const PopupMenuItem<String>(
                value: 'delete_disconnected_devices',
                child: Row(
                  children: [
                    Icon(
                      Icons.desktop_access_disabled_rounded,
                      size: 20,
                      color: AppColors.coral,
                    ),
                    SizedBox(width: 10),
                    Text(
                      'Xóa lịch sử máy cũ không còn kết nối',
                      style: TextStyle(color: AppColors.coral),
                    ),
                  ],
                ),
              ),
              const PopupMenuItem<String>(
                value: 'delete_old_30',
                child: Row(
                  children: [
                    Icon(Icons.auto_delete_rounded, size: 20),
                    SizedBox(width: 10),
                    Text('Xóa lịch sử cũ hơn 30 ngày'),
                  ],
                ),
              ),
              const PopupMenuItem<String>(
                value: 'delete_filtered',
                child: Row(
                  children: [
                    Icon(
                      Icons.delete_sweep_rounded,
                      size: 20,
                      color: AppColors.coral,
                    ),
                    SizedBox(width: 10),
                    Text(
                      'Xóa toàn bộ lịch sử đang lọc',
                      style: TextStyle(color: AppColors.coral),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ],
      );
    }

    return AppBar(title: _buildBrandedTitle(safeIndex));
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);

    return ValueListenableBuilder<int>(
      valueListenable: FcmService.instance.selectedTabIndex,
      builder: (context, selectedIndex, _) {
        final safeIndex = selectedIndex.clamp(0, _pages.length - 1);
        final inSelectionMode = safeIndex == 0 && _selectedDeviceCount > 0;

        return PopScope(
          canPop: !inSelectionMode,
          onPopInvokedWithResult: (didPop, _) {
            if (!didPop && inSelectionMode) {
              _devicesKey.currentState?.exitSelectionMode();
            }
          },
          child: Scaffold(
            extendBody: true,
            appBar: _buildAppBar(context, safeIndex),
            body: TweenAnimationBuilder<double>(
              key: ValueKey<int>(safeIndex),
              tween: Tween<double>(begin: 0, end: 1),
              duration: const Duration(milliseconds: 190),
              curve: Curves.easeOutCubic,
              builder: (context, value, child) {
                return Opacity(
                  opacity: 0.65 + (0.35 * value),
                  child: Transform.translate(
                    offset: Offset(0, (1 - value) * 6),
                    child: child,
                  ),
                );
              },
              child: IndexedStack(index: safeIndex, children: _pages),
            ),
            bottomNavigationBar: SafeArea(
              minimum: const EdgeInsets.fromLTRB(16, 0, 16, 12),
              child: ClipRRect(
                borderRadius: BorderRadius.circular(28),
                child: BackdropFilter(
                  filter: ImageFilter.blur(sigmaX: 18, sigmaY: 18),
                  child: Container(
                    height: 68,
                    padding: const EdgeInsets.symmetric(
                      horizontal: 8,
                      vertical: 6,
                    ),
                    decoration: BoxDecoration(
                      color: appColors.cardSurface.withValues(
                        alpha: appColors.isDark ? 0.82 : 0.86,
                      ),
                      borderRadius: BorderRadius.circular(28),
                      border: Border.all(color: appColors.cardBorder, width: 1),
                      boxShadow: <BoxShadow>[
                        BoxShadow(
                          color: Colors.black.withValues(
                            alpha: appColors.isDark ? 0.35 : 0.08,
                          ),
                          blurRadius: 24,
                          offset: const Offset(0, 8),
                        ),
                      ],
                    ),
                child: Row(
                  children: _navItems.asMap().entries.map((entry) {
                    final index = entry.key;
                    final item = entry.value;
                    final selected = index == safeIndex;

                    return Expanded(
                      child: GestureDetector(
                        behavior: HitTestBehavior.opaque,
                        onTap: () {
                          HapticFeedback.lightImpact();
                          if (index != 0 && _selectedDeviceCount > 0) {
                            _devicesKey.currentState?.exitSelectionMode();
                          }
                          FcmService.instance.selectedTabIndex.value = index;
                        },
                        child: AnimatedContainer(
                          duration: const Duration(milliseconds: 220),
                          curve: Curves.easeOutCubic,
                          padding: const EdgeInsets.symmetric(
                            horizontal: 6,
                            vertical: 6,
                          ),
                          decoration: BoxDecoration(
                            color: selected
                                ? appColors.accent.withValues(
                                    alpha: appColors.isDark ? 0.24 : 0.12,
                                  )
                                : Colors.transparent,
                            borderRadius: BorderRadius.circular(22),
                          ),
                          child: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            children: [
                              Icon(
                                selected ? item.selectedIcon : item.icon,
                                size: 22,
                                color: selected
                                    ? appColors.accent
                                    : appColors.secondaryText,
                              ),
                              const SizedBox(height: 2),
                              Text(
                                item.label,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: TextStyle(
                                  fontSize: 11,
                                  fontWeight: selected
                                      ? FontWeight.bold
                                      : FontWeight.w500,
                                  color: selected
                                      ? appColors.accent
                                      : appColors.secondaryText,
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
              ),
            ),
            ),
          ),
        );
      },
    );
  }
}

class _NavDestinationData {
  const _NavDestinationData({
    required this.label,
    required this.icon,
    required this.selectedIcon,
  });

  final String label;
  final IconData icon;
  final IconData selectedIcon;
}
