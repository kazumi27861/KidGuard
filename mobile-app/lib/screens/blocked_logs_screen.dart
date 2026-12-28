import 'package:cloud_firestore/cloud_firestore.dart' show DocumentSnapshot;
import 'package:flutter/services.dart';
import 'package:intl/intl.dart';
import 'package:material_ui/material_ui.dart';

import '../models/blocked_log.dart';
import '../services/fcm_service.dart';
import '../services/firebase_config_service.dart';
import '../services/firestore_service.dart';
import '../theme/app_theme.dart';
import '../widgets/pro_ui_widgets.dart';

/// Tab 2 — Realtime blocked web access history (latest 100 entries) with device & category chips.
class BlockedLogsScreen extends StatefulWidget {
  const BlockedLogsScreen({super.key});

  @override
  State<BlockedLogsScreen> createState() => BlockedLogsScreenState();
}

class BlockedLogsScreenState extends State<BlockedLogsScreen> {
  static const int _pageSize = 20;

  BlockedCategoryFilter _selectedCategory = BlockedCategoryFilter.all;
  String? _selectedDeviceId;
  String? _selectedDeviceName;
  bool _isBusy = false;
  bool _isLoadingMore = false;
  Stream<BlockedLogsPageResult>? _livePageStream;
  final BlockedLogsPaginationTracker _paginationTracker =
      BlockedLogsPaginationTracker(pageSize: _pageSize);
  DocumentSnapshot<Map<String, dynamic>>? _olderCursor;
  bool _hasMoreOlder = false;

  @override
  void initState() {
    super.initState();
    _applyGlobalDeviceSelection();
    _applyRequestedCategoryFilter(notifyState: false);
    _rebindLogsStream(notifyState: false);
    FirestoreService.instance.selectedDeviceFilter.addListener(
      _onGlobalDeviceSelectionChanged,
    );
    FcmService.instance.requestedLogsCategoryFilter.addListener(
      _onRequestedCategoryFilterChanged,
    );
    FirebaseConfigService.instance.appGenerationNotifier.addListener(
      _rebindLogsStream,
    );
    FirebaseConfigService.instance.connectionModeNotifier.addListener(
      _rebindLogsStream,
    );
    FirebaseConfigService.instance.cloudFamilyUidNotifier.addListener(
      _rebindLogsStream,
    );
  }

  @override
  void dispose() {
    FirebaseConfigService.instance.appGenerationNotifier.removeListener(
      _rebindLogsStream,
    );
    FirebaseConfigService.instance.connectionModeNotifier.removeListener(
      _rebindLogsStream,
    );
    FirebaseConfigService.instance.cloudFamilyUidNotifier.removeListener(
      _rebindLogsStream,
    );
    FirestoreService.instance.selectedDeviceFilter.removeListener(
      _onGlobalDeviceSelectionChanged,
    );
    FcmService.instance.requestedLogsCategoryFilter.removeListener(
      _onRequestedCategoryFilterChanged,
    );
    super.dispose();
  }

  void _rebindLogsStream({bool notifyState = true}) {
    _paginationTracker.reset();
    _olderCursor = null;
    _hasMoreOlder = false;
    _isLoadingMore = false;
    _livePageStream = FirestoreService.instance.watchLatestBlockedLogsPage(
      pageSize: _pageSize,
    );
    if (notifyState && mounted) {
      setState(() {});
    }
  }

  void _resetOlderPages() {
    _paginationTracker.reset();
    _olderCursor = null;
    _hasMoreOlder = false;
    _isLoadingMore = false;
  }

  Future<void> _loadMoreLogs(
    DocumentSnapshot<Map<String, dynamic>>? liveLastDoc,
  ) async {
    if (_isLoadingMore) {
      return;
    }
    final cursor = _olderCursor ?? liveLastDoc;
    if (cursor == null) {
      return;
    }

    final gen = _paginationTracker.generation;
    setState(() {
      _isLoadingMore = true;
    });

    try {
      final page = await FirestoreService.instance.fetchOlderBlockedLogsPage(
        startAfter: cursor,
        pageSize: _pageSize,
      );
      if (!mounted || gen != _paginationTracker.generation) {
        return;
      }
      setState(() {
        final applied = _paginationTracker.applyOlderPage(
          page.logs,
          generation: gen,
        );
        if (applied) {
          _olderCursor = page.lastDocument ?? cursor;
          _hasMoreOlder = page.hasMore;
        }
      });
    } catch (e) {
      if (mounted && gen == _paginationTracker.generation) {
        _showSnackBar('Không thể tải thêm lịch sử cũ: $e');
      }
    } finally {
      if (mounted && gen == _paginationTracker.generation) {
        setState(() {
          _isLoadingMore = false;
        });
      }
    }
  }

  void _onGlobalDeviceSelectionChanged() {
    if (!mounted) {
      return;
    }
    setState(_applyGlobalDeviceSelection);
  }

  void _onRequestedCategoryFilterChanged() {
    _applyRequestedCategoryFilter(notifyState: true);
  }

  void _applyRequestedCategoryFilter({required bool notifyState}) {
    final requested = FcmService.instance.requestedLogsCategoryFilter.value;
    if (requested == null) {
      return;
    }
    FcmService.instance.requestedLogsCategoryFilter.value = null;
    if (notifyState) {
      if (mounted) {
        setState(() {
          _selectedCategory = requested;
        });
      }
    } else {
      _selectedCategory = requested;
    }
  }

  void _applyGlobalDeviceSelection() {
    final selected = FirestoreService.instance.selectedDeviceFilter.value;
    _selectedDeviceId = selected?.deviceId;
    _selectedDeviceName = selected?.deviceName;
  }

  void _showSnackBar(String message) {
    if (!mounted) {
      return;
    }
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(message)));
  }

  Future<void> _handleRefresh() async {
    try {
      await FirestoreService.instance.refreshBlockedLogs(limit: _pageSize);
      if (mounted) {
        setState(() {
          _resetOlderPages();
        });
      }
      _showSnackBar('Đã làm mới lịch sử chặn');
    } catch (e) {
      _showSnackBar('Không thể làm mới lịch sử chặn: $e');
    }
  }

  Future<bool> _showConfirmDialog({
    required String title,
    required String message,
    required String confirmLabel,
    bool destructive = false,
  }) async {
    final colorScheme = Theme.of(context).colorScheme;
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        return AlertDialog(
          title: Text(title),
          content: Text(message),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Hủy'),
            ),
            FilledButton(
              onPressed: () => Navigator.of(dialogContext).pop(true),
              style: destructive
                  ? FilledButton.styleFrom(
                      backgroundColor: colorScheme.error,
                      foregroundColor: colorScheme.onError,
                    )
                  : null,
              child: Text(confirmLabel),
            ),
          ],
        );
      },
    );
    return confirmed ?? false;
  }

  Future<void> _confirmAndWhitelistDomain(BlockedLog log) async {
    if (_isBusy) {
      return;
    }
    final confirmed = await _showConfirmDialog(
      title: 'Cho phép trang này?',
      message:
          'Thêm "${log.domain}" vào danh sách cho phép (ngoại lệ) cho tất cả thiết bị?',
      confirmLabel: 'Cho phép',
    );
    if (!confirmed || !mounted) {
      return;
    }

    setState(() {
      _isBusy = true;
    });
    try {
      await FirestoreService.instance.addWhitelistDomainKeyword(log.domain);
      _showSnackBar('Đã thêm "${log.domain}" vào danh sách cho phép');
    } on FormatException catch (e) {
      _showSnackBar(e.message);
    } catch (e) {
      _showSnackBar('Không thể thêm vào danh sách cho phép: $e');
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
        });
      }
    }
  }

  /// Prompts the user to pick and delete blocked logs from offline or already-removed devices.
  Future<void> confirmAndDeleteDisconnectedDeviceLogs() async {
    if (_isBusy) {
      return;
    }
    setState(() {
      _isBusy = true;
    });

    List<DisconnectedDeviceLogGroup> groups;
    try {
      groups = await FirestoreService.instance
          .findDisconnectedDeviceBlockedLogs();
    } catch (e) {
      if (mounted) {
        setState(() {
          _isBusy = false;
        });
        _showSnackBar('Không thể kiểm tra danh sách máy cũ: $e');
      }
      return;
    }

    if (!mounted) {
      return;
    }
    setState(() {
      _isBusy = false;
    });

    if (groups.isEmpty) {
      _showSnackBar('Không có lịch sử của máy cũ nào cần xóa.');
      return;
    }

    final hasDeletedGroup = groups.any((g) => g.isDeletedFromDevices);
    final selectedKeys = <String>{
      for (final g in groups)
        if (!hasDeletedGroup || g.isDeletedFromDevices) g.key,
    };

    final colorScheme = Theme.of(context).colorScheme;
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        return StatefulBuilder(
          builder: (context, setDialogState) {
            final totalSelectedLogs = groups
                .where((g) => selectedKeys.contains(g.key))
                .fold<int>(0, (sum, g) => sum + g.logCount);

            return AlertDialog(
              icon: Icon(
                Icons.desktop_access_disabled_rounded,
                color: colorScheme.error,
                size: 32,
              ),
              title: const Text('Xóa lịch sử máy cũ'),
              content: SizedBox(
                width: double.maxFinite,
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxHeight: 340),
                  child: SingleChildScrollView(
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const Text(
                          'Chọn các máy đã gỡ hoặc đang ngoại tuyến để dọn sạch lịch sử chặn web:',
                          style: TextStyle(fontSize: 13.5),
                        ),
                        const SizedBox(height: 8),
                        ...groups.map((group) {
                          final checked = selectedKeys.contains(group.key);
                          final subtitleText = group.isDeletedFromDevices
                              ? 'Đã xóa khỏi tài khoản • ${group.logCount} bản ghi'
                              : 'Đang ngoại tuyến • ${group.logCount} bản ghi';
                          return CheckboxListTile(
                            value: checked,
                            contentPadding: EdgeInsets.zero,
                            controlAffinity: ListTileControlAffinity.leading,
                            title: Text(
                              group.displayName,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(
                                fontWeight: FontWeight.w600,
                                fontSize: 14,
                              ),
                            ),
                            subtitle: Text(
                              subtitleText,
                              style: TextStyle(
                                fontSize: 12,
                                color: group.isDeletedFromDevices
                                    ? colorScheme.error
                                    : null,
                              ),
                            ),
                            onChanged: (value) {
                              setDialogState(() {
                                if (value == true) {
                                  selectedKeys.add(group.key);
                                } else {
                                  selectedKeys.remove(group.key);
                                }
                              });
                            },
                          );
                        }),
                      ],
                    ),
                  ),
                ),
              ),
              actions: [
                TextButton(
                  onPressed: () => Navigator.of(dialogContext).pop(false),
                  child: const Text('Hủy'),
                ),
                FilledButton(
                  onPressed: selectedKeys.isEmpty
                      ? null
                      : () => Navigator.of(dialogContext).pop(true),
                  style: FilledButton.styleFrom(
                    backgroundColor: colorScheme.error,
                    foregroundColor: colorScheme.onError,
                  ),
                  child: Text('Xóa ($totalSelectedLogs)'),
                ),
              ],
            );
          },
        );
      },
    );

    if (confirmed != true || selectedKeys.isEmpty || !mounted) {
      return;
    }

    final selectedGroups = groups
        .where((g) => selectedKeys.contains(g.key))
        .toList(growable: false);
    final refsToDelete = selectedGroups
        .expand((g) => g.refs)
        .toList(growable: false);

    setState(() {
      _isBusy = true;
    });
    try {
      final deletedCount = await FirestoreService.instance.deleteBlockedLogRefs(
        refsToDelete,
      );
      if (!mounted) {
        return;
      }
      final deletedNames = selectedGroups
          .map((g) => g.displayName)
          .toSet();
      if (_selectedDeviceName != null &&
          deletedNames.contains(_selectedDeviceName)) {
        _selectedDeviceId = null;
        _selectedDeviceName = null;
        FirestoreService.instance.setSelectedDeviceFilter(null);
      }
      setState(_resetOlderPages);
      _showSnackBar(
        'Đã xóa $deletedCount bản ghi của ${selectedGroups.length} máy cũ.',
      );
    } catch (e) {
      _showSnackBar('Không thể xóa lịch sử máy cũ: $e');
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
        });
      }
    }
  }

  /// Prompts the user and deletes blocked logs older than 30 days.
  Future<void> confirmAndDeleteOlderThan30Days() async {
    if (_isBusy) {
      return;
    }
    final confirmed = await _showConfirmDialog(
      title: 'Xóa lịch sử cũ hơn 30 ngày?',
      message:
          'Tất cả bản ghi lịch sử chặn và cảnh báo bảo mật cũ hơn 30 ngày sẽ bị xóa vĩnh viễn.',
      confirmLabel: 'Xóa',
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    setState(() {
      _isBusy = true;
    });
    try {
      final count = await FirestoreService.instance.deleteOldBlockedLogs(
        olderThan: const Duration(days: 30),
      );
      if (mounted) {
        setState(_resetOlderPages);
      }
      _showSnackBar(
        count == 0
            ? 'Không có bản ghi nào cũ hơn 30 ngày.'
            : 'Đã xóa $count bản ghi cũ hơn 30 ngày.',
      );
    } catch (e) {
      _showSnackBar('Không thể xóa lịch sử cũ: $e');
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
        });
      }
    }
  }

  /// Prompts the user and deletes all blocked logs matching the active filters.
  Future<void> confirmAndDeleteFiltered() async {
    if (_isBusy) {
      return;
    }
    final machineLabel =
        (_selectedDeviceName != null && _selectedDeviceName!.isNotEmpty)
        ? _selectedDeviceName!
        : ((_selectedDeviceId != null && _selectedDeviceId!.isNotEmpty)
              ? _selectedDeviceId!
              : 'Tất cả máy');
    final categoryLabel = _selectedCategory.label;

    final confirmed = await _showConfirmDialog(
      title: 'Xóa lịch sử đang lọc?',
      message:
          'Xóa toàn bộ bản ghi phù hợp với bộ lọc hiện tại?\n\n'
          '• Thiết bị: $machineLabel\n'
          '• Danh mục: $categoryLabel\n\n'
          'Hành động này không thể hoàn tác.',
      confirmLabel: 'Xóa',
      destructive: true,
    );
    if (!confirmed || !mounted) {
      return;
    }

    setState(() {
      _isBusy = true;
    });
    try {
      final count = await FirestoreService.instance.deleteFilteredBlockedLogs(
        deviceId: _selectedDeviceId,
        deviceName: _selectedDeviceName,
        category: _selectedCategory,
      );
      if (mounted) {
        setState(_resetOlderPages);
      }
      _showSnackBar(
        count == 0
            ? 'Không có bản ghi nào phù hợp để xóa.'
            : 'Đã xóa $count bản ghi lịch sử.',
      );
    } catch (e) {
      _showSnackBar('Không thể xóa lịch sử đang lọc: $e');
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;
    final dateFormat = DateFormat('HH:mm:ss • dd/MM');
    final now = DateTime.now();

    return StreamBuilder<BlockedLogsPageResult>(
      stream: _livePageStream,
      builder: (context, snapshot) {
        if (snapshot.connectionState == ConnectionState.waiting &&
            !snapshot.hasData) {
          return const LogSkeletonList();
        }

        if (snapshot.hasError) {
          return Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Text(
                'Không thể tải lịch sử chặn: ${snapshot.error}',
                textAlign: TextAlign.center,
              ),
            ),
          );
        }

        final livePage =
            snapshot.data ??
            const BlockedLogsPageResult(
              logs: <BlockedLog>[],
              lastDocument: null,
              rawCount: 0,
              hasMore: false,
            );
        final allLogs = _paginationTracker.applyLiveSnapshot(livePage.logs);
        final hasMoreRaw =
            _olderCursor != null ? _hasMoreOlder : livePage.hasMore;

        // Build distinct device filter entries preserving deviceId so same-named PCs never collide.
        final deviceEntriesByKey = <String, ({String? id, String name})>{};
        final nameCounts = <String, Set<String>>{};
        for (final log in allLogs) {
          final name = log.deviceName.trim();
          final id = log.deviceId.trim();
          if (name.isEmpty && id.isEmpty) {
            continue;
          }
          final effectiveName = name.isNotEmpty ? name : id;
          final key = id.isNotEmpty ? 'id:$id' : 'name:$effectiveName';
          deviceEntriesByKey.putIfAbsent(
            key,
            () => (id: id.isNotEmpty ? id : null, name: effectiveName),
          );
          if (id.isNotEmpty) {
            nameCounts.putIfAbsent(effectiveName, () => <String>{}).add(id);
          }
        }
        if ((_selectedDeviceId != null && _selectedDeviceId!.isNotEmpty) ||
            (_selectedDeviceName != null && _selectedDeviceName!.isNotEmpty)) {
          final selId = _selectedDeviceId?.trim() ?? '';
          final selName = (_selectedDeviceName?.trim().isNotEmpty ?? false)
              ? _selectedDeviceName!.trim()
              : selId;
          final selKey = selId.isNotEmpty ? 'id:$selId' : 'name:$selName';
          deviceEntriesByKey.putIfAbsent(
            selKey,
            () => (id: selId.isNotEmpty ? selId : null, name: selName),
          );
        }
        final deviceEntries = deviceEntriesByKey.values.toList()
          ..sort((a, b) => a.name.toLowerCase().compareTo(b.name.toLowerCase()));

        final activeDeviceName = _selectedDeviceName;
        final activeDeviceId = _selectedDeviceId;

        final filteredLogs = allLogs
            .where(
              (log) => FirestoreService.matchesBlockedLogScope(
                log,
                deviceId: activeDeviceId,
                deviceName: activeDeviceName,
                category: _selectedCategory,
              ),
            )
            .toList(growable: false);

        return Column(
          children: [
            if (_isBusy) const LinearProgressIndicator(minHeight: 2),
            SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
              child: Row(
                children: BlockedCategoryFilter.values
                    .map((filter) {
                      return Padding(
                        padding: const EdgeInsets.only(right: 8),
                        child: ChoiceChip(
                          label: Text(filter.label),
                          selected: _selectedCategory == filter,
                          onSelected: (_) {
                            setState(() {
                              _selectedCategory = filter;
                              _resetOlderPages();
                            });
                          },
                        ),
                      );
                    })
                    .toList(growable: false),
              ),
            ),
            if (deviceEntries.isNotEmpty)
              SingleChildScrollView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.fromLTRB(16, 4, 16, 8),
                child: Row(
                  children: [
                    Padding(
                      padding: const EdgeInsets.only(right: 8),
                      child: ChoiceChip(
                        label: const Text('Tất cả máy'),
                        selected:
                            activeDeviceName == null && activeDeviceId == null,
                        onSelected: (_) {
                          setState(() {
                            _selectedDeviceId = null;
                            _selectedDeviceName = null;
                            _resetOlderPages();
                          });
                        },
                      ),
                    ),
                    ...deviceEntries.map((entry) {
                      final hasDuplicateName =
                          (nameCounts[entry.name]?.length ?? 0) > 1;
                      final shortId = entry.id != null && entry.id!.length > 4
                          ? entry.id!.substring(entry.id!.length - 4)
                          : entry.id;
                      final chipLabel = hasDuplicateName && shortId != null
                          ? '${entry.name} (#$shortId)'
                          : entry.name;
                      final isSelected = entry.id != null
                          ? activeDeviceId == entry.id
                          : (activeDeviceId == null &&
                                activeDeviceName == entry.name);
                      return Padding(
                        padding: const EdgeInsets.only(right: 8),
                        child: ChoiceChip(
                          label: Text(chipLabel),
                          selected: isSelected,
                          onSelected: (_) {
                            setState(() {
                              _selectedDeviceId = entry.id;
                              _selectedDeviceName = entry.name;
                              _resetOlderPages();
                            });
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
                child: filteredLogs.isEmpty
                    ? LayoutBuilder(
                        builder: (context, constraints) {
                          return SingleChildScrollView(
                            physics: const AlwaysScrollableScrollPhysics(),
                            padding: const EdgeInsets.only(bottom: 108),
                            child: ConstrainedBox(
                              constraints: BoxConstraints(
                                minHeight: constraints.maxHeight - 108 > 0
                                    ? constraints.maxHeight - 108
                                    : 220,
                              ),
                              child: Center(
                                child: Padding(
                                  padding: const EdgeInsets.all(24),
                                  child: Container(
                                    padding: const EdgeInsets.all(28),
                                    decoration: appColors.cardDecoration(),
                                    child: Column(
                                      mainAxisSize: MainAxisSize.min,
                                      children: [
                                        Container(
                                          width: 96,
                                          height: 96,
                                          decoration: BoxDecoration(
                                            color: AppColors.emerald.withValues(
                                              alpha: 0.14,
                                            ),
                                            shape: BoxShape.circle,
                                          ),
                                          child: const Icon(
                                            Icons.verified_user_rounded,
                                            size: 58,
                                            color: AppColors.emerald,
                                          ),
                                        ),
                                        const SizedBox(height: 16),
                                        Text(
                                          allLogs.isEmpty
                                              ? 'Chưa phát hiện truy cập độc hại nào'
                                              : 'Chưa có mục khớp trong ${allLogs.length} bản ghi gần nhất',
                                          textAlign: TextAlign.center,
                                          style: const TextStyle(
                                            fontSize: 16.5,
                                            fontWeight: FontWeight.bold,
                                          ),
                                        ),
                                        const SizedBox(height: 6),
                                        Text(
                                          allLogs.isEmpty
                                              ? 'Lá chắn DNS 4 lớp của KidGuard vẫn đang bảo vệ liên tục.'
                                              : (hasMoreRaw
                                                    ? 'Bạn có thể tải thêm các bản ghi cũ hơn hoặc đổi bộ lọc ở phía trên.'
                                                    : 'Hãy thử đổi bộ lọc phân loại hoặc tên máy ở phía trên.'),
                                          textAlign: TextAlign.center,
                                          style: TextStyle(
                                            color: appColors.secondaryText,
                                          ),
                                        ),
                                        if (hasMoreRaw) ...[
                                          const SizedBox(height: 14),
                                          OutlinedButton.icon(
                                            onPressed: _isLoadingMore
                                                ? null
                                                : () => _loadMoreLogs(
                                                    livePage.lastDocument,
                                                  ),
                                            icon: _isLoadingMore
                                                ? const SizedBox(
                                                    width: 16,
                                                    height: 16,
                                                    child:
                                                        CircularProgressIndicator(
                                                          strokeWidth: 2,
                                                        ),
                                                  )
                                                : const Icon(
                                                    Icons.expand_more_rounded,
                                                  ),
                                            label: Text(
                                              _isLoadingMore
                                                  ? 'Đang tải thêm...'
                                                  : 'Tải thêm 20 mục cũ hơn',
                                            ),
                                          ),
                                        ],
                                      ],
                                    ),
                                  ),
                                ),
                              ),
                            ),
                          );
                        },
                      )
                    : _buildGroupedLogsList(
                        context: context,
                        appColors: appColors,
                        colorScheme: colorScheme,
                        filteredLogs: filteredLogs,
                        dateFormat: dateFormat,
                        now: now,
                        hasMore: hasMoreRaw,
                        onLoadMore: () => _loadMoreLogs(livePage.lastDocument),
                      ),
              ),
            ),
          ],
        );
      },
    );
  }

  Widget _buildGroupedLogsList({
    required BuildContext context,
    required AppColors appColors,
    required ColorScheme colorScheme,
    required List<BlockedLog> filteredLogs,
    required DateFormat dateFormat,
    required DateTime now,
    required bool hasMore,
    required VoidCallback onLoadMore,
  }) {
    final entries = <_GroupedLogEntry>[];
    String? lastHeader;

    for (final log in filteredLogs) {
      final header = _formatDateGroupHeader(log.timestamp?.toLocal(), now);
      if (header != lastHeader) {
        lastHeader = header;
        entries.add(_GroupedLogEntry.header(header));
      }
      entries.add(_GroupedLogEntry.item(log));
    }

    return ListView.builder(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 108),
      itemCount: entries.length + (hasMore ? 1 : 0),
      itemBuilder: (context, index) {
        if (hasMore && index == entries.length) {
          return Padding(
            padding: const EdgeInsets.only(top: 6, bottom: 16),
            child: Center(
              child: OutlinedButton.icon(
                onPressed: _isLoadingMore ? null : onLoadMore,
                icon: _isLoadingMore
                    ? const SizedBox(
                        width: 16,
                        height: 16,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : const Icon(Icons.expand_more_rounded),
                label: Text(
                  _isLoadingMore
                      ? 'Đang tải thêm...'
                      : 'Tải thêm 20 mục cũ hơn',
                ),
              ),
            ),
          );
        }
        final entry = entries[index];
        if (entry.header != null) {
          return Padding(
            padding: EdgeInsets.only(
              top: index == 0 ? 4 : 14,
              bottom: 8,
              left: 4,
            ),
            child: Text(
              entry.header!,
              style: Theme.of(context).textTheme.labelLarge?.copyWith(
                fontWeight: FontWeight.bold,
                color: appColors.secondaryText,
              ),
            ),
          );
        }

        final log = entry.log!;
        final isSecurity = log.isSecurityAlert;
        final timeLabel = log.timestamp != null
            ? dateFormat.format(log.timestamp!.toLocal())
            : 'Vừa xong';

        return Padding(
          padding: const EdgeInsets.only(bottom: 10),
          child: Container(
            decoration: appColors.cardDecoration(
              color: isSecurity
                  ? AppColors.coral.withValues(alpha: 0.12)
                  : appColors.cardSurface,
              borderColor: isSecurity
                  ? AppColors.coral.withValues(alpha: 0.7)
                  : appColors.cardBorder,
            ),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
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
                          color: isSecurity
                              ? AppColors.coral
                              : AppColors.coral.withValues(alpha: 0.12),
                          borderRadius: BorderRadius.circular(14),
                        ),
                        child: Icon(
                          isSecurity
                              ? Icons.gpp_maybe_rounded
                              : Icons.block_rounded,
                          color: isSecurity ? Colors.white : AppColors.coral,
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              log.domain,
                              style: TextStyle(
                                fontWeight: FontWeight.bold,
                                color: isSecurity
                                    ? (appColors.isDark
                                          ? const Color(0xFFFCA5A5)
                                          : const Color(0xFF991B1B))
                                    : appColors.primaryText,
                              ),
                            ),
                            const SizedBox(height: 4),
                            Text(
                              '${log.deviceName} • $timeLabel',
                              style: AppTheme.tabular(
                                Theme.of(context).textTheme.bodySmall?.copyWith(
                                  color: appColors.secondaryText,
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 10),
                  SizedBox(
                    width: double.infinity,
                    child: Wrap(
                      alignment: WrapAlignment.spaceBetween,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      spacing: 8,
                      runSpacing: 6,
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 10,
                            vertical: 4,
                          ),
                          decoration: BoxDecoration(
                            color: isSecurity
                                ? AppColors.coral.withValues(alpha: 0.16)
                                : appColors.subtleSurface,
                            borderRadius: BorderRadius.circular(999),
                            border: isSecurity
                                ? Border.all(
                                    color: AppColors.coral.withValues(
                                      alpha: 0.5,
                                    ),
                                  )
                                : null,
                          ),
                          child: Text(
                            log.categoryLabelVi,
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w600,
                              color: isSecurity
                                  ? AppColors.coral
                                  : appColors.secondaryText,
                            ),
                          ),
                        ),
                        if (!isSecurity)
                          OutlinedButton.icon(
                            onPressed: _isBusy
                                ? null
                                : () {
                                    HapticFeedback.lightImpact();
                                    _confirmAndWhitelistDomain(log);
                                  },
                            icon: const Icon(
                              Icons.check_circle_outline_rounded,
                              size: 16,
                            ),
                            label: const Text('Cho phép trang này'),
                            style: OutlinedButton.styleFrom(
                              visualDensity: VisualDensity.compact,
                              padding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 6,
                              ),
                              textStyle: const TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
        );
      },
    );
  }

  static String _formatDateGroupHeader(DateTime? localDate, DateTime now) {
    if (localDate == null) {
      return 'Hôm nay';
    }
    final today = DateTime(now.year, now.month, now.day);
    final yesterday = today.subtract(const Duration(days: 1));
    final target = DateTime(localDate.year, localDate.month, localDate.day);

    if (target == today) {
      return 'Hôm nay';
    }
    if (target == yesterday) {
      return 'Hôm qua';
    }
    return DateFormat('dd/MM/yyyy').format(target);
  }
}

class _GroupedLogEntry {
  const _GroupedLogEntry.header(this.header) : log = null;
  const _GroupedLogEntry.item(this.log) : header = null;

  final String? header;
  final BlockedLog? log;
}

/// Standalone page wrapper for [BlockedLogsScreen] pushed from the Quy định tab or notifications.
class BlockedLogsPage extends StatefulWidget {
  const BlockedLogsPage({super.key});

  @override
  State<BlockedLogsPage> createState() => _BlockedLogsPageState();
}

class _BlockedLogsPageState extends State<BlockedLogsPage> {
  final GlobalKey<BlockedLogsScreenState> _logsKey =
      GlobalKey<BlockedLogsScreenState>();

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Lịch sử chặn & Cảnh báo'),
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
      ),
      body: BlockedLogsScreen(key: _logsKey),
    );
  }
}
