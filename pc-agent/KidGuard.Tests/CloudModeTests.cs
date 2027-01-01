using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class CloudModeTests : IDisposable
{
    private readonly string _tempDir;

    public CloudModeTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "KidGuard_CloudTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    [Fact]
    public void AppVersion_Is310_AndCompiledCloudDefaults_AreConsistent()
    {
        Assert.Equal("3.3.0", KidGuardConstants.AppVersion);
        Assert.Equal(@"C:\ProgramData\KidGuard\cloud_session.dat", KidGuardConstants.CloudSessionPath);
        bool expectedConfigured = CloudDefaults.IsConfiguredValues(
            CloudDefaults.ProjectId,
            CloudDefaults.ApiKey,
            CloudDefaults.AppId,
            CloudDefaults.MessagingSenderId);
        Assert.Equal(expectedConfigured, CloudDefaults.IsConfigured);
        if (CloudDefaults.IsConfigured)
        {
            CloudDefaults.Validate();
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => CloudDefaults.Validate());
        }
    }

    [Fact]
    public async Task FirebaseRestAuthClient_SendPasswordResetEmail_PostsOobCodeAndTranslatesErrors()
    {
        string? capturedUrl = null;
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(req =>
        {
            capturedUrl = req.RequestUri?.ToString();
            capturedBody = req.Content is null ? null : req.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return StubHttpMessageHandler.Json(HttpStatusCode.OK, "{\"email\":\"parent@kidguard.vn\"}");
        });

        using var httpClient = new HttpClient(handler);
        var authClient = new FirebaseRestAuthClient(httpClient);
        await authClient.SendPasswordResetEmailAsync("AIzaTest123", " parent@kidguard.vn ");

        Assert.NotNull(capturedUrl);
        Assert.Contains("accounts:sendOobCode?key=AIzaTest123", capturedUrl, StringComparison.Ordinal);
        Assert.NotNull(capturedBody);
        Assert.Contains("\"requestType\":\"PASSWORD_RESET\"", capturedBody, StringComparison.Ordinal);
        Assert.Contains("\"email\":\"parent@kidguard.vn\"", capturedBody, StringComparison.Ordinal);

        var errHandler = new StubHttpMessageHandler(_ =>
            StubHttpMessageHandler.Json(HttpStatusCode.BadRequest, "{\"error\":{\"message\":\"EMAIL_NOT_FOUND\"}}"));
        using var errHttp = new HttpClient(errHandler);
        var errClient = new FirebaseRestAuthClient(errHttp);
        FirebaseRestAuthException ex = await Assert.ThrowsAsync<FirebaseRestAuthException>(
            () => errClient.SendPasswordResetEmailAsync("AIzaTest123", "missing@kidguard.vn"));
        Assert.Contains("Không tìm thấy tài khoản", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CloudDefaults_ValidationHelpers_ValidateRequiredFieldsAndRelayUrl()
    {
        Assert.True(CloudDefaults.IsConfiguredValues("proj-1", "AIzaTest123", "1:123:android:abc", "123456"));
        Assert.False(CloudDefaults.IsConfiguredValues("", "AIzaTest123", "1:123:android:abc", "123456"));
        Assert.False(CloudDefaults.IsConfiguredValues("YOUR_PROJECT_ID", "AIzaTest123", "1:123:android:abc", "123456"));
        Assert.False(CloudDefaults.IsConfiguredValues("proj-1", "<API_KEY>", "1:123:android:abc", "123456"));

        Assert.True(CloudDefaults.CanUsePcCloudAuth("proj-1", "AIzaTest123"));
        Assert.False(CloudDefaults.CanUsePcCloudAuth("proj-1", "REPLACE_ME"));

        Assert.True(CloudDefaults.IsValidHttpUrl("https://kidguard-fcm-relay.example.workers.dev"));
        Assert.False(CloudDefaults.IsValidHttpUrl("ftp://invalid.example.com"));
        Assert.False(CloudDefaults.IsValidHttpUrl("not-a-url"));

        CloudDefaults.ValidateValues("proj-1", "AIzaTest123", "1:123:android:abc", "123456", "https://relay.example.com");
        Assert.Throws<InvalidOperationException>(() =>
            CloudDefaults.ValidateValues("proj-1", "AIzaTest123", "1:123:android:abc", "123456", "invalid-relay-url"));
    }

    [Fact]
    public void CloudSessionStore_DpapiEncryptDecryptAndClearRoundTrip()
    {
        string sessionPath = Path.Combine(_tempDir, "nested", "cloud_session.dat");
        var store = new CloudSessionStore(sessionPath);

        Assert.False(store.Exists);
        Assert.Null(store.Load());

        var original = new CloudSession
        {
            Email = "parent@example.com",
            LocalId = "uid_family_999",
            RefreshToken = "refresh-secret-token-xyz",
            ProjectId = "kidguard-cloud-demo",
            ApiKey = "AIzaSyDemoPublicWebKey",
            PushRelayUrl = "https://relay.example.workers.dev/",
            UpdatedAtUtc = new DateTime(2026, 12, 16, 8, 30, 0, DateTimeKind.Utc)
        };

        store.Save(original);
        Assert.True(store.Exists);

        // Verify raw file bytes on disk are DPAPI-encrypted (never plaintext JSON)
        byte[] rawBytes = File.ReadAllBytes(sessionPath);
        string rawText = Encoding.UTF8.GetString(rawBytes);
        Assert.DoesNotContain("refresh-secret-token-xyz", rawText, StringComparison.Ordinal);
        Assert.DoesNotContain("parent@example.com", rawText, StringComparison.Ordinal);

        CloudSession? loaded = store.Load();
        Assert.NotNull(loaded);
        Assert.True(loaded!.IsValid);
        Assert.Equal("parent@example.com", loaded.Email);
        Assert.Equal("uid_family_999", loaded.LocalId);
        Assert.Equal("refresh-secret-token-xyz", loaded.RefreshToken);
        Assert.Equal("kidguard-cloud-demo", loaded.ProjectId);
        Assert.Equal("AIzaSyDemoPublicWebKey", loaded.ApiKey);
        Assert.Equal("https://relay.example.workers.dev", loaded.PushRelayUrl);
        Assert.Equal(original.UpdatedAtUtc, loaded.UpdatedAtUtc);

        // Corrupted file returns null safely
        File.WriteAllBytes(sessionPath, [0x01, 0x02, 0x03, 0x04]);
        Assert.Null(store.Load());

        // Clear removes file
        store.Clear();
        Assert.False(store.Exists);
        Assert.Null(store.Load());
    }

    [Fact]
    public void FirestoreRestClient_ValueCodec_RoundTripsAllFirestoreTypes()
    {
        var timestamp = Timestamp.FromDateTime(new DateTime(2026, 12, 16, 9, 15, 30, DateTimeKind.Utc));
        var input = new Dictionary<string, object?>
        {
            ["str"] = "Xin chào KidGuard",
            ["num"] = 42,
            ["big"] = 9_000_000_000L,
            ["dbl"] = 3.25,
            ["flag"] = true,
            ["nothing"] = null,
            ["when"] = timestamp,
            ["tags"] = new List<string> { "porn", "gambling" },
            ["emptyList"] = new List<string>(),
            ["nested"] = new Dictionary<string, object?>
            {
                ["inner"] = "ok",
                ["count"] = 7
            }
        };

        JsonObject fieldsNode = FirestoreRestClient.ToFirestoreFields(input);
        using JsonDocument parsedDoc = JsonDocument.Parse(fieldsNode.ToJsonString());
        Dictionary<string, object?> roundTrip = FirestoreRestClient.FromFirestoreFields(parsedDoc.RootElement);

        Assert.Equal("Xin chào KidGuard", roundTrip["str"]);
        Assert.Equal(42L, roundTrip["num"]);
        Assert.Equal(9_000_000_000L, roundTrip["big"]);
        Assert.Equal(3.25, Assert.IsType<double>(roundTrip["dbl"]), precision: 5);
        Assert.Equal(true, roundTrip["flag"]);
        Assert.Null(roundTrip["nothing"]);
        Assert.Equal(timestamp, roundTrip["when"]);

        var tags = Assert.IsType<List<object?>>(roundTrip["tags"]);
        Assert.Equal(["porn", "gambling"], tags.Cast<string>().ToArray());

        var emptyList = Assert.IsType<List<object?>>(roundTrip["emptyList"]);
        Assert.Empty(emptyList);

        var nested = Assert.IsType<Dictionary<string, object?>>(roundTrip["nested"]);
        Assert.Equal("ok", nested["inner"]);
        Assert.Equal(7L, nested["count"]);

        // Also handle Firestore empty mapValue {} and empty arrayValue {} without inner fields/values
        using JsonDocument emptyContainers = JsonDocument.Parse("""
        {
          "emptyMap": { "mapValue": {} },
          "emptyArr": { "arrayValue": {} }
        }
        """);
        Dictionary<string, object?> emptyDecoded = FirestoreRestClient.FromFirestoreFields(emptyContainers.RootElement);
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(emptyDecoded["emptyMap"]));
        Assert.Empty(Assert.IsType<List<object?>>(emptyDecoded["emptyArr"]));
    }

    [Fact]
    public void FirestoreRestClient_ModelsRoundTrip_GlobalConfig_DeviceStatus_Command_BlockedLog()
    {
        // GlobalConfig
        GlobalConfig cfg = GlobalConfig.CreateDefault();
        cfg.MaxContinuousMinutes = 45;
        cfg.CustomBlockedDomains = ["bad.example.com"];
        cfg.ParentFcmTokens = ["fcm-token-1"];

        JsonObject cfgJson = FirestoreRestClient.ToFirestoreFields(FirestoreRestClient.ToFields(cfg));
        using JsonDocument cfgDoc = JsonDocument.Parse(cfgJson.ToJsonString());
        GlobalConfig decodedCfg = FirestoreRestClient.MapToGlobalConfig(
            FirestoreRestClient.FromFirestoreFields(cfgDoc.RootElement),
            out Dictionary<string, object?>? missing);

        Assert.Null(missing);
        Assert.Equal(45, decodedCfg.MaxContinuousMinutes);
        Assert.Equal(["bad.example.com"], decodedCfg.CustomBlockedDomains);
        Assert.Equal(["fcm-token-1"], decodedCfg.ParentFcmTokens);
        Assert.Equal(cfg.BlocklistSources.Count, decodedCfg.BlocklistSources.Count);
        Assert.True(decodedCfg.AutoUpdatePc);

        // DeviceStatus with FocusScheduleItem & WeeklyDigest & WeeklyHistory
        var digestTime = Timestamp.FromDateTime(new DateTime(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc));
        var device = new DeviceStatus
        {
            DeviceId = "pc_abcdef1234567890",
            DeviceName = "PC-HocTap",
            IsOnline = true,
            LastHeartbeat = digestTime,
            CurrentApp = "chrome",
            CurrentWindowTitle = "Toán lớp 6 - YouTube",
            ActiveSeconds = 600,
            BreakSeconds = 120,
            BonusSeconds = 300,
            IsAlertShowing = false,
            DailyDate = "2026-12-16",
            DailyTotalActiveSeconds = 1800,
            DailyAppUsage = new Dictionary<string, int> { ["chrome"] = 1200, ["RobloxPlayerBeta"] = 600 },
            WeeklyUsage = new Dictionary<string, int> { ["2026-12-16"] = 1800 },
            WeeklyHistory = new Dictionary<string, DailyHistoryEntry>
            {
                ["2026-12-16"] = new DailyHistoryEntry
                {
                    ActiveSeconds = 1800,
                    BlockedCount = 2,
                    AppUsage = new Dictionary<string, int>
                    {
                        ["chrome"] = 1200,
                        ["RobloxPlayerBeta"] = 600
                    }
                }
            },
            CurfewEnabled = true,
            CurfewStart = "22:00",
            CurfewEnd = "06:30",
            CurfewAction = "LOCK_SCREEN",
            RewardBankMinutes = 35,
            AllowEducationalYoutubeInFocus = true,
            FocusSchedules =
            [
                new FocusScheduleItem
                {
                    Id = "evening-study",
                    Name = "Học buổi tối",
                    DaysOfWeek = [1, 3, 5],
                    StartTime = "19:00",
                    EndTime = "21:00",
                    Enabled = true
                }
            ],
            LatestWeeklyDigest = new WeeklyDigest
            {
                WeekLabel = "2026-W51",
                TotalActiveMinutes = 140,
                DiffPercent = -12,
                RewardBankMinutes = 35,
                BlockedCount = 4,
                SecurityAlertCount = 1,
                GeneratedAt = digestTime
            }
        };

        JsonObject devJson = FirestoreRestClient.ToFirestoreFields(FirestoreRestClient.ToFullDeviceFields(device));
        using JsonDocument devDoc = JsonDocument.Parse(devJson.ToJsonString());
        DeviceStatus decodedDev = FirestoreRestClient.MapToDeviceStatus(
            device.DeviceId,
            FirestoreRestClient.FromFirestoreFields(devDoc.RootElement));

        Assert.Equal("pc_abcdef1234567890", decodedDev.DeviceId);
        Assert.Equal("PC-HocTap", decodedDev.DeviceName);
        Assert.True(decodedDev.CurfewEnabled);
        Assert.Equal("22:00", decodedDev.CurfewStart);
        Assert.Equal(35, decodedDev.RewardBankMinutes);
        Assert.True(decodedDev.AllowEducationalYoutubeInFocus);
        Assert.Single(decodedDev.FocusSchedules);
        Assert.Equal("Học buổi tối", decodedDev.FocusSchedules[0].Name);
        Assert.Equal([1, 3, 5], decodedDev.FocusSchedules[0].DaysOfWeek);
        Assert.NotNull(decodedDev.LatestWeeklyDigest);
        Assert.Equal("2026-W51", decodedDev.LatestWeeklyDigest!.WeekLabel);
        Assert.Equal(-12, decodedDev.LatestWeeklyDigest.DiffPercent);
        Assert.Equal(digestTime, decodedDev.LatestWeeklyDigest.GeneratedAt);
        Assert.Equal(2, decodedDev.WeeklyHistory["2026-12-16"].BlockedCount);
        Assert.Equal(1200, decodedDev.WeeklyHistory["2026-12-16"].AppUsage["chrome"]);
        Assert.Equal(600, decodedDev.WeeklyHistory["2026-12-16"].AppUsage["RobloxPlayerBeta"]);

        // DeviceCommand
        var cmd = new DeviceCommand
        {
            Id = "cmd-42",
            Type = KidGuardConstants.CommandTypeGrantTime,
            Status = KidGuardConstants.CommandStatusPending,
            CreatedAt = digestTime,
            Minutes = 20,
            Message = "Cố gắng học tốt nhé",
            RequireClose = false,
            ActedBy = "Mẹ",
            UseRewardBank = true
        };
        JsonObject cmdJson = FirestoreRestClient.ToFirestoreFields(FirestoreRestClient.ToFields(cmd));
        using JsonDocument cmdDoc = JsonDocument.Parse(cmdJson.ToJsonString());
        DeviceCommand decodedCmd = FirestoreRestClient.MapToDeviceCommand(
            "cmd-42",
            FirestoreRestClient.FromFirestoreFields(cmdDoc.RootElement));
        Assert.Equal("cmd-42", decodedCmd.Id);
        Assert.Equal(KidGuardConstants.CommandTypeGrantTime, decodedCmd.Type);
        Assert.Equal(20, decodedCmd.Minutes);
        Assert.Equal("Mẹ", decodedCmd.ActedBy);
        Assert.True(decodedCmd.UseRewardBank);

        // BlockedLog
        var log = new BlockedLog
        {
            DeviceId = "pc_abcdef1234567890",
            DeviceName = "PC-HocTap",
            Domain = "bad.example.com",
            Category = "porn",
            Timestamp = digestTime
        };
        JsonObject logJson = FirestoreRestClient.ToFirestoreFields(FirestoreRestClient.ToFields(log));
        using JsonDocument logDoc = JsonDocument.Parse(logJson.ToJsonString());
        BlockedLog decodedLog = FirestoreRestClient.MapToBlockedLog(
            FirestoreRestClient.FromFirestoreFields(logDoc.RootElement));
        Assert.Equal("bad.example.com", decodedLog.Domain);
        Assert.Equal("porn", decodedLog.Category);
        Assert.Equal(digestTime, decodedLog.Timestamp);
    }

    [Theory]
    [InlineData("EMAIL_EXISTS", "đăng ký")]
    [InlineData("EMAIL_NOT_FOUND", "Không tìm thấy")]
    [InlineData("INVALID_PASSWORD", "Mật khẩu không đúng")]
    [InlineData("INVALID_LOGIN_CREDENTIALS", "Email hoặc mật khẩu không đúng")]
    [InlineData("WEAK_PASSWORD : Password should be at least 6 characters", "6 ký tự")]
    [InlineData("TOO_MANY_ATTEMPTS_TRY_LATER : Access temporarily disabled", "quá nhiều lần")]
    [InlineData("USER_DISABLED", "vô hiệu hóa")]
    public void FirebaseRestAuthClient_TranslatesKnownErrorCodesToVietnamese(string rawError, string expectedSubstring)
    {
        string translated = FirebaseRestAuthClient.TranslateAuthError(rawError);
        Assert.Contains(expectedSubstring, translated, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FirebaseRestAuthClient_CachesTokenWithTwoMinuteEarlyRefreshBuffer()
    {
        DateTime fakeNow = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
        int refreshCalls = 0;

        var handler = new StubHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.Contains("accounts:signInWithPassword", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "idToken": "id-token-initial",
                  "email": "parent@example.com",
                  "refreshToken": "refresh-1",
                  "expiresIn": "3600",
                  "localId": "uid_cloud_1"
                }
                """);
            }

            if (url.Contains("securetoken.googleapis.com/v1/token", StringComparison.Ordinal))
            {
                refreshCalls++;
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "id_token": "id-token-refreshed",
                  "refresh_token": "refresh-2",
                  "expires_in": "3600",
                  "user_id": "uid_cloud_1"
                }
                """);
            }

            return StubHttpMessageHandler.Json(HttpStatusCode.NotFound, "{}");
        });

        using var http = new HttpClient(handler);
        using var authClient = new FirebaseRestAuthClient(http, () => fakeNow);

        FirebaseAuthResult signIn = await authClient.SignInWithEmailPasswordAsync("api-key-1", "parent@example.com", "secret123");
        Assert.Equal("uid_cloud_1", signIn.LocalId);
        Assert.Equal("id-token-initial", signIn.IdToken);

        // At +57m (3m remaining > 2m buffer) -> uses cache without HTTP call
        fakeNow = fakeNow.AddMinutes(57);
        string cached = await authClient.GetValidIdTokenAsync("api-key-1", "refresh-1");
        Assert.Equal("id-token-initial", cached);
        Assert.Equal(0, refreshCalls);

        // At +58m05s (1m55s remaining < 2m buffer) -> refreshes via securetoken
        fakeNow = fakeNow.AddMinutes(1).AddSeconds(5);
        string refreshed = await authClient.GetValidIdTokenAsync("api-key-1", "refresh-1");
        Assert.Equal("id-token-refreshed", refreshed);
        Assert.Equal(1, refreshCalls);
        Assert.Equal("refresh-2", authClient.CurrentRefreshToken);
    }

    [Fact]
    public async Task FirestoreRestClient_And_FirebaseBridge_UseTenantScopedFamilyPaths_UpdateMask_And_PollLoop()
    {
        var requests = new ConcurrentQueue<(string Method, string Url, string Body)>();
        bool deviceExists = true;
        bool returnPendingCommand = false;

        var handler = new StubHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            string body = req.Content is not null ? req.Content.ReadAsStringAsync().GetAwaiter().GetResult() : string.Empty;
            requests.Enqueue((req.Method.Method, url, body));

            if (url.Contains("accounts:signInWithPassword", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "idToken": "tok-cloud-1",
                  "email": "parent@kidguard.dev",
                  "refreshToken": "ref-cloud-1",
                  "expiresIn": "3600",
                  "localId": "fam_uid_42"
                }
                """);
            }

            if (url.Contains("securetoken.googleapis.com/v1/token", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "id_token": "tok-cloud-2",
                  "refresh_token": "ref-cloud-2",
                  "expires_in": "3600",
                  "user_id": "fam_uid_42"
                }
                """);
            }

            if (url.Contains("/families/fam_uid_42/config/global", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "name": "projects/demo-proj/databases/(default)/documents/families/fam_uid_42/config/global",
                  "fields": {
                    "maxContinuousMinutes": { "integerValue": "25" },
                    "resetBreakMinutes": { "integerValue": "10" },
                    "enforceSafeSearch": { "booleanValue": true }
                  }
                }
                """);
            }

            if (url.Contains("/families/fam_uid_42/devices/pc_test1:runQuery", StringComparison.Ordinal))
            {
                if (!returnPendingCommand)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.OK, """[{"readTime":"2026-12-16T10:00:00Z"}]""");
                }

                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                [
                  {
                    "document": {
                      "name": "projects/demo-proj/databases/(default)/documents/families/fam_uid_42/devices/pc_test1/commands/cmd_99",
                      "fields": {
                        "type": { "stringValue": "GRANT_15" },
                        "status": { "stringValue": "PENDING" },
                        "minutes": { "integerValue": "15" }
                      }
                    }
                  }
                ]
                """);
            }

            if (url.Contains("/families/fam_uid_42/devices/pc_test1", StringComparison.Ordinal))
            {
                if (!deviceExists)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.NotFound, """
                    { "error": { "code": 404, "message": "Document not found", "status": "NOT_FOUND" } }
                    """);
                }

                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "name": "projects/demo-proj/databases/(default)/documents/families/fam_uid_42/devices/pc_test1",
                  "fields": {
                    "deviceId": { "stringValue": "pc_test1" },
                    "deviceName": { "stringValue": "PC-CON" },
                    "curfewEnabled": { "booleanValue": true },
                    "rewardBankMinutes": { "integerValue": "50" }
                  }
                }
                """);
            }

            if (url.Contains("/families/fam_uid_42/blocked_logs", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"name":"projects/demo-proj/databases/(default)/documents/families/fam_uid_42/blocked_logs/log1"}""");
            }

            if (url.Contains("relay.example.workers.dev/send-push", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"ok":true,"sent":1,"failed":0,"pruned":0}""");
            }

            return StubHttpMessageHandler.Json(HttpStatusCode.NotFound, "{}");
        });

        string localConfigPath = Path.Combine(_tempDir, "local_config.json");
        string cachePath = Path.Combine(_tempDir, "config_cache.json");
        string sessionPath = Path.Combine(_tempDir, "cloud_session.dat");

        var localConfig = new LocalConfig
        {
            DeviceId = "pc_test1",
            DeviceName = "PC-CON",
            FirebaseCredentialPath = Path.Combine(_tempDir, "nonexistent-firebase-admin.json"),
            IsDeviceLinked = true
        };

        using var http = new HttpClient(handler);
        using var authClient = new FirebaseRestAuthClient(http);
        using var restClient = new FirestoreRestClient(http);

        await using (var bridge = new FirebaseBridge(
            localConfig,
            configCachePath: cachePath,
            useServicePipeProxy: false,
            cloudSessionPath: sessionPath,
            localConfigPath: localConfigPath,
            restAuthClient: authClient,
            firestoreRestClient: restClient,
            cloudPollInterval: TimeSpan.FromMilliseconds(40)))
        {
            CloudAuthState signedIn = await bridge.CloudSignInWithConfigAsync(
                "parent@kidguard.dev",
                "secret123",
                "demo-proj",
                "AIzaDemoKey",
                "https://relay.example.workers.dev");

            Assert.True(signedIn.IsAuthenticated);
            Assert.True(signedIn.IsCloudSharedMode);
            Assert.Equal("fam_uid_42", signedIn.CloudFamilyUid);
            Assert.Equal("families/fam_uid_42/config/global", bridge.PathProvider.GlobalConfigDocumentPath);
            Assert.Equal(TimeSpan.FromSeconds(30), bridge.RecommendedHeartbeatInterval);
            Assert.False(File.Exists(localConfig.FirebaseCredentialPath));
            Assert.True(File.Exists(sessionPath));

            // Backfilled missing config fields preserved maxContinuousMinutes=25
            Assert.Equal(25, bridge.CurrentConfig.MaxContinuousMinutes);
            Assert.Contains(requests, r =>
                r.Method == "PATCH"
                && r.Url.Contains("/families/fam_uid_42/config/global?updateMask.fieldPaths=", StringComparison.Ordinal));

            // Telemetry update uses ?updateMask.fieldPaths=... & currentDocument.exists=true
            await bridge.UpdateDeviceActivityAsync("chrome", "Study", 120, 0, 0, false);
            Assert.Contains(requests, r =>
                r.Method == "PATCH"
                && r.Url.Contains("/families/fam_uid_42/devices/pc_test1?", StringComparison.Ordinal)
                && r.Url.Contains("updateMask.fieldPaths=currentApp", StringComparison.Ordinal)
                && r.Url.Contains("currentDocument.exists=true", StringComparison.Ordinal)
                && !r.Body.Contains("curfewEnabled", StringComparison.Ordinal)
                && !r.Body.Contains("rewardBankMinutes", StringComparison.Ordinal));

            // BlockedLog & Relay Push hit tenant path + Cloudflare worker /send-push
            await bridge.AddBlockedLogAsync(new BlockedLog
            {
                DeviceId = "pc_test1",
                DeviceName = "PC-CON",
                Domain = "evil.example.com",
                Category = "porn",
                Timestamp = Timestamp.GetCurrentTimestamp()
            });
            Assert.Contains(requests, r =>
                r.Method == "POST"
                && r.Url.EndsWith("/families/fam_uid_42/blocked_logs", StringComparison.Ordinal));

            await bridge.SendPushNotificationAsync("Cảnh báo", "Đã chặn evil.example.com");
            Assert.Contains(requests, r =>
                r.Method == "POST"
                && r.Url == "https://relay.example.workers.dev/send-push");

            // Background poll loop emits PendingCommandsReceived and DeviceDeletedRemotely
            var cmdTcs = new TaskCompletionSource<IReadOnlyList<DeviceCommand>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var deletedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            bridge.PendingCommandsReceived += cmds =>
            {
                if (cmds.Count > 0)
                {
                    cmdTcs.TrySetResult(cmds);
                }
            };
            bridge.DeviceDeletedRemotely += () => deletedTcs.TrySetResult(true);

            returnPendingCommand = true;
            IReadOnlyList<DeviceCommand> received = await cmdTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Single(received);
            Assert.Equal("cmd_99", received[0].Id);

            deviceExists = false;
            Assert.True(await deletedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        }

        // Verify cold restart via InitializeAsync restores DPAPI session without firebase-admin.json
        var restartedConfig = LocalConfigManager.LoadOrCreate(localConfigPath);
        using var authClient2 = new FirebaseRestAuthClient(http);
        using var restClient2 = new FirestoreRestClient(http);
        await using var bridge2 = new FirebaseBridge(
            restartedConfig,
            configCachePath: cachePath,
            useServicePipeProxy: false,
            cloudSessionPath: sessionPath,
            localConfigPath: localConfigPath,
            restAuthClient: authClient2,
            firestoreRestClient: restClient2,
            cloudPollInterval: TimeSpan.FromMilliseconds(40));

        await bridge2.InitializeAsync();
        Assert.True(bridge2.IsInitialized);
        Assert.True(bridge2.IsRestModeActive);
        Assert.Equal("families/fam_uid_42/devices", bridge2.PathProvider.DevicesCollectionPath);

        CloudAuthState afterSignOut = await bridge2.CloudSignOutAsync();
        Assert.False(afterSignOut.IsAuthenticated);
        Assert.False(File.Exists(sessionPath));
    }

    [Fact]
    public async Task CloudSignUp_MarkCommandDone_RelayFailureNonFatal_And_ErrorFormatterWork()
    {
        var capturedUrls = new ConcurrentQueue<(string Method, string Url, string Body)>();
        var handler = new StubHttpMessageHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            string body = req.Content is not null ? req.Content.ReadAsStringAsync().GetAwaiter().GetResult() : string.Empty;
            capturedUrls.Enqueue((req.Method.Method, url, body));

            if (url.Contains("accounts:signUp", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """
                {
                  "idToken": "signup-id-token",
                  "email": "newparent@kidguard.dev",
                  "refreshToken": "signup-refresh-token",
                  "expiresIn": "3600",
                  "localId": "new_fam_uid"
                }
                """);
            }

            if (url.Contains("/families/new_fam_uid/config/global", StringComparison.Ordinal))
            {
                if (req.Method == HttpMethod.Get)
                {
                    return StubHttpMessageHandler.Json(HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND"}}""");
                }

                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"name":"projects/demo-proj/databases/(default)/documents/families/new_fam_uid/config/global","fields":{}}""");
            }

            if (url.Contains("/families/new_fam_uid/devices/pc_new/commands/cmd_done_1", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.OK, """{"name":"cmd_done_1","fields":{"status":{"stringValue":"DONE"}}}""");
            }

            if (url.Contains("relay.example.workers.dev/send-push", StringComparison.Ordinal))
            {
                return StubHttpMessageHandler.Json(HttpStatusCode.InternalServerError, """{"ok":false}""");
            }

            return StubHttpMessageHandler.Json(HttpStatusCode.NotFound, "{}");
        });

        string localConfigPath = Path.Combine(_tempDir, "signup_local_config.json");
        string cachePath = Path.Combine(_tempDir, "signup_cache.json");
        string sessionPath = Path.Combine(_tempDir, "signup_session.dat");

        var localConfig = new LocalConfig
        {
            DeviceId = "pc_new",
            DeviceName = "PC-NEW",
            IsDeviceLinked = true
        };

        using var http = new HttpClient(handler);
        using var authClient = new FirebaseRestAuthClient(http);
        using var restClient = new FirestoreRestClient(http);

        await using var bridge = new FirebaseBridge(
            localConfig,
            configCachePath: cachePath,
            useServicePipeProxy: false,
            cloudSessionPath: sessionPath,
            localConfigPath: localConfigPath,
            restAuthClient: authClient,
            firestoreRestClient: restClient,
            cloudPollInterval: TimeSpan.FromMinutes(5));

        CloudAuthState signedUp = await bridge.CloudSignUpWithConfigAsync(
            "newparent@kidguard.dev",
            "password123",
            "demo-proj",
            "AIzaDemoKey",
            "https://relay.example.workers.dev");

        Assert.True(signedUp.IsAuthenticated);
        Assert.Equal("new_fam_uid", signedUp.CloudFamilyUid);
        Assert.Contains(capturedUrls, r =>
            r.Method == "PATCH"
            && r.Url.EndsWith("/families/new_fam_uid/config/global", StringComparison.Ordinal));

        await bridge.MarkCommandDoneAsync("cmd_done_1");
        Assert.Contains(capturedUrls, r =>
            r.Method == "PATCH"
            && r.Url.Contains("/families/new_fam_uid/devices/pc_new/commands/cmd_done_1?updateMask.fieldPaths=status&currentDocument.exists=true", StringComparison.Ordinal)
            && r.Body.Contains("\"DONE\"", StringComparison.Ordinal));

        // Relay HTTP 500 must stay non-fatal
        await bridge.SendPushNotificationAsync(new string('A', 200), new string('B', 600));
        Assert.Contains(capturedUrls, r =>
            r.Method == "POST"
            && r.Url == "https://relay.example.workers.dev/send-push");

        // FirebaseErrorFormatter translates REST exceptions cleanly
        string restAuthMsg = FirebaseErrorFormatter.FormatFriendlyError(
            new FirebaseRestAuthException("EMAIL_EXISTS", HttpStatusCode.BadRequest, FirebaseRestAuthClient.TranslateAuthError("EMAIL_EXISTS")));
        Assert.Contains("đăng ký", restAuthMsg);

        string restPermMsg = FirebaseErrorFormatter.FormatFriendlyError(
            new FirestoreRestException(HttpStatusCode.Forbidden, "PERMISSION_DENIED", "Missing permissions"));
        Assert.Contains("PermissionDenied", restPermMsg);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_responder(request));
        }

        public static HttpResponseMessage Json(HttpStatusCode statusCode, string json)
        {
            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }
    }
}
