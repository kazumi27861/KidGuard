import 'package:cloud_firestore/cloud_firestore.dart';

/// Represents global KidGuard rules stored at Firestore "config/global".
class GlobalConfig {
  const GlobalConfig({
    required this.maxContinuousMinutes,
    required this.resetBreakMinutes,
    required this.parentPinHash,
    required this.enforceSafeSearch,
    required this.monitoredGames,
    required this.monitoredWebKeywords,
    required this.customBlockedDomains,
    required this.blockedDomainKeywords,
    required this.blockedTitleKeywords,
    required this.whitelistDomainKeywords,
    required this.parentFcmTokens,
    this.whitelistTitleKeywords = defaultWhitelistTitleKeywords,
    this.educationalYoutubeKeywords = defaultEducationalYoutubeKeywords,
    this.enforceYoutubeRestrictedMode = true,
    this.blockIncognito = true,
    this.blockVpn = true,
    this.blockVpnAndProxy = true,
    this.blockExtraBrowsers = true,
    this.blockUntrustedDownloadsExe = true,
    this.eyeCareEnabled = true,
    this.autoUpdatePc = true,
    this.dailyQuotaEnabled = true,
    this.weekdayDailyLimitMinutes = 60,
    this.weekendDailyLimitMinutes = 120,
    this.weekdayDailyQuotaMinutes = 60,
    this.weekendDailyQuotaMinutes = 120,
    this.parentTotpSecret,
    this.requireOneTimeCodeOnPc = false,
    this.alwaysAllowedApps = defaultAlwaysAllowedApps,
    this.blockedServices = const <String>[],
    this.examAllowedDomains = defaultExamAllowedDomains,
    this.experimentalAuditOnlyMode = false,
    this.experimentalAgreementMode = false,
    this.configRevision = 0,
    this.youtubeMode,
    this.gameMode,
    this.aiMode,
    this.protectionPreset,
    this.globalCurfewEnabled = false,
    this.globalCurfewStart,
    this.globalCurfewEnd,
    this.globalWeekendCurfewStart,
    this.globalWeekendCurfewEnd,
    this.globalCurfewAction,
  });

  static const List<String> defaultAlwaysAllowedApps = <String>[
    'winword',
    'excel',
    'powerpnt',
    'onenote',
    'zoom',
    'teams',
    'code',
    'scratch',
    'mspaint',
    'calc',
    'notepad',
  ];

  static const List<String> defaultExamAllowedDomains = <String>[
    'olm.vn',
    'azota.vn',
    'ioe.vn',
    'violympic.vn',
    'meet.google.com',
    'classroom.google.com',
    'docs.google.com',
    'drive.google.com',
  ];

  /// Ordered catalog of the 7 1-tap quick-block services matching PC Agent's `ServiceBlockCatalog`.
  static const List<({String id, String label, String subtitle})>
      quickBlockServices = <({String id, String label, String subtitle})>[
    (id: 'tiktok', label: 'TikTok', subtitle: 'Video ngắn'),
    (id: 'roblox', label: 'Roblox', subtitle: 'Game trực tuyến'),
    (id: 'discord', label: 'Discord', subtitle: 'Chat & Voice'),
    (id: 'steam', label: 'Steam', subtitle: 'Kho game PC'),
    (id: 'twitch', label: 'Twitch', subtitle: 'Livestream game'),
    (id: 'facebook', label: 'Facebook', subtitle: 'Mạng xã hội'),
    (id: 'ai_chat', label: 'AI / ChatGPT', subtitle: 'ChatGPT, Claude...'),
  ];

  static const List<String> defaultBlockedDomainKeywords = <String>[
    // Người lớn quốc tế & VN
    'xxx', 'porn', 'xvideos', 'xnxx', 'xhamster', 'redtube', 'youporn',
    'brazzers', 'onlyfans', 'hentai', 'hanime', 'nhentai', 'rule34',
    'stripchat', 'chaturbate', 'bongacams', 'spankbang', 'eporner',
    'erome', 'nsfw', 'fapello',
    'sex', 'javhd', 'javhot', 'javhay', 'javsub', 'javfull', 'javfree',
    'javporn', 'javmoi', 'javvietsub', 'javphim', 'javbus', 'javdb',
    'javgg', 'missav', 'jable', 'supjav', 'netflav', 'njav', 'thisav',
    'tktube',
    'vlxx', 'heovl', 'phimheo', 'phim18', 'clipnong', 'clip18', 'anhnong',
    'anh18', 'gaigoi', 'gaigu', 'checkerviet', 'lauxanh', 'thiendia',
    'rphang', 'buomtv', 'buomxinh', 'buomdem', 'buom69', 'buomhd',
    'cailon', 'ditnhau', 'chichnhau', 'quaylen', 'vungtrom', 'truyen18',
    'damdang', 'sieudam', 'khieudam', 'web18', 'xemphim18',
    // Cờ bạc, tài xỉu, cá độ, nhà cái VN
    'taixiu', 'tai-xiu', 'xocdia', 'xoc-dia', 'nohu', 'no-hu', 'quayhu',
    'bancadoithuong', 'bancah5', 'bancaonline', 'lode88', 'lodeonline',
    'soicau', 'soi-cau', 'nhacai', 'nha-cai', 'cadobongda', 'kubet',
    'go88', 'sunwin', 'hitclub', '789club', 'rikvip', 'b52club', 'iwin68',
    'twin68', 'fun88', 'w88', 'fb88', 'm88', '188bet', 'bk8', 'jun88',
    'hi88', 'new88', 'f8bet', 'shbet', 'mb66', 'qq88', 'okvip', 'ae888',
    'sv388', 'dagathomo', 'dagatructiep', 'bet88', '8xbet', '1xbet',
    'sin88', 'vn88', 'sodo66', 'mu88', 'qh88', 'tk88', 'casino',
    'baccarat', 'slotgame',
  ];

  static const List<String> defaultBlockedTitleKeywords = <String>[
    'phim sex',
    'phim người lớn',
    'phim nguoi lon',
    'phim 18+',
    'phim heo',
    'clip nóng',
    'clip nong',
    'jav hd',
    'jav vietsub',
    'không che 18',
    'khong che 18',
    'vlxx',
    'heovl',
    'xvideos',
    'xnxx',
    'pornhub',
    'gái gọi',
    'gai goi',
    'lầu xanh',
    'lau xanh',
    'sex không che',
    'sex vietsub',
    'truyện sex',
    'truyen sex',
    'phim xxx',
    'web sex',
    'tài xỉu',
    'tai xiu',
    'nổ hũ',
    'no hu',
    'xóc đĩa',
    'xoc dia',
    'cá độ bóng đá',
    'nhà cái uy tín',
    'đá gà trực tiếp',
    'lô đề online',
  ];

  static const List<String> defaultWhitelistDomainKeywords = <String>[
    'unisex',
    'essex',
    'sussex',
    'middlesex',
    'wessex',
    'sexton',
    'sextant',
    'java',
    'javascript',
    'javadoc',
    'javafx',
    'microsoft',
    'google',
    'github',
    'wikipedia',
    'youtube',
    'roblox',
    'edu.vn',
    'gov.vn',
    'baochinhphu',
    'vnexpress',
    'tuoitre',
    'thanhnien',
    'dantri',
    'vietnamnet',
    'spellchecker',
    'factchecker',
  ];

  static const List<String> defaultWhitelistTitleKeywords = <String>[
    'olm.vn',
    'vio.edu.vn',
    'hocmai',
    'wikipedia',
    'khan academy',
    'google docs',
    'google classroom',
    'microsoft teams',
    'zoom',
  ];

  static const List<String> defaultEducationalYoutubeKeywords = <String>[
    'toán',
    'tiếng anh',
    'ngữ văn',
    'vật lý',
    'hóa học',
    'sinh học',
    'lịch sử',
    'địa lý',
    'bài giảng',
    'học tập',
    'luyện thi',
    'olm',
    'vioedu',
    'english',
    'math',
    'lesson',
    'tutorial',
    'lập trình',
    'scratch',
  ];

  final int maxContinuousMinutes;
  final int resetBreakMinutes;
  final String parentPinHash;
  final bool enforceSafeSearch;
  final List<String> monitoredGames;
  final List<String> monitoredWebKeywords;
  final List<String> customBlockedDomains;
  final List<String> blockedDomainKeywords;
  final List<String> blockedTitleKeywords;
  final List<String> whitelistDomainKeywords;
  final List<String> whitelistTitleKeywords;
  final List<String> educationalYoutubeKeywords;
  final List<String> parentFcmTokens;
  final bool enforceYoutubeRestrictedMode;
  final bool blockIncognito;
  final bool blockVpn;
  final bool blockVpnAndProxy;
  final bool blockExtraBrowsers;
  final bool blockUntrustedDownloadsExe;
  final bool eyeCareEnabled;
  final bool autoUpdatePc;
  final bool dailyQuotaEnabled;
  final int weekdayDailyLimitMinutes;
  final int weekendDailyLimitMinutes;
  final int weekdayDailyQuotaMinutes;
  final int weekendDailyQuotaMinutes;
  final String? parentTotpSecret;
  final bool requireOneTimeCodeOnPc;
  final List<String> alwaysAllowedApps;
  final List<String> blockedServices;
  final List<String> examAllowedDomains;
  final bool experimentalAuditOnlyMode;
  final bool experimentalAgreementMode;
  final int configRevision;
  final String? youtubeMode; // allow | educational_only | block
  final String? gameMode; // allow | quota | block_list
  final String? aiMode; // allow | block_in_study | block_in_exam | block_listed
  final String? protectionPreset; // basic | strict | custom
  final bool globalCurfewEnabled;
  final String? globalCurfewStart;
  final String? globalCurfewEnd;
  final String? globalWeekendCurfewStart;
  final String? globalWeekendCurfewEnd;
  final String? globalCurfewAction;

  String get effectiveYoutubeMode {
    final m = youtubeMode?.trim().toLowerCase() ?? '';
    if (m == 'allow' || m == 'educational_only' || m == 'block') return m;
    if (blockedServices.contains('youtube')) return 'block';
    return 'allow';
  }

  String get effectiveGameMode {
    final m = gameMode?.trim().toLowerCase() ?? '';
    if (m == 'allow' || m == 'quota' || m == 'block_list') return m;
    if (blockedServices.contains('roblox') && blockedServices.contains('steam')) {
      return 'block_list';
    }
    return 'quota';
  }

  String get effectiveAiMode {
    final m = aiMode?.trim().toLowerCase() ?? '';
    if (m == 'allow' ||
        m == 'block_in_study' ||
        m == 'block_in_exam' ||
        m == 'block_listed') {
      return m;
    }
    if (blockedServices.contains('ai_chat')) return 'block_listed';
    return 'allow';
  }

  String get effectiveProtectionPreset {
    final p = protectionPreset?.trim().toLowerCase() ?? '';
    if (p == 'basic' || p == 'strict' || p == 'custom') return p;
    return 'custom';
  }

  factory GlobalConfig.defaults() {
    return const GlobalConfig(
      maxContinuousMinutes: 20,
      resetBreakMinutes: 20,
      parentPinHash: '',
      enforceSafeSearch: true,
      monitoredGames: <String>[],
      monitoredWebKeywords: <String>[],
      customBlockedDomains: <String>[],
      blockedDomainKeywords: defaultBlockedDomainKeywords,
      blockedTitleKeywords: defaultBlockedTitleKeywords,
      whitelistDomainKeywords: defaultWhitelistDomainKeywords,
      whitelistTitleKeywords: defaultWhitelistTitleKeywords,
      educationalYoutubeKeywords: defaultEducationalYoutubeKeywords,
      parentFcmTokens: <String>[],
      enforceYoutubeRestrictedMode: true,
      blockIncognito: true,
      blockVpn: true,
      blockVpnAndProxy: true,
      blockExtraBrowsers: true,
      blockUntrustedDownloadsExe: true,
      eyeCareEnabled: true,
      autoUpdatePc: true,
      dailyQuotaEnabled: true,
      weekdayDailyLimitMinutes: 60,
      weekendDailyLimitMinutes: 120,
      weekdayDailyQuotaMinutes: 60,
      weekendDailyQuotaMinutes: 120,
      parentTotpSecret: null,
      requireOneTimeCodeOnPc: false,
      alwaysAllowedApps: defaultAlwaysAllowedApps,
      blockedServices: <String>[],
      examAllowedDomains: defaultExamAllowedDomains,
      experimentalAuditOnlyMode: false,
      experimentalAgreementMode: false,
    );
  }

  factory GlobalConfig.fromFirestore(
    DocumentSnapshot<Map<String, dynamic>> doc,
  ) {
    final data = doc.data();
    if (data == null) {
      return GlobalConfig.defaults();
    }
    return GlobalConfig.fromMap(data);
  }

  factory GlobalConfig.fromMap(Map<String, dynamic> data) {
    return GlobalConfig(
      maxContinuousMinutes: _readInt(data['maxContinuousMinutes'], fallback: 30),
      resetBreakMinutes: _readInt(data['resetBreakMinutes'], fallback: 15),
      parentPinHash: data['parentPinHash'] is String
          ? data['parentPinHash'] as String
          : '',
      enforceSafeSearch: data['enforceSafeSearch'] is bool
          ? data['enforceSafeSearch'] as bool
          : true,
      monitoredGames: _readStringList(data['monitoredGames']),
      monitoredWebKeywords: _readStringList(data['monitoredWebKeywords']),
      customBlockedDomains: _readStringList(data['customBlockedDomains']),
      blockedDomainKeywords: _readStringListOrDefault(
        data['blockedDomainKeywords'],
        defaultBlockedDomainKeywords,
      ),
      blockedTitleKeywords: _readStringListOrDefault(
        data['blockedTitleKeywords'],
        defaultBlockedTitleKeywords,
      ),
      whitelistDomainKeywords: _readStringListOrDefault(
        data['whitelistDomainKeywords'],
        defaultWhitelistDomainKeywords,
      ),
      whitelistTitleKeywords: _readStringListOrDefault(
        data['whitelistTitleKeywords'],
        defaultWhitelistTitleKeywords,
      ),
      educationalYoutubeKeywords: _readStringListOrDefault(
        data['educationalYoutubeKeywords'],
        defaultEducationalYoutubeKeywords,
      ),
      parentFcmTokens: _readStringList(data['parentFcmTokens']),
      enforceYoutubeRestrictedMode:
          data['enforceYoutubeRestrictedMode'] is bool
              ? data['enforceYoutubeRestrictedMode'] as bool
              : true,
      blockIncognito: data['blockIncognito'] is bool
          ? data['blockIncognito'] as bool
          : true,
      blockVpn: data['blockVpn'] is bool
          ? data['blockVpn'] as bool
          : (data['blockVpnAndProxy'] is bool
                ? data['blockVpnAndProxy'] as bool
                : true),
      blockVpnAndProxy: data['blockVpnAndProxy'] is bool
          ? data['blockVpnAndProxy'] as bool
          : (data['blockVpn'] is bool ? data['blockVpn'] as bool : true),
      blockExtraBrowsers: data['blockExtraBrowsers'] is bool
          ? data['blockExtraBrowsers'] as bool
          : true,
      blockUntrustedDownloadsExe: data['blockUntrustedDownloadsExe'] is bool
          ? data['blockUntrustedDownloadsExe'] as bool
          : true,
      eyeCareEnabled: data['eyeCareEnabled'] is bool
          ? data['eyeCareEnabled'] as bool
          : true,
      autoUpdatePc: data['autoUpdatePc'] is bool
          ? data['autoUpdatePc'] as bool
          : true,
      dailyQuotaEnabled: data['dailyQuotaEnabled'] is bool
          ? data['dailyQuotaEnabled'] as bool
          : true,
      weekdayDailyLimitMinutes: _readInt(
        data['weekdayDailyQuotaMinutes'] ?? data['weekdayDailyLimitMinutes'],
        fallback: 60,
      ),
      weekendDailyLimitMinutes: _readInt(
        data['weekendDailyQuotaMinutes'] ?? data['weekendDailyLimitMinutes'],
        fallback: 120,
      ),
      weekdayDailyQuotaMinutes: _readInt(
        data['weekdayDailyQuotaMinutes'] ?? data['weekdayDailyLimitMinutes'],
        fallback: 60,
      ),
      weekendDailyQuotaMinutes: _readInt(
        data['weekendDailyQuotaMinutes'] ?? data['weekendDailyLimitMinutes'],
        fallback: 120,
      ),
      parentTotpSecret: _readNullableString(data['parentTotpSecret']),
      requireOneTimeCodeOnPc: data['requireOneTimeCodeOnPc'] is bool
          ? data['requireOneTimeCodeOnPc'] as bool
          : false,
      alwaysAllowedApps: _readStringListOrDefault(
        data['alwaysAllowedApps'],
        defaultAlwaysAllowedApps,
      ),
      blockedServices: _readStringList(data['blockedServices']),
      examAllowedDomains: _readStringListOrDefault(
        data['examAllowedDomains'],
        defaultExamAllowedDomains,
      ),
      experimentalAuditOnlyMode: data['experimentalAuditOnlyMode'] is bool
          ? data['experimentalAuditOnlyMode'] as bool
          : false,
      experimentalAgreementMode: data['experimentalAgreementMode'] is bool
          ? data['experimentalAgreementMode'] as bool
          : false,
      configRevision: data['configRevision'] is num
          ? (data['configRevision'] as num).toInt().clamp(0, 999999999)
          : 0,
      youtubeMode: _readNullableString(data['youtubeMode']),
      gameMode: _readNullableString(data['gameMode']),
      aiMode: _readNullableString(data['aiMode']),
      protectionPreset: _readNullableString(data['protectionPreset']),
      globalCurfewEnabled: data['globalCurfewEnabled'] == true,
      globalCurfewStart: _readNullableString(data['globalCurfewStart']),
      globalCurfewEnd: _readNullableString(data['globalCurfewEnd']),
      globalWeekendCurfewStart: _readNullableString(
        data['globalWeekendCurfewStart'],
      ),
      globalWeekendCurfewEnd: _readNullableString(
        data['globalWeekendCurfewEnd'],
      ),
      globalCurfewAction: _readNullableString(data['globalCurfewAction']),
    );
  }

  Map<String, dynamic> toFirestore() {
    final trimmedTotp = parentTotpSecret?.trim();
    return <String, dynamic>{
      'maxContinuousMinutes': maxContinuousMinutes,
      'resetBreakMinutes': resetBreakMinutes,
      'parentPinHash': parentPinHash,
      'enforceSafeSearch': enforceSafeSearch,
      'enforceYoutubeRestrictedMode': enforceYoutubeRestrictedMode,
      'monitoredGames': monitoredGames,
      'monitoredWebKeywords': monitoredWebKeywords,
      'customBlockedDomains': customBlockedDomains,
      'blockedDomainKeywords': blockedDomainKeywords,
      'blockedTitleKeywords': blockedTitleKeywords,
      'whitelistDomainKeywords': whitelistDomainKeywords,
      'whitelistTitleKeywords': whitelistTitleKeywords,
      'educationalYoutubeKeywords': educationalYoutubeKeywords,
      'parentFcmTokens': parentFcmTokens,
      'blockIncognito': blockIncognito,
      'blockVpn': blockVpnAndProxy,
      'blockVpnAndProxy': blockVpnAndProxy,
      'blockExtraBrowsers': blockExtraBrowsers,
      'blockUntrustedDownloadsExe': blockUntrustedDownloadsExe,
      'eyeCareEnabled': eyeCareEnabled,
      'autoUpdatePc': autoUpdatePc,
      'dailyQuotaEnabled': dailyQuotaEnabled,
      'weekdayDailyLimitMinutes': weekdayDailyQuotaMinutes,
      'weekendDailyLimitMinutes': weekendDailyQuotaMinutes,
      'weekdayDailyQuotaMinutes': weekdayDailyQuotaMinutes,
      'weekendDailyQuotaMinutes': weekendDailyQuotaMinutes,
      if (trimmedTotp != null && trimmedTotp.isNotEmpty)
        'parentTotpSecret': trimmedTotp,
      'requireOneTimeCodeOnPc': requireOneTimeCodeOnPc,
      'alwaysAllowedApps': alwaysAllowedApps,
      'blockedServices': blockedServices,
      'examAllowedDomains': examAllowedDomains,
      'experimentalAuditOnlyMode': experimentalAuditOnlyMode,
      'experimentalAgreementMode': experimentalAgreementMode,
      'configRevision': configRevision,
      if (youtubeMode != null && youtubeMode!.isNotEmpty)
        'youtubeMode': youtubeMode,
      if (gameMode != null && gameMode!.isNotEmpty) 'gameMode': gameMode,
      if (aiMode != null && aiMode!.isNotEmpty) 'aiMode': aiMode,
      if (protectionPreset != null && protectionPreset!.isNotEmpty)
        'protectionPreset': protectionPreset,
      'globalCurfewEnabled': globalCurfewEnabled,
      if (globalCurfewStart != null) 'globalCurfewStart': globalCurfewStart,
      if (globalCurfewEnd != null) 'globalCurfewEnd': globalCurfewEnd,
      if (globalWeekendCurfewStart != null)
        'globalWeekendCurfewStart': globalWeekendCurfewStart,
      if (globalWeekendCurfewEnd != null)
        'globalWeekendCurfewEnd': globalWeekendCurfewEnd,
      if (globalCurfewAction != null) 'globalCurfewAction': globalCurfewAction,
    };
  }

  /// Serializes shareable configuration settings/lists, strictly excluding
  /// `parentTotpSecret`, `parentPinHash`, and `parentFcmTokens`.
  Map<String, dynamic> toBackupJson() {
    return <String, dynamic>{
      'maxContinuousMinutes': maxContinuousMinutes,
      'resetBreakMinutes': resetBreakMinutes,
      'enforceSafeSearch': enforceSafeSearch,
      'enforceYoutubeRestrictedMode': enforceYoutubeRestrictedMode,
      'monitoredGames': monitoredGames,
      'monitoredWebKeywords': monitoredWebKeywords,
      'customBlockedDomains': customBlockedDomains,
      'blockedDomainKeywords': blockedDomainKeywords,
      'blockedTitleKeywords': blockedTitleKeywords,
      'whitelistDomainKeywords': whitelistDomainKeywords,
      'whitelistTitleKeywords': whitelistTitleKeywords,
      'educationalYoutubeKeywords': educationalYoutubeKeywords,
      'alwaysAllowedApps': alwaysAllowedApps,
      'blockedServices': blockedServices,
      'examAllowedDomains': examAllowedDomains,
      'experimentalAuditOnlyMode': experimentalAuditOnlyMode,
      'experimentalAgreementMode': experimentalAgreementMode,
      if (youtubeMode != null && youtubeMode!.isNotEmpty)
        'youtubeMode': youtubeMode,
      if (gameMode != null && gameMode!.isNotEmpty) 'gameMode': gameMode,
      if (aiMode != null && aiMode!.isNotEmpty) 'aiMode': aiMode,
      if (protectionPreset != null && protectionPreset!.isNotEmpty)
        'protectionPreset': protectionPreset,
      'globalCurfewEnabled': globalCurfewEnabled,
      if (globalCurfewStart != null) 'globalCurfewStart': globalCurfewStart,
      if (globalCurfewEnd != null) 'globalCurfewEnd': globalCurfewEnd,
      if (globalWeekendCurfewStart != null)
        'globalWeekendCurfewStart': globalWeekendCurfewStart,
      if (globalWeekendCurfewEnd != null)
        'globalWeekendCurfewEnd': globalWeekendCurfewEnd,
      if (globalCurfewAction != null) 'globalCurfewAction': globalCurfewAction,
      'blockIncognito': blockIncognito,
      'blockVpn': blockVpnAndProxy,
      'blockVpnAndProxy': blockVpnAndProxy,
      'blockExtraBrowsers': blockExtraBrowsers,
      'blockUntrustedDownloadsExe': blockUntrustedDownloadsExe,
      'eyeCareEnabled': eyeCareEnabled,
      'autoUpdatePc': autoUpdatePc,
      'dailyQuotaEnabled': dailyQuotaEnabled,
      'weekdayDailyLimitMinutes': weekdayDailyLimitMinutes,
      'weekendDailyLimitMinutes': weekendDailyLimitMinutes,
      'weekdayDailyQuotaMinutes': weekdayDailyQuotaMinutes,
      'weekendDailyQuotaMinutes': weekendDailyQuotaMinutes,
    };
  }

  /// Sanitizes an imported backup `globalConfig` map.
  /// Preserves all v3.1.0 shareable settings (`alwaysAllowedApps`, `enforceSafeSearch`,
  /// `blockedServices`, `examAllowedDomains`, etc.) and STRICTLY EXCLUDES sensitive secrets
  /// (`parentTotpSecret`, `parentPinHash`, `parentFcmTokens`) so imports never overwrite them.
  static Map<String, dynamic> parseBackupJson(Map<dynamic, dynamic> raw) {
    final payload = <String, dynamic>{};

    const boolKeys = <String>[
      'enforceSafeSearch',
      'enforceYoutubeRestrictedMode',
      'blockIncognito',
      'blockVpn',
      'blockVpnAndProxy',
      'blockExtraBrowsers',
      'blockUntrustedDownloadsExe',
      'eyeCareEnabled',
      'autoUpdatePc',
      'dailyQuotaEnabled',
      'experimentalAuditOnlyMode',
      'experimentalAgreementMode',
    ];
    for (final key in boolKeys) {
      final val = raw[key];
      if (val is bool) {
        payload[key] = val;
      }
    }
    if (payload.containsKey('blockVpnAndProxy')) {
      payload['blockVpn'] = payload['blockVpnAndProxy'];
    } else if (payload.containsKey('blockVpn')) {
      payload['blockVpnAndProxy'] = payload['blockVpn'];
    }

    const intKeys = <String>[
      'maxContinuousMinutes',
      'resetBreakMinutes',
      'weekdayDailyLimitMinutes',
      'weekendDailyLimitMinutes',
      'weekdayDailyQuotaMinutes',
      'weekendDailyQuotaMinutes',
    ];
    for (final key in intKeys) {
      final val = raw[key];
      if (val is num && val.toInt() > 0) {
        payload[key] = val.toInt();
      }
    }
    final weekday =
        payload['weekdayDailyQuotaMinutes'] ??
        payload['weekdayDailyLimitMinutes'];
    if (weekday is int) {
      payload['weekdayDailyLimitMinutes'] = weekday;
      payload['weekdayDailyQuotaMinutes'] = weekday;
    }
    final weekend =
        payload['weekendDailyQuotaMinutes'] ??
        payload['weekendDailyLimitMinutes'];
    if (weekend is int) {
      payload['weekendDailyLimitMinutes'] = weekend;
      payload['weekendDailyQuotaMinutes'] = weekend;
    }

    const listKeys = <String>[
      'monitoredGames',
      'monitoredWebKeywords',
      'customBlockedDomains',
      'blockedDomainKeywords',
      'blockedTitleKeywords',
      'whitelistDomainKeywords',
      'whitelistTitleKeywords',
      'educationalYoutubeKeywords',
      'alwaysAllowedApps',
      'blockedServices',
      'examAllowedDomains',
    ];
    for (final key in listKeys) {
      final val = raw[key];
      if (val is List) {
        payload[key] = val
            .whereType<String>()
            .map((e) => e.trim())
            .where((e) => e.isNotEmpty)
            .toList(growable: false);
      }
    }

    // Strictly exclude secrets/tokens so restore never overwrites them.
    payload.remove('parentTotpSecret');
    payload.remove('parentFcmTokens');
    payload.remove('parentPinHash');
    return payload;
  }

  static String? _readNullableString(Object? value) {
    if (value is String && value.trim().isNotEmpty) {
      return value.trim();
    }
    return null;
  }

  static int _readInt(Object? value, {required int fallback}) {
    if (value is int && value > 0) {
      return value;
    }
    if (value is num && value.toInt() > 0) {
      return value.toInt();
    }
    return fallback;
  }

  static List<String> _readStringList(Object? value) {
    if (value is! List) {
      return const <String>[];
    }
    return value
        .whereType<String>()
        .map((e) => e.trim())
        .where((e) => e.isNotEmpty)
        .toList(growable: false);
  }

  static List<String> _readStringListOrDefault(
    Object? value,
    List<String> fallback,
  ) {
    if (value is! List) {
      return fallback;
    }
    return value
        .whereType<String>()
        .map((e) => e.trim())
        .where((e) => e.isNotEmpty)
        .toList(growable: false);
  }
}
