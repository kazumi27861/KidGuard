using System.Net.Sockets;
using System.Text.Json;
using Grpc.Core;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using Xunit;

namespace KidGuard.Tests;

public sealed class GlobalConfigAndPathTests
{
    [Fact]
    public void GlobalConfig_Defaults_EnableAutoUpdateExtraBrowsersAndDownloadGuard()
    {
        var fresh = new GlobalConfig();
        Assert.True(fresh.AutoUpdatePc);
        Assert.True(fresh.BlockExtraBrowsers);
        Assert.True(fresh.BlockUntrustedDownloadsExe);
        Assert.True(fresh.EnforceSafeSearch);
        Assert.True(fresh.EnforceYoutubeRestrictedMode);
        Assert.True(fresh.BlockIncognito);
        Assert.True(fresh.BlockVpnAndProxy);

        GlobalConfig created = GlobalConfig.CreateDefault();
        Assert.True(created.AutoUpdatePc);
        Assert.True(created.BlockExtraBrowsers);
        Assert.True(created.BlockUntrustedDownloadsExe);
        Assert.NotEmpty(created.BlockedDomainKeywords);
        Assert.NotEmpty(created.EducationalYoutubeKeywords);
        Assert.NotEmpty(created.BlocklistSources);
    }

    [Fact]
    public void GlobalConfig_EnsureNonNullCollections_InitializesNullListsAndBlankPin()
    {
        var cfg = new GlobalConfig
        {
            ParentPinHash = "   ",
            MonitoredGames = null!,
            MonitoredWebKeywords = null!,
            CustomBlockedDomains = null!,
            BlockedDomainKeywords = null!,
            BlockedTitleKeywords = null!,
            WhitelistDomainKeywords = null!,
            WhitelistTitleKeywords = null!,
            EducationalYoutubeKeywords = null!,
            ParentFcmTokens = null!,
            BlocklistSources = null!
        };

        cfg.EnsureNonNullCollections();

        Assert.NotNull(cfg.MonitoredGames);
        Assert.NotNull(cfg.MonitoredWebKeywords);
        Assert.NotNull(cfg.CustomBlockedDomains);
        Assert.NotNull(cfg.BlockedDomainKeywords);
        Assert.NotNull(cfg.BlockedTitleKeywords);
        Assert.NotNull(cfg.WhitelistDomainKeywords);
        Assert.NotNull(cfg.WhitelistTitleKeywords);
        Assert.NotNull(cfg.EducationalYoutubeKeywords);
        Assert.NotNull(cfg.ParentFcmTokens);
        Assert.NotNull(cfg.BlocklistSources);
        Assert.Equal(PinHasher.ComputeSha256(KidGuardConstants.DefaultParentPin), cfg.ParentPinHash);
    }

    [Fact]
    public void LocalConfig_DeserializingLegacyJson_DefaultsToSelfHosted()
    {
        const string legacyJson = """
        {
          "DeviceId": "pc-01",
          "DeviceName": "DESKTOP-KID",
          "IsDeviceLinked": true
        }
        """;

        LocalConfig? parsed = JsonSerializer.Deserialize<LocalConfig>(legacyJson);

        Assert.NotNull(parsed);
        Assert.Equal(KidGuardConstants.ConnectionModeSelfHosted, parsed!.ConnectionMode);
        Assert.Null(parsed.CloudFamilyUid);
    }

    [Fact]
    public void FirestorePathProvider_SelfHostedAndEmptyUid_ResolveRootPaths()
    {
        var selfHosted = new FirestorePathProvider("self_hosted", null);
        Assert.False(selfHosted.IsCloudShared);
        Assert.Equal("config/global", selfHosted.GlobalConfigDocumentPath);
        Assert.Equal("devices", selfHosted.DevicesCollectionPath);
        Assert.Equal("devices/pc-123", selfHosted.GetDeviceDocumentPath("pc-123"));
        Assert.Equal("devices/pc-123/commands", selfHosted.GetDeviceCommandsCollectionPath("pc-123"));
        Assert.Equal("devices/pc-123/commands/cmd-9", selfHosted.GetDeviceCommandDocumentPath("pc-123", "cmd-9"));
        Assert.Equal("blocked_logs", selfHosted.BlockedLogsCollectionPath);

        // cloud_shared with empty UID safely falls back to self_hosted root paths
        var fallback = new FirestorePathProvider("cloud_shared", "   ");
        Assert.False(fallback.IsCloudShared);
        Assert.Equal("config/global", fallback.GlobalConfigDocumentPath);
        Assert.Equal("devices", fallback.DevicesCollectionPath);
        Assert.Equal("blocked_logs", fallback.BlockedLogsCollectionPath);
    }

    [Fact]
    public void FirestorePathProvider_CloudSharedWithUid_ResolvesTenantScopedPaths()
    {
        var cloud = new FirestorePathProvider("cloud_shared", "family_uid_42");
        Assert.True(cloud.IsCloudShared);
        Assert.Equal("cloud_shared", cloud.ConnectionMode);
        Assert.Equal("family_uid_42", cloud.CloudFamilyUid);
        Assert.Equal("families/family_uid_42/config/global", cloud.GlobalConfigDocumentPath);
        Assert.Equal("families/family_uid_42/devices", cloud.DevicesCollectionPath);
        Assert.Equal("families/family_uid_42/devices/pc-123", cloud.GetDeviceDocumentPath("pc-123"));
        Assert.Equal("families/family_uid_42/devices/pc-123/commands", cloud.GetDeviceCommandsCollectionPath("pc-123"));
        Assert.Equal("families/family_uid_42/devices/pc-123/commands/cmd-7", cloud.GetDeviceCommandDocumentPath("pc-123", "cmd-7"));
        Assert.Equal("families/family_uid_42/blocked_logs", cloud.BlockedLogsCollectionPath);

        Assert.Equal(
            "families/u1/config/global",
            FirestorePathProvider.ResolveGlobalConfigPath("cloud_shared", "u1"));
    }

    [Fact]
    public void FirebaseErrorFormatter_FormatsKnownErrorsIntoActionableVietnamese()
    {
        string apiDisabled = FirebaseErrorFormatter.FormatFriendlyError(
            "Status(StatusCode=\"PermissionDenied\", Detail=\"Cloud Firestore API has not been used in project 123 before or it is disabled.\")");
        Assert.Contains("Cloud Firestore API", apiDisabled);
        Assert.Contains("Firebase Console", apiDisabled);

        string permDenied = FirebaseErrorFormatter.FormatFriendlyError(
            new RpcException(new Status(StatusCode.PermissionDenied, "Missing or insufficient permissions")));
        Assert.Contains("Không có quyền", permDenied);

        string unauth = FirebaseErrorFormatter.FormatFriendlyError(
            new RpcException(new Status(StatusCode.Unauthenticated, "Invalid JWT Signature")));
        Assert.Contains("Xác thực Firebase thất bại", unauth);

        string unavailable = FirebaseErrorFormatter.FormatFriendlyError(
            new RpcException(new Status(StatusCode.Unavailable, "failed to connect to all addresses")));
        Assert.Contains("Không thể kết nối", unavailable);

        string timeout = FirebaseErrorFormatter.FormatFriendlyError(
            new RpcException(new Status(StatusCode.DeadlineExceeded, "Deadline Exceeded")));
        Assert.Contains("quá thời gian chờ", timeout);

        string missingKey = FirebaseErrorFormatter.FormatFriendlyError(
            new FileNotFoundException("Not found", @"C:\ProgramData\KidGuard\firebase-admin.json"));
        Assert.Contains("firebase-admin.json", missingKey);

        string badJson = FirebaseErrorFormatter.FormatFriendlyError(new JsonException("Unexpected token"));
        Assert.Contains("JSON", badJson);

        string socketErr = FirebaseErrorFormatter.FormatFriendlyError(new SocketException());
        Assert.Contains("DNS", socketErr);
    }
}
