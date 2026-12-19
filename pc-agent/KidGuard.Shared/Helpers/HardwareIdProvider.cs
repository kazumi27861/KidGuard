using System.Management;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Generates a stable, deterministic device identifier derived from machine hardware/OS identifiers.
/// </summary>
public static class HardwareIdProvider
{
    private const string DefaultFallbackId = "KIDGUARD-PC";

    /// <summary>
    /// Generates a deterministic hardware device ID in the format <c>pc_&lt;16-hex-chars&gt;</c>.
    /// Uses WMI Win32_ComputerSystemProduct.UUID, falling back to Windows MachineGuid and then MachineName.
    /// </summary>
    public static string GenerateHardwareDeviceId()
    {
        string rawId = TryReadWmiComputerSystemUuid()
            ?? TryReadMachineGuid()
            ?? (string.IsNullOrWhiteSpace(Environment.MachineName) ? DefaultFallbackId : Environment.MachineName);

        string normalized = rawId.Trim().ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        string hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"pc_{hex[..16]}";
    }

    private static string? TryReadWmiComputerSystemUuid()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT UUID FROM Win32_ComputerSystemProduct");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    string? uuid = obj["UUID"]?.ToString();
                    if (IsValidHardwareIdentifier(uuid))
                    {
                        return uuid!.Trim();
                    }
                }
            }
        }
        catch
        {
            // Fall through to MachineGuid fallback when WMI is unavailable or denied.
        }

        return null;
    }

    private static string? TryReadMachineGuid()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? cryptoKey = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", writable: false);
            string? machineGuid = cryptoKey?.GetValue("MachineGuid") as string;
            if (IsNonDegenerateText(machineGuid))
            {
                return machineGuid!.Trim();
            }
        }
        catch
        {
            // Fall through to Environment.MachineName when registry read fails.
        }

        return null;
    }

    private static bool IsValidHardwareIdentifier(string? candidate)
    {
        if (!IsNonDegenerateText(candidate))
        {
            return false;
        }

        string trimmed = candidate!.Trim();
        return Guid.TryParse(trimmed, out Guid parsedGuid) && parsedGuid != Guid.Empty;
    }

    private static bool IsNonDegenerateText(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        string compact = candidate.Trim().Replace("-", string.Empty, StringComparison.Ordinal);
        return compact.Length > 0 && !compact.All(c => c is '0' or 'F' or 'f');
    }
}
