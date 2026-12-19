using System.Buffers.Binary;
using System.Text;
using Google.Cloud.Firestore;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KidGuard.Tests;

public sealed class V31CoreTests : IDisposable
{
    private const string RfcTestSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
    private readonly string _tempDir;

    public V31CoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "KidGuard_V31Tests_" + Guid.NewGuid().ToString("N"));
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

    // -------------------------------------------------------------------------
    // 1. Cross-Platform TOTP RFC 6238 Test Vectors + TotpSecretStore + Pipe Auth
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData("2026-01-01T00:00:00Z", "613849")]
    [InlineData("2026-06-15T12:30:00Z", "156486")]
    [InlineData("2026-12-31T23:59:59Z", "308820")]
    public void TotpGenerator_MatchesCrossPlatformRfc6238Vectors_900sStep(string isoUtc, string expectedCode)
    {
        DateTime utc = DateTime.Parse(isoUtc).ToUniversalTime();
        string actual = TotpGenerator.GenerateCode(RfcTestSecret, utc, stepSeconds: 900, digits: 6);

        Assert.Equal(6, actual.Length);
        Assert.Equal(expectedCode, actual);
        Assert.True(TotpGenerator.VerifyCode(RfcTestSecret, expectedCode, utc, stepSeconds: 900, toleranceSteps: 0));
    }

    [Fact]
    public void TotpGenerator_PreservesLeadingZeroPadding_AndEnforcesToleranceWindow()
    {
        // 2026-01-01T02:30:00Z produces "068237" with leading zero
        var leadingZeroUtc = new DateTime(2026, 1, 1, 2, 30, 0, DateTimeKind.Utc);
        string leadingZeroCode = TotpGenerator.GenerateCode(RfcTestSecret, leadingZeroUtc, stepSeconds: 900, digits: 6);
        Assert.Equal("068237", leadingZeroCode);
        Assert.StartsWith("0", leadingZeroCode, StringComparison.Ordinal);
        Assert.True(TotpGenerator.VerifyCode(RfcTestSecret, "068 237", leadingZeroUtc, stepSeconds: 900, toleranceSteps: 1));
        Assert.False(TotpGenerator.VerifyCode(RfcTestSecret, "68237", leadingZeroUtc, stepSeconds: 900, toleranceSteps: 1));

        // Tolerance check: ±1 step passes, ±2 steps fails
        var baseUtc = new DateTime(2026, 6, 15, 12, 30, 0, DateTimeKind.Utc);
        string currentCode = TotpGenerator.GenerateCode(RfcTestSecret, baseUtc, stepSeconds: 900, digits: 6);
        string prevStepCode = TotpGenerator.GenerateCode(RfcTestSecret, baseUtc.AddSeconds(-900), stepSeconds: 900, digits: 6);
        string nextStepCode = TotpGenerator.GenerateCode(RfcTestSecret, baseUtc.AddSeconds(900), stepSeconds: 900, digits: 6);
        string minusTwoCode = TotpGenerator.GenerateCode(RfcTestSecret, baseUtc.AddSeconds(-1800), stepSeconds: 900, digits: 6);
        string plusTwoCode = TotpGenerator.GenerateCode(RfcTestSecret, baseUtc.AddSeconds(1800), stepSeconds: 900, digits: 6);

        Assert.True(TotpGenerator.VerifyCode(RfcTestSecret, currentCode, baseUtc, stepSeconds: 900, toleranceSteps: 1));
        Assert.True(TotpGenerator.VerifyCode(RfcTestSecret, prevStepCode, baseUtc, stepSeconds: 900, toleranceSteps: 1));
        Assert.True(TotpGenerator.VerifyCode(RfcTestSecret, nextStepCode, baseUtc, stepSeconds: 900, toleranceSteps: 1));
        Assert.False(TotpGenerator.VerifyCode(RfcTestSecret, minusTwoCode, baseUtc, stepSeconds: 900, toleranceSteps: 1));
        Assert.False(TotpGenerator.VerifyCode(RfcTestSecret, plusTwoCode, baseUtc, stepSeconds: 900, toleranceSteps: 1));
    }

    [Fact]
    public void TotpSecretStore_DpapiEncryptDecryptCorruptedAndClearRoundTrip()
    {
        string secretPath = Path.Combine(_tempDir, "nested", "totp_secret.dat");
        var store = new TotpSecretStore(secretPath);

        Assert.False(store.Exists);
        Assert.Null(store.LoadSecret());

        store.SaveSecret(RfcTestSecret);
        Assert.True(store.Exists);

        // Raw file bytes on disk must be DPAPI-encrypted (never plaintext Base32)
        byte[] raw = File.ReadAllBytes(secretPath);
        string rawText = Encoding.UTF8.GetString(raw);
        Assert.DoesNotContain(RfcTestSecret, rawText, StringComparison.Ordinal);

        Assert.Equal(RfcTestSecret, store.LoadSecret());

        // Corrupted bytes return null cleanly
        File.WriteAllBytes(secretPath, [0x10, 0x20, 0x30, 0x40]);
        Assert.Null(store.LoadSecret());

        // Clear removes file
        store.Clear();
        Assert.False(store.Exists);
        Assert.Null(store.LoadSecret());
    }

    [Fact]
    public async Task FirebaseProxyPipeServer_VerifyParentAccessCode_EnforcesTotpAndPinFallback_AndStripsSecret()
    {
        string secretPath = Path.Combine(_tempDir, "pipe_totp_secret.dat");
        var totpStore = new TotpSecretStore(secretPath);
        totpStore.SaveSecret(RfcTestSecret);

        var localConfig = new LocalConfig
        {
            DeviceId = "pc-test-auth",
            DeviceName = "PC-AUTH",
            IsDeviceLinked = true
        };
        string cachePath = Path.Combine(_tempDir, "auth_cache.json");
        await using var bridge = new FirebaseBridge(
            localConfig,
            configCachePath: cachePath,
            useServicePipeProxy: false);

        bridge.CurrentConfig.ParentPinHash = PinHasher.ComputeSha256("4321");
        bridge.CurrentConfig.ParentTotpSecret = RfcTestSecret;
        bridge.CurrentConfig.RequireOneTimeCodeOnPc = false;

        // CloneWithoutSecrets must strip ParentTotpSecret
        GlobalConfig stripped = bridge.CurrentConfig.CloneWithoutSecrets();
        Assert.Null(stripped.ParentTotpSecret);
        Assert.Equal(bridge.CurrentConfig.ParentPinHash, stripped.ParentPinHash);

        var pipeServer = new FirebaseProxyPipeServer(
            localConfig,
            bridge,
            NullLogger<FirebaseProxyPipeServer>.Instance,
            totpSecretStore: totpStore);

        // Valid TOTP code passes with Method="TOTP"
        string liveTotp = TotpGenerator.GenerateCode(RfcTestSecret, NetworkTimeService.Instance.GetTrustedUtcNow());
        FirebasePipeResponse totpResp = pipeServer.HandleVerifyParentAccessCode(new FirebasePipeRequest
        {
            Op = FirebasePipeOp.VerifyParentAccessCode,
            AccessCode = liveTotp
        });
        Assert.True(totpResp.Success);
        Assert.True(totpResp.BoolResult);
        Assert.Equal("TOTP", totpResp.VerificationMethod);

        // Static PIN passes with Method="PIN" when RequireOneTimeCodeOnPc is false
        FirebasePipeResponse pinResp = pipeServer.HandleVerifyParentAccessCode(new FirebasePipeRequest
        {
            Op = FirebasePipeOp.VerifyParentAccessCode,
            AccessCode = "4321"
        });
        Assert.True(pinResp.Success);
        Assert.True(pinResp.BoolResult);
        Assert.Equal("PIN", pinResp.VerificationMethod);

        // Static PIN rejected when RequireOneTimeCodeOnPc is true, while TOTP still passes
        bridge.CurrentConfig.RequireOneTimeCodeOnPc = true;
        FirebasePipeResponse blockedPinResp = pipeServer.HandleVerifyParentAccessCode(new FirebasePipeRequest
        {
            Op = FirebasePipeOp.VerifyParentAccessCode,
            AccessCode = "4321"
        });
        Assert.True(blockedPinResp.Success);
        Assert.False(blockedPinResp.BoolResult);
        Assert.Equal("NONE", blockedPinResp.VerificationMethod);

        FirebasePipeResponse stillValidTotp = pipeServer.HandleVerifyParentAccessCode(new FirebasePipeRequest
        {
            Op = FirebasePipeOp.VerifyParentAccessCode,
            AccessCode = liveTotp
        });
        Assert.True(stillValidTotp.BoolResult);
        Assert.Equal("TOTP", stillValidTotp.VerificationMethod);
    }

    // -------------------------------------------------------------------------
    // 2. AppQuotaEvaluator Tests
    // -------------------------------------------------------------------------

    [Fact]
    public void AppQuotaEvaluator_AlwaysAllowed_StripsExeAndPath_CaseInsensitive()
    {
        IReadOnlyList<string> allowed = ["WinWord", "Code.exe", "zoom"];

        Assert.True(AppQuotaEvaluator.IsAlwaysAllowed("WINWORD.EXE", allowed));
        Assert.True(AppQuotaEvaluator.IsAlwaysAllowed(@"C:\Program Files\Microsoft VS Code\Code.exe", allowed));
        Assert.True(AppQuotaEvaluator.IsAlwaysAllowed("  Zoom.EXE  ", allowed));
        Assert.False(AppQuotaEvaluator.IsAlwaysAllowed("RobloxPlayerBeta.exe", allowed));
        Assert.False(AppQuotaEvaluator.IsAlwaysAllowed("", allowed));
    }

    [Fact]
    public void AppQuotaEvaluator_PerAppLimit_Emits5m1mWarningsAndExceeded()
    {
        var limits = new Dictionary<string, int>
        {
            ["RobloxPlayerBeta.exe"] = 30, // 1800s
            ["minecraft"] = 0 // disabled
        };

        // 20m used -> 10m remaining -> no warning, not exceeded
        PerAppLimitEvaluation plenty = AppQuotaEvaluator.EvaluatePerAppLimit("robloxplayerbeta", 20 * 60, limits);
        Assert.True(plenty.HasLimit);
        Assert.Equal(30, plenty.LimitMinutes);
        Assert.Equal(600, plenty.RemainingSeconds);
        Assert.False(plenty.IsExceeded);
        Assert.Null(plenty.WarningMinutes);

        // 25m used -> 5m (300s) remaining -> 5-minute warning
        PerAppLimitEvaluation warn5 = AppQuotaEvaluator.EvaluatePerAppLimit("ROBLOXPLAYERBETA.EXE", 25 * 60, limits);
        Assert.True(warn5.HasLimit);
        Assert.Equal(300, warn5.RemainingSeconds);
        Assert.False(warn5.IsExceeded);
        Assert.Equal(5, warn5.WarningMinutes);

        // 29m05s used -> 55s remaining -> 1-minute warning
        PerAppLimitEvaluation warn1 = AppQuotaEvaluator.EvaluatePerAppLimit("robloxplayerbeta", (29 * 60) + 5, limits);
        Assert.True(warn1.HasLimit);
        Assert.Equal(55, warn1.RemainingSeconds);
        Assert.False(warn1.IsExceeded);
        Assert.Equal(1, warn1.WarningMinutes);

        // 30m used -> 0s remaining -> exceeded, no warning
        PerAppLimitEvaluation exceeded = AppQuotaEvaluator.EvaluatePerAppLimit("robloxplayerbeta", 30 * 60, limits);
        Assert.True(exceeded.HasLimit);
        Assert.Equal(0, exceeded.RemainingSeconds);
        Assert.True(exceeded.IsExceeded);
        Assert.Null(exceeded.WarningMinutes);

        // Zero-minute entry or unconfigured app has no limit
        Assert.False(AppQuotaEvaluator.EvaluatePerAppLimit("minecraft", 9999, limits).HasLimit);
        Assert.False(AppQuotaEvaluator.EvaluatePerAppLimit("chrome", 9999, limits).HasLimit);
    }

    [Fact]
    public void AppQuotaEvaluator_TodayOverride_AppliesOnlyOnMatchingDate_AndWrapsBedtimePastMidnight()
    {
        var overrideToday = new TodayOverride
        {
            Date = "2026-06-15",
            ExtraQuotaMinutes = 30,
            BedtimeExtensionMinutes = 60,
            DisableBedtimeToday = false
        };

        var sameDay = new DateTime(2026, 6, 15, 22, 0, 0, DateTimeKind.Local);
        var nextDayAfterMidnight = new DateTime(2026, 6, 16, 0, 0, 1, DateTimeKind.Local);

        // Matching date adds +30m quota
        Assert.True(AppQuotaEvaluator.IsTodayOverrideActive(overrideToday, sameDay));
        Assert.Equal(90, AppQuotaEvaluator.ComputeEffectiveDailyQuotaMinutes(60, overrideToday, sameDay));

        // Next day after midnight auto-expires override
        Assert.False(AppQuotaEvaluator.IsTodayOverrideActive(overrideToday, nextDayAfterMidnight));
        Assert.Equal(60, AppQuotaEvaluator.ComputeEffectiveDailyQuotaMinutes(60, overrideToday, nextDayAfterMidnight));

        // Bedtime 23:30 + 60m wraps cleanly past 00:00 -> 00:30
        EffectiveCurfewResult wrapped = AppQuotaEvaluator.ComputeEffectiveCurfew("23:30", "06:30", overrideToday, sameDay);
        Assert.False(wrapped.IsDisabledToday);
        Assert.Equal("00:30", wrapped.EffectiveStartHHmm);
        Assert.Equal("06:30", wrapped.EffectiveEndHHmm);

        // After midnight, original curfew returns unchanged
        EffectiveCurfewResult expiredCurfew = AppQuotaEvaluator.ComputeEffectiveCurfew("23:30", "06:30", overrideToday, nextDayAfterMidnight);
        Assert.False(expiredCurfew.IsDisabledToday);
        Assert.Equal("23:30", expiredCurfew.EffectiveStartHHmm);
        Assert.Equal("06:30", expiredCurfew.EffectiveEndHHmm);

        // disableBedtimeToday disables curfew on matching date only
        var disableBedtime = new TodayOverride
        {
            Date = "2026-06-15",
            DisableBedtimeToday = true
        };
        EffectiveCurfewResult disabled = AppQuotaEvaluator.ComputeEffectiveCurfew("22:00", "06:30", disableBedtime, sameDay);
        Assert.True(disabled.IsDisabledToday);
        Assert.Null(disabled.EffectiveStartHHmm);
        Assert.Null(disabled.EffectiveEndHHmm);

        EffectiveCurfewResult reenabledTomorrow = AppQuotaEvaluator.ComputeEffectiveCurfew("22:00", "06:30", disableBedtime, nextDayAfterMidnight);
        Assert.False(reenabledTomorrow.IsDisabledToday);
        Assert.Equal("22:00", reenabledTomorrow.EffectiveStartHHmm);
    }

    // -------------------------------------------------------------------------
    // 3. DownloadApprovalManager & DownloadGuard Tests
    // -------------------------------------------------------------------------

    [Fact]
    public void DownloadApprovalManager_Sha256MatchAndTamperReblock_OnceExpiry_AlwaysPersistence_AndRateLimits()
    {
        string approvedFile = Path.Combine(_tempDir, "approved_files.json");
        string sampleExe = Path.Combine(_tempDir, "study_installer.exe");
        File.WriteAllText(sampleExe, "Original safe educational installer v1");

        Assert.True(DownloadApprovalManager.TryComputeFileSha256(sampleExe, out string hashV1));
        Assert.Equal(64, hashV1.Length);

        var manager = new DownloadApprovalManager(approvedFile);
        var t0 = new DateTime(2026, 6, 15, 10, 0, 0, DateTimeKind.Utc);

        Assert.False(manager.IsSha256Approved(hashV1, t0));

        // ApproveOnce valid for 15 minutes
        manager.ApproveOnce(hashV1, t0);
        Assert.True(manager.IsSha256Approved(hashV1, t0.AddMinutes(14).AddSeconds(59)));
        Assert.False(manager.IsSha256Approved(hashV1, t0.AddMinutes(15)));

        // ApproveAlways persists across reloads
        manager.ApproveAlways(hashV1, "study_installer.exe");
        Assert.True(manager.IsSha256Approved(hashV1, t0.AddDays(30)));

        var reloaded = new DownloadApprovalManager(approvedFile);
        Assert.True(reloaded.IsSha256Approved(hashV1, t0.AddDays(30)));
        Assert.Single(reloaded.GetPermanentApprovals());

        // Modified file content produces a different SHA-256 and is blocked again!
        File.WriteAllText(sampleExe, "Tampered executable payload v2");
        Assert.True(DownloadApprovalManager.TryComputeFileSha256(sampleExe, out string hashV2));
        Assert.NotEqual(hashV1, hashV2);
        Assert.False(reloaded.IsSha256Approved(hashV2, t0));

        // Cooldown: 30s per target
        Assert.True(reloaded.CanSubmitRequest(hashV2, [], t0));
        reloaded.RecordRequestSubmitted(hashV2, t0);
        Assert.False(reloaded.CanSubmitRequest(hashV2, [], t0.AddSeconds(29)));
        Assert.True(reloaded.CanSubmitRequest(hashV2, [], t0.AddSeconds(30)));

        // Max 5 PENDING cap
        List<ApprovalRequest> fivePending = Enumerable.Range(1, 5)
            .Select(i => new ApprovalRequest { RequestId = $"req-{i}", Status = ApprovalRequest.StatusPending })
            .ToList();
        Assert.False(reloaded.CanSubmitRequest("new-target", fivePending, t0.AddMinutes(5)));

        // 4 PENDING + 3 RESOLVED -> allowed
        fivePending[0].Status = ApprovalRequest.StatusDenied;
        fivePending.Add(new ApprovalRequest { RequestId = "req-6", Status = ApprovalRequest.StatusApprovedAlways });
        fivePending.Add(new ApprovalRequest { RequestId = "req-7", Status = ApprovalRequest.StatusApprovedOnce });
        Assert.True(reloaded.CanSubmitRequest("new-target", fivePending, t0.AddMinutes(5)));
    }

    [Fact]
    public void DownloadGuard_ClassifiesDownloadsVsUsbSourceLabels()
    {
        const string temp = @"C:\Windows\Temp\";
        const string appBase = @"C:\Program Files\KidGuard\Service\";

        Assert.True(DownloadGuard.TryClassifyUntrustedDownloadOrUsbExecutable(
            @"C:\Users\Child\Downloads\game.exe",
            temp,
            appBase,
            out string dlSource,
            isRemovableDrive: _ => false));
        Assert.Equal("Downloads", dlSource);

        Assert.True(DownloadGuard.TryClassifyUntrustedDownloadOrUsbExecutable(
            @"E:\usb_tools\setup.exe",
            temp,
            appBase,
            out string usbSource,
            isRemovableDrive: _ => true));
        Assert.Equal("Ổ đĩa USB", usbSource);
    }

    // -------------------------------------------------------------------------
    // 4. DnsPolicyEvaluator, ServiceBlockCatalog, DnsPacketHelper & LocalDnsServer Tests
    // -------------------------------------------------------------------------

    [Fact]
    public void DnsPolicyEvaluator_SystemBypassAlwaysAllowsFirebaseWorkerAndOta_EvenUnderPauseAndExamMode()
    {
        var now = new DateTime(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);
        var pauseCtx = new DnsPolicyContext
        {
            PauseInternet = true,
            ExamAllowlistMode = true,
            ExamAllowedDomains = ["olm.vn"],
            AutoUpdatePc = true,
            PushRelayHost = "https://kidguard-fcm-relay.kidguard-fcm-relay.workers.dev/",
            UtcNow = now
        };

        string[] requiredBypassDomains =
        [
            "firestore.googleapis.com",
            "identitytoolkit.googleapis.com",
            "securetoken.googleapis.com",
            "oauth2.googleapis.com",
            "firebaseinstallations.googleapis.com",
            "fcm.googleapis.com",
            "www.googleapis.com",
            "kidguard-fcm-relay.kidguard-fcm-relay.workers.dev",
            "api.github.com"
        ];

        foreach (string domain in requiredBypassDomains)
        {
            DnsPolicyDecision decision = DnsPolicyEvaluator.Evaluate(domain, pauseCtx);
            Assert.Equal(DnsPolicyAction.Allow, decision.Action);
            Assert.Equal("SystemBypass", decision.Reason);
        }

        // When AutoUpdatePc is false, api.github.com is NOT system-bypassed under PauseInternet
        var noAutoUpdateCtx = new DnsPolicyContext
        {
            PauseInternet = true,
            AutoUpdatePc = false,
            UtcNow = now
        };
        DnsPolicyDecision githubDecision = DnsPolicyEvaluator.Evaluate("api.github.com", noAutoUpdateCtx);
        Assert.Equal(DnsPolicyAction.Block, githubDecision.Action);
        Assert.Equal((uint)5, githubDecision.TtlSeconds);
    }

    [Fact]
    public void DnsPolicyEvaluator_PauseInternet_BlocksWithTtl5_ParentModeOverrides_AndRespectsExpiry()
    {
        var now = new DateTime(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);

        var activePause = new DnsPolicyContext
        {
            IsBypassed = false,
            PauseInternet = true,
            PauseInternetUntilUtc = now.AddMinutes(30),
            UtcNow = now
        };
        DnsPolicyDecision blocked = DnsPolicyEvaluator.Evaluate("wikipedia.org", activePause);
        Assert.Equal(DnsPolicyAction.Block, blocked.Action);
        Assert.Equal((uint)5, blocked.TtlSeconds);

        // ParentMode / ProtectionUnlocked bypasses PauseInternet
        var parentBypass = new DnsPolicyContext
        {
            IsBypassed = true,
            PauseInternet = true,
            PauseInternetUntilUtc = now.AddMinutes(30),
            UtcNow = now
        };
        DnsPolicyDecision allowed = DnsPolicyEvaluator.Evaluate("wikipedia.org", parentBypass);
        Assert.Equal(DnsPolicyAction.Allow, allowed.Action);
        Assert.Equal("Bypassed", allowed.Reason);

        // Expired PauseInternetUntilUtc falls through to legacy filter
        var expiredPause = new DnsPolicyContext
        {
            PauseInternet = true,
            PauseInternetUntilUtc = now.AddSeconds(-1),
            UtcNow = now
        };
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("wikipedia.org", expiredPause).Action);
    }

    [Fact]
    public void DnsPolicyEvaluator_ExamAllowlistMode_AllowsExactSubdomainAndGoogleHelpers_BlocksOthersWithTtl5()
    {
        var now = new DateTime(2026, 6, 15, 14, 0, 0, DateTimeKind.Utc);
        var examCtx = new DnsPolicyContext
        {
            ExamAllowlistMode = true,
            ExamModeUntilUtc = now.AddHours(2),
            ExamAllowedDomains = ["olm.vn", "meet.google.com", "*.azota.vn"],
            UtcNow = now
        };

        // Exact and subdomain matches allowed
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("olm.vn", examCtx).Action);
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("cdn.olm.vn", examCtx).Action);
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("meet.google.com", examCtx).Action);
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("de-thi.azota.vn", examCtx).Action);

        // Google auth/static helpers allowed because meet.google.com is in examAllowedDomains
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("accounts.google.com", examCtx).Action);
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("fonts.gstatic.com", examCtx).Action);
        Assert.Equal(DnsPolicyAction.Allow, DnsPolicyEvaluator.Evaluate("lh3.googleusercontent.com", examCtx).Action);

        // Non-listed sites blocked with TTL 5s
        DnsPolicyDecision blockedGame = DnsPolicyEvaluator.Evaluate("roblox.com", examCtx);
        Assert.Equal(DnsPolicyAction.Block, blockedGame.Action);
        Assert.Equal((uint)5, blockedGame.TtlSeconds);

        // Partial suffix collision must NOT be allowed
        Assert.Equal(DnsPolicyAction.Block, DnsPolicyEvaluator.Evaluate("fakeolm.vn", examCtx).Action);

        // Without any *.google.com in allowlist, Google helpers are NOT implicitly allowed
        var noGoogleExam = new DnsPolicyContext
        {
            ExamAllowlistMode = true,
            ExamAllowedDomains = ["olm.vn"],
            UtcNow = now
        };
        Assert.Equal(DnsPolicyAction.Block, DnsPolicyEvaluator.Evaluate("accounts.google.com", noGoogleExam).Action);
    }

    [Fact]
    public void DnsPolicyEvaluator_SafeSearch_RedirectsGoogleBingDuckDuckGoOnly()
    {
        var ctx = new DnsPolicyContext { EnforceSafeSearch = true };

        DnsPolicyDecision google = DnsPolicyEvaluator.Evaluate("www.google.com.vn", ctx);
        Assert.Equal(DnsPolicyAction.RedirectSafeSearch, google.Action);
        Assert.Equal(SafeSearchProvider.Google, google.SafeSearchProvider);

        DnsPolicyDecision bing = DnsPolicyEvaluator.Evaluate("www.bing.com", ctx);
        Assert.Equal(DnsPolicyAction.RedirectSafeSearch, bing.Action);
        Assert.Equal(SafeSearchProvider.Bing, bing.SafeSearchProvider);

        DnsPolicyDecision ddg = DnsPolicyEvaluator.Evaluate("duckduckgo.com", ctx);
        Assert.Equal(DnsPolicyAction.RedirectSafeSearch, ddg.Action);
        Assert.Equal(SafeSearchProvider.DuckDuckGo, ddg.SafeSearchProvider);

        // Non-search-engine domains continue to legacy filter
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("www.youtube.com", ctx).Action);
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("mail.google.com", ctx).Action);

        // Disabled SafeSearch continues to legacy filter
        var disabled = new DnsPolicyContext { EnforceSafeSearch = false };
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("www.google.com", disabled).Action);
    }

    [Fact]
    public void ServiceBlockCatalog_And_DnsPolicyEvaluator_BlockEnabledServicesAndCdnWithoutFalsePositives()
    {
        Assert.Equal(7, ServiceBlockCatalog.AllServiceIds.Count);

        // Verify every enabled service blocks all its primary + CDN domains (and subdomains) with TTL=10
        foreach (string serviceId in ServiceBlockCatalog.AllServiceIds)
        {
            var ctx = new DnsPolicyContext
            {
                EnforceSafeSearch = true,
                BlockedServices = [serviceId]
            };

            foreach (string rootDomain in ServiceBlockCatalog.Services[serviceId])
            {
                DnsPolicyDecision rootDecision = DnsPolicyEvaluator.Evaluate(rootDomain, ctx);
                Assert.Equal(DnsPolicyAction.Block, rootDecision.Action);
                Assert.Equal((uint)10, rootDecision.TtlSeconds);
                Assert.Equal(serviceId, rootDecision.MatchedServiceId);

                DnsPolicyDecision subDecision = DnsPolicyEvaluator.Evaluate($"cdn.{rootDomain}", ctx);
                Assert.Equal(DnsPolicyAction.Block, subDecision.Action);
                Assert.Equal(serviceId, subDecision.MatchedServiceId);
            }
        }

        // Only enabled services are blocked; disabled services continue to legacy filter
        var onlyTikTok = new DnsPolicyContext { BlockedServices = [ServiceBlockCatalog.ServiceTikTok] };
        Assert.Equal(DnsPolicyAction.Block, DnsPolicyEvaluator.Evaluate("v16.tiktokcdn.com", onlyTikTok).Action);
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("www.roblox.com", onlyTikTok).Action);

        // False-positive checks (especially short root "c.ai")
        var aiBlocked = new DnsPolicyContext { BlockedServices = [ServiceBlockCatalog.ServiceAiChat, ServiceBlockCatalog.ServiceRoblox] };
        Assert.Equal(DnsPolicyAction.Block, DnsPolicyEvaluator.Evaluate("c.ai", aiBlocked).Action);
        Assert.Equal(DnsPolicyAction.Block, DnsPolicyEvaluator.Evaluate("beta.c.ai", aiBlocked).Action);
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("abc.ai", aiBlocked).Action);
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("notroblox.com", aiBlocked).Action);
        Assert.Equal(DnsPolicyAction.ContinueToLegacyFilter, DnsPolicyEvaluator.Evaluate("olm.vn", aiBlocked).Action);
    }

    [Fact]
    public async Task DnsPacketHelper_BuildBlockedResponse_WritesCustomTtl_AndLocalDnsServerTracksRecentNonSecurityDomain()
    {
        byte[] query = DnsPacketHelper.BuildARecordQuery(0x55AA, "www.tiktok.com");
        Assert.True(DnsPacketHelper.TryParseQuery(query, out DnsQueryInfo info));

        byte[] blockedTtl5 = DnsPacketHelper.BuildBlockedResponse(query, info, ttlSeconds: 5);
        int ttlOffset = info.QuestionEndOffset + 6; // 2 (name ptr) + 2 (type) + 2 (class)
        Assert.Equal((uint)5, BinaryPrimitives.ReadUInt32BigEndian(blockedTtl5.AsSpan(ttlOffset, 4)));

        byte[] blockedTtl10 = DnsPacketHelper.BuildBlockedResponse(query, info, ttlSeconds: 10);
        Assert.Equal((uint)10, BinaryPrimitives.ReadUInt32BigEndian(blockedTtl10.AsSpan(ttlOffset, 4)));

        byte[] blockedDefault = DnsPacketHelper.BuildBlockedResponse(query, info);
        Assert.Equal((uint)60, BinaryPrimitives.ReadUInt32BigEndian(blockedDefault.AsSpan(ttlOffset, 4)));

        // LocalDnsServer recent blocked domain tracking excludes security alerts and respects maxAge
        var localConfig = new LocalConfig { DeviceId = "pc-dns-test", DeviceName = "PC-DNS" };
        await using var bridge = new FirebaseBridge(localConfig, configCachePath: Path.Combine(_tempDir, "dns_cache.json"), useServicePipeProxy: false);
        using var blocklist = new BlocklistManager(NullLogger<BlocklistManager>.Instance, _tempDir);
        var blockedLogs = new BlockedLogService(localConfig, bridge, NullLogger<BlockedLogService>.Instance, _tempDir);
        using var dnsServer = new LocalDnsServer(blocklist, blockedLogs, NullLogger<LocalDnsServer>.Instance);

        DateTime nowUtc = DateTime.UtcNow;
        dnsServer.RecordRecentBlockedDomain("tamper.vpn.example", KidGuardConstants.SecurityAlertCategory, nowUtc);
        Assert.False(dnsServer.TryGetRecentBlockedDomain(TimeSpan.FromMinutes(5), out _, out _, out _));

        dnsServer.RecordRecentBlockedDomain("www.tiktok.com", "Dịch vụ bị chặn (TikTok)", nowUtc.AddSeconds(-30));
        Assert.True(dnsServer.TryGetRecentBlockedDomain(TimeSpan.FromMinutes(5), out string domain, out string cat, out DateTime blockedAt));
        Assert.Equal("www.tiktok.com", domain);
        Assert.Equal("Dịch vụ bị chặn (TikTok)", cat);
        Assert.True((nowUtc - blockedAt) < TimeSpan.FromMinutes(1));

        // Expired maxAge returns false
        Assert.False(dnsServer.TryGetRecentBlockedDomain(TimeSpan.FromSeconds(5), out _, out _, out _));
    }
}
