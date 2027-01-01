using System.Text.Json.Serialization;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;

namespace KidGuard.Shared.Models;

/// <summary>
/// Global configuration schema stored at Firestore document "config/global" and cached locally.
/// </summary>
[FirestoreData]
public sealed class GlobalConfig
{
    public static readonly IReadOnlyList<string> GamblingKeywordSetSource =
    [
        "taixiu", "tai-xiu", "xocdia", "xoc-dia", "nohu", "no-hu", "quayhu",
        "bancadoithuong", "bancah5", "bancaonline", "lode88", "lodeonline",
        "soicau", "soi-cau", "nhacai", "nha-cai", "cadobongda", "kubet",
        "go88", "sunwin", "hitclub", "789club", "rikvip", "b52club", "iwin68",
        "twin68", "fun88", "w88", "fb88", "m88", "188bet", "bk8", "jun88",
        "hi88", "new88", "f8bet", "shbet", "mb66", "qq88", "okvip", "ae888",
        "sv388", "dagathomo", "dagatructiep", "bet88", "8xbet", "1xbet",
        "sin88", "vn88", "sodo66", "mu88", "qh88", "tk88", "casino",
        "baccarat", "slotgame"
    ];

    public static readonly IReadOnlyList<string> DefaultBlockedDomainKeywords =
    [
        // Người lớn quốc tế & VN
        "xxx", "porn", "xvideos", "xnxx", "xhamster", "redtube", "youporn",
        "brazzers", "onlyfans", "hentai", "hanime", "nhentai", "rule34",
        "stripchat", "chaturbate", "bongacams", "spankbang", "eporner",
        "erome", "nsfw", "fapello",
        "sex", "javhd", "javhot", "javhay", "javsub", "javfull", "javfree",
        "javporn", "javmoi", "javvietsub", "javphim", "javbus", "javdb",
        "javgg", "missav", "jable", "supjav", "netflav", "njav", "thisav",
        "tktube",
        "vlxx", "heovl", "phimheo", "phim18", "clipnong", "clip18", "anhnong",
        "anh18", "gaigoi", "gaigu", "checkerviet", "lauxanh", "thiendia",
        "rphang", "buomtv", "buomxinh", "buomdem", "buom69", "buomhd",
        "cailon", "ditnhau", "chichnhau", "quaylen", "vungtrom", "truyen18",
        "damdang", "sieudam", "khieudam", "web18", "xemphim18",
        // Cờ bạc, tài xỉu, cá độ, nhà cái VN
        "taixiu", "tai-xiu", "xocdia", "xoc-dia", "nohu", "no-hu", "quayhu",
        "bancadoithuong", "bancah5", "bancaonline", "lode88", "lodeonline",
        "soicau", "soi-cau", "nhacai", "nha-cai", "cadobongda", "kubet",
        "go88", "sunwin", "hitclub", "789club", "rikvip", "b52club", "iwin68",
        "twin68", "fun88", "w88", "fb88", "m88", "188bet", "bk8", "jun88",
        "hi88", "new88", "f8bet", "shbet", "mb66", "qq88", "okvip", "ae888",
        "sv388", "dagathomo", "dagatructiep", "bet88", "8xbet", "1xbet",
        "sin88", "vn88", "sodo66", "mu88", "qh88", "tk88", "casino",
        "baccarat", "slotgame"
    ];

    public static readonly IReadOnlyList<string> DefaultBlockedTitleKeywords =
    [
        "phim sex", "phim người lớn", "phim nguoi lon", "phim 18+", "phim heo",
        "clip nóng", "clip nong", "jav hd", "jav vietsub", "không che 18",
        "khong che 18", "vlxx", "heovl", "xvideos", "xnxx", "pornhub",
        "gái gọi", "gai goi", "lầu xanh", "lau xanh", "sex không che",
        "sex vietsub", "truyện sex", "truyen sex", "phim xxx", "web sex",
        "tài xỉu", "tai xiu", "nổ hũ", "no hu", "xóc đĩa", "xoc dia",
        "cá độ bóng đá", "nhà cái uy tín", "đá gà trực tiếp", "lô đề online"
    ];

    public static readonly IReadOnlyList<string> DefaultWhitelistDomainKeywords =
    [
        "unisex", "essex", "sussex", "middlesex", "wessex", "sexton", "sextant",
        "java", "javascript", "javadoc", "javafx", "microsoft", "google",
        "github", "wikipedia", "youtube", "roblox", "edu.vn", "gov.vn",
        "baochinhphu", "vnexpress", "tuoitre", "thanhnien", "dantri",
        "vietnamnet", "spellchecker", "factchecker"
    ];

    public static readonly IReadOnlyList<string> DefaultWhitelistTitleKeywords =
    [
#if KIDGUARD_INTERNAL_ONLY
        "kidstudy",
#endif
        "olm.vn", "vio.edu.vn", "hocmai", "wikipedia", "khan academy",
        "google docs", "google classroom", "microsoft teams", "zoom"
    ];

    public static readonly IReadOnlyList<string> DefaultEducationalYoutubeKeywords =
    [
        "toán", "tiếng anh", "ngữ văn", "vật lý", "hóa học", "sinh học",
        "lịch sử", "địa lý", "bài giảng", "học tập", "luyện thi", "olm",
        "vioedu", "english", "math", "lesson", "tutorial", "lập trình", "scratch"
    ];

    public static readonly IReadOnlyList<string> DefaultAlwaysAllowedApps =
    [
#if KIDGUARD_INTERNAL_ONLY
        "kidstudy",
#endif
        "winword", "excel", "powerpnt", "onenote", "zoom", "teams",
        "code", "scratch", "mspaint", "calc", "notepad"
    ];

    public static readonly IReadOnlyList<string> DefaultExamAllowedDomains =
    [
        "olm.vn", "azota.vn", "ioe.vn", "violympic.vn",
        "meet.google.com", "classroom.google.com", "docs.google.com", "drive.google.com"
    ];

    [FirestoreProperty("maxContinuousMinutes")]
    [JsonPropertyName("maxContinuousMinutes")]
    public int MaxContinuousMinutes { get; set; } = 30;

    [FirestoreProperty("resetBreakMinutes")]
    [JsonPropertyName("resetBreakMinutes")]
    public int ResetBreakMinutes { get; set; } = 15;

    [FirestoreProperty("parentPinHash")]
    [JsonPropertyName("parentPinHash")]
    public string ParentPinHash { get; set; } = PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin);

    [FirestoreProperty("parentTotpSecret")]
    [JsonPropertyName("parentTotpSecret")]
    public string? ParentTotpSecret { get; set; }

    [FirestoreProperty("requireOneTimeCodeOnPc")]
    [JsonPropertyName("requireOneTimeCodeOnPc")]
    public bool RequireOneTimeCodeOnPc { get; set; }

    [FirestoreProperty("enforceSafeSearch")]
    [JsonPropertyName("enforceSafeSearch")]
    public bool EnforceSafeSearch { get; set; } = true;

    [FirestoreProperty("enforceYoutubeRestrictedMode")]
    [JsonPropertyName("enforceYoutubeRestrictedMode")]
    public bool EnforceYoutubeRestrictedMode { get; set; } = true;

    [FirestoreProperty("blockIncognito")]
    [JsonPropertyName("blockIncognito")]
    public bool BlockIncognito { get; set; } = true;

    [FirestoreProperty("blockVpn")]
    [JsonPropertyName("blockVpn")]
    public bool BlockVpn { get; set; } = true;

    [FirestoreProperty("blockVpnAndProxy")]
    [JsonPropertyName("blockVpnAndProxy")]
    public bool BlockVpnAndProxy { get; set; } = true;

    [FirestoreProperty("blockExtraBrowsers")]
    [JsonPropertyName("blockExtraBrowsers")]
    public bool BlockExtraBrowsers { get; set; } = true;

    [FirestoreProperty("blockUntrustedDownloadsExe")]
    [JsonPropertyName("blockUntrustedDownloadsExe")]
    public bool BlockUntrustedDownloadsExe { get; set; } = true;

    [FirestoreProperty("autoUpdatePc")]
    [JsonPropertyName("autoUpdatePc")]
    public bool AutoUpdatePc { get; set; } = true;

    [FirestoreProperty("eyeCareEnabled")]
    [JsonPropertyName("eyeCareEnabled")]
    public bool EyeCareEnabled { get; set; } = true;

    [FirestoreProperty("dailyQuotaEnabled")]
    [JsonPropertyName("dailyQuotaEnabled")]
    public bool DailyQuotaEnabled { get; set; } = true;

    [FirestoreProperty("weekdayDailyLimitMinutes")]
    [JsonPropertyName("weekdayDailyLimitMinutes")]
    public int WeekdayDailyLimitMinutes { get; set; } = 60;

    [FirestoreProperty("weekendDailyLimitMinutes")]
    [JsonPropertyName("weekendDailyLimitMinutes")]
    public int WeekendDailyLimitMinutes { get; set; } = 120;

    [FirestoreProperty("weekdayDailyQuotaMinutes")]
    [JsonPropertyName("weekdayDailyQuotaMinutes")]
    public int WeekdayDailyQuotaMinutes { get; set; } = 60;

    [FirestoreProperty("weekendDailyQuotaMinutes")]
    [JsonPropertyName("weekendDailyQuotaMinutes")]
    public int WeekendDailyQuotaMinutes { get; set; } = 120;

    [FirestoreProperty("monitoredGames")]
    [JsonPropertyName("monitoredGames")]
    public List<string> MonitoredGames { get; set; } = [];

    [FirestoreProperty("monitoredWebKeywords")]
    [JsonPropertyName("monitoredWebKeywords")]
    public List<string> MonitoredWebKeywords { get; set; } = [];

    [FirestoreProperty("customBlockedDomains")]
    [JsonPropertyName("customBlockedDomains")]
    public List<string> CustomBlockedDomains { get; set; } = [];

    [FirestoreProperty("blockedDomainKeywords")]
    [JsonPropertyName("blockedDomainKeywords")]
    public List<string> BlockedDomainKeywords { get; set; } = [];

    [FirestoreProperty("blockedTitleKeywords")]
    [JsonPropertyName("blockedTitleKeywords")]
    public List<string> BlockedTitleKeywords { get; set; } = [];

    [FirestoreProperty("whitelistDomainKeywords")]
    [JsonPropertyName("whitelistDomainKeywords")]
    public List<string> WhitelistDomainKeywords { get; set; } = [];

    [FirestoreProperty("whitelistTitleKeywords")]
    [JsonPropertyName("whitelistTitleKeywords")]
    public List<string> WhitelistTitleKeywords { get; set; } = [];

    [FirestoreProperty("educationalYoutubeKeywords")]
    [JsonPropertyName("educationalYoutubeKeywords")]
    public List<string> EducationalYoutubeKeywords { get; set; } = [];

    [FirestoreProperty("parentFcmTokens")]
    [JsonPropertyName("parentFcmTokens")]
    public List<string> ParentFcmTokens { get; set; } = [];

    [FirestoreProperty("blocklistSources")]
    [JsonPropertyName("blocklistSources")]
    public List<BlocklistSource> BlocklistSources { get; set; } = [];

    [FirestoreProperty("alwaysAllowedApps")]
    [JsonPropertyName("alwaysAllowedApps")]
    public List<string> AlwaysAllowedApps { get; set; } = [];

    [FirestoreProperty("blockedServices")]
    [JsonPropertyName("blockedServices")]
    public List<string> BlockedServices { get; set; } = [];

    [FirestoreProperty("examAllowedDomains")]
    [JsonPropertyName("examAllowedDomains")]
    public List<string> ExamAllowedDomains { get; set; } = [];

    [FirestoreProperty("experimentalAuditOnlyMode")]
    [JsonPropertyName("experimentalAuditOnlyMode")]
    public bool ExperimentalAuditOnlyMode { get; set; } = false;

    [FirestoreProperty("experimentalAgreementMode")]
    [JsonPropertyName("experimentalAgreementMode")]
    public bool ExperimentalAgreementMode { get; set; } = false;

    [FirestoreProperty("configRevision")]
    [JsonPropertyName("configRevision")]
    public long ConfigRevision { get; set; } = 0;

    /// <summary>
    /// Policy mode for YouTube: <c>allow</c>, <c>educational_only</c>, <c>block</c>. Null/empty preserves legacy behavior.
    /// </summary>
    [FirestoreProperty("youtubeMode")]
    [JsonPropertyName("youtubeMode")]
    public string? YoutubeMode { get; set; }

    /// <summary>
    /// Policy mode for Games: <c>allow</c>, <c>quota</c>, <c>block_list</c>. Null/empty preserves legacy behavior.
    /// </summary>
    [FirestoreProperty("gameMode")]
    [JsonPropertyName("gameMode")]
    public string? GameMode { get; set; }

    /// <summary>
    /// Policy mode for External AI: <c>allow</c>, <c>block_in_study</c>, <c>block_in_exam</c>, <c>block_listed</c>. Null/empty preserves legacy behavior.
    /// </summary>
    [FirestoreProperty("aiMode")]
    [JsonPropertyName("aiMode")]
    public string? AiMode { get; set; }

    /// <summary>
    /// High-level protection preset label: <c>basic</c>, <c>strict</c>, <c>custom</c>.
    /// </summary>
    [FirestoreProperty("protectionPreset")]
    [JsonPropertyName("protectionPreset")]
    public string? ProtectionPreset { get; set; }

    [FirestoreProperty("globalCurfewEnabled")]
    [JsonPropertyName("globalCurfewEnabled")]
    public bool GlobalCurfewEnabled { get; set; }

    [FirestoreProperty("globalCurfewStart")]
    [JsonPropertyName("globalCurfewStart")]
    public string? GlobalCurfewStart { get; set; }

    [FirestoreProperty("globalCurfewEnd")]
    [JsonPropertyName("globalCurfewEnd")]
    public string? GlobalCurfewEnd { get; set; }

    [FirestoreProperty("globalWeekendCurfewStart")]
    [JsonPropertyName("globalWeekendCurfewStart")]
    public string? GlobalWeekendCurfewStart { get; set; }

    [FirestoreProperty("globalWeekendCurfewEnd")]
    [JsonPropertyName("globalWeekendCurfewEnd")]
    public string? GlobalWeekendCurfewEnd { get; set; }

    [FirestoreProperty("globalCurfewAction")]
    [JsonPropertyName("globalCurfewAction")]
    public string? GlobalCurfewAction { get; set; }

    [FirestoreProperty("globalFocusSchedules")]
    [JsonPropertyName("globalFocusSchedules")]
    public List<FocusScheduleItem> GlobalFocusSchedules { get; set; } = [];

    /// <summary>
    /// Creates a new <see cref="GlobalConfig"/> populated with KidGuard default settings and blocklist feeds.
    /// </summary>
    public static GlobalConfig CreateDefault() => new()
    {
        MaxContinuousMinutes = 20,
        ResetBreakMinutes = 20,
        ParentPinHash = PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin),
        ParentTotpSecret = null,
        RequireOneTimeCodeOnPc = false,
        EnforceSafeSearch = true,
        EnforceYoutubeRestrictedMode = true,
        BlockIncognito = true,
        BlockVpn = true,
        BlockVpnAndProxy = true,
        BlockExtraBrowsers = true,
        BlockUntrustedDownloadsExe = true,
        AutoUpdatePc = true,
        EyeCareEnabled = true,
        DailyQuotaEnabled = true,
        WeekdayDailyLimitMinutes = 60,
        WeekendDailyLimitMinutes = 120,
        WeekdayDailyQuotaMinutes = 60,
        WeekendDailyQuotaMinutes = 120,
        MonitoredGames =
        [
            "RobloxPlayerBeta",
            "Bloxstrap",
            "Minecraft.Windows",
            "javaw",
            "TLauncher",
            "Lunar Client",
            "League of Legends",
            "VALORANT-Win64-Shipping",
            "GenshinImpact",
            "FortniteClient-Win64-Shipping",
            "Among Us",
            "Stumble Guys",
            "GeometryDash",
            "PlantsVsZombies",
            "HD-Player",
            "dnplayer",
            "Nox",
            "MuMuPlayer"
        ],
        MonitoredWebKeywords =
        [
            "YouTube",
            "Roblox",
            "Poki",
            "CrazyGames",
            "Y8",
            "Friv",
            "GameVui",
            "Game Vui",
            "Game24h",
            "Game 24h",
            "TroChoi",
            "Trò Chơi",
            "PlayHop",
            "Lagged",
            "KBH Games",
            "Now.gg",
            "itch.io",
            "Bloxd",
            "MineFun",
            "Krunker",
            "Slither.io",
            "Agar.io",
            "1v1.LOL",
            "Shell Shockers",
            "Smash Karts",
            "Subway Surfers",
            "Twitch"
        ],
        CustomBlockedDomains = [],
        BlockedDomainKeywords = [.. DefaultBlockedDomainKeywords],
        BlockedTitleKeywords = [.. DefaultBlockedTitleKeywords],
        WhitelistDomainKeywords = [.. DefaultWhitelistDomainKeywords],
        WhitelistTitleKeywords = [.. DefaultWhitelistTitleKeywords],
        EducationalYoutubeKeywords = [.. DefaultEducationalYoutubeKeywords],
        ParentFcmTokens = [],
        AlwaysAllowedApps = [.. DefaultAlwaysAllowedApps],
        BlockedServices = [],
        ExamAllowedDomains = [.. DefaultExamAllowedDomains],
        ExperimentalAuditOnlyMode = false,
        ExperimentalAgreementMode = false,
        BlocklistSources =
        [
            new BlocklistSource
            {
                Category = "porn",
                Url = "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts"
            },
            new BlocklistSource
            {
                Category = "porn",
                Url = "https://nsfw-small.oisd.nl/domainswild2"
            },
            new BlocklistSource
            {
                Category = "gambling",
                Url = "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling-only/hosts"
            },
            new BlocklistSource
            {
                Category = "gambling",
                Url = "https://raw.githubusercontent.com/bigdargon/hostsVN/master/extensions/gambling/hosts-VN"
            },
            new BlocklistSource
            {
                Category = "phishing",
                Url = "https://phishing.army/download/phishing_army_blocklist.txt"
            },
            new BlocklistSource
            {
                Category = "malware",
                Url = "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/wildcard/tif.medium-onlydomains.txt"
            }
        ]
    };

    /// <summary>
    /// Ensures all collection properties and <see cref="ParentPinHash"/> are initialized after deserialization.
    /// </summary>
    public void EnsureNonNullCollections()
    {
        MonitoredGames ??= [];
        MonitoredWebKeywords ??= [];
        CustomBlockedDomains ??= [];
        BlockedDomainKeywords ??= [];
        BlockedTitleKeywords ??= [];
        WhitelistDomainKeywords ??= [];
        WhitelistTitleKeywords ??= [];
        EducationalYoutubeKeywords ??= [];
        ParentFcmTokens ??= [];
        BlocklistSources ??= [];
        AlwaysAllowedApps ??= [];
        BlockedServices ??= [];
        ExamAllowedDomains ??= [];
        GlobalFocusSchedules ??= [];

        if (string.IsNullOrWhiteSpace(ParentPinHash))
        {
            ParentPinHash = PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin);
        }
    }

    /// <summary>
    /// Returns a shallow-cloned copy of this configuration with <see cref="ParentTotpSecret"/> cleared,
    /// suitable for sending to <c>KidGuard.Tray</c> over the Named Pipe or persisting to plaintext cache.
    /// </summary>
    public GlobalConfig CloneWithoutSecrets()
    {
        EnsureNonNullCollections();
        return new GlobalConfig
        {
            MaxContinuousMinutes = MaxContinuousMinutes,
            ResetBreakMinutes = ResetBreakMinutes,
            ParentPinHash = ParentPinHash,
            ParentTotpSecret = null,
            RequireOneTimeCodeOnPc = RequireOneTimeCodeOnPc,
            EnforceSafeSearch = EnforceSafeSearch,
            EnforceYoutubeRestrictedMode = EnforceYoutubeRestrictedMode,
            BlockIncognito = BlockIncognito,
            BlockVpn = BlockVpn,
            BlockVpnAndProxy = BlockVpnAndProxy,
            BlockExtraBrowsers = BlockExtraBrowsers,
            BlockUntrustedDownloadsExe = BlockUntrustedDownloadsExe,
            AutoUpdatePc = AutoUpdatePc,
            EyeCareEnabled = EyeCareEnabled,
            DailyQuotaEnabled = DailyQuotaEnabled,
            WeekdayDailyLimitMinutes = WeekdayDailyLimitMinutes,
            WeekendDailyLimitMinutes = WeekendDailyLimitMinutes,
            WeekdayDailyQuotaMinutes = WeekdayDailyQuotaMinutes,
            WeekendDailyQuotaMinutes = WeekendDailyQuotaMinutes,
            MonitoredGames = [.. MonitoredGames],
            MonitoredWebKeywords = [.. MonitoredWebKeywords],
            CustomBlockedDomains = [.. CustomBlockedDomains],
            BlockedDomainKeywords = [.. BlockedDomainKeywords],
            BlockedTitleKeywords = [.. BlockedTitleKeywords],
            WhitelistDomainKeywords = [.. WhitelistDomainKeywords],
            WhitelistTitleKeywords = [.. WhitelistTitleKeywords],
            EducationalYoutubeKeywords = [.. EducationalYoutubeKeywords],
            ParentFcmTokens = [.. ParentFcmTokens],
            AlwaysAllowedApps = [.. AlwaysAllowedApps],
            BlockedServices = [.. BlockedServices],
            ExamAllowedDomains = [.. ExamAllowedDomains],
            ExperimentalAuditOnlyMode = ExperimentalAuditOnlyMode,
            ExperimentalAgreementMode = ExperimentalAgreementMode,
            ConfigRevision = ConfigRevision,
            YoutubeMode = YoutubeMode,
            GameMode = GameMode,
            AiMode = AiMode,
            ProtectionPreset = ProtectionPreset,
            GlobalCurfewEnabled = GlobalCurfewEnabled,
            GlobalCurfewStart = GlobalCurfewStart,
            GlobalCurfewEnd = GlobalCurfewEnd,
            GlobalWeekendCurfewStart = GlobalWeekendCurfewStart,
            GlobalWeekendCurfewEnd = GlobalWeekendCurfewEnd,
            GlobalCurfewAction = GlobalCurfewAction,
            GlobalFocusSchedules = (GlobalFocusSchedules ?? [])
                .Select(s => new FocusScheduleItem
                {
                    Id = s.Id,
                    Name = s.Name,
                    DaysOfWeek = [.. (s.DaysOfWeek ?? [])],
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    Enabled = s.Enabled
                })
                .ToList(),
            BlocklistSources = BlocklistSources
                .Select(s => new BlocklistSource { Category = s.Category, Url = s.Url })
                .ToList()
        };
    }
}
