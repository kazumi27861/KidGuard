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
                "claude.ai",
                "poe.com",
                "character.ai",
                "c.ai"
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
}
