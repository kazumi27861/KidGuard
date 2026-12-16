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
  });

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

  factory GlobalConfig.defaults() {
    return const GlobalConfig(
      maxContinuousMinutes: 30,
      resetBreakMinutes: 15,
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
    );
  }

  Map<String, dynamic> toFirestore() {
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
    };
  }

  /// Serializes shareable configuration settings/lists, excluding FCM tokens and PIN hash.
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
