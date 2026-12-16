import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../models/global_config.dart';
import '../services/firestore_service.dart';
import '../theme/app_theme.dart';
import '../widgets/pro_ui_widgets.dart';

/// Tab 3 — Realtime management of keyword shields, whitelist exceptions, custom blocked domains, and games.
class RulesScreen extends StatefulWidget {
  const RulesScreen({super.key});

  @override
  State<RulesScreen> createState() => _RulesScreenState();
}

class _RulesScreenState extends State<RulesScreen> {
  final _domainKeywordController = TextEditingController();
  final _domainKeywordFilterController = TextEditingController();
  final _titleKeywordController = TextEditingController();
  final _whitelistKeywordController = TextEditingController();
  final _whitelistTitleController = TextEditingController();
  final _educationalYoutubeController = TextEditingController();
  final _customDomainController = TextEditingController();
  final _gameController = TextEditingController();
  final _monitoredWebController = TextEditingController();

  bool _isMutating = false;
  String _domainKeywordFilter = '';

  @override
  void dispose() {
    _domainKeywordController.dispose();
    _domainKeywordFilterController.dispose();
    _titleKeywordController.dispose();
    _whitelistKeywordController.dispose();
    _whitelistTitleController.dispose();
    _educationalYoutubeController.dispose();
    _customDomainController.dispose();
    _gameController.dispose();
    _monitoredWebController.dispose();
    super.dispose();
  }

  Future<void> _runMutation(
    Future<void> Function() action,
    TextEditingController? clearController,
    String successMessage,
  ) async {
    setState(() {
      _isMutating = true;
    });

    try {
      HapticFeedback.lightImpact();
      await action();
      clearController?.clear();
      if (!mounted) {
        return;
      }
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text(successMessage)));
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
      ScaffoldMessenger.of(
        context,
      ).showSnackBar(SnackBar(content: Text('Thao tác thất bại: $e')));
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
    final colorScheme = Theme.of(context).colorScheme;

    return StreamBuilder<GlobalConfig>(
      stream: FirestoreService.instance.watchGlobalConfig(),
      builder: (context, snapshot) {
        if (snapshot.connectionState == ConnectionState.waiting &&
            !snapshot.hasData) {
          return const RulesSkeletonList();
        }

        if (snapshot.hasError) {
          return Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Text(
                'Không thể tải quy tắc cấu hình: ${snapshot.error}',
                textAlign: TextAlign.center,
              ),
            ),
          );
        }

        final config = snapshot.data ?? GlobalConfig.defaults();
        final filteredDomainKeywords = _domainKeywordFilter.isEmpty
            ? config.blockedDomainKeywords
            : config.blockedDomainKeywords
                  .where((kw) => kw.toLowerCase().contains(_domainKeywordFilter))
                  .toList(growable: false);

        return ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 108),
          children: [
            // 1. Từ khóa chặn tên miền (blockedDomainKeywords)
            _SectionCard(
              initiallyExpanded: true,
              icon: Icons.security_rounded,
              title: 'Từ khóa chặn tên miền',
              subtitle:
                  '${config.blockedDomainKeywords.length} từ khóa người lớn & cờ bạc chặn ở tầng DNS',
              children: [
                _AddRow(
                  controller: _domainKeywordController,
                  hintText: 'VD: buomtv, kubet...',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addBlockedDomainKeyword(
                      _domainKeywordController.text,
                    ),
                    _domainKeywordController,
                    'Đã thêm từ khóa chặn tên miền.',
                  ),
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _domainKeywordFilterController,
                        onChanged: (value) {
                          setState(() {
                            _domainKeywordFilter = value.trim().toLowerCase();
                          });
                        },
                        decoration: InputDecoration(
                          hintText: 'Lọc nhanh trong danh sách...',
                          prefixIcon: const Icon(Icons.search_rounded, size: 20),
                          suffixIcon: _domainKeywordFilter.isEmpty
                              ? null
                              : IconButton(
                                  icon: const Icon(Icons.clear_rounded, size: 18),
                                  onPressed: () {
                                    _domainKeywordFilterController.clear();
                                    setState(() {
                                      _domainKeywordFilter = '';
                                    });
                                  },
                                ),
                          isDense: true,
                          contentPadding: const EdgeInsets.symmetric(
                            horizontal: 16,
                            vertical: 10,
                          ),
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(999),
                          ),
                          enabledBorder: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(999),
                            borderSide: BorderSide(
                              color: AppColors.of(context).cardBorder,
                            ),
                          ),
                          focusedBorder: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(999),
                            borderSide: BorderSide(
                              color: AppColors.of(context).accent,
                              width: 1.6,
                            ),
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    OutlinedButton.icon(
                      onPressed: _isMutating
                          ? null
                          : () => _runMutation(
                              () => FirestoreService.instance
                                  .restoreDefaultBlockedDomainKeywords(),
                              null,
                              'Đã nạp bổ sung từ khóa chặn tên miền mặc định.',
                            ),
                      icon: const Icon(Icons.restore_rounded, size: 18),
                      label: const Text('Nạp mặc định'),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                _ChipList(
                  items: filteredDomainKeywords,
                  emptyText: _domainKeywordFilter.isEmpty
                      ? 'Chưa có từ khóa chặn tên miền nào.'
                      : 'Không tìm thấy từ khóa phù hợp.',
                  isBusy: _isMutating,
                  onRemove: (kw) => _runMutation(
                    () => FirestoreService.instance.removeBlockedDomainKeyword(kw),
                    null,
                    'Đã xóa từ khóa "$kw"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 2. Từ khóa tiêu đề web (blockedTitleKeywords)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.tab_unselected_rounded,
              title: 'Từ khóa tiêu đề web',
              subtitle:
                  '${config.blockedTitleKeywords.length} cụm từ tự đóng tab trình duyệt (Ctrl+W)',
              children: [
                _AddRow(
                  controller: _titleKeywordController,
                  hintText: 'VD: phim sex, tài xỉu...',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addBlockedTitleKeyword(
                      _titleKeywordController.text,
                    ),
                    _titleKeywordController,
                    'Đã thêm từ khóa tiêu đề web.',
                  ),
                ),
                const SizedBox(height: 8),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating
                        ? null
                        : () => _runMutation(
                            () => FirestoreService.instance
                                .restoreDefaultBlockedTitleKeywords(),
                            null,
                            'Đã nạp bổ sung từ khóa tiêu đề mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại từ khóa mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.blockedTitleKeywords,
                  emptyText: 'Chưa có từ khóa tiêu đề web nào.',
                  isBusy: _isMutating,
                  onRemove: (kw) => _runMutation(
                    () => FirestoreService.instance.removeBlockedTitleKeyword(kw),
                    null,
                    'Đã xóa "$kw"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 3. Ngoại lệ (Cho phép) (whitelistDomainKeywords)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.verified_user_outlined,
              title: 'Ngoại lệ (Cho phép)',
              subtitle:
                  '${config.whitelistDomainKeywords.length} từ khóa ưu tiên bỏ qua bộ lọc để tránh chặn nhầm',
              children: [
                _AddRow(
                  controller: _whitelistKeywordController,
                  hintText: 'VD: vnexpress, edu.vn...',
                  buttonLabel: 'Mở khóa',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addWhitelistDomainKeyword(
                      _whitelistKeywordController.text,
                    ),
                    _whitelistKeywordController,
                    'Đã thêm vào danh sách ngoại lệ.',
                  ),
                ),
                const SizedBox(height: 8),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating
                        ? null
                        : () => _runMutation(
                            () => FirestoreService.instance
                                .restoreDefaultWhitelistDomainKeywords(),
                            null,
                            'Đã nạp bổ sung danh sách ngoại lệ mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại ngoại lệ mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.whitelistDomainKeywords,
                  emptyText: 'Chưa có từ khóa ngoại lệ nào.',
                  isBusy: _isMutating,
                  onRemove: (kw) => _runMutation(
                    () => FirestoreService.instance.removeWhitelistDomainKeyword(
                      kw,
                    ),
                    null,
                    'Đã xóa ngoại lệ "$kw"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 4. Từ khóa tiêu đề ngoại lệ (whitelistTitleKeywords)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.fact_check_outlined,
              title: 'Từ khóa tiêu đề ngoại lệ',
              subtitle:
                  '${config.whitelistTitleKeywords.length} cụm từ tiêu đề học tập bỏ qua bộ lọc web',
              children: [
                _AddRow(
                  controller: _whitelistTitleController,
                  hintText: 'VD: olm.vn, khan academy...',
                  buttonLabel: 'Mở khóa',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addWhitelistTitleKeyword(
                      _whitelistTitleController.text,
                    ),
                    _whitelistTitleController,
                    'Đã thêm từ khóa tiêu đề ngoại lệ.',
                  ),
                ),
                const SizedBox(height: 8),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating
                        ? null
                        : () => _runMutation(
                            () => FirestoreService.instance
                                .restoreDefaultWhitelistTitleKeywords(),
                            null,
                            'Đã nạp bổ sung từ khóa tiêu đề ngoại lệ mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại ngoại lệ mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.whitelistTitleKeywords,
                  emptyText: 'Chưa có từ khóa tiêu đề ngoại lệ nào.',
                  isBusy: _isMutating,
                  onRemove: (kw) => _runMutation(
                    () => FirestoreService.instance.removeWhitelistTitleKeyword(
                      kw,
                    ),
                    null,
                    'Đã xóa ngoại lệ tiêu đề "$kw"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 5. Từ khóa YouTube học tập (educationalYoutubeKeywords)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.school_rounded,
              title: 'Từ khóa YouTube học tập',
              subtitle:
                  '${config.educationalYoutubeKeywords.length} từ khóa nhận diện video học tập trong Giờ học bài',
              children: [
                _AddRow(
                  controller: _educationalYoutubeController,
                  hintText: 'VD: toán, tiếng anh, scratch...',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addEducationalYoutubeKeyword(
                      _educationalYoutubeController.text,
                    ),
                    _educationalYoutubeController,
                    'Đã thêm từ khóa YouTube học tập.',
                  ),
                ),
                const SizedBox(height: 8),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating
                        ? null
                        : () => _runMutation(
                            () => FirestoreService.instance
                                .restoreDefaultEducationalYoutubeKeywords(),
                            null,
                            'Đã nạp bổ sung từ khóa YouTube học tập mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại từ khóa mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.educationalYoutubeKeywords,
                  emptyText: 'Chưa có từ khóa YouTube học tập nào.',
                  isBusy: _isMutating,
                  onRemove: (kw) => _runMutation(
                    () => FirestoreService.instance
                        .removeEducationalYoutubeKeyword(kw),
                    null,
                    'Đã xóa từ khóa "$kw"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 6. Tên miền chặn riêng & Game
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.videogame_asset_outlined,
              title: 'Tên miền chặn riêng & Game',
              subtitle:
                  '${config.customBlockedDomains.length} domain • ${config.monitoredGames.length} game • ${config.monitoredWebKeywords.length} web giải trí',
              children: [
                Text(
                  'Tên miền chặn riêng',
                  style: Theme.of(context).textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                const SizedBox(height: 8),
                _AddRow(
                  controller: _customDomainController,
                  hintText: 'VD: tiktok.com',
                  buttonLabel: 'Chặn ngay',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addCustomBlockedDomain(
                      _customDomainController.text,
                    ),
                    _customDomainController,
                    'Đã thêm tên miền vào danh sách chặn.',
                  ),
                ),
                const SizedBox(height: 8),
                if (config.customBlockedDomains.isEmpty)
                  Text(
                    'Chưa có tên miền chặn riêng.',
                    style: TextStyle(color: colorScheme.onSurfaceVariant),
                  )
                else
                  Column(
                    children: config.customBlockedDomains
                        .map(
                          (domain) => ListTile(
                            dense: true,
                            contentPadding: EdgeInsets.zero,
                            leading: const Icon(Icons.public_off_rounded),
                            title: Text(domain),
                            trailing: IconButton(
                              tooltip: 'Xóa tên miền',
                              icon: const Icon(Icons.delete_outline_rounded),
                              onPressed: _isMutating
                                  ? null
                                  : () => _runMutation(
                                      () => FirestoreService.instance
                                          .removeCustomBlockedDomain(domain),
                                      null,
                                      'Đã bỏ chặn $domain',
                                    ),
                            ),
                          ),
                        )
                        .toList(growable: false),
                  ),
                const Divider(height: 24),
                Text(
                  'Game PC theo dõi (tính giờ giải trí)',
                  style: Theme.of(context).textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                const SizedBox(height: 8),
                _AddRow(
                  controller: _gameController,
                  hintText: 'VD: RobloxPlayerBeta',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addMonitoredGame(
                      _gameController.text,
                    ),
                    _gameController,
                    'Đã thêm game theo dõi.',
                  ),
                ),
                const SizedBox(height: 10),
                _ChipList(
                  items: config.monitoredGames,
                  emptyText: 'Chưa có game nào trong danh sách.',
                  isBusy: _isMutating,
                  onRemove: (game) => _runMutation(
                    () => FirestoreService.instance.removeMonitoredGame(game),
                    null,
                    'Đã xóa $game',
                  ),
                ),
                const Divider(height: 24),
                Text(
                  'Từ khóa Web giải trí (tính giờ)',
                  style: Theme.of(context).textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.bold,
                  ),
                ),
                const SizedBox(height: 8),
                _AddRow(
                  controller: _monitoredWebController,
                  hintText: 'VD: YouTube',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addMonitoredWebKeyword(
                      _monitoredWebController.text,
                    ),
                    _monitoredWebController,
                    'Đã thêm từ khóa web.',
                  ),
                ),
                const SizedBox(height: 10),
                _ChipList(
                  items: config.monitoredWebKeywords,
                  emptyText: 'Chưa có từ khóa web nào.',
                  isBusy: _isMutating,
                  onRemove: (keyword) => _runMutation(
                    () => FirestoreService.instance.removeMonitoredWebKeyword(
                      keyword,
                    ),
                    null,
                    'Đã xóa "$keyword"',
                  ),
                ),
              ],
            ),
          ],
        );
      },
    );
  }
}

class _SectionCard extends StatelessWidget {
  const _SectionCard({
    required this.initiallyExpanded,
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.children,
  });

  final bool initiallyExpanded;
  final IconData icon;
  final String title;
  final String subtitle;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final colorScheme = Theme.of(context).colorScheme;

    return Container(
      decoration: appColors.cardDecoration(),
      clipBehavior: Clip.antiAlias,
      child: Theme(
        data: Theme.of(context).copyWith(dividerColor: Colors.transparent),
        child: ExpansionTile(
          initiallyExpanded: initiallyExpanded,
          leading: Icon(icon, color: colorScheme.primary),
          title: Text(
            title,
            style: const TextStyle(fontWeight: FontWeight.bold),
          ),
          subtitle: Text(
            subtitle,
            style: TextStyle(fontSize: 12, color: colorScheme.onSurfaceVariant),
          ),
          childrenPadding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
          expandedCrossAxisAlignment: CrossAxisAlignment.start,
          children: children,
        ),
      ),
    );
  }
}

class _AddRow extends StatelessWidget {
  const _AddRow({
    required this.controller,
    required this.hintText,
    required this.buttonLabel,
    required this.isBusy,
    required this.onAdd,
  });

  final TextEditingController controller;
  final String hintText;
  final String buttonLabel;
  final bool isBusy;
  final VoidCallback onAdd;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: TextField(
            controller: controller,
            textInputAction: TextInputAction.done,
            onSubmitted: (_) => isBusy ? null : onAdd(),
            decoration: InputDecoration(
              hintText: hintText,
              isDense: true,
              border: const OutlineInputBorder(),
            ),
          ),
        ),
        const SizedBox(width: 8),
        FilledButton(
          onPressed: isBusy ? null : onAdd,
          style: FilledButton.styleFrom(minimumSize: const Size(96, 46)),
          child: Text(buttonLabel),
        ),
      ],
    );
  }
}

class _ChipList extends StatelessWidget {
  const _ChipList({
    required this.items,
    required this.emptyText,
    required this.isBusy,
    required this.onRemove,
  });

  final List<String> items;
  final String emptyText;
  final bool isBusy;
  final ValueChanged<String> onRemove;

  @override
  Widget build(BuildContext context) {
    if (items.isEmpty) {
      return Text(
        emptyText,
        style: TextStyle(color: Theme.of(context).colorScheme.onSurfaceVariant),
      );
    }

    return Wrap(
      spacing: 8,
      runSpacing: 8,
      children: items
          .map(
            (item) => InputChip(
              label: Text(
                item,
                style: const TextStyle(
                  fontSize: 12.5,
                  fontWeight: FontWeight.w500,
                ),
              ),
              materialTapTargetSize: MaterialTapTargetSize.shrinkWrap,
              visualDensity: VisualDensity.compact,
              onDeleted: isBusy ? null : () => onRemove(item),
            ),
          )
          .toList(growable: false),
    );
  }
}
