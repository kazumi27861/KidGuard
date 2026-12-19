using System.Diagnostics;
using KidGuard.Shared.Constants;

namespace KidGuard.Service.Services;

/// <summary>
/// Monitors KidGuard.Tray and relaunches it inside the active desktop session via Scheduled Task if terminated.
/// </summary>
internal static class TrayWatchdog
{
    public static void EnsureTrayRunning(ILogger logger)
    {
        if (IsProcessRunning(KidGuardConstants.TrayProcessName))
        {
            return;
        }

        // Only launch the Tray UI when an interactive desktop shell (explorer.exe) is present
        if (!IsProcessRunning("explorer"))
        {
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("/run");
            startInfo.ArgumentList.Add("/tn");
            startInfo.ArgumentList.Add(KidGuardConstants.TrayStartupTaskName);

            using Process? process = Process.Start(startInfo);
            if (process is not null)
            {
                process.WaitForExit(5000);
                if (process.ExitCode == 0)
                {
                    logger.LogWarning("KidGuard.Tray was not running; triggered Scheduled Task '{TaskName}'.",
                        KidGuardConstants.TrayStartupTaskName);
                }
                else
                {
                    string err = process.StandardError.ReadToEnd().Trim();
                    logger.LogDebug("schtasks /run {TaskName} exited with code {Code}: {Err}",
                        KidGuardConstants.TrayStartupTaskName,
                        process.ExitCode,
                        err);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to invoke Scheduled Task '{TaskName}'.", KidGuardConstants.TrayStartupTaskName);
        }
    }

    private static bool IsProcessRunning(string processName)
    {
        Process[] processes = Process.GetProcessesByName(processName);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (Process proc in processes)
            {
                proc.Dispose();
            }
        }
    }
}
