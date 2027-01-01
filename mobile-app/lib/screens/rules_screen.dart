import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../widgets/compact_settings_widgets.dart';
import '../models/global_config.dart';
import '../services/firebase_config_service.dart';
import '../services/firestore_service.dart';
import '../theme/app_theme.dart';
import '../widgets/pro_ui_widgets.dart';
import 'blocked_logs_screen.dart';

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
  final _alwaysAllowedAppController = TextEditingController();
  final _examAllowedDomainController = TextEditingController();
  final _customDomainController = TextEditingController();
  final _gameController = TextEditingController();
  final _monitoredWebController = TextEditingController();

  bool _isMutating = false;
  String _domainKeywordFilter = '';
  String _activeSheet = 'overview';
  Stream<GlobalConfig>? _configStream;

  @override
  void initState() {
    super.initState();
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
  }

  void _rebindConfigStream({bool notifyState = true}) {
    _configStream = FirestoreService.instance.watchGlobalConfig();
    if (notifyState && mounted) {
      setState(() {});
    }
  }

  @override
  void dispose() {
    FirebaseConfigService.instance.appGenerationNotifier.removeListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.connectionModeNotifier.removeListener(
      _rebindConfigStream,
    );
    FirebaseConfigService.instance.cloudFamilyUidNotifier.removeListener(
      _rebindConfigStream,
    );
    _domainKeywordController.dispose();
    _domainKeywordFilterController.dispose();
    _titleKeywordController.dispose();
    _whitelistKeywordController.dispose();
    _whitelistTitleController.dispose();
    _educationalYoutubeController.dispose();
    _alwaysAllowedAppController.dispose();
    _examAllowedDomainController.dispose();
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

  Widget _buildModeSelectorRow({
    required String title,
    required String currentValue,
    required List<(String, String)> options,
    required ValueChanged<String> onChanged,
  }) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          title,
          style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w600),
        ),
        const SizedBox(height: 6),
        Wrap(
          spacing: 6,
          runSpacing: 6,
          children: options
              .map(
                (opt) => ChoiceChip(
                  label: Text(opt.$2, style: const TextStyle(fontSize: 12)),
                  selected: currentValue == opt.$1,
                  onSelected: _isMutating ? null : (_) => onChanged(opt.$1),
                ),
              )
              .toList(growable: false),
        ),
      ],
    );
  }

  Future<void> _confirmAndApplyPreset(GlobalConfig current, String preset) async {
    final isStrict = preset == 'strict';
    final summary = isStrict
        ? 'Bật lọc nội dung độc hại + SafeSearch, chặn TikTok/Facebook/Discord/Twitch/Roblox/Steam, YouTube Chỉ học tập, Game Chặn theo danh sách, AI Chặn khi học. Giữ nguyên danh sách từ khóa/tên miền bạn đã tự thêm.'
        : 'Ưu tiên lọc nội dung độc hại + SafeSearch, YouTube Cho phép, Game Theo hạn mức, AI Cho phép. Giữ nguyên danh sách bạn đã tự thêm.';
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogCtx) => AlertDialog(
        title: Text(
          isStrict ? 'Áp dụng mẫu Nghiêm ngặt?' : 'Áp dụng mẫu Cơ bản?',
        ),
        content: Text(
          '$summary\n\nThay đổi sẽ áp dụng chung cho tất cả máy tính trong gia đình.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogCtx).pop(false),
            child: const Text('Hủy'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(dialogCtx).pop(true),
            child: const Text('Áp dụng'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    final previousSnapshot = <String, dynamic>{
      'enforceSafeSearch': current.enforceSafeSearch,
      'youtubeMode': current.youtubeMode ?? 'allow',
      'gameMode': current.gameMode ?? 'quota',
      'aiMode': current.aiMode ?? 'allow',
      'blockedServices': current.blockedServices,
      'protectionPreset': current.effectiveProtectionPreset,
    };

    final nextFields = isStrict
        ? <String, dynamic>{
            'enforceSafeSearch': true,
            'youtubeMode': 'educational_only',
            'gameMode': 'block_list',
            'aiMode': 'block_in_study',
            'blockedServices': <String>[
              'tiktok',
              'facebook',
              'discord',
              'twitch',
              'roblox',
              'steam',
            ],
            'protectionPreset': 'strict',
          }
        : <String, dynamic>{
            'enforceSafeSearch': true,
            'youtubeMode': 'allow',
            'gameMode': 'quota',
            'aiMode': 'allow',
            'blockedServices': <String>[],
            'protectionPreset': 'basic',
          };

    setState(() => _isMutating = true);
    try {
      await FirestoreService.instance.updateGlobalProtectionFields(
        nextFields,
        markCustomPreset: false,
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            isStrict
                ? 'Đã áp dụng cấu hình Nghiêm ngặt.'
                : 'Đã áp dụng cấu hình Cơ bản.',
          ),
          action: SnackBarAction(
            label: 'Hoàn tác',
            onPressed: () {
              FirestoreService.instance.updateGlobalProtectionFields(
                previousSnapshot,
                markCustomPreset: false,
              );
            },
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Không thể áp dụng mẫu: $e')),
        );
      }
    } finally {
      if (mounted) setState(() => _isMutating = false);
    }
  }

  Future<void> _openPresetSheet(GlobalConfig config) async {
    final picked = await showSettingsSelectionSheet<String>(
      context: context,
      title: 'Chế độ bảo vệ',
      subtitle: 'Áp dụng cho tất cả máy tính trong gia đình',
      currentValue: config.effectiveProtectionPreset,
      options: const [
        SettingsSelectionOption(
          value: 'basic',
          label: 'Cơ bản',
          subtitle: 'Lọc nội dung độc hại & SafeSearch',
        ),
        SettingsSelectionOption(
          value: 'strict',
          label: 'Nghiêm ngặt',
          subtitle: 'Chặn thêm mạng xã hội, game & YouTube giải trí',
        ),
        SettingsSelectionOption(
          value: 'custom',
          label: 'Tùy chỉnh',
          subtitle: 'Giữ nguyên thiết lập riêng của bạn',
        ),
      ],
    );
    if (picked == null || picked == 'custom' || !mounted) return;
    await _confirmAndApplyPreset(config, picked);
  }

  Future<void> _openHarmfulContentSheet(GlobalConfig config) async {
    await showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Text(
                'Nội dung độc hại',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 12),
              SettingsGroup(
                margin: EdgeInsets.zero,
                children: [
                  SettingsSwitchRow(
                    title: 'Tìm kiếm an toàn (SafeSearch)',
                    subtitle: 'Google, Bing, DuckDuckGo và chặn web độc hại',
                    value: config.enforceSafeSearch,
                    onChanged: (next) {
                      Navigator.of(ctx).pop();
                      _runMutation(
                        () => FirestoreService.instance
                            .updateGlobalProtectionFields(<String, dynamic>{
                              'enforceSafeSearch': next,
                            }),
                        null,
                        next ? 'Đã bật SafeSearch.' : 'Đã tắt SafeSearch.',
                      );
                    },
                  ),
                  SettingsSwitchRow(
                    title: 'Chế độ hạn chế YouTube',
                    subtitle: 'Ẩn video 18+ và nội dung nhạy cảm',
                    value: config.enforceYoutubeRestrictedMode,
                    onChanged: (next) {
                      Navigator.of(ctx).pop();
                      _runMutation(
                        () => FirestoreService.instance
                            .updateGlobalProtectionFields(<String, dynamic>{
                              'enforceYoutubeRestrictedMode': next,
                            }),
                        null,
                        next
                            ? 'Đã bật chế độ hạn chế YouTube.'
                            : 'Đã tắt chế độ hạn chế YouTube.',
                      );
                    },
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _openYoutubeSheet(GlobalConfig config) async {
    final picked = await showSettingsSelectionSheet<String>(
      context: context,
      title: 'YouTube',
      currentValue: config.effectiveYoutubeMode,
      options: const [
        SettingsSelectionOption(value: 'allow', label: 'Cho phép'),
        SettingsSelectionOption(value: 'educational_only', label: 'Chỉ học tập'),
        SettingsSelectionOption(value: 'block', label: 'Chặn'),
      ],
    );
    if (picked == null || picked == config.effectiveYoutubeMode || !mounted) {
      return;
    }
    await _runMutation(
      () => FirestoreService.instance.updateGlobalProtectionFields(
        <String, dynamic>{'youtubeMode': picked},
      ),
      null,
      'Đã cập nhật chế độ YouTube.',
    );
  }

  Future<void> _openGamesSheet(GlobalConfig config) async {
    final blockedSet = config.blockedServices.toSet();
    await showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      builder: (ctx) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Text(
                'Trò chơi',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 12),
              SettingsGroup(
                children: [
                  for (final opt in const [
                    ('allow', 'Cho phép'),
                    ('quota', 'Theo hạn mức'),
                    ('block_list', 'Chặn theo danh sách'),
                  ])
                    SettingsRow(
                      icon: opt.$1 == config.effectiveGameMode
                          ? Icons.check_circle_rounded
                          : Icons.circle_outlined,
                      title: opt.$2,
                      showChevron: false,
                      onTap: () {
                        Navigator.of(ctx).pop();
                        _runMutation(
                          () => FirestoreService.instance
                              .updateGlobalProtectionFields(<String, dynamic>{
                                'gameMode': opt.$1,
                              }),
                          null,
                          'Đã cập nhật chế độ Trò chơi.',
                        );
                      },
                    ),
                ],
              ),
              const CompactSectionHeader('Chặn riêng dịch vụ'),
              SettingsGroup(
                children: [
                  SettingsSwitchRow(
                    title: 'Roblox',
                    value: blockedSet.contains('roblox'),
                    onChanged: (next) {
                      Navigator.of(ctx).pop();
                      _runMutation(
                        () => FirestoreService.instance
                            .toggleBlockedService('roblox', next),
                        null,
                        next ? 'Đã chặn Roblox.' : 'Đã bỏ chặn Roblox.',
                      );
                    },
                  ),
                  SettingsSwitchRow(
                    title: 'Steam',
                    value: blockedSet.contains('steam'),
                    onChanged: (next) {
                      Navigator.of(ctx).pop();
                      _runMutation(
                        () => FirestoreService.instance
                            .toggleBlockedService('steam', next),
                        null,
                        next ? 'Đã chặn Steam.' : 'Đã bỏ chặn Steam.',
                      );
                    },
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _openAiSheet(GlobalConfig config) async {
    final picked = await showSettingsSelectionSheet<String>(
      context: context,
      title: 'Trợ lý AI',
      subtitle: 'Không chặn nhầm KidStudy; giữ bảo vệ khi thi',
      currentValue: config.effectiveAiMode,
      options: const [
        SettingsSelectionOption(value: 'allow', label: 'Cho phép'),
        SettingsSelectionOption(value: 'block_in_study', label: 'Chặn khi học'),
        SettingsSelectionOption(value: 'block_in_exam', label: 'Chặn khi làm bài'),
        SettingsSelectionOption(
          value: 'block_listed',
          label: 'Chặn các dịch vụ AI đã liệt kê',
        ),
      ],
    );
    if (picked == null || picked == config.effectiveAiMode || !mounted) return;
    await _runMutation(
      () => FirestoreService.instance.updateGlobalProtectionFields(
        <String, dynamic>{'aiMode': picked},
      ),
      null,
      'Đã cập nhật chế độ Trợ lý AI.',
    );
  }

  Future<void> _openSocialSheet(GlobalConfig config) async {
    final blockedSet = config.blockedServices.toSet();
    await showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Text(
                'Mạng xã hội',
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 12),
              SettingsGroup(
                margin: EdgeInsets.zero,
                children: [
                  for (final s in const [
                    ('tiktok', 'TikTok'),
                    ('facebook', 'Facebook'),
                    ('discord', 'Discord'),
                    ('twitch', 'Twitch'),
                  ])
                    SettingsSwitchRow(
                      title: s.$2,
                      value: blockedSet.contains(s.$1),
                      onChanged: (next) {
                        Navigator.of(ctx).pop();
                        _runMutation(
                          () => FirestoreService.instance
                              .toggleBlockedService(s.$1, next),
                          null,
                          next ? 'Đã chặn ${s.$2}.' : 'Đã bỏ chặn ${s.$2}.',
                        );
                      },
                    ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final colorScheme = Theme.of(context).colorScheme;

    return StreamBuilder<GlobalConfig>(
      stream: _configStream,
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

        final blockedSet = config.blockedServices.toSet();
        const socialIds = <String>['tiktok', 'facebook', 'discord', 'twitch'];
        final socialBlockedCount =
            socialIds.where((id) => blockedSet.contains(id)).length;
        final gameBlockedCount = const <String>['roblox', 'steam']
            .where((id) => blockedSet.contains(id))
            .length;
        final presetLabel = switch (config.effectiveProtectionPreset) {
          'strict' => 'Nghiêm ngặt',
          'basic' => 'Cơ bản',
          _ => 'Tùy chỉnh',
        };
        final harmfulCount = (config.enforceSafeSearch ? 1 : 0) +
            (config.enforceYoutubeRestrictedMode ? 1 : 0);
        final youtubeLabel = switch (config.effectiveYoutubeMode) {
          'block' => 'Chặn',
          'educational_only' => 'Chỉ học tập',
          _ => 'Cho phép',
        };
        final baseGameLabel = switch (config.effectiveGameMode) {
          'block_list' => 'Chặn theo danh sách',
          'allow' => 'Cho phép',
          _ => 'Theo hạn mức',
        };
        final gameLabel = (gameBlockedCount > 0 &&
                config.effectiveGameMode != 'block_list')
            ? '$baseGameLabel · $gameBlockedCount dịch vụ bị chặn'
            : baseGameLabel;
        final aiLabel = switch (config.effectiveAiMode) {
          'block_listed' => 'Chặn các dịch vụ đã liệt kê',
          'block_in_study' => 'Chặn khi học',
          'block_in_exam' => 'Chặn khi làm bài',
          _ => 'Cho phép',
        };

        return ListView(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 108),
          children: [
            if (_activeSheet == 'overview') ...[
              Text(
                'Áp dụng cho tất cả máy tính',
                style: TextStyle(
                  fontSize: 13,
                  color: colorScheme.onSurfaceVariant,
                ),
              ),
              const SizedBox(height: 10),
              SettingsGroup(
                children: [
                  SettingsRow(
                    icon: Icons.shield_outlined,
                    title: 'Chế độ bảo vệ',
                    value: presetLabel,
                    onTap: () => _openPresetSheet(config),
                  ),
                  SettingsRow(
                    icon: Icons.gpp_good_outlined,
                    iconColor: AppColors.coral,
                    title: 'Nội dung độc hại',
                    value: '$harmfulCount/2 đang bật',
                    onTap: () => _openHarmfulContentSheet(config),
                  ),
                ],
              ),
              const CompactSectionHeader('Dịch vụ và giải trí'),
              SettingsGroup(
                children: [
                  SettingsRow(
                    icon: Icons.play_circle_outline_rounded,
                    iconColor: Colors.redAccent,
                    title: 'YouTube',
                    value: youtubeLabel,
                    onTap: () => _openYoutubeSheet(config),
                  ),
                  SettingsRow(
                    icon: Icons.sports_esports_outlined,
                    title: 'Trò chơi',
                    value: gameLabel,
                    onTap: () => _openGamesSheet(config),
                  ),
                  SettingsRow(
                    icon: Icons.auto_awesome_outlined,
                    title: 'Trợ lý AI',
                    value: aiLabel,
                    onTap: () => _openAiSheet(config),
                  ),
                  SettingsRow(
                    icon: Icons.groups_outlined,
                    title: 'Mạng xã hội',
                    value: 'Chặn $socialBlockedCount/4',
                    onTap: () => _openSocialSheet(config),
                  ),
                ],
              ),
              const CompactSectionHeader('Quản lý nâng cao'),
              SettingsGroup(
                children: [
                  SettingsRow(
                    icon: Icons.language_rounded,
                    title: 'Website và từ khóa',
                    value: 'Quản lý',
                    onTap: () => setState(() => _activeSheet = 'web'),
                  ),
                  SettingsRow(
                    icon: Icons.apps_rounded,
                    title: 'Ứng dụng',
                    value: 'Quản lý',
                    onTap: () => setState(() => _activeSheet = 'apps'),
                  ),
                  SettingsRow(
                    icon: Icons.verified_user_outlined,
                    title: 'Danh sách ngoại lệ',
                    value: 'Quản lý',
                    onTap: () => setState(() => _activeSheet = 'web'),
                  ),
                  SettingsRow(
                    icon: Icons.history_rounded,
                    title: 'Lịch sử chặn',
                    value: 'Xem',
                    onTap: () {
                      HapticFeedback.lightImpact();
                      Navigator.of(context).push(
                        MaterialPageRoute<void>(
                          builder: (_) => const BlockedLogsPage(),
                        ),
                      );
                    },
                  ),
                ],
              ),
            ] else ...[
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton.icon(
                  onPressed: () => setState(() => _activeSheet = 'overview'),
                  icon: const Icon(Icons.arrow_back_rounded, size: 18),
                  label: const Text('Quay lại Bảo vệ'),
                ),
              ),
              const SizedBox(height: 6),
            ],

            if (_activeSheet == 'web') ...[
            // 1. Từ khóa chặn tên miền (blockedDomainKeywords)
            _SectionCard(
              initiallyExpanded: false,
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
                TextField(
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
                const SizedBox(height: 6),
                Align(
                  alignment: Alignment.centerRight,
                  child: TextButton.icon(
                    onPressed: _isMutating
                        ? null
                        : () => _runMutation(
                            () => FirestoreService.instance
                                .restoreDefaultBlockedDomainKeywords(),
                            null,
                            'Đã nạp bổ sung từ khóa chặn tên miền mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại từ khóa mặc định'),
                  ),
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
            ],

            if (_activeSheet == 'apps') ...[
            // 5.5 Ứng dụng học tập — Luôn cho phép (alwaysAllowedApps)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.verified_rounded,
              title: 'Ứng dụng học tập — Luôn cho phép',
              subtitle:
                  '${config.alwaysAllowedApps.length} ứng dụng không bị tính vào hạn mức giải trí',
              children: [
                _AddRow(
                  controller: _alwaysAllowedAppController,
                  hintText: 'VD: winword, scratch, code...',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addAlwaysAllowedApp(
                      _alwaysAllowedAppController.text,
                    ),
                    _alwaysAllowedAppController,
                    'Đã thêm ứng dụng học tập luôn cho phép.',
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
                                .restoreDefaultAlwaysAllowedApps(),
                            null,
                            'Đã nạp bổ sung danh sách ứng dụng học tập mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.alwaysAllowedApps,
                  emptyText: 'Chưa có ứng dụng học tập nào.',
                  isBusy: _isMutating,
                  onRemove: (app) => _runMutation(
                    () => FirestoreService.instance.removeAlwaysAllowedApp(app),
                    null,
                    'Đã xóa "$app"',
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),

            // 5.6 Trang học tập cho Chế độ Mùa thi (examAllowedDomains)
            _SectionCard(
              initiallyExpanded: false,
              icon: Icons.workspace_premium_rounded,
              title: 'Trang học tập cho Chế độ Mùa thi',
              subtitle:
                  '${config.examAllowedDomains.length} tên miền duy nhất được mở khi bật Chế độ Mùa thi',
              children: [
                _AddRow(
                  controller: _examAllowedDomainController,
                  hintText: 'VD: olm.vn, azota.vn...',
                  buttonLabel: 'Thêm',
                  isBusy: _isMutating,
                  onAdd: () => _runMutation(
                    () => FirestoreService.instance.addExamAllowedDomain(
                      _examAllowedDomainController.text,
                    ),
                    _examAllowedDomainController,
                    'Đã thêm trang học tập cho Chế độ Mùa thi.',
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
                                .restoreDefaultExamAllowedDomains(),
                            null,
                            'Đã nạp bổ sung danh sách trang Mùa thi mặc định.',
                          ),
                    icon: const Icon(Icons.restore_rounded, size: 18),
                    label: const Text('Nạp lại mặc định'),
                  ),
                ),
                _ChipList(
                  items: config.examAllowedDomains,
                  emptyText: 'Chưa có trang học tập nào cho Chế độ Mùa thi.',
                  isBusy: _isMutating,
                  onRemove: (domain) => _runMutation(
                    () => FirestoreService.instance.removeExamAllowedDomain(
                      domain,
                    ),
                    null,
                    'Đã xóa "$domain"',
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
          ],
        );
      },
    );
  }
}

class _QuickServiceBlockCard extends StatelessWidget {
  const _QuickServiceBlockCard({
    required this.blockedServices,
    required this.isBusy,
    required this.onToggle,
  });

  final List<String> blockedServices;
  final bool isBusy;
  final void Function(String serviceId, String label, bool nextBlocked) onToggle;

  static IconData _iconForService(String id) {
    return switch (id) {
      'tiktok' => Icons.music_note_rounded,
      'roblox' => Icons.sports_esports_rounded,
      'discord' => Icons.headset_mic_rounded,
      'steam' => Icons.videogame_asset_rounded,
      'twitch' => Icons.live_tv_rounded,
      'facebook' => Icons.public_rounded,
      'ai_chat' => Icons.auto_awesome_rounded,
      _ => Icons.block_rounded,
    };
  }

  static Color _colorForService(String id) {
    return switch (id) {
      'tiktok' => const Color(0xFFE11D48),
      'roblox' => const Color(0xFFEA580C),
      'discord' => const Color(0xFF5865F2),
      'steam' => const Color(0xFF0284C7),
      'twitch' => const Color(0xFF7C3AED),
      'facebook' => const Color(0xFF2563EB),
      'ai_chat' => const Color(0xFF0D9488),
      _ => AppColors.coral,
    };
  }

  @override
  Widget build(BuildContext context) {
    final appColors = AppColors.of(context);
    final textTheme = Theme.of(context).textTheme;
    final blockedSet = blockedServices.map((e) => e.toLowerCase()).toSet();
    final activeCount = GlobalConfig.quickBlockServices
        .where((svc) => blockedSet.contains(svc.id))
        .length;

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
                  color: AppColors.coral.withValues(alpha: 0.14),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: const Icon(
                  Icons.flash_on_rounded,
                  color: AppColors.coral,
                  size: 22,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Chặn nhanh theo Dịch vụ (1 chạm)',
                      style: textTheme.titleMedium?.copyWith(
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    Text(
                      activeCount > 0
                          ? 'Đang chặn $activeCount/${GlobalConfig.quickBlockServices.length} dịch vụ ở tầng DNS'
                          : 'Bật công tắc để chặn ngay toàn bộ tên miền của dịch vụ',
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
          LayoutBuilder(
            builder: (context, constraints) {
              const spacing = 10.0;
              final textScale = MediaQuery.textScalerOf(context).scale(14) / 14;
              final columns = (constraints.maxWidth >= 260 && textScale <= 1.35)
                  ? 2
                  : 1;
              final tileWidth = columns == 2
                  ? (constraints.maxWidth - spacing) / 2
                  : constraints.maxWidth;
              return Wrap(
                spacing: spacing,
                runSpacing: spacing,
                children: GlobalConfig.quickBlockServices
                    .map((service) {
                      final isBlocked = blockedSet.contains(service.id);
                      final brandColor = _colorForService(service.id);
                      return SizedBox(
                        width: tileWidth,
                        child: InkWell(
                          onTap: isBusy
                              ? null
                              : () => onToggle(
                                  service.id,
                                  service.label,
                                  !isBlocked,
                                ),
                          borderRadius: BorderRadius.circular(16),
                          child: AnimatedContainer(
                            duration: const Duration(milliseconds: 180),
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: isBlocked
                                  ? AppColors.coral.withValues(
                                      alpha: appColors.isDark ? 0.20 : 0.10,
                                    )
                                  : appColors.subtleSurface.withValues(
                                      alpha: 0.65,
                                    ),
                              borderRadius: BorderRadius.circular(16),
                              border: Border.all(
                                color: isBlocked
                                    ? AppColors.coral.withValues(alpha: 0.55)
                                    : appColors.cardBorder,
                                width: isBlocked ? 1.4 : 1.0,
                              ),
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              mainAxisSize: MainAxisSize.min,
                              children: [
                                Row(
                                  children: [
                                    Container(
                                      width: 36,
                                      height: 36,
                                      decoration: BoxDecoration(
                                        color: (isBlocked
                                                ? AppColors.coral
                                                : brandColor)
                                            .withValues(alpha: 0.16),
                                        borderRadius: BorderRadius.circular(10),
                                      ),
                                      child: Icon(
                                        _iconForService(service.id),
                                        size: 20,
                                        color: isBlocked
                                            ? AppColors.coral
                                            : brandColor,
                                      ),
                                    ),
                                    const Spacer(),
                                    SizedBox(
                                      width: 46,
                                      height: 28,
                                      child: FittedBox(
                                        fit: BoxFit.contain,
                                        child: Switch(
                                          value: isBlocked,
                                          activeThumbColor: AppColors.coral,
                                          materialTapTargetSize:
                                              MaterialTapTargetSize.shrinkWrap,
                                          onChanged: isBusy
                                              ? null
                                              : (val) => onToggle(
                                                  service.id,
                                                  service.label,
                                                  val,
                                                ),
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 10),
                                Text(
                                  service.label,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: textTheme.titleSmall?.copyWith(
                                    fontWeight: FontWeight.bold,
                                    fontSize: 14.5,
                                  ),
                                ),
                                const SizedBox(height: 2),
                                Text(
                                  isBlocked ? 'Đang chặn' : service.subtitle,
                                  maxLines: 2,
                                  overflow: TextOverflow.ellipsis,
                                  style: textTheme.bodySmall?.copyWith(
                                    fontSize: 12,
                                    color: isBlocked
                                        ? AppColors.coral
                                        : appColors.secondaryText,
                                    fontWeight: isBlocked
                                        ? FontWeight.w700
                                        : FontWeight.normal,
                                  ),
                                ),
                              ],
                            ),
                          ),
                        ),
                      );
                    })
                    .toList(growable: false),
              );
            },
          ),
        ],
      ),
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
