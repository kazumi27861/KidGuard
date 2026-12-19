using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace KidGuard.Service.Services;

/// <summary>
/// Writes Windows Group Policy registry keys and Firefox policies.json to disable DNS-over-HTTPS (DoH),
/// built-in DNS clients, Guest Mode, and Incognito/Private browsing across Chrome, Edge, Brave, Cốc Cốc, and Firefox.
/// </summary>
internal static class BrowserPolicyManager
{
    private const string FirefoxPolicyPath = @"SOFTWARE\Policies\Mozilla\Firefox";
    private const string FirefoxDohPolicyPath = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";
    private const string KidGuardMarkerFileName = ".kidguard_managed";

    private static readonly (string Name, string RegistryPath, string IncognitoValueName)[] ChromiumBrowsers =
    [
        ("Chrome", @"SOFTWARE\Policies\Google\Chrome", "IncognitoModeAvailability"),
        ("Edge", @"SOFTWARE\Policies\Microsoft\Edge", "InPrivateModeAvailability"),
        ("Brave", @"SOFTWARE\Policies\BraveSoftware\Brave", "IncognitoModeAvailability"),
        ("CocCoc", @"SOFTWARE\Policies\CocCoc\Browser", "IncognitoModeAvailability")
    ];

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static bool _lastBlockIncognito = true;

    public static void DisableBrowserDoH(ILogger logger)
    {
        try
        {
            foreach ((_, string registryPath, _) in ChromiumBrowsers)
            {
                SetChromiumDnsAndGuestPolicies(registryPath);
            }

            SetFirefoxDohRegistryPolicy();
            EnsureFirefoxPoliciesJson(_lastBlockIncognito, logger);

            logger.LogInformation(
                "Browser DoH, built-in DNS, and Guest Mode policies enforced (Chrome, Edge, Brave, CocCoc, Firefox).");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            logger.LogWarning(ex, "Insufficient privileges to write browser DoH policies under HKLM.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unexpected error applying browser DoH policies.");
        }
    }

    public static void ApplyIncognitoPolicy(bool blockIncognito, ILogger logger)
    {
        _lastBlockIncognito = blockIncognito;

        try
        {
            if (blockIncognito)
            {
                foreach ((_, string registryPath, string incognitoValueName) in ChromiumBrowsers)
                {
                    using RegistryKey key = Registry.LocalMachine.CreateSubKey(registryPath, writable: true);
                    key.SetValue(incognitoValueName, 1, RegistryValueKind.DWord);
                }

                using (RegistryKey firefoxKey = Registry.LocalMachine.CreateSubKey(FirefoxPolicyPath, writable: true))
                {
                    firefoxKey.SetValue("DisablePrivateBrowsing", 1, RegistryValueKind.DWord);
                }

                EnsureFirefoxPoliciesJson(blockIncognito: true, logger);
                logger.LogInformation(
                    "Browser Incognito/Private browsing disabled via HKLM & Firefox policies (Chrome, Edge, Brave, CocCoc, Firefox).");
            }
            else
            {
                foreach ((_, string registryPath, string incognitoValueName) in ChromiumBrowsers)
                {
                    DeleteRegistryValueIfExists(registryPath, incognitoValueName);
                }

                DeleteRegistryValueIfExists(FirefoxPolicyPath, "DisablePrivateBrowsing");
                EnsureFirefoxPoliciesJson(blockIncognito: false, logger);
                logger.LogInformation(
                    "Browser Incognito/Private browsing policies removed (Chrome, Edge, Brave, CocCoc, Firefox).");
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            logger.LogWarning(ex, "Insufficient privileges to update browser Incognito policies under HKLM.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unexpected error applying browser Incognito policies.");
        }
    }

    /// <summary>
    /// Removes all KidGuard-managed browser Registry policies and marker-guarded Firefox distribution policies.json files.
    /// </summary>
    public static void RestoreDefaults(ILogger logger)
    {
        try
        {
            foreach ((_, string registryPath, string incognitoValueName) in ChromiumBrowsers)
            {
                DeleteRegistryValueIfExists(registryPath, "DnsOverHttpsMode");
                DeleteRegistryValueIfExists(registryPath, "BuiltInDnsClientEnabled");
                DeleteRegistryValueIfExists(registryPath, incognitoValueName);
                DeleteRegistryValueIfExists(registryPath, "BrowserGuestModeEnabled");
            }

            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(FirefoxDohPolicyPath, throwOnMissingSubKey: false);
            }
            catch (ArgumentException)
            {
                // Subkey does not exist
            }

            DeleteRegistryValueIfExists(FirefoxPolicyPath, "DisablePrivateBrowsing");
            CleanupFirefoxPoliciesJson(logger);

            logger.LogInformation(
                "Restored browser DoH, Incognito, and Guest Mode defaults (Chrome, Edge, Brave, CocCoc, Firefox).");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            logger.LogWarning(ex, "Insufficient privileges to restore browser policies under HKLM.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unexpected error restoring browser policies.");
        }
    }

    private static void DeleteRegistryValueIfExists(string subKeyPath, string valueName)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKeyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    private static void SetChromiumDnsAndGuestPolicies(string subKeyPath)
    {
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(subKeyPath, writable: true);
        key.SetValue("DnsOverHttpsMode", "off", RegistryValueKind.String);
        key.SetValue("BuiltInDnsClientEnabled", 0, RegistryValueKind.DWord);
        key.SetValue("BrowserGuestModeEnabled", 0, RegistryValueKind.DWord);
    }

    private static void SetFirefoxDohRegistryPolicy()
    {
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(FirefoxDohPolicyPath, writable: true);
        key.SetValue("Enabled", 0, RegistryValueKind.DWord);
        key.SetValue("Locked", 1, RegistryValueKind.DWord);
    }

    private static void EnsureFirefoxPoliciesJson(bool blockIncognito, ILogger logger)
    {
        foreach (string firefoxDir in GetInstalledFirefoxDirectories())
        {
            try
            {
                string distDir = Path.Combine(firefoxDir, "distribution");
                string policiesPath = Path.Combine(distDir, "policies.json");
                string markerPath = Path.Combine(distDir, KidGuardMarkerFileName);

                // Never overwrite a pre-existing user/enterprise policies.json that lacks KidGuard's marker
                if (File.Exists(policiesPath) && !File.Exists(markerPath))
                {
                    logger.LogDebug(
                        "Skipping existing non-KidGuard Firefox policies.json at '{PoliciesPath}'.",
                        policiesPath);
                    continue;
                }

                Directory.CreateDirectory(distDir);
                var payload = new
                {
                    policies = new
                    {
                        DNSOverHTTPS = new { Enabled = false },
                        DisablePrivateBrowsing = blockIncognito
                    }
                };
                string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(policiesPath, json, Utf8NoBom);
                if (!File.Exists(markerPath))
                {
                    File.WriteAllText(markerPath, "Managed by KidGuard\n", Utf8NoBom);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to update Firefox policies.json in '{FirefoxDir}'.", firefoxDir);
            }
        }
    }

    private static void CleanupFirefoxPoliciesJson(ILogger logger)
    {
        foreach (string firefoxDir in GetFirefoxCandidateDirectories())
        {
            try
            {
                string distDir = Path.Combine(firefoxDir, "distribution");
                string policiesPath = Path.Combine(distDir, "policies.json");
                string markerPath = Path.Combine(distDir, KidGuardMarkerFileName);

                if (!File.Exists(markerPath))
                {
                    continue;
                }

                if (File.Exists(policiesPath))
                {
                    File.Delete(policiesPath);
                }

                File.Delete(markerPath);

                if (Directory.Exists(distDir) && !Directory.EnumerateFileSystemEntries(distDir).Any())
                {
                    Directory.Delete(distDir, recursive: false);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to clean up KidGuard Firefox policies.json in '{FirefoxDir}'.", firefoxDir);
            }
        }
    }

    private static IEnumerable<string> GetInstalledFirefoxDirectories()
    {
        foreach (string candidate in GetFirefoxCandidateDirectories())
        {
            if (File.Exists(Path.Combine(candidate, "firefox.exe")))
            {
                yield return candidate;
            }
        }
    }

    private static IEnumerable<string> GetFirefoxCandidateDirectories()
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\Program Files\Mozilla Firefox",
            @"C:\Program Files (x86)\Mozilla Firefox"
        };

        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(pf))
        {
            dirs.Add(Path.Combine(pf, "Mozilla Firefox"));
        }

        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(pf86))
        {
            dirs.Add(Path.Combine(pf86, "Mozilla Firefox"));
        }

        return dirs;
    }
}
