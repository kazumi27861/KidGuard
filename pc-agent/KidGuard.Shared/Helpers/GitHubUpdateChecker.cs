using System.Net.Http.Headers;
using System.Text.Json;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Services;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Checks GitHub Releases API for newer KidGuard versions using semantic version comparison.
/// </summary>
public static class GitHubUpdateChecker
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = Ipv4HttpClientFactory.Create(TimeSpan.FromSeconds(10));
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("KidGuard", KidGuardConstants.AppVersion));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    /// <summary>
    /// Queries GitHub latest release for <see cref="KidGuardConstants.GitHubRepo"/> and compares semver against <see cref="KidGuardConstants.AppVersion"/>.
    /// Skips cleanly if the repo placeholder has not been configured.
    /// </summary>
    public static async Task<(bool HasUpdate, string LatestVersion, string ReleaseUrl)> CheckForUpdateAsync(
        CancellationToken cancellationToken = default)
    {
        string repo = KidGuardConstants.GitHubRepo;
        if (string.IsNullOrWhiteSpace(repo)
            || repo.Contains("YOUR_USERNAME", StringComparison.OrdinalIgnoreCase))
        {
            return (false, KidGuardConstants.AppVersion, string.Empty);
        }

        try
        {
            string url = $"https://api.github.com/repos/{repo.Trim('/')}/releases/latest";
            using HttpResponseMessage response = await Http.GetAsync(url, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return (false, KidGuardConstants.AppVersion, string.Empty);
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            JsonElement root = doc.RootElement;
            string rawTag = root.TryGetProperty("tag_name", out JsonElement tagEl)
                ? tagEl.GetString() ?? string.Empty
                : string.Empty;
            string releaseUrl = root.TryGetProperty("html_url", out JsonElement urlEl)
                ? urlEl.GetString() ?? string.Empty
                : string.Empty;

            if (!TryParseSemVer(rawTag, out Version? latest)
                || !TryParseSemVer(KidGuardConstants.AppVersion, out Version? current))
            {
                return (false, KidGuardConstants.AppVersion, releaseUrl);
            }

            string normalizedLatest = rawTag.Trim().TrimStart('v', 'V');
            bool hasUpdate = latest > current;
            return (hasUpdate, normalizedLatest, releaseUrl);
        }
        catch
        {
            return (false, KidGuardConstants.AppVersion, string.Empty);
        }
    }

    private static bool TryParseSemVer(string? raw, out Version? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dashIndex = cleaned.IndexOf('-');
        if (dashIndex >= 0)
        {
            cleaned = cleaned[..dashIndex];
        }

        int plusIndex = cleaned.IndexOf('+');
        if (plusIndex >= 0)
        {
            cleaned = cleaned[..plusIndex];
        }

        if (!Version.TryParse(cleaned, out Version? parsed))
        {
            return false;
        }

        version = new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build));
        return true;
    }
}
