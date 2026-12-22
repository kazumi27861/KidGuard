namespace KidGuard.Shared.Helpers;

/// <summary>
/// Action decided by the 7-step <see cref="DnsPolicyEvaluator"/>.
/// </summary>
public enum DnsPolicyAction
{
    Allow,
    Block,
    RedirectSafeSearch,
    ContinueToLegacyFilter
}

/// <summary>
/// Search engine target for SafeSearch DNS redirection.
/// </summary>
public enum SafeSearchProvider
{
    None,
    Google,
    Bing,
    DuckDuckGo
}

/// <summary>
/// Immutable snapshot of DNS policy flags and lists evaluated by <see cref="DnsPolicyEvaluator"/>.
/// </summary>
public sealed class DnsPolicyContext
{
    /// <summary>True when Parent Mode or Protection Unlock is active.</summary>
    public bool IsBypassed { get; init; }

    /// <summary>Optional Cloudflare Worker push relay host (or full URL) that must remain reachable.</summary>
    public string? PushRelayHost { get; init; }

    /// <summary>When true, <c>api.github.com</c> is included in System Bypass for OTA updates.</summary>
    public bool AutoUpdatePc { get; init; } = true;

    public bool PauseInternet { get; init; }

    public DateTime? PauseInternetUntilUtc { get; init; }

    public bool ExamAllowlistMode { get; init; }

    public DateTime? ExamModeUntilUtc { get; init; }

    public IReadOnlyCollection<string>? ExamAllowedDomains { get; init; }

    public bool EnforceSafeSearch { get; init; } = true;

    public IReadOnlyCollection<string>? BlockedServices { get; init; }

    public DateTime UtcNow { get; init; } = DateTime.UtcNow;
}

/// <summary>
/// Output of <see cref="DnsPolicyEvaluator.Evaluate"/>.
/// </summary>
public sealed record DnsPolicyDecision(
    DnsPolicyAction Action,
    uint TtlSeconds = 0,
    string? Reason = null,
    SafeSearchProvider SafeSearchProvider = SafeSearchProvider.None,
    string? MatchedServiceId = null);

/// <summary>
/// Pure 7-step priority DNS policy evaluator shared between <c>KidGuard.Service</c> and unit tests:
/// 1) IsBypassed -> Allow
/// 2) System Bypass -> Allow
/// 3) PauseInternet -> Block(ttl: 5)
/// 4) ExamAllowlistMode -> Allow only ExamAllowedDomains (+ Google auth/static helpers if *.google.com present) else Block(ttl: 5)
/// 5) EnforceSafeSearch -> RedirectSafeSearch (Google / Bing / DuckDuckGo)
/// 6) BlockedServices -> Block(ttl: 10)
/// 7) ContinueToLegacyFilter.
/// </summary>
public static class DnsPolicyEvaluator
{
    private static readonly HashSet<string> FixedSystemBypassDomains = new(StringComparer.Ordinal)
    {
        "firestore.googleapis.com",
        "identitytoolkit.googleapis.com",
        "securetoken.googleapis.com",
        "oauth2.googleapis.com",
        "firebaseinstallations.googleapis.com",
        "fcm.googleapis.com",
        "www.googleapis.com"
    };

    private static readonly string[] GoogleExamSupportDomains =
    [
        "accounts.google.com",
        "gstatic.com",
        "googleusercontent.com"
    ];

    private static readonly HashSet<string> GoogleSafeSearchDomains = new(StringComparer.Ordinal)
    {
        "google.com",
        "www.google.com",
        "google.com.vn",
        "www.google.com.vn",
        "images.google.com",
        "images.google.com.vn"
    };

    private static readonly HashSet<string> BingSafeSearchDomains = new(StringComparer.Ordinal)
    {
        "bing.com",
        "www.bing.com"
    };

    private static readonly HashSet<string> DuckDuckGoSafeSearchDomains = new(StringComparer.Ordinal)
    {
        "duckduckgo.com",
        "www.duckduckgo.com"
    };

    /// <summary>
    /// Evaluates the 7-step DNS policy priority pipeline for <paramref name="domain"/>.
    /// </summary>
    public static DnsPolicyDecision Evaluate(string? domain, DnsPolicyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        string normalized = NormalizeDomain(domain);
        if (normalized.Length == 0)
        {
            return new DnsPolicyDecision(DnsPolicyAction.Allow);
        }

        // Step 1: ParentMode or ProtectionUnlocked bypasses all DNS filtering
        if (context.IsBypassed)
        {
            return new DnsPolicyDecision(DnsPolicyAction.Allow, Reason: "Bypassed");
        }

        // Step 2: System Bypass (Firebase / Push Relay / GitHub OTA)
        if (IsSystemBypassDomain(normalized, context.PushRelayHost, context.AutoUpdatePc))
        {
            return new DnsPolicyDecision(DnsPolicyAction.Allow, Reason: "SystemBypass");
        }

        DateTime utcNow = NormalizeUtc(context.UtcNow);

        // Step 3: Pause Internet ("Cắt mạng")
        if (context.PauseInternet && IsUnexpired(context.PauseInternetUntilUtc, utcNow))
        {
            return new DnsPolicyDecision(
                DnsPolicyAction.Block,
                TtlSeconds: 5,
                Reason: "Tạm ngắt Internet");
        }

        // Step 4: Exam Allowlist Mode ("Chế độ Mùa thi")
        if (context.ExamAllowlistMode && IsUnexpired(context.ExamModeUntilUtc, utcNow))
        {
            if (IsAllowedByExamList(normalized, context.ExamAllowedDomains))
            {
                return new DnsPolicyDecision(DnsPolicyAction.Allow, Reason: "ExamAllowlist");
            }

            return new DnsPolicyDecision(
                DnsPolicyAction.Block,
                TtlSeconds: 5,
                Reason: "Chế độ Mùa thi");
        }

        // Step 5: SafeSearch DNS enforcement
        if (context.EnforceSafeSearch)
        {
            SafeSearchProvider provider = MatchSafeSearchProvider(normalized);
            if (provider != SafeSearchProvider.None)
            {
                return new DnsPolicyDecision(
                    DnsPolicyAction.RedirectSafeSearch,
                    SafeSearchProvider: provider,
                    Reason: $"SafeSearch ({provider})");
            }
        }

        // Step 6: 1-tap Blocked Services
        if (ServiceBlockCatalog.TryMatchBlockedService(normalized, context.BlockedServices, out string matchedServiceId))
        {
            return new DnsPolicyDecision(
                DnsPolicyAction.Block,
                TtlSeconds: 10,
                Reason: $"Dịch vụ bị chặn ({matchedServiceId})",
                MatchedServiceId: matchedServiceId);
        }

        // Step 7: Fall through to legacy BlocklistManager (custom domains, Focus Mode, hosts/keywords)
        return new DnsPolicyDecision(DnsPolicyAction.ContinueToLegacyFilter);
    }

    /// <summary>
    /// Normalizes a domain or URL input into a clean lowercase DNS hostname without trailing dots or wildcards.
    /// </summary>
    public static string NormalizeDomain(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        string trimmed = raw.Trim();
        if (trimmed.Contains("://", StringComparison.Ordinal)
            && Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            && !string.IsNullOrWhiteSpace(uri.Host))
        {
            trimmed = uri.Host;
        }
        else
        {
            int slashIndex = trimmed.IndexOf('/');
            if (slashIndex >= 0)
            {
                trimmed = trimmed[..slashIndex];
            }

            int colonIndex = trimmed.IndexOf(':');
            if (colonIndex >= 0)
            {
                trimmed = trimmed[..colonIndex];
            }
        }

        if (trimmed.StartsWith("*.", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }

        return trimmed.Trim().Trim('.').ToLowerInvariant();
    }

    private static bool IsSystemBypassDomain(string normalizedDomain, string? pushRelayHost, bool autoUpdatePc)
    {
        if (FixedSystemBypassDomains.Contains(normalizedDomain))
        {
            return true;
        }

        if (autoUpdatePc && string.Equals(normalizedDomain, "api.github.com", StringComparison.Ordinal))
        {
            return true;
        }

        string normalizedRelay = NormalizeDomain(pushRelayHost);
        if (normalizedRelay.Length > 0 && string.Equals(normalizedDomain, normalizedRelay, StringComparison.Ordinal))
        {
            return true;
        }

        if (ServiceBlockCatalog.IsDomainOrSubdomain(normalizedDomain, "firebaseapp.com")
            || ServiceBlockCatalog.IsDomainOrSubdomain(normalizedDomain, "workers.dev"))
        {
            return true;
        }

        return false;
    }

    private static bool IsAllowedByExamList(string normalizedDomain, IReadOnlyCollection<string>? examAllowedDomains)
    {
        if (examAllowedDomains is null || examAllowedDomains.Count == 0)
        {
            return false;
        }

        bool hasGoogleDomain = false;
        foreach (string rawEntry in examAllowedDomains)
        {
            string entry = NormalizeDomain(rawEntry);
            if (entry.Length == 0)
            {
                continue;
            }

            if (ServiceBlockCatalog.IsDomainOrSubdomain(normalizedDomain, entry))
            {
                return true;
            }

            if (string.Equals(entry, "google.com", StringComparison.Ordinal)
                || entry.EndsWith(".google.com", StringComparison.Ordinal))
            {
                hasGoogleDomain = true;
            }
        }

        if (hasGoogleDomain)
        {
            foreach (string helper in GoogleExamSupportDomains)
            {
                if (ServiceBlockCatalog.IsDomainOrSubdomain(normalizedDomain, helper))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static SafeSearchProvider MatchSafeSearchProvider(string normalizedDomain)
    {
        if (GoogleSafeSearchDomains.Contains(normalizedDomain))
        {
            return SafeSearchProvider.Google;
        }

        if (BingSafeSearchDomains.Contains(normalizedDomain))
        {
            return SafeSearchProvider.Bing;
        }

        if (DuckDuckGoSafeSearchDomains.Contains(normalizedDomain))
        {
            return SafeSearchProvider.DuckDuckGo;
        }

        return SafeSearchProvider.None;
    }

    private static bool IsUnexpired(DateTime? untilUtc, DateTime utcNow) =>
        !untilUtc.HasValue || utcNow < NormalizeUtc(untilUtc.Value);

    private static DateTime NormalizeUtc(DateTime dt) => dt.Kind switch
    {
        DateTimeKind.Utc => dt,
        DateTimeKind.Local => dt.ToUniversalTime(),
        _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
    };
}
