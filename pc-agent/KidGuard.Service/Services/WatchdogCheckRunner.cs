using System.Diagnostics;
using System.ServiceProcess;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

public enum ServiceStartModeKind
{
    Unknown,
    Automatic,
    Manual,
    Disabled
}

public enum ServiceRunStateKind
{
    Unknown,
    Running,
    Stopped,
    Other
}

/// <summary>
/// Abstraction over Windows SCM queries and <c>sc.exe</c> recovery/start operations so
/// <see cref="WatchdogCheckRunner"/> can be unit-tested without modifying the host OS.
/// </summary>
public interface IServiceControllerFacade
{
    ServiceStartModeKind GetStartMode(string serviceName);
    ServiceRunStateKind GetRunState(string serviceName);
    bool SetStartModeAutomatic(string serviceName);
    bool StartService(string serviceName);
}

/// <summary>
/// Lightweight <c>--watchdog-check</c> entrypoint executed by the <c>KidGuardSystemWatchdog</c>
/// Scheduled Task (running as <c>NT AUTHORITY\SYSTEM</c>). Completes in &lt;200ms with no console window.
/// </summary>
public static class WatchdogCheckRunner
{
    public const string WatchdogTaskName = "KidGuardSystemWatchdog";

    public static int Run(
        IServiceControllerFacade facade,
        MaintenanceUnlockState unlockState,
        BypassEventLogger? bypassLogger = null,
        bool auditOnlyModeEnabled = false,
        string? serviceName = null)
    {
        ArgumentNullException.ThrowIfNull(facade);
        ArgumentNullException.ThrowIfNull(unlockState);

        if (unlockState.IsCurrentlyUnlocked(out _, out _))
        {
            return 0;
        }

        string targetService = string.IsNullOrWhiteSpace(serviceName)
            ? KidGuardConstants.ServiceName
            : serviceName;

        ServiceStartModeKind startMode = facade.GetStartMode(targetService);
        if (startMode is ServiceStartModeKind.Disabled or ServiceStartModeKind.Manual)
        {
            facade.SetStartModeAutomatic(targetService);
        }

        ServiceRunStateKind runState = facade.GetRunState(targetService);
        if (runState == ServiceRunStateKind.Stopped)
        {
            facade.StartService(targetService);
            bypassLogger?.TryLog(
                auditOnlyModeEnabled,
                "service_stopped",
                $"KidGuardSystemWatchdog restarted stopped service '{targetService}'.",
                severity: "warn");
        }

        return 0;
    }

    public static void EnsureServiceRecoveryConfigured(ILogger? logger = null, string? serviceName = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string targetService = string.IsNullOrWhiteSpace(serviceName)
            ? KidGuardConstants.ServiceName
            : serviceName;

        TryRunSc(["failure", targetService, "reset=", "0", "actions=", "restart/1000/restart/1000/restart/1000"], logger);
        TryRunSc(["failureflag", targetService, "1"], logger);
    }

    private static void TryRunSc(string[] args, ILogger? logger)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "sc.exe",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using Process? proc = Process.Start(startInfo);
            proc?.WaitForExit(3000);
        }
        catch (Exception ex)
        {
            logger?.LogDebug(ex, "sc.exe command failed during recovery configuration.");
        }
    }
}

public sealed class WindowsServiceControllerFacade : IServiceControllerFacade
{
    public ServiceStartModeKind GetStartMode(string serviceName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return ServiceStartModeKind.Unknown;
        }

        try
        {
            using var sc = new ServiceController(serviceName);
            return sc.StartType switch
            {
                ServiceStartMode.Automatic => ServiceStartModeKind.Automatic,
                ServiceStartMode.Manual => ServiceStartModeKind.Manual,
                ServiceStartMode.Disabled => ServiceStartModeKind.Disabled,
                _ => ServiceStartModeKind.Unknown
            };
        }
        catch
        {
            return ServiceStartModeKind.Unknown;
        }
    }

    public ServiceRunStateKind GetRunState(string serviceName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return ServiceRunStateKind.Unknown;
        }

        try
        {
            using var sc = new ServiceController(serviceName);
            return sc.Status switch
            {
                ServiceControllerStatus.Running => ServiceRunStateKind.Running,
                ServiceControllerStatus.Stopped => ServiceRunStateKind.Stopped,
                _ => ServiceRunStateKind.Other
            };
        }
        catch
        {
            return ServiceRunStateKind.Unknown;
        }
    }

    public bool SetStartModeAutomatic(string serviceName)
    {
        return RunProcess("sc.exe", ["config", serviceName, "start=", "auto"]);
    }

    public bool StartService(string serviceName)
    {
        return RunProcess("sc.exe", ["start", serviceName]);
    }

    private static bool RunProcess(string fileName, string[] args)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in args)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using Process? proc = Process.Start(startInfo);
            if (proc is null)
            {
                return false;
            }

            proc.WaitForExit(5000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
