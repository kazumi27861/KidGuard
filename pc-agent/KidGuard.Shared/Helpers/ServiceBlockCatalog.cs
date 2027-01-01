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
    public const string ServiceYouTube = "youtube";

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
                "tongyi.aliyun.com",
                "kimi.moonshot.cn",
                "kimi.ai",
                "doubao.com",
                "you.com",
                "cici.com",
                "coze.com",
                "phind.com",
                "blackbox.ai",
                "duck.ai",
                "gauthmath.com",
                "qanda.ai",
                "brainly.com",
                "photomath.com",
                "wolframalpha.com",
                "symbolab.com",
                "mathway.com"
            ],
            [ServiceYouTube] =
            [
                "youtube.com",
                "youtu.be",
                "m.youtube.com",
                "music.youtube.com",
                "youtube-nocookie.com",
                "ytimg.com",
                "googlevideo.com"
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
            ServiceYouTube => "YouTube",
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

    /// <summary>
    /// Supported AI desktop application executable names (without <c>.exe</c>).
    /// </summary>
    public static readonly IReadOnlyList<string> AiDesktopProcessNames =
    [
        "chatgpt",
        "claude",
        "copilot",
        "perplexity",
        "deepseek",
        "poe",
        "doubao",
        "lmstudio",
        "jan",
        "gpt4all",
        "anythingllm",
        "cherrystudio"
    ];

    /// <summary>
    /// Specific URL path rules for AI assistants hosted on multi-purpose platforms
    /// (blocks only the AI path without blocking Google Search, Bing Search, GitHub, or YouTube).
    /// </summary>
    public static readonly IReadOnlyList<(string HostRoot, string PathPrefix, string Label)> AiBrowserUrlPathRules =
    [
        ("bing.com", "/chat", "bing-copilot"),
        ("x.com", "/i/grok", "grok"),
        ("google.com", "/aimode", "google-ai-mode")
    ];

    /// <summary>
    /// Recognized local AI web UI ports (strictly distinct from KidStudy port 8756).
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string> LocalAiApiPorts =
        new Dictionary<int, string>
        {
            [11434] = "ollama-local",
            [1234] = "lmstudio-local"
        };

    /// <summary>
    /// Unambiguous browser tab title signals for AI assistants and local AI web UIs.
    /// Deliberately excludes overly broad words such as AI, Chat, Open, Google, Microsoft, Study, Assistant, or bare Copilot/Claude.
    /// </summary>
    public static readonly IReadOnlyList<string> AiBrowserTitleKeywords =
    [
        "chatgpt",
        "openai",
        "claude -",
        "claude.ai",
        "google gemini",
        "gemini -",
        "google ai studio",
        "notebooklm",
        "microsoft copilot",
        "copilot -",
        "deepseek",
        "perplexity",
        "grok -",
        "grok /",
        "poe -",
        "character.ai",
        "meta ai",
        "mistral",
        "qwen",
        "tongyi",
        "kimi.ai",
        "kimi chat",
        "doubao",
        "cici ai",
        "cici -",
        "coze ai",
        "coze.com",
        "phind",
        "blackbox ai",
        "duck.ai",
        "open webui",
        "lm studio",
        "anythingllm",
        "librechat",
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
    /// Checks strict loopback KidStudy URL or launcher process name.
    /// Note: For security-sensitive exemptions in <c>ActivityMonitor</c>, ALWAYS prefer
    /// <see cref="KidStudyIdentityVerifier.IsVerifiedKidStudyForeground"/> which requires a verified backend process.
    /// </summary>
    public static bool IsKidStudyActivity(string? processName, string? windowTitle, string? activeUrl)
    {
        if (KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl(activeUrl))
        {
            return true;
        }

        string normalizedProcess = KidStudyIdentityVerifier.NormalizeProcessName(processName);
        if (string.Equals(normalizedProcess, "kidstudy", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true if a desktop process or active browser tab matches an AI assistant / homework-solver service
    /// that must be blocked during a protected KidStudy session.
    /// </summary>
    public static bool IsAiAssistantTabOrApp(
        string? processName,
        string? windowTitle,
        string? activeUrl,
        out string matchedLabel) =>
        IsAiAssistantTabOrApp(
            processName,
            windowTitle,
            activeUrl,
            isVerifiedKidStudy: KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl(activeUrl),
            out matchedLabel,
            out _);

    /// <summary>
    /// Classified detector separating desktop AI apps, domain/subdomain matches, specific URL paths,
    /// local AI web UIs, and unambiguous browser title signals.
    /// </summary>
    public static bool IsAiAssistantTabOrApp(
        string? processName,
        string? windowTitle,
        string? activeUrl,
        bool isVerifiedKidStudy,
        out string matchedLabel,
        out string matchCategory)
    {
        matchedLabel = string.Empty;
        matchCategory = string.Empty;

        if (isVerifiedKidStudy)
        {
            return false;
        }

        string normalizedProcess = KidStudyIdentityVerifier.NormalizeProcessName(processName);
        foreach (string aiProc in AiDesktopProcessNames)
        {
            if (string.Equals(normalizedProcess, aiProc, StringComparison.Ordinal))
            {
                matchedLabel = aiProc;
                matchCategory = "desktop_app";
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

            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri? uri) && !string.IsNullOrWhiteSpace(uri.Host))
            {
                string host = DnsPolicyEvaluator.NormalizeDomain(uri.Host);

                // Never treat KidStudy loopback endpoint as a local AI UI
                if (KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl(activeUrl))
                {
                    return false;
                }

                // 1. Exact AI domain / subdomain match
                if (TryMatchBlockedService(host, [ServiceAiChat], out _))
                {
                    matchedLabel = host;
                    matchCategory = "domain";
                    return true;
                }

                // 2. Specific AI path on multi-purpose platform (e.g. bing.com/chat, x.com/i/grok, google.com/aimode)
                string path = uri.AbsolutePath ?? string.Empty;
                foreach ((string hostRoot, string pathPrefix, string label) in AiBrowserUrlPathRules)
                {
                    if (IsDomainOrSubdomain(host, hostRoot)
                        && (path.Equals(pathPrefix, StringComparison.OrdinalIgnoreCase)
                            || path.StartsWith(pathPrefix + "/", StringComparison.OrdinalIgnoreCase)))
                    {
                        matchedLabel = label;
                        matchCategory = "url_path";
                        return true;
                    }
                }

                // DuckDuckGo AI chat query (?ia=chat) without blocking DuckDuckGo search
                if (IsDomainOrSubdomain(host, "duckduckgo.com")
                    && uri.Query.Contains("ia=chat", StringComparison.OrdinalIgnoreCase))
                {
                    matchedLabel = "duck.ai";
                    matchCategory = "url_path";
                    return true;
                }

                // 3. Recognized local AI server ports (Ollama 11434, LM Studio 1234)
                if ((host is "127.0.0.1" or "localhost")
                    && LocalAiApiPorts.TryGetValue(uri.Port, out string? localAiLabel))
                {
                    matchedLabel = localAiLabel;
                    matchCategory = "local_ai_ui";
                    return true;
                }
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
                    matchCategory = "browser_title";
                    return true;
                }
            }
        }

        return false;
    }
}
