namespace KidGuard.Shared.Helpers;

/// <summary>
/// Classifies active browser address-bar URLs strictly in memory to detect short-video platforms
/// (such as Facebook Reels/Watch, Instagram Reels, TikTok, and YouTube Shorts) without counting
/// regular social-network pages (feed, groups, or chat).
/// </summary>
public static class ShortVideoUrlClassifier
{
    public const string LabelFacebookReels = "Facebook Reels";
    public const string LabelFacebookWatch = "Facebook Watch";
    public const string LabelInstagramReels = "Instagram Reels";
    public const string LabelTikTok = "TikTok";
    public const string LabelYouTubeShorts = "YouTube Shorts";

    /// <summary>
    /// Returns a concise display label if <paramref name="rawUrl"/> belongs to a tracked short-video
    /// platform/section; otherwise returns <c>null</c>.
    /// </summary>
    public static string? Classify(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        string trimmed = rawUrl.Trim();

        // Ignore non-HTTP browser internal schemes (chrome://, edge://, about:, file://, etc.)
        int schemeIdx = trimmed.IndexOf("://", StringComparison.Ordinal);
        if (schemeIdx >= 0)
        {
            string scheme = trimmed[..schemeIdx];
            if (!scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                && !scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }
        else if (trimmed.StartsWith("about:", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("chrome:", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("edge:", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string candidate = schemeIdx >= 0 ? trimmed : $"https://{trimmed}";
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri))
        {
            return null;
        }

        string host = uri.Host.TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(host))
        {
            return null;
        }

        string path = uri.AbsolutePath.ToLowerInvariant();

        if (IsHostMatch(host, "facebook.com"))
        {
            if (IsPathSegmentMatch(path, "/reel") || IsPathSegmentMatch(path, "/reels"))
            {
                return LabelFacebookReels;
            }

            if (IsPathSegmentMatch(path, "/watch"))
            {
                return LabelFacebookWatch;
            }

            return null;
        }

        if (IsHostMatch(host, "instagram.com"))
        {
            if (IsPathSegmentMatch(path, "/reel") || IsPathSegmentMatch(path, "/reels"))
            {
                return LabelInstagramReels;
            }

            return null;
        }

        if (IsHostMatch(host, "tiktok.com"))
        {
            return LabelTikTok;
        }

        if (IsHostMatch(host, "youtube.com"))
        {
            if (IsPathSegmentMatch(path, "/shorts"))
            {
                return LabelYouTubeShorts;
            }

            return null;
        }

        return null;
    }

    private static bool IsHostMatch(string host, string rootDomain)
    {
        return host.Equals(rootDomain, StringComparison.Ordinal)
            || host.EndsWith("." + rootDomain, StringComparison.Ordinal);
    }

    private static bool IsPathSegmentMatch(string lowerPath, string segmentPrefix)
    {
        if (lowerPath.Equals(segmentPrefix, StringComparison.Ordinal))
        {
            return true;
        }

        return lowerPath.StartsWith(segmentPrefix + "/", StringComparison.Ordinal);
    }
}
