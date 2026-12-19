using System.Diagnostics;

namespace KidGuard.Service.Services;

/// <summary>
/// Actively scans and terminates unsupported browsers with built-in VPNs (Opera / Opera GX)
/// while blockExtraBrowsers is enabled and neither Parent Mode nor Protection Unlock is active.
/// </summary>
public static class ExtraBrowserShield
{
    private static readonly HashSet<string> BlockedExtraBrowserNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "opera",
        "opera_gx",
        "operagx"
    };

    /// <summary>
    /// Scans running processes and terminates exact-matching extra browsers (Opera / Opera GX).
    /// Returns the list of terminated process names.
    /// </summary>
    public static IReadOnlyList<string> ScanAndKillExtraBrowsers(ILogger logger)
    {
        var killed = new List<string>();
        Process[] processes;

        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to enumerate processes in ExtraBrowserShield.");
            return killed;
        }

        foreach (Process process in processes)
        {
            try
            {
                string name = process.ProcessName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || !BlockedExtraBrowserNames.Contains(name))
                {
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

                killed.Add(name);
                logger.LogWarning(
                    "ExtraBrowserShield terminated VPN-enabled browser '{ProcessName}' (PID {Pid}).",
                    name,
                    process.Id);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to inspect or terminate process in ExtraBrowserShield.");
            }
            finally
            {
                process.Dispose();
            }
        }

        return killed;
    }
}
