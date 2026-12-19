using System.Diagnostics;

namespace KidGuard.Service.Services;

/// <summary>
/// Actively blocks uninstaller tools (including Your Uninstaller!, Revo, IObit, HiBit, Geek, and Inno unins000) while protection is locked.
/// </summary>
public static class UninstallerShield
{
    private static readonly string[] BlockedProcessSubstrings =
    [
        "ursoftware",
        "youruninstaller",
        "yuruninstaller",
        "your uninstaller",
        "hibituninstaller",
        "revounin",
        "revouninpro",
        "iobituninstaller",
        "bcuninstaller",
        "geekuninstaller",
        "uninstalltool",
        "wiseprogramuninstaller",
        "unins000"
    ];

    private static readonly string[] ExactBlockedProcessNames =
    [
        "geek"
    ];

    private static readonly string[] BlockedWindowTitleSubstrings =
    [
        "your uninstaller",
        "hibit uninstaller",
        "revo uninstaller",
        "iobit uninstaller",
        "geek uninstaller",
        "bulk crap uninstaller",
        "uninstall tool",
        "wise program uninstaller"
    ];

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
        "coccoc",
        "opera"
    };

    /// <summary>
    /// Scans running processes and terminates matching uninstaller tools immediately.
    /// Returns the list of terminated process names.
    /// </summary>
    public static IReadOnlyList<string> ScanAndKillUninstallers(ILogger logger)
    {
        var killed = new List<string>();
        Process[] processes;

        try
        {
            processes = Process.GetProcesses();
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to enumerate processes in UninstallerShield.");
            return killed;
        }

        foreach (Process process in processes)
        {
            try
            {
                string name = process.ProcessName ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name) || ProtectedProcessNames.Contains(name))
                {
                    continue;
                }

                string title = string.Empty;
                try
                {
                    title = process.MainWindowTitle ?? string.Empty;
                }
                catch
                {
                    // Some processes restrict MainWindowTitle inspection
                }

                if (!IsBlockedUninstaller(name, title))
                {
                    continue;
                }

                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    process.Kill();
                }

                killed.Add(name);
                logger.LogWarning("UninstallerShield terminated process '{ProcessName}' (PID {Pid}).", name, process.Id);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Failed to inspect or kill process in UninstallerShield.");
            }
            finally
            {
                process.Dispose();
            }
        }

        return killed;
    }

    private static bool IsBlockedUninstaller(string processName, string windowTitle)
    {
        foreach (string exact in ExactBlockedProcessNames)
        {
            if (processName.Equals(exact, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (string token in BlockedProcessSubstrings)
        {
            if (processName.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(windowTitle))
        {
            foreach (string phrase in BlockedWindowTitleSubstrings)
            {
                if (windowTitle.Contains(phrase, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
