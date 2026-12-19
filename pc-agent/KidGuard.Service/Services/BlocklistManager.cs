using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Downloads, caches, parses, and indexes multi-format blocklists and realtime custom domains for fast DNS lookup.
/// </summary>
public sealed class BlocklistManager : IDisposable
{
    private static readonly TimeSpan CacheMaxAge = TimeSpan.FromHours(24);
    private static readonly HashSet<string> IgnoredHostEntries = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "localhost.localdomain",
        "local",
        "broadcasthost",
        "ip6-localhost",
        "ip6-loopback",
        "ip6-localnet",
        "ip6-mcastprefix",
        "ip6-allnodes",
        "ip6-allrouters",
        "ip6-allhosts",
        "0.0.0.0",
        "127.0.0.1",
        "::",
        "::1"
    };

    private readonly ILogger<BlocklistManager> _logger;
    private readonly string _cacheDirectory;
    private readonly HttpClient _httpClient;
    private readonly object _rebuildLock = new();
    private readonly ConcurrentDictionary<string, string> _blockedDomains = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string> _sourceDomains = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _customDomains = new(StringComparer.OrdinalIgnoreCase);
    private string[] _blockedDomainKeywords = [];
    private string[] _whitelistDomainKeywords = [];
    private long _focusModeUntilUtcTicks;
    private volatile bool _isAutoFocusScheduleActive;
    private volatile bool _allowEducationalYoutubeInFocus;
    private bool _blockVpn = true;

    private static readonly string[] VpnBlockedDomains =
    [
        "cloudflarewarp.com",
        "warp.plus",
        "protonvpn.com",
        "protonvpn.net",
        "nordvpn.com",
        "expressvpn.com",
        "surfshark.com",
        "psiphon.ca",
        "psiphon3.com",
        "hotspotshield.com",
        "windscribe.com",
        "tunnelbear.com",
        "urban-vpn.com",
        "hola.org",
        "torproject.org",
        "hide.me",
        "proxysite.com",
        "croxyproxy.com",
        "blockaway.net"
    ];

    private static readonly string[] FocusModeYoutubeDomains =
    [
        "youtube.com",
        "youtu.be",
        "googlevideo.com"
    ];

    private static readonly string[] FocusModeOtherEntertainmentDomains =
    [
        "tiktok.com",
        "roblox.com",
        "poki.com",
        "crazygames.com",
        "y8.com",
        "gamevui.vn",
        "game24h.vn"
    ];

    private static readonly HashSet<string> GamblingKeywords = new(
        GlobalConfig.GamblingKeywordSetSource,
        StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> DisallowedShortTlds = new(StringComparer.OrdinalIgnoreCase)
    {
        "com", "net", "org", "edu", "gov", "vn"
    };

    public BlocklistManager(ILogger<BlocklistManager> logger, string? cacheDirectory = null)
    {
        _logger = logger;
        _cacheDirectory = string.IsNullOrWhiteSpace(cacheDirectory)
            ? KidGuardConstants.CacheDirectory
            : cacheDirectory;

        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("KidGuard-DNS/1.0");
    }

    public int BlockedCount => _blockedDomains.Count;

    /// <summary>
    /// Loads all locally cached blocklist files and custom domains synchronously for immediate offline protection.
    /// </summary>
    public void LoadFromCache(IEnumerable<BlocklistSource> sources, IEnumerable<string> customBlockedDomains)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(customBlockedDomains);

        Directory.CreateDirectory(_cacheDirectory);

        Dictionary<string, string> parsedSources = ParseCachedFiles(sources);
        HashSet<string> parsedCustom = ParseCustomDomains(customBlockedDomains);

        lock (_rebuildLock)
        {
            _sourceDomains = parsedSources;
            _customDomains = parsedCustom;
            ReconcileLocked();
        }

        _logger.LogInformation("Loaded {Count} blocked domains from local cache.", _blockedDomains.Count);
    }

    /// <summary>
    /// Downloads stale or missing blocklist sources (every 24h) into local cache and refreshes the lookup table.
    /// </summary>
    public async Task RefreshSourcesAsync(
        IEnumerable<BlocklistSource> sources,
        bool forceDownload,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sources);
        Directory.CreateDirectory(_cacheDirectory);

        List<BlocklistSource> sourceList = sources
            .Where(s => !string.IsNullOrWhiteSpace(s.Url))
            .ToList();

        foreach (BlocklistSource source in sourceList)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string cachePath = GetCacheFilePath(source);
            bool needsDownload = forceDownload
                || !File.Exists(cachePath)
                || File.GetLastWriteTimeUtc(cachePath) < DateTime.UtcNow - CacheMaxAge;

            if (!needsDownload)
            {
                continue;
            }

            try
            {
                using HttpResponseMessage response = await _httpClient
                    .GetAsync(source.Url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                response.EnsureSuccessStatusCode();

                string tempPath = cachePath + ".tmp";
                await using (Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
                await using (FileStream fileStream = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                {
                    await contentStream.CopyToAsync(fileStream, cancellationToken).ConfigureAwait(false);
                }

                File.Move(tempPath, cachePath, overwrite: true);
                _logger.LogInformation("Updated blocklist cache ({Category}): {Url}", source.Category, source.Url);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to refresh blocklist source {Url}; keeping cached copy if present.", source.Url);
            }
        }

        Dictionary<string, string> parsedSources = ParseCachedFiles(sourceList);
        lock (_rebuildLock)
        {
            _sourceDomains = parsedSources;
            ReconcileLocked();
        }

        _logger.LogInformation("Blocklist refresh complete. Active blocked domains: {Count}.", _blockedDomains.Count);
    }

    /// <summary>
    /// Applies realtime changes to customBlockedDomains from Firestore immediately.
    /// </summary>
    public void UpdateCustomBlockedDomains(IEnumerable<string> customBlockedDomains)
    {
        ArgumentNullException.ThrowIfNull(customBlockedDomains);

        HashSet<string> parsedCustom = ParseCustomDomains(customBlockedDomains);
        lock (_rebuildLock)
        {
            _customDomains = parsedCustom;
            ReconcileLocked();
        }

        _logger.LogInformation("Updated custom blocked domains ({CustomCount}). Total blocked: {TotalCount}.",
            parsedCustom.Count,
            _blockedDomains.Count);
    }

    /// <summary>
    /// Enables or disables blocking of common VPN provider domains in the DNS lookup table.
    /// </summary>
    public void UpdateBlockVpn(bool blockVpn)
    {
        lock (_rebuildLock)
        {
            if (_blockVpn == blockVpn)
            {
                return;
            }

            _blockVpn = blockVpn;
            ReconcileLocked();
        }

        _logger.LogInformation("Updated VPN domain blocking: {BlockVpn}. Total blocked: {TotalCount}.",
            blockVpn,
            _blockedDomains.Count);
    }

    /// <summary>
    /// Updates dynamic domain keyword and whitelist keyword arrays in memory without restarting the service.
    /// </summary>
    public void UpdateKeywordRules(
        IEnumerable<string> blockedDomainKeywords,
        IEnumerable<string> whitelistDomainKeywords)
    {
        ArgumentNullException.ThrowIfNull(blockedDomainKeywords);
        ArgumentNullException.ThrowIfNull(whitelistDomainKeywords);

        string[] normalizedBlocked = blockedDomainKeywords
            .Select(k => k?.Trim().ToLowerInvariant() ?? string.Empty)
            .Where(k => k.Length >= 3 && !DisallowedShortTlds.Contains(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        string[] normalizedWhitelist = whitelistDomainKeywords
            .Select(k => k?.Trim().ToLowerInvariant() ?? string.Empty)
            .Where(k => k.Length >= 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Volatile.Write(ref _blockedDomainKeywords, normalizedBlocked);
        Volatile.Write(ref _whitelistDomainKeywords, normalizedWhitelist);

        _logger.LogInformation(
            "Updated keyword rules: {BlockedCount} blocked domain keywords, {WhitelistCount} whitelist keywords.",
            normalizedBlocked.Length,
            normalizedWhitelist.Length);
    }

    /// <summary>
    /// Sets or clears the active Focus Mode UTC deadline for temporary entertainment domain blocking.
    /// </summary>
    public void UpdateFocusModeUntil(DateTime? focusModeUntilUtc)
    {
        long ticks = focusModeUntilUtc.HasValue
            ? focusModeUntilUtc.Value.ToUniversalTime().Ticks
            : 0L;
        Interlocked.Exchange(ref _focusModeUntilUtcTicks, ticks);
    }

    /// <summary>
    /// Updates Focus Mode deadline, recurring auto-schedule state, and Educational YouTube exemption atomically.
    /// </summary>
    public void UpdateFocusModeState(
        DateTime? focusModeUntilUtc,
        bool isAutoFocusScheduleActive,
        bool allowEducationalYoutubeInFocus)
    {
        UpdateFocusModeUntil(focusModeUntilUtc);
        _isAutoFocusScheduleActive = isAutoFocusScheduleActive;
        _allowEducationalYoutubeInFocus = allowEducationalYoutubeInFocus;
    }

    /// <summary>
    /// Returns true if <paramref name="domain"/> should be DNS-blocked under current Focus Mode and blocklist rules.
    /// </summary>
    public bool IsBlocked(string domain) => TryGetBlockedCategory(domain, out _);

    private bool IsFocusModeActiveUtc()
    {
        long ticks = Volatile.Read(ref _focusModeUntilUtcTicks);
        return ticks > 0 && NetworkTimeService.Instance.GetTrustedUtcNow().Ticks < ticks;
    }

    private bool IsEffectiveFocusModeActive()
    {
        return _isAutoFocusScheduleActive || IsFocusModeActiveUtc();
    }

    private static bool MatchesAnyDomain(string normalizedDomain, string[] domains)
    {
        foreach (string blockedRoot in domains)
        {
            if (normalizedDomain.Equals(blockedRoot, StringComparison.OrdinalIgnoreCase)
                || normalizedDomain.EndsWith("." + blockedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFocusModeBlockedDomain(string normalizedDomain, bool allowEducationalYoutube)
    {
        if (MatchesAnyDomain(normalizedDomain, FocusModeOtherEntertainmentDomains))
        {
            return true;
        }

        return !allowEducationalYoutube && MatchesAnyDomain(normalizedDomain, FocusModeYoutubeDomains);
    }

    /// <summary>
    /// Checks Focus Mode blocks, then whitelist, then custom/community blocklists, then smart domain keywords.
    /// </summary>
    public bool TryGetBlockedCategory(string domain, out string category)
    {
        category = string.Empty;
        if (string.IsNullOrWhiteSpace(domain))
        {
            return false;
        }

        string normalized = domain.Trim().TrimEnd('.').ToLowerInvariant();

        // 0. During Focus Mode ("Giờ học bài"), block major entertainment sites BEFORE whitelistDomainKeywords
        //    (exempting YouTube domains when allowEducationalYoutubeInFocus is enabled; Restricted Mode still applies)
        if (IsEffectiveFocusModeActive() && IsFocusModeBlockedDomain(normalized, _allowEducationalYoutubeInFocus))
        {
            category = KidGuardConstants.FocusModeCategory;
            return true;
        }

        // 1. Always evaluate whitelistDomainKeywords first to prevent false positives
        string[] whitelist = Volatile.Read(ref _whitelistDomainKeywords);
        foreach (string allowedKeyword in whitelist)
        {
            if (normalized.Contains(allowedKeyword, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        // 2. Check customBlockedDomains and community blocklist feeds (exact + parent domains)
        string candidate = normalized;
        while (true)
        {
            if (_blockedDomains.TryGetValue(candidate, out string? matchedCategory))
            {
                category = matchedCategory;
                return true;
            }

            int dotIndex = candidate.IndexOf('.');
            if (dotIndex < 0 || dotIndex == candidate.Length - 1)
            {
                break;
            }

            candidate = candidate[(dotIndex + 1)..];
            if (!candidate.Contains('.'))
            {
                break;
            }
        }

        // 3. Check blockedDomainKeywords across the entire domain/subdomain
        string[] blockedKeywords = Volatile.Read(ref _blockedDomainKeywords);
        foreach (string keyword in blockedKeywords)
        {
            if (keyword.Length < 3)
            {
                continue;
            }

            if (normalized.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                category = GamblingKeywords.Contains(keyword)
                    ? "Cờ bạc (Từ khóa)"
                    : "Người lớn (Từ khóa)";
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Parses a blocklist entry supporting hosts ("0.0.0.0 domain.com"), adblock ("||domain.com^"),
    /// wildcard ("*.domain.com"), and plain domain formats.
    /// </summary>
    public static bool TryParseLine(string? rawLine, out string domain)
    {
        domain = string.Empty;
        if (string.IsNullOrWhiteSpace(rawLine))
        {
            return false;
        }

        string line = rawLine.Trim();

        // Skip comments, exceptions, and section headers
        if (line.StartsWith('#')
            || line.StartsWith('!')
            || line.StartsWith(';')
            || line.StartsWith("@@", StringComparison.Ordinal)
            || line.StartsWith('['))
        {
            return false;
        }

        // Strip inline comments
        int commentIdx = line.IndexOfAny(['#', '!']);
        if (commentIdx >= 0)
        {
            line = line[..commentIdx].Trim();
            if (line.Length == 0)
            {
                return false;
            }
        }

        string candidate;
        if (line.StartsWith("||", StringComparison.Ordinal))
        {
            // Adblock format: ||example.com^ or ||example.com^$third-party
            string body = line[2..];
            int stopIdx = body.IndexOfAny(['^', '$']);
            if (stopIdx >= 0)
            {
                body = body[..stopIdx];
            }

            // Skip URL path rules such as ||example.com/path
            if (body.Contains('/'))
            {
                return false;
            }

            candidate = body;
        }
        else
        {
            string[] tokens = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                return false;
            }

            if (tokens.Length >= 2 && IsHostSinkIp(tokens[0]))
            {
                candidate = tokens[1];
            }
            else if (tokens.Length == 1)
            {
                candidate = tokens[0];
            }
            else
            {
                return false;
            }
        }

        candidate = candidate.Trim();
        if (candidate.StartsWith("*.", StringComparison.Ordinal))
        {
            candidate = candidate[2..];
        }

        candidate = candidate.TrimEnd('.').ToLowerInvariant();
        if (!IsValidBlockableDomain(candidate))
        {
            return false;
        }

        domain = candidate;
        return true;
    }

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    private Dictionary<string, string> ParseCachedFiles(IEnumerable<BlocklistSource> sources)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (BlocklistSource source in sources)
        {
            if (string.IsNullOrWhiteSpace(source.Url))
            {
                continue;
            }

            string cachePath = GetCacheFilePath(source);
            if (!File.Exists(cachePath))
            {
                continue;
            }

            string category = string.IsNullOrWhiteSpace(source.Category) ? "blocked" : source.Category.Trim();

            try
            {
                foreach (string line in File.ReadLines(cachePath))
                {
                    if (TryParseLine(line, out string domain))
                    {
                        result.TryAdd(domain, category);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error reading cached blocklist file {Path}.", cachePath);
            }
        }

        return result;
    }

    private static HashSet<string> ParseCustomDomains(IEnumerable<string> customBlockedDomains)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in customBlockedDomains)
        {
            if (TryParseLine(entry, out string domain))
            {
                result.Add(domain);
            }
        }

        return result;
    }

    private void ReconcileLocked()
    {
        var target = new Dictionary<string, string>(_sourceDomains, StringComparer.OrdinalIgnoreCase);
        if (_blockVpn)
        {
            foreach (string vpnDomain in VpnBlockedDomains)
            {
                target[vpnDomain] = KidGuardConstants.VpnAlertCategory;
            }
        }

        foreach (string customDomain in _customDomains)
        {
            target[customDomain] = "custom";
        }

        foreach (string existingKey in _blockedDomains.Keys)
        {
            if (!target.ContainsKey(existingKey))
            {
                _blockedDomains.TryRemove(existingKey, out _);
            }
        }

        foreach ((string domain, string category) in target)
        {
            _blockedDomains[domain] = category;
        }
    }

    private string GetCacheFilePath(BlocklistSource source)
    {
        string safeCategory = string.IsNullOrWhiteSpace(source.Category) ? "list" : source.Category.Trim().ToLowerInvariant();
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            safeCategory = safeCategory.Replace(invalid, '_');
        }

        byte[] urlHash = SHA256.HashData(Encoding.UTF8.GetBytes(source.Url));
        string shortHash = Convert.ToHexString(urlHash)[..12].ToLowerInvariant();
        return Path.Combine(_cacheDirectory, $"{safeCategory}_{shortHash}.txt");
    }

    private static bool IsHostSinkIp(string token)
    {
        return token is "0.0.0.0" or "127.0.0.1" or "::" or "::1" or "0:0:0:0:0:0:0:0" or "0:0:0:0:0:0:0:1";
    }

    private static bool IsValidBlockableDomain(string candidate)
    {
        if (candidate.Length is < 3 or > 253)
        {
            return false;
        }

        if (IgnoredHostEntries.Contains(candidate))
        {
            return false;
        }

        if (!candidate.Contains('.') || IPAddress.TryParse(candidate, out _))
        {
            return false;
        }

        string[] labels = candidate.Split('.');
        if (labels.Length < 2)
        {
            return false;
        }

        foreach (string label in labels)
        {
            if (label.Length is 0 or > 63)
            {
                return false;
            }

            if (label.StartsWith('-') || label.EndsWith('-'))
            {
                return false;
            }

            foreach (char ch in label)
            {
                bool valid = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_';
                if (!valid)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
