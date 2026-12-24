using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using KidGuard.Shared.Helpers;

namespace KidGuard.Service.Services;

/// <summary>
/// Manages Windows network adapter DNS settings, routing active adapters to 127.0.0.1 and restoring DHCP on stop.
/// </summary>
internal static class NetworkDnsManager
{
    public static void SetActiveAdaptersDnsToLoopback(ILogger logger)
    {
        try
        {
            foreach (NetworkInterface nic in GetActivePhysicalOrVirtualAdapters())
            {
                SetAdapterDnsToLoopback(logger, nic.Name);
                logger.LogInformation("Set IPv4 (127.0.0.1) and IPv6 (::1) DNS on adapter '{AdapterName}'.", nic.Name);
            }

            FlushDnsCache(logger);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to configure loopback DNS on one or more network adapters.");
        }
    }

    /// <summary>
    /// Inspects active, connected network adapters and immediately restores loopback DNS (127.0.0.1 / ::1)
    /// on any adapter whose IPv4 DNS is missing/non-loopback or whose IPv6 DNS points to a non-loopback resolver.
    /// </summary>
    /// <returns>Names of adapters that were detected as tampered and restored; empty if clean.</returns>
    public static IReadOnlyList<string> CheckAndRestoreTamperedIPv4Dns(ILogger logger)
    {
        var tamperedAdapters = new List<string>();

        try
        {
            foreach (NetworkInterface nic in GetActivePhysicalOrVirtualAdapters())
            {
                if (!nic.Supports(NetworkInterfaceComponent.IPv4))
                {
                    continue;
                }

                IPInterfaceProperties ipProps;
                try
                {
                    ipProps = nic.GetIPProperties();
                }
                catch (NetworkInformationException ex)
                {
                    logger.LogDebug(ex, "Skipping adapter '{AdapterName}' while reading IP properties.", nic.Name);
                    continue;
                }

                if (!IsConnectedIPv4Adapter(ipProps))
                {
                    continue;
                }

                bool ipv4Tampered = DnsTamperEvaluator.IsTamperedIpv4Dns(ipProps.DnsAddresses);
                bool ipv6Tampered = nic.Supports(NetworkInterfaceComponent.IPv6)
                    && DnsTamperEvaluator.IsTamperedIpv6Dns(ipProps.DnsAddresses);

                if (!ipv4Tampered && !ipv6Tampered)
                {
                    continue;
                }

                string observedDns = ipProps.DnsAddresses.Count == 0
                    ? "<none>"
                    : string.Join(", ", ipProps.DnsAddresses
                        .Where(a => !DnsTamperEvaluator.IsWindowsIpv6DnsPlaceholder(a))
                        .Select(a => a.ToString()));

                logger.LogWarning(
                    "Tampered DNS detected on active adapter '{AdapterName}' (IPv4={Ipv4Tampered}, IPv6={Ipv6Tampered}, found: {ObservedDns}). Restoring loopback DNS...",
                    nic.Name,
                    ipv4Tampered,
                    ipv6Tampered,
                    observedDns);

                SetAdapterDnsToLoopback(logger, nic.Name);
                tamperedAdapters.Add(nic.Name);
            }

            if (tamperedAdapters.Count > 0)
            {
                FlushDnsCache(logger);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed while checking active network adapters for DNS tampering.");
        }

        return tamperedAdapters;
    }

    public static void RestoreActiveAdaptersDnsToDhcp(ILogger logger)
    {
        try
        {
            foreach (NetworkInterface nic in GetActivePhysicalOrVirtualAdapters())
            {
                RunNetsh(logger, "interface", "ip", "set", "dns", $"name={nic.Name}", "source=dhcp");
                RunNetsh(logger, "interface", "ipv6", "set", "dnsservers", $"name={nic.Name}", "source=dhcp");
                logger.LogInformation("Restored DHCP DNS on adapter '{AdapterName}'.", nic.Name);
            }

            FlushDnsCache(logger);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Error while restoring DHCP DNS on network adapters.");
        }
    }

    private static void SetAdapterDnsToLoopback(ILogger logger, string adapterName)
    {
        RunNetsh(logger, "interface", "ip", "set", "dns", $"name={adapterName}", "source=static", "address=127.0.0.1");
        RunNetsh(logger, "interface", "ipv6", "set", "dnsservers", $"name={adapterName}", "source=static", "address=::1", "validate=no");
    }

    private static bool IsConnectedIPv4Adapter(IPInterfaceProperties ipProps)
    {
        bool hasNonLoopbackIPv4Gateway = ipProps.GatewayAddresses.Any(gateway =>
            gateway.Address.AddressFamily == AddressFamily.InterNetwork
            && !IPAddress.IsLoopback(gateway.Address)
            && !gateway.Address.Equals(IPAddress.Any));

        if (hasNonLoopbackIPv4Gateway)
        {
            return true;
        }

        return ipProps.UnicastAddresses.Any(unicast => IsNonApipaIPv4Address(unicast.Address));
    }

    private static bool IsNonApipaIPv4Address(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork
            || IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any))
        {
            return false;
        }

        byte[] bytes = address.GetAddressBytes();
        return !(bytes[0] == 169 && bytes[1] == 254);
    }

    private static IEnumerable<NetworkInterface> GetActivePhysicalOrVirtualAdapters()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic =>
                nic.OperationalStatus == OperationalStatus.Up
                && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback
                && nic.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                && !string.IsNullOrWhiteSpace(nic.Name));
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern bool DnsFlushResolverCache();

    public static void FlushDnsCache(ILogger logger)
    {
        try
        {
            if (OperatingSystem.IsWindows() && DnsFlushResolverCache())
            {
                logger.LogDebug("Flushed Windows DNS resolver cache via dnsapi.dll.");
                return;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "DnsFlushResolverCache P/Invoke failed; falling back to ipconfig /flushdns.");
        }

        RunCommand(logger, "ipconfig.exe", "/flushdns");
    }

    private static void RunNetsh(ILogger logger, params string[] arguments)
    {
        RunCommand(logger, "netsh.exe", arguments);
    }

    private static void RunCommand(ILogger logger, string fileName, params string[] arguments)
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

            foreach (string arg in arguments)
            {
                startInfo.ArgumentList.Add(arg);
            }

            using Process? process = Process.Start(startInfo);
            process?.WaitForExit(5000);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Command '{FileName}' failed.", fileName);
        }
    }
}
