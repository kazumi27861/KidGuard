using KidGuard.Service.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class DownloadGuardAndAutoUpdateTests
{
    private const string SystemTemp = @"C:\Windows\Temp\";
    private const string AppBase = @"C:\Program Files\KidGuard\Service\";

    [Theory]
    [InlineData(@"C:\Users\Child\Downloads\free-roblox-hack.exe", false, true)]
    [InlineData(@"C:\Users\Child\Downloads\subfolder\installer.msi", false, true)]
    [InlineData(@"C:\Users\Child\Downloads\bypass.ps1", false, true)]
    [InlineData(@"E:\usb_game\cheat.exe", true, true)]
    [InlineData(@"E:\usb_game\script.bat", true, true)]
    [InlineData(@"C:\Users\Child\Downloads\KidGuard_Setup_Public.exe", false, false)]
    [InlineData(@"C:\Users\Child\Downloads\KidGuard_Setup_2.2.0.exe", false, false)]
    [InlineData(@"C:\Windows\Temp\KidGuard_Update\KidGuard_Setup_2.3.0.exe", false, false)]
    [InlineData(@"C:\Windows\Temp\unpacked_helper.exe", false, false)]
    [InlineData(@"C:\Users\Child\AppData\Local\Temp\installer_tmp.exe", false, false)]
    [InlineData(@"C:\Program Files\KidGuard\KidGuard.Tray.exe", false, false)]
    [InlineData(@"C:\Users\Child\Downloads\homework.pdf", false, false)]
    [InlineData(@"E:\photos\family.jpg", true, false)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", false, false)]
    public void DownloadGuard_ClassifiesExecutablePathsDeterministically(
        string fullPath,
        bool simulateRemovableDrive,
        bool expectedBlocked)
    {
        bool actual = DownloadGuard.IsUntrustedDownloadOrUsbExecutable(
            fullPath,
            SystemTemp,
            AppBase,
            isRemovableDrive: _ => simulateRemovableDrive);

        Assert.Equal(expectedBlocked, actual);
    }

    [Theory]
    [InlineData("2.3.0", "2.2.0", 1)]
    [InlineData("v2.3.0", "2.2.0", 1)]
    [InlineData("v2.10.0", "2.2.0", 1)]
    [InlineData("2.2.1+7", "2.2.0+6", 1)]
    [InlineData("2.2.0", "2.2.0", 0)]
    [InlineData("v2.2.0+6", "2.2.0", 0)]
    [InlineData("2.1.0", "2.2.0", -1)]
    [InlineData("v2.2.0-beta.1", "2.2.0", -1)]
    [InlineData("2.2.0", "2.2.0-rc.1", 1)]
    [InlineData("invalid", "2.2.0", 0)]
    [InlineData(null, "2.2.0", 0)]
    public void AutoUpdateService_CompareVersions_HandlesSemVerAndMetadata(
        string? remote,
        string? current,
        int expectedSign)
    {
        int cmp = AutoUpdateService.CompareVersions(remote, current);
        Assert.Equal(expectedSign, Math.Sign(cmp));
    }

    [Fact]
    public void AutoUpdateService_TryParseSha256FromSumsText_ParsesStandardFormatsAndRejectsInvalid()
    {
        const string validHashUpper = "A1B2C3D4E5F60718293A4B5C6D7E8F9011223344556677889900AABBCCDDEEFF";
        string validHashLower = validHashUpper.ToLowerInvariant();
        const string otherHash = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";

        string gnuText = $"""
            # KidGuard v2.2.0 checksums
            {otherHash}  KidGuard-Parent-Public.apk
            {validHashUpper}  KidGuard_Setup_Public.exe
            """;

        Assert.True(AutoUpdateService.TryParseSha256FromSumsText(
            gnuText,
            AutoUpdateService.PreferredInstallerAssetName,
            out string parsedGnu));
        Assert.Equal(validHashLower, parsedGnu);

        string binaryStarWithPath = $"{validHashLower} *./release/KidGuard_Setup_Public.exe";
        Assert.True(AutoUpdateService.TryParseSha256FromSumsText(
            binaryStarWithPath,
            AutoUpdateService.PreferredInstallerAssetName,
            out string parsedStar));
        Assert.Equal(validHashLower, parsedStar);

        string bsdFormat = $"SHA256 (KidGuard_Setup_Public.exe) = {validHashUpper}";
        Assert.True(AutoUpdateService.TryParseSha256FromSumsText(
            bsdFormat,
            AutoUpdateService.PreferredInstallerAssetName,
            out string parsedBsd));
        Assert.Equal(validHashLower, parsedBsd);

        // Missing file or corrupted short hash -> must return false
        Assert.False(AutoUpdateService.TryParseSha256FromSumsText(gnuText, "Missing.exe", out _));
        Assert.False(AutoUpdateService.TryParseSha256FromSumsText("deadbeef  KidGuard_Setup_Public.exe", "KidGuard_Setup_Public.exe", out _));
        Assert.False(AutoUpdateService.TryParseSha256FromSumsText(null, "KidGuard_Setup_Public.exe", out _));

        // GitHub API digest format
        Assert.True(AutoUpdateService.TryParseGitHubDigest($"sha256:{validHashUpper}", out string parsedDigest));
        Assert.Equal(validHashLower, parsedDigest);
        Assert.False(AutoUpdateService.TryParseGitHubDigest("sha256:not-a-valid-hash", out _));
    }

    [Fact]
    public void AutoUpdateService_ScorePublicInstallerAsset_PrefersVersionedOverLegacyAndRejectsNonPublic()
    {
        int exactVersioned = AutoUpdateService.ScorePublicInstallerAsset("KidGuard_Setup_Public_v3.2.6.exe", "3.2.6");
        int legacyExact = AutoUpdateService.ScorePublicInstallerAsset("KidGuard_Setup_Public.exe", "3.2.6");
        int internalSetup = AutoUpdateService.ScorePublicInstallerAsset("KidGuard_Setup_v3.2.6.exe", "3.2.6");
        int apkFile = AutoUpdateService.ScorePublicInstallerAsset("KidGuard-Parent-Public-v3.2.6.apk", "3.2.6");

        Assert.True(exactVersioned > legacyExact);
        Assert.True(legacyExact > 0);
        Assert.Equal(0, internalSetup);
        Assert.Equal(0, apkFile);
    }
}
