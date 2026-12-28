using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Performs silent, strictly SHA256-verified OTA self-updates of the KidGuard PC agent from GitHub Releases.
/// Never executes any binary whose SHA256 digest cannot be verified against release checksums.
/// </summary>
public sealed class AutoUpdateService : IDisposable
{
    public const string PreferredInstallerAssetName = "KidGuard_Setup_Public.exe";
    public const string ChecksumsAssetName = "SHA256SUMS.txt";
    public const long MinInstallerSizeBytes = 10L * 1024L * 1024L; // 10 MB

    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly ILogger<AutoUpdateService> _logger;
    private readonly Action<string, string>? _notifyTray;
    private readonly Action? _prepareForInstall;
    private readonly HttpClient _apiClient;
    private readonly HttpClient _downloadClient;
    private readonly string _logPath;
    private readonly SemaphoreSlim _checkGate = new(1, 1);

    private string? _lastAttemptedVersion;

    public AutoUpdateService(
        ILogger<AutoUpdateService> logger,
        Action<string, string>? notifyTray = null,
        string? logPath = null,
        Action? prepareForInstall = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _notifyTray = notifyTray;
        _prepareForInstall = prepareForInstall;
        _logPath = string.IsNullOrWhiteSpace(logPath)
            ? KidGuardConstants.AutoUpdateLogPath
            : logPath;

        _apiClient = CreateHttpClient(ApiTimeout);
        _downloadClient = CreateHttpClient(DownloadTimeout);
    }

    /// <summary>
    /// Checks GitHub Releases for a newer stable PC installer, strictly verifies its SHA256 checksum,
    /// notifies KidGuard.Tray, and launches the Inno Setup installer silently in detached mode.
    /// </summary>
    public async Task<bool> CheckAndApplyUpdateIfAvailableAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (!await _checkGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        try
        {
            string repo = KidGuardConstants.GitHubRepo;
            if (string.IsNullOrWhiteSpace(repo)
                || repo.Contains("YOUR_USERNAME", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string releaseApiUrl = $"https://api.github.com/repos/{repo.Trim('/')}/releases/latest";
            using HttpResponseMessage response = await _apiClient
                .GetAsync(releaseApiUrl, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogDebug("AutoUpdate GitHub API returned HTTP {StatusCode}.", (int)response.StatusCode);
                return false;
            }

            await using Stream jsonStream = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);
            using JsonDocument doc = await JsonDocument
                .ParseAsync(jsonStream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            JsonElement root = doc.RootElement;
            bool isDraft = root.TryGetProperty("draft", out JsonElement draftEl)
                && draftEl.ValueKind == JsonValueKind.True;
            bool isPrerelease = root.TryGetProperty("prerelease", out JsonElement preEl)
                && preEl.ValueKind == JsonValueKind.True;
            if (isDraft || isPrerelease)
            {
                _logger.LogDebug("AutoUpdate skipping draft or prerelease GitHub release.");
                return false;
            }

            string rawTag = root.TryGetProperty("tag_name", out JsonElement tagEl)
                ? tagEl.GetString() ?? string.Empty
                : string.Empty;
            string remoteVer = NormalizeVersionLabel(rawTag);

            if (CompareVersions(remoteVer, KidGuardConstants.AppVersion) <= 0)
            {
                _logger.LogDebug(
                    "AutoUpdate: current v{Current} is up to date (remote: '{Remote}').",
                    KidGuardConstants.AppVersion,
                    rawTag);
                return false;
            }

            if (string.Equals(_lastAttemptedVersion, remoteVer, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation(
                    "AutoUpdate: already attempted v{RemoteVersion} in this session; skipping repeat attempt.",
                    remoteVer);
                return false;
            }

            if (!root.TryGetProperty("assets", out JsonElement assetsEl)
                || assetsEl.ValueKind != JsonValueKind.Array)
            {
                WriteAutoUpdateLog($"ABORT v{remoteVer}: GitHub release contains no assets.");
                _logger.LogWarning("AutoUpdate aborted for v{Version}: release contains no assets.", remoteVer);
                return false;
            }

            string? installerName = null;
            string? installerUrl = null;
            string? installerDigest = null;
            string? checksumsUrl = null;
            int bestInstallerScore = 0;

            foreach (JsonElement asset in assetsEl.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nameEl)
                    ? nameEl.GetString()
                    : null;
                string? downloadUrl = asset.TryGetProperty("browser_download_url", out JsonElement urlEl)
                    ? urlEl.GetString()
                    : null;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(downloadUrl))
                {
                    continue;
                }

                int score = ScorePublicInstallerAsset(name, remoteVer);
                if (score > bestInstallerScore)
                {
                    bestInstallerScore = score;
                    installerName = name.Trim();
                    installerUrl = downloadUrl;
                    installerDigest = asset.TryGetProperty("digest", out JsonElement digestEl)
                        && digestEl.ValueKind == JsonValueKind.String
                        ? digestEl.GetString()
                        : null;
                }
                else if (name.Equals(ChecksumsAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    checksumsUrl = downloadUrl;
                }
            }

            if (string.IsNullOrWhiteSpace(installerUrl) || string.IsNullOrWhiteSpace(installerName))
            {
                WriteAutoUpdateLog($"ABORT v{remoteVer}: asset '{PreferredInstallerAssetName}' (or versioned equivalent) not found.");
                _logger.LogWarning(
                    "AutoUpdate aborted for v{Version}: asset '{Asset}' (or versioned equivalent) not found.",
                    remoteVer,
                    PreferredInstallerAssetName);
                return false;
            }

            // MANDATORY strict SHA256 resolution: prefer SHA256SUMS.txt, fallback to GitHub API asset "digest"
            string expectedSha256 = string.Empty;
            if (!string.IsNullOrWhiteSpace(checksumsUrl))
            {
                try
                {
                    using HttpResponseMessage sumsResp = await _apiClient
                        .GetAsync(checksumsUrl, cancellationToken)
                        .ConfigureAwait(false);
                    if (sumsResp.IsSuccessStatusCode)
                    {
                        string sumsText = await sumsResp.Content
                            .ReadAsStringAsync(cancellationToken)
                            .ConfigureAwait(false);
                        _ = TryParseSha256FromSumsText(sumsText, installerName, out expectedSha256);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "AutoUpdate failed to fetch {Asset}; checking GitHub API digest fallback.", ChecksumsAssetName);
                }
            }

            if (string.IsNullOrEmpty(expectedSha256) && !string.IsNullOrWhiteSpace(installerDigest))
            {
                _ = TryParseGitHubDigest(installerDigest, out expectedSha256);
            }

            if (!IsValidSha256Hex(expectedSha256))
            {
                WriteAutoUpdateLog($"ABORT v{remoteVer}: no expected SHA256 checksum found for '{installerName}'. Refusing to execute unverified binary.");
                _logger.LogWarning(
                    "AutoUpdate ABORTED for v{Version}: no valid SHA256 checksum found for '{Asset}' in {Checksums} or GitHub asset digest.",
                    remoteVer,
                    installerName,
                    ChecksumsAssetName);
                return false;
            }

            string updateDir = Path.Combine(Path.GetTempPath(), "KidGuard_Update");
            Directory.CreateDirectory(updateDir);
            string safeVer = SanitizeFileNameSegment(remoteVer);
            string installerPath = Path.Combine(updateDir, $"KidGuard_Setup_{safeVer}.exe");

            WriteAutoUpdateLog($"START v{remoteVer}: downloading '{installerName}' (expected SHA256={expectedSha256}).");
            _logger.LogInformation("AutoUpdate downloading KidGuard v{Version} to '{Path}'...", remoteVer, installerPath);

            try
            {
                using HttpResponseMessage downloadResp = await _downloadClient
                    .GetAsync(installerUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                downloadResp.EnsureSuccessStatusCode();

                await using (Stream remoteStream = await downloadResp.Content
                    .ReadAsStreamAsync(cancellationToken)
                    .ConfigureAwait(false))
                await using (FileStream localFile = new(
                    installerPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 81920,
                    useAsync: true))
                {
                    await remoteStream.CopyToAsync(localFile, cancellationToken).ConfigureAwait(false);
                    await localFile.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch
            {
                TryDeleteFile(installerPath);
                throw;
            }

            var fileInfo = new FileInfo(installerPath);
            if (!fileInfo.Exists || fileInfo.Length <= MinInstallerSizeBytes)
            {
                long actualSize = fileInfo.Exists ? fileInfo.Length : 0;
                TryDeleteFile(installerPath);
                WriteAutoUpdateLog($"ABORT v{remoteVer}: downloaded installer size ({actualSize} bytes) <= 10MB minimum threshold.");
                _logger.LogError(
                    "AutoUpdate ABORTED for v{Version}: downloaded file size {Size} bytes is below 10MB threshold.",
                    remoteVer,
                    actualSize);
                return false;
            }

            string actualSha256;
            await using (FileStream verifyStream = new(
                installerPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                useAsync: true))
            {
                byte[] hashBytes = await SHA256.HashDataAsync(verifyStream, cancellationToken).ConfigureAwait(false);
                actualSha256 = Convert.ToHexString(hashBytes).ToLowerInvariant();
            }

            if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteFile(installerPath);
                WriteAutoUpdateLog($"ABORT v{remoteVer}: SHA256 mismatch! Expected={expectedSha256}, Actual={actualSha256}. File deleted.");
                _logger.LogError(
                    "AutoUpdate ABORTED for v{Version}: SHA256 mismatch (expected {Expected}, actual {Actual}). Deleted file.",
                    remoteVer,
                    expectedSha256,
                    actualSha256);
                return false;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            _lastAttemptedVersion = remoteVer;
            WriteAutoUpdateLog($"VERIFIED v{remoteVer}: SHA256={actualSha256}, Size={fileInfo.Length} bytes. Notifying Tray and launching silent installer.");
            _logger.LogInformation(
                "AutoUpdate verified KidGuard v{Version} (SHA256 {Sha256}). Launching silent installer.",
                remoteVer,
                actualSha256);

            _notifyTray?.Invoke(
                "🔄 KidGuard đang tự cập nhật",
                $"Đã tải và xác minh bản v{remoteVer}, đang cập nhật ngầm...");

            // Give Tray one poll cycle (2s) to surface the notification before installer restarts services
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            _prepareForInstall?.Invoke();

            var startInfo = new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = updateDir
            };

            using Process? installerProcess = Process.Start(startInfo);
            if (installerProcess is null)
            {
                WriteAutoUpdateLog($"ERROR v{remoteVer}: Process.Start returned null for '{installerPath}'.");
                _logger.LogError("AutoUpdate failed to launch installer process '{Path}'.", installerPath);
                return false;
            }

            WriteAutoUpdateLog($"LAUNCHED v{remoteVer}: PID={installerProcess.Id} ({installerPath}).");
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            WriteAutoUpdateLog($"ERROR: {ex.GetType().Name}: {ex.Message}");
            _logger.LogWarning(ex, "AutoUpdate check/install failed; will retry on next scheduled cycle.");
            return false;
        }
        finally
        {
            _checkGate.Release();
        }
    }

    /// <summary>
    /// Compares two semantic version strings (stripping leading 'v'/'V' and '+build' metadata).
    /// Returns &gt; 0 if <paramref name="remote"/> is newer than <paramref name="current"/>,
    /// 0 if equal or unparseable, and &lt; 0 if <paramref name="remote"/> is older.
    /// </summary>
    public static int CompareVersions(string? remote, string? current)
    {
        if (!TryParseSemVer(remote, out SemVerParts remoteVer)
            || !TryParseSemVer(current, out SemVerParts currentVer))
        {
            return 0;
        }

        int cmp = remoteVer.Major.CompareTo(currentVer.Major);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = remoteVer.Minor.CompareTo(currentVer.Minor);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = remoteVer.Patch.CompareTo(currentVer.Patch);
        if (cmp != 0)
        {
            return cmp;
        }

        cmp = remoteVer.Revision.CompareTo(currentVer.Revision);
        if (cmp != 0)
        {
            return cmp;
        }

        // Per SemVer: stable release (no prerelease) > prerelease
        bool remoteHasPre = !string.IsNullOrEmpty(remoteVer.PreRelease);
        bool currentHasPre = !string.IsNullOrEmpty(currentVer.PreRelease);
        if (!remoteHasPre && !currentHasPre)
        {
            return 0;
        }

        if (!remoteHasPre && currentHasPre)
        {
            return 1;
        }

        if (remoteHasPre && !currentHasPre)
        {
            return -1;
        }

        return ComparePreRelease(remoteVer.PreRelease!, currentVer.PreRelease!);
    }

    /// <summary>
    /// Parses a 64-hex SHA256 checksum for <paramref name="targetFileName"/> from a SHA256SUMS.txt payload.
    /// Supports GNU coreutils ("&lt;hex&gt;  file", "&lt;hex&gt; *file", "&lt;hex&gt;  ./dir/file") and BSD ("SHA256 (file) = &lt;hex&gt;") lines.
    /// </summary>
    public static bool TryParseSha256FromSumsText(
        string? sumsText,
        string targetFileName,
        out string sha256Hex)
    {
        sha256Hex = string.Empty;
        if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(targetFileName))
        {
            return false;
        }

        string expectedName = Path.GetFileName(targetFileName.Trim());
        if (string.IsNullOrEmpty(expectedName))
        {
            return false;
        }

        using var reader = new StringReader(sumsText);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            // BSD format: SHA256 (KidGuard_Setup_Public.exe) = <64-hex>
            if (line.StartsWith("SHA256", StringComparison.OrdinalIgnoreCase))
            {
                int openParen = line.IndexOf('(');
                int closeParen = line.IndexOf(')');
                int eqIdx = line.IndexOf('=');
                if (openParen >= 0 && closeParen > openParen && eqIdx > closeParen)
                {
                    string fileToken = line[(openParen + 1)..closeParen].Trim().TrimStart('*');
                    string hashToken = line[(eqIdx + 1)..].Trim();
                    if (MatchesTargetFileName(fileToken, expectedName) && IsValidSha256Hex(hashToken))
                    {
                        sha256Hex = hashToken.ToLowerInvariant();
                        return true;
                    }
                }

                continue;
            }

            // GNU coreutils / PowerShell format: <64-hex>  [*][./path/]KidGuard_Setup_Public.exe
            int firstWhitespace = line.IndexOfAny([' ', '\t']);
            if (firstWhitespace <= 0)
            {
                continue;
            }

            string candidateHash = line[..firstWhitespace].Trim();
            if (!IsValidSha256Hex(candidateHash))
            {
                continue;
            }

            string remainder = line[(firstWhitespace + 1)..].Trim();
            if (remainder.StartsWith('*'))
            {
                remainder = remainder[1..].Trim();
            }

            if (MatchesTargetFileName(remainder, expectedName))
            {
                sha256Hex = candidateHash.ToLowerInvariant();
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Scores a GitHub release asset name for public Windows PC installer selection.
    /// Supports both versioned names (e.g. KidGuard_Setup_Public_v3.2.6.exe) and legacy KidGuard_Setup_Public.exe.
    /// </summary>
    public static int ScorePublicInstallerAsset(string? assetName, string? remoteVersion)
    {
        if (string.IsNullOrWhiteSpace(assetName))
        {
            return 0;
        }

        string trimmed = assetName.Trim();
        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        string normalizedVer = NormalizeVersionLabel(remoteVersion ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(normalizedVer))
        {
            if (trimmed.Equals($"KidGuard_Setup_Public_v{normalizedVer}.exe", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals($"KidGuard_Setup_Public-{normalizedVer}.exe", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals($"KidGuard_Setup_Public_{normalizedVer}.exe", StringComparison.OrdinalIgnoreCase))
            {
                return 100;
            }
        }

        if (trimmed.Equals(PreferredInstallerAssetName, StringComparison.OrdinalIgnoreCase))
        {
            return 80;
        }

        if (trimmed.StartsWith("KidGuard_Setup_Public", StringComparison.OrdinalIgnoreCase))
        {
            return 60;
        }

        return 0;
    }

    /// <summary>
    /// Parses a GitHub Releases API asset digest string (e.g. "sha256:abcdef...").
    /// </summary>
    public static bool TryParseGitHubDigest(string? digest, out string sha256Hex)
    {
        sha256Hex = string.Empty;
        if (string.IsNullOrWhiteSpace(digest))
        {
            return false;
        }

        string trimmed = digest.Trim();
        const string prefix = "sha256:";
        if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[prefix.Length..].Trim();
        }

        if (!IsValidSha256Hex(trimmed))
        {
            return false;
        }

        sha256Hex = trimmed.ToLowerInvariant();
        return true;
    }

    public void Dispose()
    {
        _apiClient.Dispose();
        _downloadClient.Dispose();
        _checkGate.Dispose();
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var client = Ipv4HttpClientFactory.Create(timeout);
        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("KidGuard-PC", KidGuardConstants.AppVersion));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private void WriteAutoUpdateLog(string message)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_logPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {message}{Environment.NewLine}";
            File.AppendAllText(_logPath, line, Utf8NoBom);
        }
        catch
        {
            // Best-effort diagnostic log
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup failures
        }
    }

    private static string NormalizeVersionLabel(string rawTag)
    {
        string cleaned = rawTag.Trim().TrimStart('v', 'V');
        int plusIdx = cleaned.IndexOf('+');
        if (plusIdx >= 0)
        {
            cleaned = cleaned[..plusIdx];
        }

        return cleaned.Trim();
    }

    private static string SanitizeFileNameSegment(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char ch in value)
        {
            if (char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_')
            {
                sb.Append(ch);
            }
        }

        return sb.Length > 0 ? sb.ToString() : "latest";
    }

    private static bool MatchesTargetFileName(string candidatePath, string expectedFileName)
    {
        if (string.IsNullOrWhiteSpace(candidatePath))
        {
            return false;
        }

        string cleaned = candidatePath.Trim().Trim('"');
        if (cleaned.Equals(expectedFileName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string normalizedSeparators = cleaned.Replace('/', '\\');
        string baseName = Path.GetFileName(normalizedSeparators);
        return baseName.Equals(expectedFileName, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsValidSha256Hex(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 64)
        {
            return false;
        }

        foreach (char ch in value)
        {
            bool isHex = (ch >= '0' && ch <= '9')
                || (ch >= 'a' && ch <= 'f')
                || (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct SemVerParts(int Major, int Minor, int Patch, int Revision, string? PreRelease);

    private static bool TryParseSemVer(string? raw, out SemVerParts parts)
    {
        parts = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string cleaned = raw.Trim().TrimStart('v', 'V');
        int plusIdx = cleaned.IndexOf('+');
        if (plusIdx >= 0)
        {
            cleaned = cleaned[..plusIdx];
        }

        string? preRelease = null;
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx >= 0)
        {
            preRelease = cleaned[(dashIdx + 1)..].Trim();
            cleaned = cleaned[..dashIdx];
        }

        string[] segments = cleaned.Split('.', StringSplitOptions.None);
        if (segments.Length is < 2 or > 4)
        {
            return false;
        }

        int[] nums = new int[4];
        for (int i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.None, CultureInfo.InvariantCulture, out int num) || num < 0)
            {
                return false;
            }

            nums[i] = num;
        }

        parts = new SemVerParts(nums[0], nums[1], nums[2], nums[3], string.IsNullOrEmpty(preRelease) ? null : preRelease);
        return true;
    }

    private static int ComparePreRelease(string left, string right)
    {
        string[] leftParts = left.Split('.');
        string[] rightParts = right.Split('.');
        int count = Math.Min(leftParts.Length, rightParts.Length);

        for (int i = 0; i < count; i++)
        {
            bool leftIsNum = int.TryParse(leftParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int leftNum);
            bool rightIsNum = int.TryParse(rightParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int rightNum);

            int cmp;
            if (leftIsNum && rightIsNum)
            {
                cmp = leftNum.CompareTo(rightNum);
            }
            else if (leftIsNum)
            {
                cmp = -1;
            }
            else if (rightIsNum)
            {
                cmp = 1;
            }
            else
            {
                cmp = string.Compare(leftParts[i], rightParts[i], StringComparison.OrdinalIgnoreCase);
            }

            if (cmp != 0)
            {
                return cmp;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }
}
