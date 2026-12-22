using System.Diagnostics;
using System.IO;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using Microsoft.Win32;

namespace KidGuard.Tray.Services;

/// <summary>
/// Manages Windows logon auto-startup for the KidGuard tray application via Registry Run entries
/// with safe fallback detection for the installer-configured Scheduled Task.
/// </summary>
public static class WindowsStartupManager
{
    private const string RunSubKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "KidGuardTray";

    /// <summary>
    /// Returns true when KidGuardService auto-startup is enabled in local config
    /// (since v3.2.0 KidGuardService launches KidGuard.Tray directly without Startup Apps entries).
    /// </summary>
    public static bool IsEnabled()
    {
        return LocalConfigManager.LoadOrCreate().AutoStartWithWindows;
    }

    /// <summary>
    /// Cleans up legacy HKCU/HKLM Run and Scheduled Task entries so KidGuard.Tray stays hidden
    /// from Windows Settings -> Startup Apps, and persists AutoStartWithWindows in local config.
    /// </summary>
    public static bool SetEnabled(bool enabled)
    {
        CleanupLegacyStartupEntries();
        LocalConfig config = LocalConfigManager.LoadOrCreate();
        config.AutoStartWithWindows = enabled;
        LocalConfigManager.Save(config);
        return config.AutoStartWithWindows == enabled;
    }

    /// <summary>
    /// Cleans up legacy HKCU/HKLM Run entries on upgrade from v3.1.x so KidGuard.Tray no longer
    /// appears in Windows Settings -> Startup Apps or Task Manager -> Startup apps.
    /// </summary>
    public static void EnsureEnabledOnFirstRunIfUnset(LocalConfig? localConfig = null)
    {
        _ = localConfig;
        CleanupLegacyStartupEntries();
    }

    public static void CleanupLegacyStartupEntries()
    {
        DeleteRegistryRunValue(Registry.CurrentUser);
        DeleteRegistryRunValue(Registry.LocalMachine);
        TrySetScheduledTaskEnabled(enabled: false);
    }

    private static bool IsExistingRunEntryValid(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return false;
        }

        string trimmed = rawValue.Trim();
        string exePath;
        if (trimmed.StartsWith('"'))
        {
            int closingQuote = trimmed.IndexOf('"', 1);
            exePath = closingQuote > 1 ? trimmed[1..closingQuote] : trimmed.Trim('"');
        }
        else
        {
            int autostartIdx = trimmed.IndexOf(" --autostart", StringComparison.OrdinalIgnoreCase);
            exePath = autostartIdx > 0 ? trimmed[..autostartIdx].Trim() : trimmed;
        }

        return File.Exists(exePath);
    }

    private static string? GetExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
        {
            return Environment.ProcessPath;
        }

        try
        {
            using Process current = Process.GetCurrentProcess();
            return current.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasRegistryRunEntry(RegistryKey rootKey)
    {
        return !string.IsNullOrWhiteSpace(GetRegistryRunValue(rootKey));
    }

    private static string? GetRegistryRunValue(RegistryKey rootKey)
    {
        try
        {
            using RegistryKey? runKey = rootKey.OpenSubKey(RunSubKeyPath, writable: false);
            return runKey?.GetValue(RunValueName) as string;
        }
        catch
        {
            return null;
        }
    }

    private static void SetRegistryRunValue(RegistryKey rootKey, string quotedPath)
    {
        try
        {
            using RegistryKey? runKey = rootKey.CreateSubKey(RunSubKeyPath, writable: true);
            runKey?.SetValue(RunValueName, quotedPath, RegistryValueKind.String);
        }
        catch
        {
            // Ignore registry permission errors in restricted user contexts
        }
    }

    private static void DeleteRegistryRunValue(RegistryKey rootKey)
    {
        try
        {
            using RegistryKey? runKey = rootKey.OpenSubKey(RunSubKeyPath, writable: true);
            runKey?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore permission or missing-key errors (e.g., HKLM without Administrator rights)
        }
    }

    private static bool IsScheduledTaskEnabled()
    {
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
            startInfo.ArgumentList.Add("/query");
            startInfo.ArgumentList.Add("/tn");
            startInfo.ArgumentList.Add(KidGuardConstants.TrayStartupTaskName);
            startInfo.ArgumentList.Add("/xml");

            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return false;
            }

            string xmlOutput = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(3000) || process.ExitCode != 0)
            {
                return false;
            }

            return !xmlOutput.Contains("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static void TrySetScheduledTaskEnabled(bool enabled)
    {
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
            startInfo.ArgumentList.Add("/change");
            startInfo.ArgumentList.Add("/tn");
            startInfo.ArgumentList.Add(KidGuardConstants.TrayStartupTaskName);
            startInfo.ArgumentList.Add(enabled ? "/enable" : "/disable");

            using Process? process = Process.Start(startInfo);
            process?.WaitForExit(3000);
        }
        catch
        {
            // Safe fallback if Scheduled Task does not exist or requires elevation
        }
    }
}
