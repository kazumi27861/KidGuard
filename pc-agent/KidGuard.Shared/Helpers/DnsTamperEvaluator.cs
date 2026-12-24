using System.Net;
using System.Net.Sockets;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Pure helper to detect whether a network adapter's IPv4 or IPv6 DNS servers
/// have been changed away from KidGuard's loopback proxy (127.0.0.1 / ::1).
/// </summary>
public static class DnsTamperEvaluator
{
    /// <summary>
    /// Returns true if the adapter's IPv4 DNS list is empty or contains any non-loopback address.
    /// </summary>
    public static bool IsTamperedIpv4Dns(IEnumerable<IPAddress> dnsAddresses)
    {
        bool hasAnyIpv4 = false;
        foreach (IPAddress address in dnsAddresses)
        {
            if (address.AddressFamily != AddressFamily.InterNetwork)
            {
                continue;
            }

            hasAnyIpv4 = true;
            if (!address.Equals(IPAddress.Loopback))
            {
                return true;
            }
        }

        return !hasAnyIpv4;
    }

    /// <summary>
    /// Returns true if the adapter's IPv6 DNS list contains any non-loopback address
    /// other than Windows's default fec0:0:0:ffff::* site-local placeholder entries.
    /// </summary>
    public static bool IsTamperedIpv6Dns(IEnumerable<IPAddress> dnsAddresses)
    {
        foreach (IPAddress address in dnsAddresses)
        {
            if (address.AddressFamily != AddressFamily.InterNetworkV6)
            {
                continue;
            }

            if (address.Equals(IPAddress.IPv6Loopback))
            {
                continue;
            }

            if (IsWindowsIpv6DnsPlaceholder(address))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// Identifies Windows's well-known automatic placeholder IPv6 DNS addresses
    /// (fec0:0:0:ffff::1, ::2, ::3) reported on IPv4-only interfaces with no IPv6 DNS.
    /// </summary>
    public static bool IsWindowsIpv6DnsPlaceholder(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        byte[] bytes = address.GetAddressBytes();
        if (bytes.Length != 16)
        {
            return false;
        }

        return bytes[0] == 0xFE
            && bytes[1] == 0xC0
            && bytes[2] == 0x00
            && bytes[3] == 0x00
            && bytes[4] == 0x00
            && bytes[5] == 0x00
            && bytes[6] == 0xFF
            && bytes[7] == 0xFF
            && bytes[8] == 0x00
            && bytes[9] == 0x00
            && bytes[10] == 0x00
            && bytes[11] == 0x00
            && bytes[12] == 0x00
            && bytes[13] == 0x00
            && bytes[14] == 0x00
            && bytes[15] is >= 1 and <= 3;
    }
}
