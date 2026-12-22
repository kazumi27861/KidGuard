using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class NetworkTimeoutAndBypassTests
{
    [Fact]
    public void OrderAddressesIpv4First_PrioritizesInterNetworkOverIpv6()
    {
        var input = new[]
        {
            IPAddress.Parse("2404:6800:4005:81b::200a"),
            IPAddress.Parse("142.250.199.74"),
            IPAddress.Parse("2001:4860:4860::8888"),
            IPAddress.Parse("172.217.160.106")
        };

        IPAddress[] ordered = Ipv4HttpClientFactory.OrderAddressesIpv4First(input);

        Assert.Equal(
            [
                IPAddress.Parse("142.250.199.74"),
                IPAddress.Parse("172.217.160.106"),
                IPAddress.Parse("2404:6800:4005:81b::200a"),
                IPAddress.Parse("2001:4860:4860::8888")
            ],
            ordered);
    }

    [Fact]
    public void DnsPolicyEvaluator_BypassesFirebaseAppAndWorkersDevEvenDuringPauseInternet()
    {
        var context = new DnsPolicyContext
        {
            PauseInternet = true,
            UtcNow = DateTime.UtcNow
        };

        DnsPolicyDecision firebaseApp = DnsPolicyEvaluator.Evaluate("kidguard-cloud-31680.firebaseapp.com", context);
        DnsPolicyDecision workersDev = DnsPolicyEvaluator.Evaluate("kidguard-fcm-relay.kidguard-fcm-relay.workers.dev", context);

        Assert.Equal(DnsPolicyAction.Allow, firebaseApp.Action);
        Assert.Equal("SystemBypass", firebaseApp.Reason);
        Assert.Equal(DnsPolicyAction.Allow, workersDev.Action);
        Assert.Equal("SystemBypass", workersDev.Reason);
    }

    [Fact]
    public void Ipv4HttpClientFactory_UsesExpected25sRequestAnd8sConnectTimeouts()
    {
        using HttpClient client = Ipv4HttpClientFactory.Create();
        Assert.Equal(TimeSpan.FromSeconds(25), client.Timeout);
        Assert.Equal(TimeSpan.FromSeconds(8), Ipv4HttpClientFactory.DefaultConnectTimeout);
    }

    [Fact]
    public void FirebaseErrorFormatter_DistinguishesTimeoutDnsTlsWrongPasswordAndPipeErrors()
    {
        string timeoutMsg = FirebaseErrorFormatter.FormatFriendlyError(new TimeoutException("Request timed out"));
        string dnsMsg = FirebaseErrorFormatter.FormatFriendlyError(new SocketException((int)SocketError.HostNotFound));
        string tlsMsg = FirebaseErrorFormatter.FormatFriendlyError(
            new HttpRequestException("SSL failure", new AuthenticationException("RemoteCertificateNameMismatch")));
        string authMsg = FirebaseErrorFormatter.FormatFriendlyError("INVALID_LOGIN_CREDENTIALS");
        string pipeMsg = FirebaseErrorFormatter.FormatFriendlyError(
            new TimeoutException("Phản hồi từ KidGuard Service qua Named Pipe quá thời gian chờ."));

        Assert.Contains("quá thời gian chờ", timeoutMsg);
        Assert.Contains("DNS", dnsMsg);
        Assert.Contains("SSL/TLS", tlsMsg);
        Assert.Contains("Đăng ký tài khoản mới", authMsg);
        Assert.Contains("Named Pipe", pipeMsg);
    }
}
