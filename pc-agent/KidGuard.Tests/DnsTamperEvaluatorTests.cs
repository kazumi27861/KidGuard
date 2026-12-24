using System.Net;
using KidGuard.Shared.Helpers;
using Xunit;

namespace KidGuard.Tests;

public sealed class DnsTamperEvaluatorTests
{
    [Fact]
    public void IsTamperedIpv4Dns_LoopbackOnly_ReturnsFalse()
    {
        Assert.False(DnsTamperEvaluator.IsTamperedIpv4Dns([IPAddress.Loopback]));
    }

    [Fact]
    public void IsTamperedIpv4Dns_Empty_ReturnsTrue()
    {
        Assert.True(DnsTamperEvaluator.IsTamperedIpv4Dns([]));
    }

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("192.168.1.1")]
    public void IsTamperedIpv4Dns_ExternalOrMixedDns_ReturnsTrue(string dns)
    {
        IPAddress addr = IPAddress.Parse(dns);
        Assert.True(DnsTamperEvaluator.IsTamperedIpv4Dns([addr]));
        Assert.True(DnsTamperEvaluator.IsTamperedIpv4Dns([IPAddress.Loopback, addr]));
    }

    [Fact]
    public void IsTamperedIpv6Dns_LoopbackOrEmptyOrWindowsPlaceholder_ReturnsFalse()
    {
        Assert.False(DnsTamperEvaluator.IsTamperedIpv6Dns([]));
        Assert.False(DnsTamperEvaluator.IsTamperedIpv6Dns([IPAddress.IPv6Loopback]));
        Assert.False(DnsTamperEvaluator.IsTamperedIpv6Dns([
            IPAddress.Parse("fec0:0:0:ffff::1"),
            IPAddress.Parse("fec0:0:0:ffff::2"),
            IPAddress.Parse("fec0:0:0:ffff::3")
        ]));
        Assert.False(DnsTamperEvaluator.IsTamperedIpv6Dns([
            IPAddress.IPv6Loopback,
            IPAddress.Parse("fec0:0:0:ffff::1")
        ]));
    }

    [Theory]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("fe80::1")]
    public void IsTamperedIpv6Dns_ExternalIpv6Dns_ReturnsTrue(string dns)
    {
        IPAddress addr = IPAddress.Parse(dns);
        Assert.True(DnsTamperEvaluator.IsTamperedIpv6Dns([addr]));
        Assert.True(DnsTamperEvaluator.IsTamperedIpv6Dns([IPAddress.IPv6Loopback, addr]));
    }
}
