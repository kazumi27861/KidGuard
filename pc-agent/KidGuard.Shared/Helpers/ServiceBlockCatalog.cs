namespace KidGuard.Shared.Helpers;

/// <summary>
/// Built-in 1-tap Service Block Catalog mapping the 7 supported service IDs to their domain trees.
/// </summary>
public static class ServiceBlockCatalog
{
    public const string ServiceTikTok = "tiktok";
    public const string ServiceRoblox = "roblox";
    public const string ServiceDiscord = "discord";
    public const string ServiceSteam = "steam";
    public const string ServiceTwitch = "twitch";
    public const string ServiceFacebook = "facebook";
    public const string ServiceAiChat = "ai_chat";

    public static readonly IReadOnlyList<string> AllServiceIds =
    [
        ServiceTikTok,
        ServiceRoblox,
        ServiceDiscord,
        ServiceSteam,
        ServiceTwitch,
        ServiceFacebook,
        ServiceAiChat
    ];

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Services =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [ServiceTikTok] =
            [
                "tiktok.com",
                "tiktokcdn.com",
                "tiktokv.com",
                "musical.ly",
                "byteoversea.com",
                "ibytedtos.com",
                "muscdn.com"
            ],
            [ServiceRoblox] =
            [
                "roblox.com",
                "rbxcdn.com",
                "rbxtrk.com",
                "rbxinfra.net",
                "roblox.qq.com"
            ],
            [ServiceDiscord] =
            [
                "discord.com",
                "discord.gg",
                "discordapp.com",
                "discordapp.net",
                "discord.media",
                "discordcdn.com"
            ],
            [ServiceSteam] =
            [
                "steampowered.com",
                "steamcommunity.com",
                "steamstatic.com",
                "steamcontent.com",
                "steamgames.com"
            ],
            [ServiceTwitch] =
            [
                "twitch.tv",
                "ttvnw.net",
                "jtvnw.net",
                "twitchcdn.net"
            ],
            [ServiceFacebook] =
            [
                "facebook.com",
                "fbcdn.net",
                "fb.com",
                "messenger.com",
                "fbsbx.com"
            ],
            [ServiceAiChat] =
            [
                "chatgpt.com",
                "openai.com",
                "oaistatic.com",
                "oaiusercontent.com",
                "claude.ai",
                "anthropic.com",
                "gemini.google.com",
                "aistudio.google.com",
                "bard.google.com",
                "notebooklm.google.com",
                "copilot.microsoft.com",
                "copilot.cloud.microsoft",
                "deepseek.com",
                "perplexity.ai",
                "grok.com",
                "x.ai",
                "poe.com",
                "character.ai",
                "c.ai",
                "meta.ai",
                "mistral.ai",
                "qwen.ai",
                "kimi.moonshot.cn",
                "kimi.ai",
                "you.com",
                "cici.com",
                "coze.com",
                "phind.com",
                "blackbox.ai",
                "gauthmath.com",
                "qanda.ai",
                "brainly.com",
                "photomath.com",
                "wolframalpha.com",
                "symbolab.com",
                "mathway.com"
            ]
        };

    /// <summary>
    /// Returns a human-readable display name for a known service ID.
    /// </summary>
    public static string GetDisplayName(string serviceId) =>
        (serviceId ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            ServiceTikTok => "TikTok",
            ServiceRoblox => "Roblox",
            ServiceDiscord => "Discord",
            ServiceSteam => "Steam",
            ServiceTwitch => "Twitch",
            ServiceFacebook => "Facebook",
            ServiceAiChat => "AI / ChatGPT",
            var other => other
        };

    /// <summary>
    /// Checks whether <paramref name="domain"/> belongs to any service enabled in <paramref name="enabledServices"/>.
    /// Matches exact domains and subdomains only (preventing partial suffix collisions such as <c>abc.ai</c> matching <c>c.ai</c>).
    /// </summary>
    public static bool TryMatchBlockedService(
        string? domain,
        IEnumerable<string>? enabledServices,
        out string matchedServiceId)
    {
        matchedServiceId = string.Empty;
        string normalizedDomain = DnsPolicyEvaluator.NormalizeDomain(domain);
        if (normalizedDomain.Length == 0 || enabledServices is null)
        {
            return false;
        }

        foreach (string rawServiceId in enabledServices)
        {
            if (string.IsNullOrWhiteSpace(rawServiceId))
            {
                continue;
            }

            string serviceId = rawServiceId.Trim().ToLowerInvariant();
            if (!Services.TryGetValue(serviceId, out IReadOnlyList<string>? domains))
            {
                continue;
            }

            foreach (string candidate in domains)
            {
                if (IsDomainOrSubdomain(normalizedDomain, candidate))
                {
                    matchedServiceId = serviceId;
                    return true;
                }
            }
        }

        return false;
    }

    internal static bool IsDomainOrSubdomain(string normalizedDomain, string normalizedRoot)
    {
        if (normalizedDomain.Length == 0 || normalizedRoot.Length == 0)
        {
            return false;
        }

        if (string.Equals(normalizedDomain, normalizedRoot, StringComparison.Ordinal))
        {
            return true;
        }

        return normalizedDomain.Length > normalizedRoot.Length
            && normalizedDomain.EndsWith(normalizedRoot, StringComparison.Ordinal)
            && normalizedDomain[normalizedDomain.Length - normalizedRoot.Length - 1] == '.';
    }

    private static readonly string[] AiDesktopProcessNames =
    [
        "chatgpt",
        "claude",
        "copilot",
        "perplexity",
        "deepseek",
        "poe"
    ];

    private static readonly string[] AiBrowserTitleKeywords =
    [
        "chatgpt",
        "openai",
        "claude",
        "google gemini",
        "gemini -",
        "google ai studio",
        "notebooklm",
        "microsoft copilot",
        "copilot",
        "deepseek",
        "perplexity",
        "grok",
        "poe -",
        "character.ai",
        "meta ai",
        "mistral",
        "qwen",
        "kimi.ai",
        "kimi chat",
        "cici ai",
        "cici -",
        "coze ai",
        "coze.com",
        "phind",
        "blackbox ai",
        "gauthmath",
        "qanda",
        "brainly",
        "photomath",
        "wolfram|alpha",
        "wolframalpha",
        "symbolab",
        "mathway"
    ];

    /// <summary>
    /// Returns true strictly if the active foreground window belongs to a verified KidStudy process
    /// or a browser tab whose exact URI origin is http://127.0.0.1:8756 or http://localhost:8756 (KS-A12).
    /// Window titles alone (e.g. YouTube/game titled "KidStudy") are NEVER trusted.
    /// </summary>
    public static bool IsKidStudyActivity(string? processName, string? windowTitle, string? activeUrl)
    {
        string normalizedProcess = (processName ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedProcess.EndsWith(".exe", StringComparison.Ordinal))
        {
            normalizedProcess = normalizedProcess[..^4];
        }

        if (string.Equals(normalizedProcess, "kidstudy", StringComparison.Ordinal))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(activeUrl)
            && Uri.TryCreate(activeUrl.Trim(), UriKind.Absolute, out Uri? uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && uri.Port == 8756
            && (string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true if a desktop process or active browser tab matches an AI assistant / homework-solver service
    /// that must be blocked while the child is taking a KidStudy exam.
    /// </summary>
    public static bool IsAiAssistantTabOrApp(
        string? processName,
        string? windowTitle,
        string? activeUrl,
        out string matchedLabel)
    {
        matchedLabel = string.Empty;

        if (IsKidStudyActivity(processName, windowTitle, activeUrl))
        {
            return false;
        }

        string normalizedProcess = (processName ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedProcess.EndsWith(".exe", StringComparison.Ordinal))
        {
            normalizedProcess = normalizedProcess[..^4];
        }

        foreach (string aiProc in AiDesktopProcessNames)
        {
            if (string.Equals(normalizedProcess, aiProc, StringComparison.Ordinal))
            {
                matchedLabel = aiProc;
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(activeUrl))
        {
            string rawUrl = activeUrl.Trim();
            if (!rawUrl.Contains("://", StringComparison.Ordinal))
            {
                rawUrl = "https://" + rawUrl;
            }

            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri? uri)
                && !string.IsNullOrWhiteSpace(uri.Host)
                && TryMatchBlockedService(uri.Host, [ServiceAiChat], out _))
            {
                matchedLabel = uri.Host;
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(windowTitle))
        {
            string title = windowTitle.Trim();
            foreach (string keyword in AiBrowserTitleKeywords)
            {
                if (title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    matchedLabel = keyword;
                    return true;
                }
            }
        }

        return false;
    }
}
