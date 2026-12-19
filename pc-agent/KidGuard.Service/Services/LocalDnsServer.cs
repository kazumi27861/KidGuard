using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Dual-stack local UDP DNS server (127.0.0.1:53 and [::1]:53) implementing domain/keyword blocking,
/// SafeSearch enforcement, and Family DNS forwarding (1.1.1.3 / 94.140.14.15 / 1.0.0.3).
/// </summary>
public sealed class LocalDnsServer : IDisposable
{
    private const int DnsPort = 53;
    private const int SioUdpConnReset = -1744830452;

    private static readonly IPEndPoint[] FamilyUpstreams =
    [
        new(IPAddress.Parse("1.1.1.3"), DnsPort),
        new(IPAddress.Parse("94.140.14.15"), DnsPort),
        new(IPAddress.Parse("1.0.0.3"), DnsPort)
    ];

    private static readonly IPEndPoint[] DirectResolutionUpstreams =
    [
        new(IPAddress.Parse("1.1.1.1"), DnsPort),
        new(IPAddress.Parse("8.8.8.8"), DnsPort)
    ];

    private const uint YoutubeRestrictedTtlSeconds = 30;
    private const uint SafeSearchTtlSeconds = 300;
    private static readonly TimeSpan ServiceBlockLogCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ExamModeLogCooldown = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PauseInternetLogCooldown = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultTemporaryDomainApprovalDuration = TimeSpan.FromMinutes(15);

    private static readonly HashSet<string> YoutubeRestrictedHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "www.youtube.com",
        "m.youtube.com",
        "youtubei.googleapis.com",
        "youtube.googleapis.com",
        "www.youtube-nocookie.com"
    };

    private sealed record PolicyState(
        bool IsBypassed,
        bool PauseInternet,
        DateTime? PauseInternetUntilUtc,
        bool ExamAllowlistMode,
        DateTime? ExamModeUntilUtc,
        IReadOnlyList<string> ExamAllowedDomains,
        IReadOnlyList<string> BlockedServices,
        bool EnforceSafeSearch,
        bool AutoUpdatePc,
        string? PushRelayHost);

    private sealed record RecentBlockedDomainEntry(string Domain, string Category, DateTime BlockedAtUtc);

    private readonly BlocklistManager _blocklistManager;
    private readonly BlockedLogService _blockedLogService;
    private readonly ILogger<LocalDnsServer> _logger;
    private readonly SemaphoreSlim _concurrencyGate = new(256, 256);
    private readonly ConcurrentDictionary<string, DateTime> _policyLogCooldowns = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _temporaryApprovedDomains = new(StringComparer.OrdinalIgnoreCase);

    private PolicyState _policyState = new(
        IsBypassed: false,
        PauseInternet: false,
        PauseInternetUntilUtc: null,
        ExamAllowlistMode: false,
        ExamModeUntilUtc: null,
        ExamAllowedDomains: [],
        BlockedServices: [],
        EnforceSafeSearch: true,
        AutoUpdatePc: true,
        PushRelayHost: null);
    private RecentBlockedDomainEntry? _recentBlockedDomain;

    private UdpClient? _udpClientV4;
    private UdpClient? _udpClientV6;
    private CancellationTokenSource? _internalCts;
    private Task? _receiveLoopTaskV4;
    private Task? _receiveLoopTaskV6;
    private bool _disposed;

    private volatile IPAddress _googleSafeSearchIp = IPAddress.Parse("216.239.38.120");
    private volatile IPAddress _bingSafeSearchIp = IPAddress.Parse("204.79.197.220");
    private volatile IPAddress? _duckDuckGoSafeSearchIp;
    private volatile IPAddress _youtubeRestrictedIp = IPAddress.Parse("216.239.38.119");

    public LocalDnsServer(
        BlocklistManager blocklistManager,
        BlockedLogService blockedLogService,
        ILogger<LocalDnsServer> logger)
    {
        _blocklistManager = blocklistManager;
        _blockedLogService = blockedLogService;
        _logger = logger;
    }

    public bool EnforceSafeSearch
    {
        get => Volatile.Read(ref _policyState).EnforceSafeSearch;
        set
        {
            PolicyState current = Volatile.Read(ref _policyState);
            if (current.EnforceSafeSearch != value)
            {
                Volatile.Write(ref _policyState, current with { EnforceSafeSearch = value });
            }
        }
    }

    public bool EnforceYoutubeRestrictedMode { get; set; } = true;

    public bool IsRunning => _udpClientV4 is not null || _udpClientV6 is not null;

    /// <summary>
    /// Atomically replaces the active v3.1.0 DNS policy state snapshot evaluated on every query.
    /// </summary>
    public void UpdatePolicyState(
        bool isBypassed,
        bool pauseInternet,
        DateTime? pauseInternetUntilUtc,
        bool examAllowlistMode,
        DateTime? examModeUntilUtc,
        IEnumerable<string>? examAllowedDomains,
        IEnumerable<string>? blockedServices,
        bool enforceSafeSearch,
        bool autoUpdatePc,
        string? pushRelayHost)
    {
        string[] examList = examAllowedDomains is null
            ? []
            : examAllowedDomains.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).ToArray();
        string[] serviceList = blockedServices is null
            ? []
            : blockedServices.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToArray();

        Volatile.Write(ref _policyState, new PolicyState(
            IsBypassed: isBypassed,
            PauseInternet: pauseInternet,
            PauseInternetUntilUtc: pauseInternetUntilUtc,
            ExamAllowlistMode: examAllowlistMode,
            ExamModeUntilUtc: examModeUntilUtc,
            ExamAllowedDomains: examList,
            BlockedServices: serviceList,
            EnforceSafeSearch: enforceSafeSearch,
            AutoUpdatePc: autoUpdatePc,
            PushRelayHost: string.IsNullOrWhiteSpace(pushRelayHost) ? null : pushRelayHost.Trim()));
    }

    /// <summary>
    /// Grants a temporary allowlist entry (default 15 minutes) for a parent-approved web domain.
    /// </summary>
    public void ApproveDomainTemporarily(string domain, TimeSpan? duration = null)
    {
        string normalized = DnsPolicyEvaluator.NormalizeDomain(domain);
        if (normalized.Length == 0)
        {
            return;
        }

        TimeSpan effective = duration.HasValue && duration.Value > TimeSpan.Zero
            ? duration.Value
            : DefaultTemporaryDomainApprovalDuration;
        DateTime expiresAtUtc = NetworkTimeService.Instance.GetTrustedUtcNow() + effective;
        _temporaryApprovedDomains[normalized] = expiresAtUtc;
    }

    /// <summary>
    /// Returns the most recently blocked non-security web domain within <paramref name="maxAge"/>.
    /// </summary>
    public bool TryGetRecentBlockedDomain(
        TimeSpan maxAge,
        out string domain,
        out string category,
        out DateTime blockedAtUtc)
    {
        RecentBlockedDomainEntry? snapshot = Volatile.Read(ref _recentBlockedDomain);
        if (snapshot is not null)
        {
            DateTime nowUtc = DateTime.UtcNow;
            if (maxAge <= TimeSpan.Zero || (nowUtc - snapshot.BlockedAtUtc) <= maxAge)
            {
                domain = snapshot.Domain;
                category = snapshot.Category;
                blockedAtUtc = snapshot.BlockedAtUtc;
                return true;
            }
        }

        domain = string.Empty;
        category = string.Empty;
        blockedAtUtc = default;
        return false;
    }

    internal void RecordRecentBlockedDomain(string domain, string category, DateTime? blockedAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return;
        }

        if (string.Equals(category, KidGuardConstants.SecurityAlertCategory, StringComparison.OrdinalIgnoreCase)
            || string.Equals(category, KidGuardConstants.VpnAlertCategory, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string normalized = DnsPolicyEvaluator.NormalizeDomain(domain);
        if (normalized.Length == 0
            || normalized.EndsWith(".in-addr.arpa", StringComparison.Ordinal)
            || normalized.EndsWith(".ip6.arpa", StringComparison.Ordinal)
            || normalized.EndsWith(".local", StringComparison.Ordinal))
        {
            return;
        }

        string cleanCategory = string.IsNullOrWhiteSpace(category) ? "Chặn web" : category.Trim();
        DateTime timestampUtc = blockedAtUtc ?? DateTime.UtcNow;
        Volatile.Write(ref _recentBlockedDomain, new RecentBlockedDomainEntry(normalized, cleanCategory, timestampUtc));
    }

    /// <summary>
    /// Binds to 127.0.0.1:53 and [::1]:53 and begins processing DNS queries asynchronously.
    /// </summary>
    public bool TryStart(CancellationToken stoppingToken)
    {
        if (_disposed || IsRunning)
        {
            return IsRunning;
        }

        _internalCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

        bool boundV4 = false;
        try
        {
            var udpV4 = new UdpClient(new IPEndPoint(IPAddress.Loopback, DnsPort));
            udpV4.Client.IOControl((IOControlCode)SioUdpConnReset, new byte[] { 0 }, null);
            _udpClientV4 = udpV4;
            _receiveLoopTaskV4 = ReceiveLoopAsync(udpV4, _internalCts.Token);
            boundV4 = true;
            _logger.LogInformation("Local DNS proxy listening on 127.0.0.1:53.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to bind local DNS proxy on 127.0.0.1:53.");
        }

        bool boundV6 = false;
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var udpV6 = new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, DnsPort));
                udpV6.Client.IOControl((IOControlCode)SioUdpConnReset, new byte[] { 0 }, null);
                _udpClientV6 = udpV6;
                _receiveLoopTaskV6 = ReceiveLoopAsync(udpV6, _internalCts.Token);
                boundV6 = true;
                _logger.LogInformation("Local DNS proxy listening on [::1]:53.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not bind local DNS proxy on [::1]:53; continuing with IPv4 only.");
            }
        }

        if (!boundV4 && !boundV6)
        {
            _internalCts.Dispose();
            _internalCts = null;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves SafeSearch VIP addresses directly via Family DNS upstreams so searches never bypass SafeSearch.
    /// </summary>
    public async Task WarmUpSafeSearchAsync(CancellationToken cancellationToken)
    {
        IPAddress? googleIp = await ResolveUpstreamARecordAsync("forcesafesearch.google.com", cancellationToken).ConfigureAwait(false);
        if (googleIp is not null)
        {
            _googleSafeSearchIp = googleIp;
        }

        IPAddress? bingIp = await ResolveUpstreamARecordAsync("strict.bing.com", cancellationToken).ConfigureAwait(false);
        if (bingIp is not null)
        {
            _bingSafeSearchIp = bingIp;
        }

        IPAddress? ddgIp = await ResolveUpstreamARecordAsync("safe.duckduckgo.com", cancellationToken).ConfigureAwait(false);
        if (ddgIp is not null)
        {
            _duckDuckGoSafeSearchIp = ddgIp;
        }

        IPAddress? ytIp = await ResolveDirectUpstreamARecordAsync("restrictmoderate.youtube.com", cancellationToken).ConfigureAwait(false);
        if (ytIp is not null)
        {
            _youtubeRestrictedIp = ytIp;
        }

        _logger.LogInformation(
            "SafeSearch & YouTube VIPs ready — Google: {Google}, Bing: {Bing}, DuckDuckGo: {DuckDuckGo}, YouTubeRestricted: {YouTube}.",
            _googleSafeSearchIp,
            _bingSafeSearchIp,
            _duckDuckGoSafeSearchIp?.ToString() ?? "(upstream fallback)",
            _youtubeRestrictedIp);
    }

    public async Task StopAsync()
    {
        CancellationTokenSource? cts = Interlocked.Exchange(ref _internalCts, null);
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch
            {
                // Ignore cancellation exceptions during shutdown
            }
            finally
            {
                cts.Dispose();
            }
        }

        CloseUdpSocket(ref _udpClientV4);
        CloseUdpSocket(ref _udpClientV6);

        await WaitLoopTaskAsync(_receiveLoopTaskV4).ConfigureAwait(false);
        _receiveLoopTaskV4 = null;

        await WaitLoopTaskAsync(_receiveLoopTaskV6).ConfigureAwait(false);
        _receiveLoopTaskV6 = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _internalCts?.Cancel();
        _internalCts?.Dispose();
        _udpClientV4?.Dispose();
        _udpClientV6?.Dispose();
        _concurrencyGate.Dispose();
    }

    private async Task ReceiveLoopAsync(UdpClient udp, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult received = await udp.ReceiveAsync(ct).ConfigureAwait(false);
                if (received.Buffer.Length == 0)
                {
                    continue;
                }

                await _concurrencyGate.WaitAsync(ct).ConfigureAwait(false);
                _ = HandleQueryWithReleaseAsync(udp, received, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex) when (ex.SocketErrorCode is SocketError.OperationAborted or SocketError.Interrupted)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unexpected error in DNS receive loop.");
            }
        }
    }

    private async Task HandleQueryWithReleaseAsync(UdpClient serverSocket, UdpReceiveResult request, CancellationToken ct)
    {
        try
        {
            await HandleQueryAsync(serverSocket, request, ct).ConfigureAwait(false);
        }
        finally
        {
            _concurrencyGate.Release();
        }
    }

    private async Task HandleQueryAsync(UdpClient serverSocket, UdpReceiveResult request, CancellationToken ct)
    {
        if (!DnsPacketHelper.TryParseQuery(request.Buffer, out DnsQueryInfo queryInfo))
        {
            return;
        }

        PolicyState state = Volatile.Read(ref _policyState);
        DateTime trustedUtc = NetworkTimeService.Instance.GetTrustedUtcNow();
        var context = new DnsPolicyContext
        {
            IsBypassed = state.IsBypassed,
            PushRelayHost = state.PushRelayHost,
            AutoUpdatePc = state.AutoUpdatePc,
            PauseInternet = state.PauseInternet,
            PauseInternetUntilUtc = state.PauseInternetUntilUtc,
            ExamAllowlistMode = state.ExamAllowlistMode,
            ExamModeUntilUtc = state.ExamModeUntilUtc,
            ExamAllowedDomains = state.ExamAllowedDomains,
            EnforceSafeSearch = state.EnforceSafeSearch,
            BlockedServices = state.BlockedServices,
            UtcNow = trustedUtc
        };

        DnsPolicyDecision decision = DnsPolicyEvaluator.Evaluate(queryInfo.Domain, context);
        byte[] responsePacket;

        switch (decision.Action)
        {
            case DnsPolicyAction.Allow:
            {
                bool useDirectUpstream = string.Equals(decision.Reason, "Bypassed", StringComparison.Ordinal)
                    || string.Equals(decision.Reason, "SystemBypass", StringComparison.Ordinal);
                byte[]? upstreamResponse = useDirectUpstream
                    ? await ForwardToDirectUpstreamsAsync(request.Buffer, ct).ConfigureAwait(false)
                    : await ForwardToFamilyUpstreamsAsync(request.Buffer, ct).ConfigureAwait(false);
                responsePacket = upstreamResponse ?? DnsPacketHelper.BuildServFailResponse(request.Buffer, queryInfo);
                break;
            }

            case DnsPolicyAction.Block:
            {
                bool isPauseBlock = string.Equals(decision.Reason, "Tạm ngắt Internet", StringComparison.Ordinal);
                if (!isPauseBlock && IsDomainTemporarilyApproved(queryInfo.Domain, trustedUtc))
                {
                    byte[]? upstreamResponse = await ForwardToFamilyUpstreamsAsync(request.Buffer, ct).ConfigureAwait(false);
                    responsePacket = upstreamResponse ?? DnsPacketHelper.BuildServFailResponse(request.Buffer, queryInfo);
                    break;
                }

                uint ttl = decision.TtlSeconds > 0 ? decision.TtlSeconds : 60;
                responsePacket = DnsPacketHelper.BuildBlockedResponse(request.Buffer, queryInfo, ttl);
                RecordPolicyBlock(queryInfo.Domain, decision);
                break;
            }

            case DnsPolicyAction.RedirectSafeSearch:
            {
                if (TryBuildSafeSearchResponse(request.Buffer, queryInfo, decision.SafeSearchProvider, out byte[]? safeSearchResponse))
                {
                    responsePacket = safeSearchResponse!;
                }
                else
                {
                    byte[]? upstreamResponse = await ForwardToFamilyUpstreamsAsync(request.Buffer, ct).ConfigureAwait(false);
                    responsePacket = upstreamResponse ?? DnsPacketHelper.BuildServFailResponse(request.Buffer, queryInfo);
                }
                break;
            }

            default:
            {
                if (!IsDomainTemporarilyApproved(queryInfo.Domain, trustedUtc)
                    && _blocklistManager.TryGetBlockedCategory(queryInfo.Domain, out string category))
                {
                    responsePacket = DnsPacketHelper.BuildBlockedResponse(request.Buffer, queryInfo);
                    _blockedLogService.RecordBlockedAccess(queryInfo.Domain, category);
                    RecordRecentBlockedDomain(queryInfo.Domain, category);
                }
                else if (TryBuildYoutubeRestrictedResponse(request.Buffer, queryInfo, out byte[]? ytRestrictedResponse))
                {
                    responsePacket = ytRestrictedResponse!;
                }
                else
                {
                    byte[]? upstreamResponse = await ForwardToFamilyUpstreamsAsync(request.Buffer, ct).ConfigureAwait(false);
                    responsePacket = upstreamResponse ?? DnsPacketHelper.BuildServFailResponse(request.Buffer, queryInfo);
                }
                break;
            }
        }

        try
        {
            await serverSocket.SendAsync(responsePacket, responsePacket.Length, request.RemoteEndPoint).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // Server is stopping
        }
        catch (SocketException)
        {
            // Client socket closed before reply
        }
    }

    private void RecordPolicyBlock(string domain, DnsPolicyDecision decision)
    {
        if (!string.IsNullOrWhiteSpace(decision.MatchedServiceId))
        {
            string serviceName = ServiceBlockCatalog.GetDisplayName(decision.MatchedServiceId);
            string category = $"Dịch vụ bị chặn ({serviceName})";
            RecordRecentBlockedDomain(domain, category);
            if (ShouldLogPolicyBlock($"svc:{decision.MatchedServiceId}", ServiceBlockLogCooldown))
            {
                _blockedLogService.RecordBlockedAccess(domain, category);
            }
            return;
        }

        const string pauseReason = "Tạm ngắt Internet";
        if (string.Equals(decision.Reason, pauseReason, StringComparison.Ordinal))
        {
            RecordRecentBlockedDomain(domain, pauseReason);
            if (ShouldLogPolicyBlock("policy:pause_internet", PauseInternetLogCooldown))
            {
                _blockedLogService.RecordBlockedAccess(domain, pauseReason);
            }
            return;
        }

        string policyCategory = string.IsNullOrWhiteSpace(decision.Reason) ? "Chế độ Mùa thi" : decision.Reason;
        RecordRecentBlockedDomain(domain, policyCategory);
        if (ShouldLogPolicyBlock("policy:exam_mode", ExamModeLogCooldown))
        {
            _blockedLogService.RecordBlockedAccess(domain, policyCategory);
        }
    }

    private bool ShouldLogPolicyBlock(string key, TimeSpan cooldown)
    {
        DateTime nowUtc = DateTime.UtcNow;
        bool shouldLog = false;
        _policyLogCooldowns.AddOrUpdate(
            key,
            _ =>
            {
                shouldLog = true;
                return nowUtc;
            },
            (_, prevUtc) =>
            {
                if (nowUtc - prevUtc >= cooldown)
                {
                    shouldLog = true;
                    return nowUtc;
                }

                return prevUtc;
            });
        return shouldLog;
    }

    private bool IsDomainTemporarilyApproved(string domain, DateTime utcNow)
    {
        if (_temporaryApprovedDomains.IsEmpty)
        {
            return false;
        }

        string normalized = DnsPolicyEvaluator.NormalizeDomain(domain);
        if (normalized.Length == 0)
        {
            return false;
        }

        foreach ((string approvedRoot, DateTime expiresAtUtc) in _temporaryApprovedDomains)
        {
            if (utcNow >= expiresAtUtc)
            {
                _temporaryApprovedDomains.TryRemove(approvedRoot, out _);
                continue;
            }

            if (string.Equals(normalized, approvedRoot, StringComparison.Ordinal)
                || (normalized.Length > approvedRoot.Length
                    && normalized.EndsWith(approvedRoot, StringComparison.Ordinal)
                    && normalized[normalized.Length - approvedRoot.Length - 1] == '.'))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryBuildSafeSearchResponse(
        ReadOnlySpan<byte> query,
        DnsQueryInfo queryInfo,
        SafeSearchProvider provider,
        out byte[]? response)
    {
        response = null;
        switch (provider)
        {
            case SafeSearchProvider.Google:
                response = DnsPacketHelper.BuildIpv4OverrideResponse(query, queryInfo, _googleSafeSearchIp, SafeSearchTtlSeconds);
                return true;

            case SafeSearchProvider.Bing:
                response = DnsPacketHelper.BuildIpv4OverrideResponse(query, queryInfo, _bingSafeSearchIp, SafeSearchTtlSeconds);
                return true;

            case SafeSearchProvider.DuckDuckGo when _duckDuckGoSafeSearchIp is not null:
                response = DnsPacketHelper.BuildIpv4OverrideResponse(query, queryInfo, _duckDuckGoSafeSearchIp, SafeSearchTtlSeconds);
                return true;

            default:
                return false;
        }
    }

    private bool TryBuildYoutubeRestrictedResponse(ReadOnlySpan<byte> query, DnsQueryInfo queryInfo, out byte[]? response)
    {
        response = null;
        if (!EnforceYoutubeRestrictedMode)
        {
            return false;
        }

        if (YoutubeRestrictedHosts.Contains(queryInfo.Domain))
        {
            response = DnsPacketHelper.BuildIpv4OverrideResponse(
                query,
                queryInfo,
                _youtubeRestrictedIp,
                YoutubeRestrictedTtlSeconds);
            return true;
        }

        return false;
    }

    private static async Task<IPAddress?> ResolveDirectUpstreamARecordAsync(string domain, CancellationToken ct)
    {
        ushort txId = (ushort)Random.Shared.Next(1, ushort.MaxValue);
        byte[] queryPacket = DnsPacketHelper.BuildARecordQuery(txId, domain);
        foreach (IPEndPoint upstream in DirectResolutionUpstreams)
        {
            byte[]? response = await ForwardToUpstreamAsync(queryPacket, upstream, 2000, ct).ConfigureAwait(false);
            if (response is not null && DnsPacketHelper.TryExtractFirstARecord(response, out IPAddress address))
            {
                return address;
            }
        }

        return null;
    }

    private static async Task<IPAddress?> ResolveUpstreamARecordAsync(string domain, CancellationToken ct)
    {
        ushort txId = (ushort)Random.Shared.Next(1, ushort.MaxValue);
        byte[] queryPacket = DnsPacketHelper.BuildARecordQuery(txId, domain);
        byte[]? response = await ForwardToFamilyUpstreamsAsync(queryPacket, ct).ConfigureAwait(false);
        if (response is not null && DnsPacketHelper.TryExtractFirstARecord(response, out IPAddress address))
        {
            return address;
        }

        return null;
    }

    private static async Task<byte[]?> ForwardToDirectUpstreamsAsync(byte[] queryPacket, CancellationToken ct)
    {
        foreach (IPEndPoint upstream in DirectResolutionUpstreams)
        {
            byte[]? reply = await ForwardToUpstreamAsync(queryPacket, upstream, 2000, ct).ConfigureAwait(false);
            if (reply is not null)
            {
                return reply;
            }
        }

        return await ForwardToFamilyUpstreamsAsync(queryPacket, ct).ConfigureAwait(false);
    }

    private static async Task<byte[]?> ForwardToFamilyUpstreamsAsync(byte[] queryPacket, CancellationToken ct)
    {
        foreach (IPEndPoint upstream in FamilyUpstreams)
        {
            byte[]? reply = await ForwardToUpstreamAsync(queryPacket, upstream, 2000, ct).ConfigureAwait(false);
            if (reply is not null)
            {
                return reply;
            }
        }

        return null;
    }

    private static async Task<byte[]?> ForwardToUpstreamAsync(
        byte[] queryPacket,
        IPEndPoint upstream,
        int timeoutMs,
        CancellationToken ct)
    {
        using var client = new UdpClient(AddressFamily.InterNetwork);
        client.Client.IOControl((IOControlCode)SioUdpConnReset, new byte[] { 0 }, null);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeoutMs);

        try
        {
            await client.SendAsync(queryPacket, queryPacket.Length, upstream).ConfigureAwait(false);
            UdpReceiveResult result = await client.ReceiveAsync(timeoutCts.Token).ConfigureAwait(false);
            return result.Buffer;
        }
        catch
        {
            return null;
        }
    }

    private static void CloseUdpSocket(ref UdpClient? field)
    {
        UdpClient? udp = Interlocked.Exchange(ref field, null);
        if (udp is not null)
        {
            try
            {
                udp.Close();
                udp.Dispose();
            }
            catch
            {
                // Ignore socket close exceptions during shutdown
            }
        }
    }

    private static async Task WaitLoopTaskAsync(Task? loopTask)
    {
        if (loopTask is not null)
        {
            try
            {
                await loopTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort wait
            }
        }
    }
}
