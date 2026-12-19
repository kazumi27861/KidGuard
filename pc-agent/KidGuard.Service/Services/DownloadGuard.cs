using System.Diagnostics;
using KidGuard.Shared.Helpers;

namespace KidGuard.Service.Services;

/// <summary>
/// Represents an untrusted executable terminated by <see cref="DownloadGuard"/>.
/// </summary>
public sealed record BlockedDownloadProcess(
    string FileName,
    string NormalizedPath,
    string FileSha256 = "",
    string SourceLabel = "Downloads");

/// <summary>
/// Scans user-mode processes every 1.5s and terminates untrusted executables/scripts launched
/// directly from Downloads folders or removable USB drives while protection is active.
/// </summary>
public static class DownloadGuard
{
    private const string KidGuardInstallPrefix = @"C:\Program Files\KidGuard\";

    private static readonly HashSet<string> TargetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe",
        ".msi",
        ".bat",
        ".cmd",
        ".vbs",
        ".ps1"
    };

    /// <summary>
    /// Inspects user-mode processes and kills executables matching untrusted Downloads/USB rules
    /// unless their SHA-256 hash is approved by <paramref name="isSha256Approved"/>.
    /// </summary>
    public static IReadOnlyList<BlockedDownloadProcess> ScanAndKillUntrustedDownloads(
        ILogger logger,
        Func<string, bool>? isSha256Approved = null)
    {
        var blocked = new List<BlockedDownloadProcess>();
        int currentPid = Environment.ProcessId;
        string systemTempPrefix = NormalizeDirectoryPrefix(Path.GetTempPath());
        string appBasePrefix = NormalizeDirectoryPrefix(AppContext.BaseDirectory);

        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to enumerate processes in DownloadGuard.");
            return blocked;
        }

        foreach (Process process in processes)
        {
            try
            {
                if (process.Id == currentPid || process.SessionId <= 0)
                {
                    continue;
                }

                string? fileName;
                try
                {
                    fileName = process.MainModule?.FileName;
                }
                catch
                {
                    // Protected, system, or exited process
                    continue;
                }

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    continue;
                }

                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(fileName);
                }
                catch
                {
                    continue;
                }

                if (!TryClassifyUntrustedDownloadOrUsbExecutable(fullPath, systemTempPrefix, appBasePrefix, out string sourceLabel))
                {
                    continue;
                }

                DownloadApprovalManager.TryComputeFileSha256(fullPath, out string sha256);
                if (!string.IsNullOrEmpty(sha256)
                    && isSha256Approved is not null
                    && isSha256Approved(sha256))
                {
                    logger.LogDebug(
                        "DownloadGuard skipped approved executable '{FilePath}' (PID {Pid}).",
                        fullPath,
                        process.Id);
                    continue;
                }

                if (!process.HasExited)
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                }

                string shortName = Path.GetFileName(fullPath);
                string normalizedPath = fullPath.ToLowerInvariant();
                blocked.Add(new BlockedDownloadProcess(shortName, normalizedPath, sha256, sourceLabel));
                logger.LogWarning(
                    "DownloadGuard terminated untrusted executable '{FilePath}' from {SourceLabel} (PID {Pid}).",
                    fullPath,
                    sourceLabel,
                    process.Id);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to inspect or kill process in DownloadGuard.");
            }
            finally
            {
                process.Dispose();
            }
        }

        return blocked;
    }

    public static bool IsUntrustedDownloadOrUsbExecutable(
        string fullPath,
        string systemTempPrefix,
        string appBasePrefix,
        Func<string, bool>? isRemovableDrive = null)
    {
        return TryClassifyUntrustedDownloadOrUsbExecutable(
            fullPath,
            systemTempPrefix,
            appBasePrefix,
            out _,
            isRemovableDrive);
    }

    public static bool TryClassifyUntrustedDownloadOrUsbExecutable(
        string fullPath,
        string systemTempPrefix,
        string appBasePrefix,
        out string sourceLabel,
        Func<string, bool>? isRemovableDrive = null)
    {
        sourceLabel = string.Empty;
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        string ext = Path.GetExtension(fullPath);
        if (!TargetExtensions.Contains(ext))
        {
            return false;
        }

        string fileName = Path.GetFileName(fullPath);
        if (fileName.StartsWith("KidGuard_Setup", StringComparison.OrdinalIgnoreCase)
            && ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (fullPath.StartsWith(KidGuardInstallPrefix, StringComparison.OrdinalIgnoreCase)
            || (!string.IsNullOrEmpty(appBasePrefix)
                && fullPath.StartsWith(appBasePrefix, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if ((!string.IsNullOrEmpty(systemTempPrefix)
                && fullPath.StartsWith(systemTempPrefix, StringComparison.OrdinalIgnoreCase))
            || fullPath.Contains(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (IsInsideUserDownloads(fullPath))
        {
            sourceLabel = "Downloads";
            return true;
        }

        Func<string, bool> removableCheck = isRemovableDrive ?? IsOnRemovableDrive;
        if (removableCheck(fullPath))
        {
            sourceLabel = "Ổ đĩa USB";
            return true;
        }

        return false;
    }

    private static bool IsInsideUserDownloads(string fullPath)
    {
        const string usersToken = @"\Users\";
        const string downloadsToken = @"\Downloads\";

        int usersIdx = fullPath.IndexOf(usersToken, StringComparison.OrdinalIgnoreCase);
        while (usersIdx >= 0)
        {
            int userStart = usersIdx + usersToken.Length;
            int slashAfterUser = fullPath.IndexOf('\\', userStart);
            if (slashAfterUser > userStart)
            {
                if (fullPath.AsSpan(slashAfterUser).StartsWith(downloadsToken, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            usersIdx = fullPath.IndexOf(usersToken, userStart, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static bool IsOnRemovableDrive(string fullPath)
    {
        try
        {
            string? root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrWhiteSpace(root) || root.Length < 2 || root[1] != ':')
            {
                return false;
            }

            var drive = new DriveInfo(root);
            return drive.DriveType == DriveType.Removable;
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizeDirectoryPrefix(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return trimmed + Path.DirectorySeparatorChar;
    }
}
