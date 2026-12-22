using System.Net;
using System.Net.Sockets;

namespace KidGuard.Shared.Services;

/// <summary>
/// Creates <see cref="HttpClient"/> instances backed by <see cref="SocketsHttpHandler"/> that prefer
/// IPv4 (<see cref="AddressFamily.InterNetwork"/>) before falling back to IPv6, avoiding 15s+ TLS
/// handshake stalls on networks with broken or partial IPv6 routing.
/// </summary>
public static class Ipv4HttpClientFactory
{
    public static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan DefaultConnectTimeout = TimeSpan.FromSeconds(8);

    public static HttpClient Create(TimeSpan? timeout = null, TimeSpan? connectTimeout = null)
    {
        TimeSpan effectiveConnectTimeout = connectTimeout ?? DefaultConnectTimeout;
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = effectiveConnectTimeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            ConnectCallback = async (context, cancellationToken) =>
            {
                string host = context.DnsEndPoint.Host;
                IPAddress[] addresses = [];
                try
                {
                    addresses = await Dns
                        .GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (SocketException)
                {
                    // Fall back to IPv6 below if IPv4 resolution fails or returns empty.
                }

                if (addresses.Length == 0)
                {
                    addresses = await Dns
                        .GetHostAddressesAsync(host, AddressFamily.InterNetworkV6, cancellationToken)
                        .ConfigureAwait(false);
                }

                IPAddress[] ordered = OrderAddressesIpv4First(addresses);
                if (ordered.Length == 0)
                {
                    throw new SocketException((int)SocketError.HostNotFound);
                }

                Exception? lastError = null;
                foreach (IPAddress ip in ordered)
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                    {
                        NoDelay = true
                    };
                    try
                    {
                        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        connectCts.CancelAfter(effectiveConnectTimeout);
                        await socket.ConnectAsync(ip, context.DnsEndPoint.Port, connectCts.Token).ConfigureAwait(false);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                    {
                        lastError = ex;
                        socket.Dispose();
                    }
                }

                throw lastError ?? new SocketException((int)SocketError.TimedOut);
            }
        };

        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = timeout ?? DefaultRequestTimeout
        };
    }

    /// <summary>
    /// Orders resolved IP addresses with IPv4 (<see cref="AddressFamily.InterNetwork"/>) first,
    /// preserving relative order within each family.
    /// </summary>
    public static IPAddress[] OrderAddressesIpv4First(IEnumerable<IPAddress> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var ipv4 = new List<IPAddress>();
        var other = new List<IPAddress>();

        foreach (IPAddress addr in addresses)
        {
            if (addr.AddressFamily == AddressFamily.InterNetwork)
            {
                ipv4.Add(addr);
            }
            else
            {
                other.Add(addr);
            }
        }

        if (other.Count > 0)
        {
            ipv4.AddRange(other);
        }

        return ipv4.ToArray();
    }
}
