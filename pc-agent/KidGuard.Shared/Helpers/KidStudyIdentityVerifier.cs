using System.Globalization;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Process metadata collected from the local machine (or mocked in unit tests) to verify genuine KidStudy identity.
/// </summary>
public sealed record KidStudyProcessCandidate(
    int ProcessId,
    int ParentProcessId,
    int SessionId,
    string ProcessName,
    string ExecutablePath,
    DateTime StartTimeUtc,
    bool HasVerifiedRuntimeLayout,
    bool IsListeningOnKidStudyPort,
    string? ExecutableSha256 = null,
    bool HasValidAuthenticodeSignature = false);

/// <summary>
/// Snapshot of verified KidStudy processes currently observed on the machine.
/// </summary>
public sealed record KidStudyProcessSnapshot(
    bool HasVerifiedKidStudyBackend,
    bool HasActiveUserWindow,
    int ActiveWindowsSessionId,
    IReadOnlyList<int> VerifiedProcessIds,
    string? VerifiedInstallDirectory = null,
    bool HasUnverifiedSuspiciousProcess = false)
{
    public static readonly KidStudyProcessSnapshot Empty = new(
        HasVerifiedKidStudyBackend: false,
        HasActiveUserWindow: false,
        ActiveWindowsSessionId: -1,
        VerifiedProcessIds: [],
        VerifiedInstallDirectory: null,
        HasUnverifiedSuspiciousProcess: false);
}

/// <summary>
/// Optional pinned integrity policy for KidStudy installation verification.
/// </summary>
public sealed record KidStudyVerificationPolicy(
    IReadOnlyCollection<string>? AllowedInstallRoots = null,
    IReadOnlyCollection<string>? AllowedExecutableSha256s = null,
    bool RequireAuthenticodeSignature = false);

/// <summary>
/// Context describing the current foreground window for KidStudy exemption checks.
/// </summary>
public sealed record KidStudyForegroundContext(
    string? ProcessName,
    int ProcessId,
    int WindowsSessionId,
    string? WindowTitle,
    string? ActiveBrowserUrl,
    bool IsBrowserProcess,
    bool HasVerifiedBackendInSameSession,
    IReadOnlyCollection<int>? VerifiedBackendPids);

/// <summary>
/// Multi-signal identity verifier for KidStudy (KG-AI-05).
/// Never relies solely on process name, window title substring, generic localhost, or broad browser/python exemptions.
/// </summary>
public static class KidStudyIdentityVerifier
{
    public const int KidStudyPort = 8756;

    /// <summary>
    /// Verifies that <paramref name="url"/> strictly targets the local KidStudy HTTP endpoint
    /// (<c>http://127.0.0.1:8756/...</c> or <c>http://localhost:8756/...</c>).
    /// Rejects other localhost ports, HTTPS spoofs, and external URLs containing "kidstudy" or "127.0.0.1:8756" in path/query.
    /// </summary>
    public static bool IsStrictKidStudyLoopbackUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        string candidate = url.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal))
        {
            if (candidate.StartsWith("127.0.0.1:8756", StringComparison.OrdinalIgnoreCase)
                || candidate.StartsWith("localhost:8756", StringComparison.OrdinalIgnoreCase))
            {
                candidate = "http://" + candidate;
            }
            else
            {
                return false;
            }
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (uri.Port != KidStudyPort)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        string host = uri.Host.Trim().ToLowerInvariant();
        return host is "127.0.0.1" or "localhost";
    }

    /// <summary>
    /// Verifies whether a candidate OS process is a legitimate KidStudy launcher or its embedded runtime Python backend.
    /// Never blindly trusts a bare process name like <c>KidStudy.exe</c> or arbitrary <c>python.exe</c>.
    /// </summary>
    public static bool IsVerifiedKidStudyProcess(
        KidStudyProcessCandidate? candidate,
        KidStudyVerificationPolicy? policy = null)
    {
        if (candidate is null)
        {
            return false;
        }

        if (candidate.ProcessId <= 0 || candidate.SessionId <= 0)
        {
            return false;
        }

        if (candidate.StartTimeUtc == default || candidate.StartTimeUtc > DateTime.UtcNow.AddMinutes(5))
        {
            return false;
        }

        string normalizedProc = NormalizeProcessName(candidate.ProcessName);
        string fullPath = (candidate.ExecutablePath ?? string.Empty).Trim();
        if (normalizedProc.Length == 0 || fullPath.Length == 0 || !Path.IsPathRooted(fullPath))
        {
            return false;
        }

        bool isLauncher = string.Equals(normalizedProc, "kidstudy", StringComparison.Ordinal);
        bool isEmbeddedPython = normalizedProc is "python" or "pythonw";
        if (!isLauncher && !isEmbeddedPython)
        {
            return false;
        }

        if (isEmbeddedPython)
        {
            // Generic system python.exe / pythonw.exe is NEVER trusted unless located inside a verified KidStudy runtime folder
            // AND serving the KidStudy loopback port (or holding verified layout).
            string? dir = Path.GetDirectoryName(fullPath);
            string dirName = Path.GetFileName(dir ?? string.Empty);
            if (!string.Equals(dirName, "runtime", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!candidate.HasVerifiedRuntimeLayout)
            {
                return false;
            }

            if (!candidate.IsListeningOnKidStudyPort && candidate.ParentProcessId <= 0)
            {
                return false;
            }
        }
        else
        {
            // Launcher KidStudy.exe MUST have verified sibling runtime layout (runtime\kidstudy.zip + runtime\python*.dll)
            // so a renamed game copied to Downloads\KidStudy.exe is rejected.
            if (!candidate.HasVerifiedRuntimeLayout)
            {
                return false;
            }
        }

        if (policy is not null)
        {
            if (policy.RequireAuthenticodeSignature && !candidate.HasValidAuthenticodeSignature)
            {
                return false;
            }

            if (policy.AllowedInstallRoots is { Count: > 0 })
            {
                bool underAllowedRoot = false;
                foreach (string root in policy.AllowedInstallRoots)
                {
                    if (string.IsNullOrWhiteSpace(root))
                    {
                        continue;
                    }

                    string normalizedRoot = root.Trim().TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                    if (fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        underAllowedRoot = true;
                        break;
                    }
                }

                if (!underAllowedRoot)
                {
                    return false;
                }
            }

            if (isLauncher && policy.AllowedExecutableSha256s is { Count: > 0 })
            {
                string actualHash = (candidate.ExecutableSha256 ?? string.Empty).Trim();
                bool hashMatch = actualHash.Length == 64
                    && policy.AllowedExecutableSha256s.Any(h =>
                        string.Equals(h?.Trim(), actualHash, StringComparison.OrdinalIgnoreCase));
                if (!hashMatch)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Checks whether a browser tab is an authentic KidStudy study tab.
    /// Requires BOTH an active verified KidStudy backend in the same Windows user session AND a strict
    /// <c>http://127.0.0.1:8756</c> / <c>http://localhost:8756</c> URL.
    /// Window titles containing "KidStudy" alone are NEVER sufficient.
    /// </summary>
    public static bool IsVerifiedBrowserKidStudyTab(
        bool isBrowserProcess,
        string? activeBrowserUrl,
        bool hasVerifiedBackendInSameSession)
    {
        if (!isBrowserProcess || !hasVerifiedBackendInSameSession)
        {
            return false;
        }

        return IsStrictKidStudyLoopbackUrl(activeBrowserUrl);
    }

    /// <summary>
    /// Evaluates whether the current foreground window should be exempted as verified KidStudy activity.
    /// Never exempts entire browsers, generic localhost, generic Python, WebView2, or spoofed window titles.
    /// </summary>
    public static bool IsVerifiedKidStudyForeground(KidStudyForegroundContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.IsBrowserProcess)
        {
            return IsVerifiedBrowserKidStudyTab(
                isBrowserProcess: true,
                activeBrowserUrl: context.ActiveBrowserUrl,
                hasVerifiedBackendInSameSession: context.HasVerifiedBackendInSameSession);
        }

        if (context.ProcessId > 0
            && context.HasVerifiedBackendInSameSession
            && context.VerifiedBackendPids is not null
            && context.VerifiedBackendPids.Contains(context.ProcessId))
        {
            string normalizedProc = NormalizeProcessName(context.ProcessName);
            return string.Equals(normalizedProc, "kidstudy", StringComparison.Ordinal);
        }

        return false;
    }

    /// <summary>
    /// Verifies on-disk KidStudy layout next to an executable path (<c>KidStudy.exe</c> or <c>runtime\python*.exe</c>).
    /// Expects <c>runtime\kidstudy.zip</c> and at least one <c>runtime\python*.dll</c>.
    /// </summary>
    public static bool VerifyInstallDirectoryLayout(string? executablePath, out string? installRoot)
    {
        installRoot = null;
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return false;
        }

        try
        {
            string? dir = Path.GetDirectoryName(executablePath.Trim());
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return false;
            }

            string dirName = Path.GetFileName(dir);
            string candidateRoot;
            string runtimeDir;
            if (string.Equals(dirName, "runtime", StringComparison.OrdinalIgnoreCase))
            {
                runtimeDir = dir;
                candidateRoot = Directory.GetParent(dir)?.FullName ?? string.Empty;
            }
            else
            {
                candidateRoot = dir;
                runtimeDir = Path.Combine(dir, "runtime");
            }

            if (string.IsNullOrWhiteSpace(candidateRoot) || !Directory.Exists(runtimeDir))
            {
                return false;
            }

            string zipPath = Path.Combine(runtimeDir, "kidstudy.zip");
            string launcherPath = Path.Combine(candidateRoot, "KidStudy.exe");
            if (!File.Exists(zipPath) || !File.Exists(launcherPath))
            {
                return false;
            }

            bool hasPythonDll = Directory.EnumerateFiles(runtimeDir, "python*.dll", SearchOption.TopDirectoryOnly).Any();
            if (!hasPythonDll)
            {
                return false;
            }

            installRoot = candidateRoot;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string NormalizeProcessName(string? processName)
    {
        string normalized = (processName ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.EndsWith(".exe", StringComparison.Ordinal))
        {
            normalized = normalized[..^4];
        }

        return normalized;
    }
}
