using System.Net;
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
}
