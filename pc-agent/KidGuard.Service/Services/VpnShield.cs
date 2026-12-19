using System.Diagnostics;
using System.ServiceProcess;

namespace KidGuard.Service.Services;

/// <summary>
/// Actively scans and terminates known VPN/proxy client processes (exact process-name match)
/// while blockVpnAndProxy is enabled and neither Parent Mode nor Protection Unlock is active.
/// </summary>
public static class VpnShield
{
    private const string CloudflareWarpServiceName = "CloudflareWARP";

    private static readonly HashSet<string> BlockedVpnProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cloudflare-warp",
        "warp-svc",
        "protonvpn",
        "protonvpnservice",
        "psiphon3",
        "psiphon",
        "hotspotshield",
        "windscribe",
        "nordvpn",
        "tor",
        "ultrasurf"
    };

    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "KidGuard.Service",
        "KidGuard.Tray",
        "explorer",
        "svchost",
        "csrss",
        "wininit",
        "services",
        "lsass",
        "dwm",
        "System",
        "Idle",
        "chrome",
        "msedge",
        "firefox",
        "brave",
        "coccoc"
    };

    /// <summary>
    /// Scans running processes and terminates exact-matching VPN/proxy applications immediately.
    /// Stops the CloudflareWARP Windows service first when warp-svc/cloudflare-warp is detected.
    /// Returns the list of terminated process names.
    /// </summary>
    public static IReadOnlyList<string> ScanAndKillVpnProcesses(ILogger logger)
    {
        var killed = new List<string>();
        Process[] processes;

        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to enumerate processes in VpnShield.");
            return killed;
        }

        bool warpServiceStopAttempted = false;

        foreach (Process process in processes)
        {
            try
            {
                string name = process.ProcessName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || ProtectedProcessNames.Contains(name))
                {
                    continue;
                }

                if (!BlockedVpnProcessNames.Contains(name))
                {
                    continue;
                }

                if (!warpServiceStopAttempted
                    && (name.Equals("warp-svc", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("cloudflare-warp", StringComparison.OrdinalIgnoreCase)))
                {
                    warpServiceStopAttempted = true;
                    TryStopCloudflareWarpService(logger);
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
                logger.LogWarning("VpnShield terminated VPN/proxy process '{ProcessName}' (PID {Pid}).", name, process.Id);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to inspect or kill process in VpnShield.");
            }
            finally
            {
                process.Dispose();
            }
        }

        return killed;
    }

    private static void TryStopCloudflareWarpService(ILogger logger)
    {
        try
        {
            using var service = new ServiceController(CloudflareWarpServiceName);
            if (service.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
            {
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                logger.LogWarning("VpnShield stopped Windows Service '{ServiceName}'.", CloudflareWarpServiceName);
            }
        }
        catch (InvalidOperationException)
        {
            // Service not installed on this machine
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not stop Windows Service '{ServiceName}' cleanly; falling back to Process.Kill.", CloudflareWarpServiceName);
        }
    }
}
