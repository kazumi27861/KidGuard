using System.Buffers.Binary;
using System.Net;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KidGuard.Tests;

public sealed class BlocklistAndDnsTests : IDisposable
{
    private readonly string _tempCacheDir;

    public BlocklistAndDnsTests()
    {
        _tempCacheDir = Path.Combine(Path.GetTempPath(), "KidGuard_Tests_Blocklist_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempCacheDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempCacheDir))
            {
                Directory.Delete(_tempCacheDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup failures
        }
    }

    [Theory]
    [InlineData("0.0.0.0 bad-adult.example.com", true, "bad-adult.example.com")]
    [InlineData("127.0.0.1 evil.test.org # inline comment", true, "evil.test.org")]
    [InlineData("||tracker.example.net^", true, "tracker.example.net")]
    [InlineData("||casino.example.vn^$third-party", true, "casino.example.vn")]
    [InlineData("*.wildcard-bad.com", true, "wildcard-bad.com")]
    [InlineData("plain-domain.org", true, "plain-domain.org")]
    [InlineData("# comment line", false, "")]
    [InlineData("! adblock comment", false, "")]
    [InlineData("@@||whitelisted.example.com^", false, "")]
    [InlineData("||example.com/only-path", false, "")]
    [InlineData("0.0.0.0 localhost", false, "")]
    [InlineData("127.0.0.1", false, "")]
    public void BlocklistManager_TryParseLine_HandlesHostsAdblockWildcardAndPlain(
        string rawLine,
        bool expectedOk,
        string expectedDomain)
    {
        bool ok = BlocklistManager.TryParseLine(rawLine, out string domain);
        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedDomain, domain);
    }

    [Fact]
    public void BlocklistManager_WhitelistTakesPrecedenceOverKeywordsAndCustomDomains()
    {
        using var manager = new BlocklistManager(NullLogger<BlocklistManager>.Instance, _tempCacheDir);
        manager.UpdateBlockVpn(false);
        manager.UpdateKeywordRules(
            blockedDomainKeywords: ["sex", "taixiu"],
            whitelistDomainKeywords: ["unisex", "essex", "edu.vn"]);
        manager.LoadFromCache([], ["custom-bad.example.com"]);

        Assert.False(manager.TryGetBlockedCategory("unisex-fashion.com", out _));
        Assert.False(manager.TryGetBlockedCategory("portal.essex.ac.uk", out _));
        Assert.False(manager.TryGetBlockedCategory("sex-education.edu.vn", out _));

        Assert.True(manager.TryGetBlockedCategory("hot-sex-videos.net", out string adultCat));
        Assert.Equal("Người lớn (Từ khóa)", adultCat);

        Assert.True(manager.TryGetBlockedCategory("play.taixiu88.win", out string gamblingCat));
        Assert.Equal("Cờ bạc (Từ khóa)", gamblingCat);

        Assert.True(manager.TryGetBlockedCategory("sub.custom-bad.example.com", out string customCat));
        Assert.Equal("custom", customCat);
    }

    [Fact]
    public void BlocklistManager_FocusMode_EducationalYoutubeExemptionWorks()
    {
        using var manager = new BlocklistManager(NullLogger<BlocklistManager>.Instance, _tempCacheDir);
        manager.UpdateBlockVpn(false);
        manager.UpdateKeywordRules([], GlobalConfig.DefaultWhitelistDomainKeywords);
        manager.LoadFromCache([], []);

        DateTime futureUtc = DateTime.UtcNow.AddHours(1);

        // Focus Mode active WITHOUT Educational YouTube exemption -> YouTube & Roblox both blocked
        manager.UpdateFocusModeState(futureUtc, isAutoFocusScheduleActive: false, allowEducationalYoutubeInFocus: false);
        Assert.True(manager.TryGetBlockedCategory("www.youtube.com", out string ytCat));
        Assert.Equal(KidGuardConstants.FocusModeCategory, ytCat);
        Assert.True(manager.TryGetBlockedCategory("youtu.be", out _));
        Assert.True(manager.TryGetBlockedCategory("rr1---sn.googlevideo.com", out _));
        Assert.True(manager.TryGetBlockedCategory("www.roblox.com", out _));

        // Focus Mode active WITH Educational YouTube exemption -> YouTube allowed, Roblox/TikTok still blocked
        manager.UpdateFocusModeState(futureUtc, isAutoFocusScheduleActive: false, allowEducationalYoutubeInFocus: true);
        Assert.False(manager.IsBlocked("www.youtube.com"));
        Assert.False(manager.IsBlocked("youtu.be"));
        Assert.False(manager.IsBlocked("rr1---sn.googlevideo.com"));
        Assert.True(manager.TryGetBlockedCategory("www.roblox.com", out string robloxCat));
        Assert.Equal(KidGuardConstants.FocusModeCategory, robloxCat);
        Assert.True(manager.TryGetBlockedCategory("www.tiktok.com", out _));

        // Focus Mode turned off -> entertainment allowed again
        manager.UpdateFocusModeState(null, isAutoFocusScheduleActive: false, allowEducationalYoutubeInFocus: false);
        Assert.False(manager.IsBlocked("www.youtube.com"));
        Assert.False(manager.IsBlocked("www.roblox.com"));
    }

    [Fact]
    public void DnsPacketHelper_ParsesQueryAndBuildsZeroIpBlockedResponses()
    {
        byte[] queryA = DnsPacketHelper.BuildARecordQuery(0x1234, "Bad.Example.COM");
        Assert.True(DnsPacketHelper.TryParseQuery(queryA, out DnsQueryInfo infoA));
        Assert.Equal("bad.example.com", infoA.Domain);
        Assert.Equal(DnsPacketHelper.TypeA, infoA.QueryType);
        Assert.Equal((ushort)1, infoA.QueryClass);

        byte[] blockedA = DnsPacketHelper.BuildBlockedResponse(queryA, infoA);
        Assert.Equal(0x12, blockedA[0]);
        Assert.Equal(0x34, blockedA[1]);
        Assert.True((blockedA[2] & 0x80) != 0); // QR=1 response
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16BigEndian(blockedA.AsSpan(6, 2))); // ANCOUNT=1
        Assert.True(DnsPacketHelper.TryExtractFirstARecord(blockedA, out IPAddress blockedIp));
        Assert.Equal(IPAddress.Any, blockedIp); // 0.0.0.0

        // Construct AAAA query by patching QTYPE from 1 to 28
        byte[] queryAaaa = (byte[])queryA.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(queryAaaa.AsSpan(infoA.QuestionEndOffset - 4, 2), DnsPacketHelper.TypeAaaa);
        Assert.True(DnsPacketHelper.TryParseQuery(queryAaaa, out DnsQueryInfo infoAaaa));
        Assert.Equal(DnsPacketHelper.TypeAaaa, infoAaaa.QueryType);

        byte[] blockedAaaa = DnsPacketHelper.BuildBlockedResponse(queryAaaa, infoAaaa);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16BigEndian(blockedAaaa.AsSpan(6, 2)));
        int rdataOffset = blockedAaaa.Length - 16;
        var ipv6 = new IPAddress(blockedAaaa.AsSpan(rdataOffset, 16));
        Assert.Equal(IPAddress.IPv6Any, ipv6); // ::

        // SafeSearch IPv4 override returns specified IPv4 for A and NODATA for AAAA
        var safeSearchIp = IPAddress.Parse("216.239.38.120");
        byte[] safeA = DnsPacketHelper.BuildIpv4OverrideResponse(queryA, infoA, safeSearchIp);
        Assert.True(DnsPacketHelper.TryExtractFirstARecord(safeA, out IPAddress extractedSafeIp));
        Assert.Equal(safeSearchIp, extractedSafeIp);

        byte[] safeAaaa = DnsPacketHelper.BuildIpv4OverrideResponse(queryAaaa, infoAaaa, safeSearchIp);
        Assert.Equal((ushort)0, BinaryPrimitives.ReadUInt16BigEndian(safeAaaa.AsSpan(6, 2))); // NODATA

        // Truncated packet rejected
        Assert.False(DnsPacketHelper.TryParseQuery(new byte[10], out _));
        // Response packet (QR=1) rejected as query
        Assert.False(DnsPacketHelper.TryParseQuery(blockedA, out _));
    }
}
