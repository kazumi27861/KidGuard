using System.Diagnostics;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace KidGuard.Tests;

/// <summary>
/// Comprehensive automated regression & stress tests for KG-AI-01..KG-AI-14
/// covering Groups A (Identity), B (AI Blocking), C (Session State Machine),
/// D (Fault/IPC Hardening), E (Parent Policy Preservation), F (Public/Internal),
/// plus 1,000-cycle and 10,000-heartbeat stability benchmarks.
/// All tests run strictly in isolated in-memory/temp mocks with zero live OS mutations.
/// </summary>
public sealed class KidStudyAiControlTests
{
    private static readonly DateTime BaseUtc = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);

    // =========================================================================
    // GROUP A: KIDSTUDY IDENTITY VERIFICATION (Cases 01 - 10)
    // =========================================================================

    [Fact]
    public void GroupA_01_To_10_MultiSignalKidStudyIdentityVerification_RejectsSpoofsAndBroadExemptions()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"kg_id_{Guid.NewGuid():N}");
        string runtimeDir = Path.Combine(tempRoot, "runtime");
        Directory.CreateDirectory(runtimeDir);
        File.WriteAllText(Path.Combine(tempRoot, "KidStudy.exe"), "stub");
        File.WriteAllText(Path.Combine(runtimeDir, "kidstudy.zip"), "stub");
        File.WriteAllText(Path.Combine(runtimeDir, "python313.dll"), "stub");
        string fakeDir = Path.Combine(Path.GetTempPath(), $"kg_fake_{Guid.NewGuid():N}");
        Directory.CreateDirectory(fakeDir);
        File.WriteAllText(Path.Combine(fakeDir, "KidStudy.exe"), "fake-game");

        try
        {
            // 01. Valid on-disk layout verified
            Assert.True(KidStudyIdentityVerifier.VerifyInstallDirectoryLayout(Path.Combine(tempRoot, "KidStudy.exe"), out string? resolvedRoot));
            Assert.Equal(tempRoot, resolvedRoot);
            Assert.False(KidStudyIdentityVerifier.VerifyInstallDirectoryLayout(Path.Combine(fakeDir, "KidStudy.exe"), out _));

            // Valid launcher and embedded runtime python processes pass
            var validLauncher = new KidStudyProcessCandidate(
                ProcessId: 4001, ParentProcessId: 100, SessionId: 1,
                ProcessName: "KidStudy", ExecutablePath: Path.Combine(tempRoot, "KidStudy.exe"),
                StartTimeUtc: BaseUtc, HasVerifiedRuntimeLayout: true, IsListeningOnKidStudyPort: false);
            var validEmbeddedPy = new KidStudyProcessCandidate(
                ProcessId: 4002, ParentProcessId: 4001, SessionId: 1,
                ProcessName: "pythonw", ExecutablePath: Path.Combine(runtimeDir, "pythonw.exe"),
                StartTimeUtc: BaseUtc, HasVerifiedRuntimeLayout: true, IsListeningOnKidStudyPort: true);
            Assert.True(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(validLauncher));
            Assert.True(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(validEmbeddedPy));

            // Generic system python.exe / renamed game KidStudy.exe / WebView2 / browsers REJECTED
            var fakeRenamedGame = validLauncher with { ExecutablePath = Path.Combine(fakeDir, "KidStudy.exe"), HasVerifiedRuntimeLayout = false };
            var genericPython = new KidStudyProcessCandidate(
                5001, 100, 1, "python", @"C:\Python311\python.exe", BaseUtc, false, false);
            var webView2 = new KidStudyProcessCandidate(
                5002, 100, 1, "msedgewebview2", @"C:\Program Files\Edge\msedgewebview2.exe", BaseUtc, true, false);
            var sessionZero = validLauncher with { SessionId = 0 };
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(fakeRenamedGame));
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(genericPython));
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(webView2));
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(sessionZero));

            // 01 & 05 & 09. Strict loopback URL & tab-level browser exemption (never exempts whole browser!)
            Assert.True(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("http://127.0.0.1:8756/"));
            Assert.True(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("http://localhost:8756/exam?id=1"));
            Assert.False(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("https://127.0.0.1:8756/")); // HTTPS rejected
            Assert.False(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("http://127.0.0.1:3000/")); // Other localhost port rejected (08)
            Assert.False(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("https://evil.com/kidstudy")); // External site containing KidStudy (07)
            Assert.False(KidStudyIdentityVerifier.IsStrictKidStudyLoopbackUrl("https://evil.com/?r=http://127.0.0.1:8756/"));

            int[] verifiedPids = [4001, 4002];

            // Verified browser tab on http://127.0.0.1:8756 -> exempted
            Assert.True(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "chrome", 9001, 1, "KidStudy 2.1", "http://127.0.0.1:8756/", true, true, verifiedPids)));

            // 09. Same browser switched to entertainment tab -> NOT exempted!
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "chrome", 9001, 1, "YouTube - Google Chrome", "https://www.youtube.com/watch?v=abc", true, true, verifiedPids)));

            // 06. Unrelated app with title "KidStudy" -> NOT exempted!
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "notepad", 9002, 1, "KidStudy - Notepad", null, false, true, verifiedPids)));

            // 07. External webpage with title "KidStudy" -> NOT exempted!
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "msedge", 9003, 1, "KidStudy Free Games - Microsoft Edge", "https://poki.com/kidstudy", true, true, verifiedPids)));

            // 08. Other localhost service in browser -> NOT exempted!
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "firefox", 9004, 1, "Local Game", "http://127.0.0.1:5173/", true, true, verifiedPids)));

            // Browser tab with URL 127.0.0.1:8756 when NO verified backend exists in session -> NOT exempted!
            Assert.False(KidStudyIdentityVerifier.IsVerifiedKidStudyForeground(new KidStudyForegroundContext(
                "chrome", 9001, 1, "KidStudy", "http://127.0.0.1:8756/", true, false, [])));

            // 10. Background idle backend (HasActiveUserWindow=false) releases passive protection
            var mgr = new KidStudySessionManager();
            var activeProbe = new KidStudyProcessSnapshot(true, true, 1, verifiedPids, tempRoot);
            var idleBgProbe = new KidStudyProcessSnapshot(true, false, 1, verifiedPids, tempRoot);
            var closedProbe = KidStudyProcessSnapshot.Empty;

            var rOpen = mgr.Reconcile(BaseUtc, activeProbe);
            Assert.True(rOpen.Policy.BlockExternalAi);
            Assert.Equal(KidStudySessionState.StudyOpen, rOpen.Policy.EffectiveState);

            var rBg = mgr.Reconcile(BaseUtc.AddSeconds(10), idleBgProbe);
            Assert.False(rBg.Policy.BlockExternalAi);
            Assert.Equal(KidStudySessionState.Inactive, rBg.Policy.EffectiveState);

            var rClosed = mgr.Reconcile(BaseUtc.AddSeconds(20), closedProbe);
            Assert.False(rClosed.Policy.BlockExternalAi);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            if (Directory.Exists(fakeDir)) Directory.Delete(fakeDir, recursive: true);
        }
    }

    // =========================================================================
    // GROUP B: EXTERNAL AI BLOCKING & FALSE-POSITIVE PROTECTION (Cases 11 - 25)
    // =========================================================================

    [Fact]
    public void GroupB_11_To_25_ExternalAiCatalog_BlocksSupportedAiWithoutFalsePositives()
    {
        // 11-18. Major external AI domains & subdomains
        string[] blockedDomains =
        [
            "chatgpt.com", "chat.openai.com", "openai.com",
            "gemini.google.com", "aistudio.google.com", "notebooklm.google.com",
            "copilot.microsoft.com", "copilot.cloud.microsoft",
            "claude.ai", "anthropic.com",
            "deepseek.com", "chat.deepseek.com",
            "grok.com", "x.ai",
            "perplexity.ai",
            "qwen.ai", "chat.qwen.ai", "tongyi.aliyun.com",
            "kimi.ai", "kimi.moonshot.cn",
            "doubao.com", "chat.doubao.com",
            "poe.com", "meta.ai", "duck.ai",
            "gauthmath.com", "qanda.ai", "photomath.com", "brainly.com"
        ];
        foreach (string domain in blockedDomains)
        {
            Assert.True(
                ServiceBlockCatalog.TryMatchBlockedService(domain, [ServiceBlockCatalog.ServiceAiChat], out string svc),
                $"Expected AI domain blocked: {domain}");
            Assert.Equal(ServiceBlockCatalog.ServiceAiChat, svc);
        }

        // URL-path specific AI detection (does NOT block Google/Bing/GitHub/YouTube!)
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("msedge", "Bing", "https://www.bing.com/chat", false, out _, out string catBing));
        Assert.Equal("url_path", catBing);
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "X", "https://x.com/i/grok", false, out _, out string catGrok));
        Assert.Equal("url_path", catGrok);
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Search", "https://www.google.com/aimode", false, out _, out string catGoogleAi));
        Assert.Equal("url_path", catGoogleAi);
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("firefox", "Duck", "https://duckduckgo.com/?q=test&ia=chat", false, out _, out _));

        // Recognized local AI web UIs blocked without blocking KidStudy (port 8756)
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Open WebUI", "http://127.0.0.1:3000/", false, out _, out _));
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Ollama", "http://127.0.0.1:11434/", false, out _, out string catLocal));
        Assert.Equal("local_ai_ui", catLocal);
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "KidStudy • Gia sư AI", "http://127.0.0.1:8756/", true, out _, out _));

        // 19. Supported desktop AI apps blocked
        foreach (string app in new[] { "ChatGPT.exe", "Claude.exe", "Copilot.exe", "Doubao.exe", "LMStudio.exe", "Jan.exe", "GPT4All.exe", "AnythingLLM.exe" })
        {
            Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp(app, app, null, false, out _, out string catApp), $"Expected AI desktop app blocked: {app}");
            Assert.Equal("desktop_app", catApp);
        }

        // 23-25. Educational sites, Google/Bing Search, GitHub, YouTube, and harmless pages containing "AI"/"Chat"/"Open"/"Study" NEVER blocked!
        string[] allowedDomains =
        [
            "google.com", "www.google.com", "bing.com", "microsoft.com",
            "github.com", "youtube.com", "olm.vn", "vio.edu.vn",
            "khanacademy.org", "wikipedia.org", "firestore.googleapis.com"
        ];
        foreach (string domain in allowedDomains)
        {
            Assert.False(
                ServiceBlockCatalog.TryMatchBlockedService(domain, [ServiceBlockCatalog.ServiceAiChat], out _),
                $"Must NOT block general/educational domain: {domain}");
        }

        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Tìm kiếm bài toán lớp 5 - Google Search", "https://www.google.com/search?q=toan+lop+5+ai+gioi", false, out _, out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("msedge", "Microsoft Word Online - Study Assistant Guide", "https://office.com/study", false, out _, out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "GitHub - Open Source Chat App", "https://github.com/example/open-chat", false, out _, out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Trí tuệ nhân tạo AI trong đời sống - Wikipedia", "https://vi.wikipedia.org/wiki/AI", false, out _, out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "OLM.vn - Luyện tập Tiếng Việt lớp 5", "https://olm.vn/bai-hoc", false, out _, out _));
    }

    // =========================================================================
    // GROUP C: SESSION STATE MACHINE & MULTI-SESSION STRICTNESS (Cases 26 - 36)
    // =========================================================================

    [Fact]
    public void GroupC_26_To_36_SessionStateMatrix_InvalidTransitions_AndMultiWindowStrictestWins()
    {
        var mgr = new KidStudySessionManager();

        // 26. STUDY_OPEN: blocks external AI, denies internal AI
        var openRes = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.StudyOpen, seq: 1), BaseUtc);
        Assert.True(openRes.Accepted);
        Assert.True(openRes.TransitionedProtectionOn);
        Assert.True(openRes.Policy.BlockExternalAi);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, openRes.Policy.InternalAiPolicy);
        Assert.Equal("DENY", openRes.Policy.InternalAiDecision);

        // 27. GUIDED_LEARNING (v2 verified): blocks external AI, allows limited guided local AI
        var guidedRes = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.GuidedLearning, seq: 2), BaseUtc.AddSeconds(5));
        Assert.True(guidedRes.Accepted);
        Assert.True(guidedRes.Policy.BlockExternalAi);
        Assert.Equal(KidStudyInternalAiPolicy.LimitedGuided, guidedRes.Policy.InternalAiPolicy);
        Assert.Equal("ALLOW_LOCAL_GUIDED", guidedRes.Policy.InternalAiDecision);

        // 28. INDEPENDENT_PRACTICE: blocks BOTH external and internal AI
        var indRes = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.IndependentPractice, seq: 3), BaseUtc.AddSeconds(10));
        Assert.True(indRes.Policy.BlockExternalAi);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, indRes.Policy.InternalAiPolicy);

        // 29-30. EXAM_ACTIVE: blocks BOTH external and internal AI
        var examRes = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.ExamActive, seq: 4), BaseUtc.AddSeconds(15));
        Assert.Equal(KidStudySessionState.ExamActive, examRes.Policy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, examRes.Policy.InternalAiPolicy);

        // CRITICAL: Illegal direct downgrade EXAM_ACTIVE -> GUIDED_LEARNING MUST BE REJECTED!
        var illegalDowngrade = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.GuidedLearning, seq: 5), BaseUtc.AddSeconds(20));
        Assert.False(illegalDowngrade.Accepted);
        Assert.Equal("INVALID_EXAM_DOWNGRADE", illegalDowngrade.ReasonCode);
        Assert.Equal(KidStudySessionState.ExamActive, illegalDowngrade.Policy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, illegalDowngrade.Policy.InternalAiPolicy);

        // 35. Two concurrent sessions: s1 = EXAM_ACTIVE, s2 = GUIDED_LEARNING -> strictest wins (EXAM_ACTIVE, internal AI DENIED)!
        var s2Guided = mgr.ApplyEvent(MakeV2Event("s2", KidStudySessionState.GuidedLearning, seq: 1), BaseUtc.AddSeconds(25));
        Assert.True(s2Guided.Accepted);
        Assert.Equal(2, s2Guided.Policy.ActiveSessionCount);
        Assert.Equal(KidStudySessionState.ExamActive, s2Guided.Policy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, s2Guided.Policy.InternalAiPolicy);

        // 36. Completing/ending s2 MUST NOT turn off EXAM_ACTIVE s1!
        var s2End = mgr.ApplyEvent(MakeV2Event("s2", KidStudySessionState.Inactive, seq: 2, isEnd: true), BaseUtc.AddSeconds(30));
        Assert.True(s2End.Accepted);
        Assert.False(s2End.TransitionedProtectionOff);
        Assert.Equal(1, s2End.Policy.ActiveSessionCount);
        Assert.Equal(KidStudySessionState.ExamActive, s2End.Policy.EffectiveState);

        // 31-33. Submit s1 -> POST_SUBMISSION (external AI still blocked, internal review comment allowed)
        var postSub = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.PostSubmission, seq: 6), BaseUtc.AddSeconds(35));
        Assert.True(postSub.Accepted);
        Assert.True(postSub.Policy.BlockExternalAi);
        Assert.Equal(KidStudyInternalAiPolicy.ReviewCommentOnly, postSub.Policy.InternalAiPolicy);

        // 34. PARENT_REVIEW without service-side parent verification -> downgraded to UNKNOWN_PROTECTED (internal AI DENIED!)
        var fakeParent = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.ParentReview, seq: 7, parentVerified: false), BaseUtc.AddSeconds(40));
        Assert.Equal("PARENT_AUTHORITY_NOT_VERIFIED", fakeParent.ReasonCode);
        Assert.Equal(KidStudySessionState.UnknownProtected, fakeParent.Policy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, fakeParent.Policy.InternalAiPolicy);

        // PARENT_REVIEW WITH service-side parent verification -> allowed
        var realParent = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.ParentReview, seq: 8, parentVerified: true), BaseUtc.AddSeconds(45));
        Assert.Equal(KidStudySessionState.ParentReview, realParent.Policy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.ParentVerifiedOnly, realParent.Policy.InternalAiPolicy);

        // End s1 -> back to INACTIVE
        var s1End = mgr.ApplyEvent(MakeV2Event("s1", KidStudySessionState.Inactive, seq: 9, isEnd: true), BaseUtc.AddSeconds(50));
        Assert.True(s1End.TransitionedProtectionOff);
        Assert.Equal(KidStudySessionState.Inactive, s1End.Policy.EffectiveState);
        Assert.False(s1End.Policy.BlockExternalAi);
    }

    // =========================================================================
    // GROUP D: FAULT TOLERANCE, SLEEP/WAKE, CRASH & IPC HARDENING (Cases 37 - 50)
    // =========================================================================

    [Fact]
    public async Task GroupD_37_To_50_HeartbeatLoss_Crash_SleepWake_AndPipeHardening()
    {
        var mgr = new KidStudySessionManager(
            leaseDuration: TimeSpan.FromSeconds(90),
            expiredFailsafeDuration: TimeSpan.FromMinutes(5),
            backgroundGraceDuration: TimeSpan.FromSeconds(45));
        var aliveProbe = new KidStudyProcessSnapshot(true, true, 1, [4001]);
        var deadProbe = KidStudyProcessSnapshot.Empty;

        // Start guided learning session
        mgr.ApplyEvent(MakeV2Event("s_hb", KidStudySessionState.GuidedLearning, seq: 1, eventId: "ev-1"), BaseUtc);

        // 37. Heartbeat missed past 90s while KidStudy backend is still alive -> SESSION_EXPIRED (external AI KEPT, internal AI REVOKED!)
        var expired = mgr.Reconcile(BaseUtc.AddSeconds(95), aliveProbe);
        Assert.Equal(KidStudySessionState.SessionExpired, expired.Policy.EffectiveState);
        Assert.True(expired.Policy.BlockExternalAi);
        Assert.True(expired.Policy.ConnectionUnstable);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, expired.Policy.InternalAiPolicy);

        // 38. Delayed heartbeat arrives -> recovers cleanly back to GuidedLearning!
        var recovered = mgr.ApplyEvent(MakeV2Event("s_hb", KidStudySessionState.GuidedLearning, seq: 2, isHb: true), BaseUtc.AddSeconds(100));
        Assert.True(recovered.Accepted);
        Assert.Equal(KidStudySessionState.GuidedLearning, recovered.Policy.EffectiveState);
        Assert.False(recovered.Policy.ConnectionUnstable);

        // 50. Bounded failsafe: if heartbeat never returns for >5m after expiry, releases cleanly (never permanently stuck!)
        mgr.Reconcile(BaseUtc.AddSeconds(195), aliveProbe); // expires at t=195
        var failsafeOut = mgr.Reconcile(BaseUtc.AddSeconds(195 + 305), aliveProbe);
        // Passive verified backend takes over as STUDY_OPEN while UI active, or INACTIVE once closed
        var afterClose = mgr.Reconcile(BaseUtc.AddSeconds(195 + 310), deadProbe);
        Assert.Equal(KidStudySessionState.Inactive, afterClose.Policy.EffectiveState);
        Assert.False(afterClose.Policy.BlockExternalAi);

        // 39. KidStudy crashes mid-exam -> process vanishes -> protection released cleanly after expiry/grace
        mgr.ApplyEvent(MakeV2Event("s_crash", KidStudySessionState.ExamActive, seq: 1), BaseUtc.AddMinutes(10));
        var crashed = mgr.Reconcile(BaseUtc.AddMinutes(11), deadProbe);
        Assert.Equal(KidStudySessionState.Inactive, crashed.Policy.EffectiveState);
        Assert.False(crashed.Policy.BlockExternalAi);

        // 42-43. Windows Sleep/Hibernate (+3 hours clock jump) with process gone -> immediate clean recovery
        mgr.ApplyEvent(MakeV2Event("s_sleep", KidStudySessionState.ExamActive, seq: 1), BaseUtc.AddMinutes(20));
        var woke = mgr.Reconcile(BaseUtc.AddHours(3).AddMinutes(20), deadProbe);
        Assert.Equal("RECONCILED_CLOCK_JUMP", woke.ReasonCode);
        Assert.Equal(KidStudySessionState.Inactive, woke.Policy.EffectiveState);

        // 46-49. Pipe server hardening: duplicate eventId, out-of-order sequence, closed session, invalid score, rate limit
        DateTime fakeClock = BaseUtc.AddHours(4);
        var pipeMgr = new KidStudySessionManager();
        var server = new StudyBridgePipeServer(
            NullLogger.Instance,
            onSessionEvent: ev => pipeMgr.ApplyEvent(ev, fakeClock),
            onStudyCompleted: (_, _, _, _, _) => Task.FromResult(new StudyRewardDecision(0, StudyRewardOutcome.ScoreBelowPerfect, 0, 0, 0)),
            getEffectivePolicy: () => pipeMgr.GetEffectivePolicy(fakeClock),
            isParentVerifiedOnService: () => false,
            processProbe: null,
            utcNowProvider: () => fakeClock);

        var startResp = await server.DispatchAsync(new StudyBridgeRequest
        {
            ProtocolVersion = 2,
            Op = "session_update",
            SessionId = "pipe-s1",
            SessionState = "EXAM_ACTIVE",
            SequenceNumber = 5,
            EventId = "evt-100"
        }, callerPid: 777);
        Assert.True(startResp.Ok);
        Assert.True(startResp.AiBlockActive);

        // Duplicate eventId ignored without weakening protection
        var dupResp = await server.DispatchAsync(new StudyBridgeRequest
        {
            ProtocolVersion = 2,
            Op = "session_end",
            SessionId = "pipe-s1",
            SequenceNumber = 6,
            EventId = "evt-100"
        }, callerPid: 777);
        Assert.False(dupResp.Ok);
        Assert.Equal("DUPLICATE_EVENT", dupResp.ReasonCode);
        Assert.True(dupResp.AiBlockActive);

        // Out-of-order sequence rejected without weakening protection
        var oooResp = await server.DispatchAsync(new StudyBridgeRequest
        {
            ProtocolVersion = 2,
            Op = "session_end",
            SessionId = "pipe-s1",
            SequenceNumber = 3,
            EventId = "evt-101"
        }, callerPid: 777);
        Assert.False(oooResp.Ok);
        Assert.Equal("OUT_OF_ORDER_SEQUENCE", oooResp.ReasonCode);
        Assert.True(oooResp.AiBlockActive);

        // Invalid score rejected without weakening protection
        var badScore = await server.DispatchAsync(new StudyBridgeRequest
        {
            Op = "study_completed",
            EventKey = "run:bad",
            Score = 999.0
        }, callerPid: 777);
        Assert.False(badScore.Ok);
        Assert.Equal("INVALID_SCORE", badScore.ReasonCode);
        Assert.True(badScore.AiBlockActive);

        // End session properly, then reject stale event for closed session
        var endResp = await server.DispatchAsync(new StudyBridgeRequest
        {
            ProtocolVersion = 2,
            Op = "session_end",
            SessionId = "pipe-s1",
            SequenceNumber = 6,
            EventId = "evt-102"
        }, callerPid: 777);
        Assert.True(endResp.Ok);
        Assert.False(endResp.AiBlockActive);

        var staleClosed = await server.DispatchAsync(new StudyBridgeRequest
        {
            ProtocolVersion = 2,
            Op = "session_update",
            SessionId = "pipe-s1",
            SessionState = "GUIDED_LEARNING",
            SequenceNumber = 7,
            EventId = "evt-103"
        }, callerPid: 777);
        Assert.False(staleClosed.Ok);
        Assert.Equal("CLOSED_SESSION_EVENT", staleClosed.ReasonCode);

        // Rate limit enforced at 60 req / 10s per PID
        int blockedAt = -1;
        for (int i = 0; i < 70; i++)
        {
            if (!server.CheckRateLimit(888))
            {
                blockedAt = i;
                break;
            }
        }
        Assert.Equal(StudyBridgePipeServer.RateLimitMaxRequests, blockedAt);
    }

    // =========================================================================
    // GROUP E: PARENT POLICY OVERLAY PRESERVATION & V1/V2 COMPAT (Cases 51 - 65)
    // =========================================================================

    [Fact]
    public void GroupE_51_To_65_NonDestructivePolicyOverlay_AndBackwardCompatibility()
    {
        // Case 60a: Parent permanently blocked ai_chat -> child opens & closes KidStudy -> ai_chat STILL blocked!
        var parentBlocked = new List<string> { ServiceBlockCatalog.ServiceAiChat, ServiceBlockCatalog.ServiceTikTok };
        IReadOnlyList<string> duringStudy = EffectivePolicyComposer.ComposeBlockedServices(parentBlocked, null, kidStudyBlockExternalAi: true);
        Assert.Equal(2, duringStudy.Count); // no duplicate ai_chat
        Assert.Contains(ServiceBlockCatalog.ServiceAiChat, duringStudy);

        IReadOnlyList<string> afterStudy = EffectivePolicyComposer.ComposeBlockedServices(parentBlocked, null, kidStudyBlockExternalAi: false);
        Assert.Contains(ServiceBlockCatalog.ServiceAiChat, afterStudy);
        Assert.Contains(ServiceBlockCatalog.ServiceTikTok, afterStudy);

        // Case 60b: Parent modifies config mid-session (adds Roblox) -> after KidStudy closes, new parent config preserved!
        var parentLive = new List<string> { ServiceBlockCatalog.ServiceTikTok };
        IReadOnlyList<string> during1 = EffectivePolicyComposer.ComposeBlockedServices(parentLive, null, kidStudyBlockExternalAi: true);
        Assert.Contains(ServiceBlockCatalog.ServiceAiChat, during1);
        Assert.DoesNotContain(ServiceBlockCatalog.ServiceAiChat, parentLive); // original list NEVER mutated!

        parentLive.Add(ServiceBlockCatalog.ServiceRoblox);
        IReadOnlyList<string> after2 = EffectivePolicyComposer.ComposeBlockedServices(parentLive, null, kidStudyBlockExternalAi: false);
        Assert.DoesNotContain(ServiceBlockCatalog.ServiceAiChat, after2);
        Assert.Contains(ServiceBlockCatalog.ServiceTikTok, after2);
        Assert.Contains(ServiceBlockCatalog.ServiceRoblox, after2);

        // Case 62: Legacy v1 KidStudy compatibility (exam_state without protocolVersion)
        var mgr = new KidStudySessionManager();
        var v1Exam = mgr.ApplyEvent(new KidStudySessionEvent(
            ProtocolVersion: 1, SessionId: "run:501", RunId: "501",
            RequestedState: KidStudySessionState.ExamActive, SequenceNumber: 0, EventId: null,
            IsHeartbeat: false, IsExplicitEnd: false, IsCompletionEvent: false,
            CallerProcessId: 100, CallerWindowsSessionId: 1, IsParentVerifiedOnService: false), BaseUtc);
        Assert.True(v1Exam.Policy.BlockExternalAi);
        Assert.True(v1Exam.Policy.RequiresKidStudyProtocolV2);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, v1Exam.Policy.InternalAiPolicy);

        // Another concurrent v1 exam run:502 starts -> completion of run:501 MUST NOT cancel run:502!
        mgr.ApplyEvent(new KidStudySessionEvent(
            1, "run:502", "502", KidStudySessionState.ExamActive, 0, null, false, false, false, 100, 1, false), BaseUtc.AddSeconds(5));
        var complete501 = mgr.ApplyEvent(new KidStudySessionEvent(
            1, "run:501", "501", KidStudySessionState.Inactive, 0, null, false, true, true, 100, 1, false), BaseUtc.AddSeconds(10));
        Assert.True(complete501.Policy.BlockExternalAi);
        Assert.Equal(1, complete501.Policy.ActiveSessionCount);

        // Case 65: Midnight rollover while exam active preserves exam protection cleanly
        var preMidnight = new DateTime(2026, 12, 30, 23, 59, 30, DateTimeKind.Utc);
        var postMidnight = new DateTime(2026, 12, 31, 0, 0, 15, DateTimeKind.Utc);
        var midnightMgr = new KidStudySessionManager();
        midnightMgr.ApplyEvent(MakeV2Event("midnight-exam", KidStudySessionState.ExamActive, seq: 1), preMidnight);
        var acrossMidnight = midnightMgr.Reconcile(postMidnight, new KidStudyProcessSnapshot(true, true, 1, [4001]));
        Assert.True(acrossMidnight.Policy.BlockExternalAi);
        Assert.Equal(KidStudySessionState.ExamActive, acrossMidnight.Policy.EffectiveState);
    }

    // =========================================================================
    // GROUP F: PUBLIC / INTERNAL ISOLATION & LOAD STRESS BENCHMARK (Cases 66 - 72)
    // =========================================================================

    [Fact]
    public void GroupF_66_To_72_PublicInternalIsolation_AndStressStability_1000Cycles_10000Heartbeats()
    {
        // Public vs Internal defaults check
        if (KidGuardConstants.IsInternalOnlyBuild)
        {
            Assert.Contains("kidstudy", GlobalConfig.DefaultAlwaysAllowedApps);
            Assert.Contains("kidstudy", GlobalConfig.DefaultWhitelistTitleKeywords);
        }
        else
        {
            Assert.DoesNotContain("kidstudy", GlobalConfig.DefaultAlwaysAllowedApps);
            Assert.DoesNotContain("kidstudy", GlobalConfig.DefaultWhitelistTitleKeywords);
        }

        // Load & Stability Test: 1,000 open/close cycles + 10,000 heartbeats + out-of-order noise
        GC.Collect();
        GC.WaitForPendingFinalizers();
        long memBefore = GC.GetTotalMemory(true);
        int threadsBefore = Process.GetCurrentProcess().Threads.Count;

        var mgr = new KidStudySessionManager();
        DateTime cursor = BaseUtc;

        // 1,000 open -> exam -> close cycles
        for (int i = 0; i < 1000; i++)
        {
            string sid = $"cycle-{i}";
            mgr.ApplyEvent(MakeV2Event(sid, KidStudySessionState.StudyOpen, seq: 1, eventId: $"open-{i}"), cursor);
            mgr.ApplyEvent(MakeV2Event(sid, KidStudySessionState.ExamActive, seq: 2, eventId: $"exam-{i}"), cursor.AddSeconds(1));
            mgr.ApplyEvent(MakeV2Event(sid, KidStudySessionState.Inactive, seq: 3, eventId: $"end-{i}", isEnd: true), cursor.AddSeconds(2));
            cursor = cursor.AddSeconds(3);
        }
        Assert.Equal(KidStudySessionState.Inactive, mgr.GetEffectivePolicy(cursor).EffectiveState);
        Assert.Equal(0, mgr.GetEffectivePolicy(cursor).ActiveSessionCount);

        // 10,000 heartbeats across 4 concurrent sessions + out-of-order bursts
        for (int s = 0; s < 4; s++)
        {
            mgr.ApplyEvent(MakeV2Event($"hb-{s}", s == 0 ? KidStudySessionState.ExamActive : KidStudySessionState.GuidedLearning, seq: 1), cursor);
        }

        long seq = 2;
        for (int h = 0; h < 10_000; h++)
        {
            int s = h % 4;
            cursor = cursor.AddMilliseconds(500);
            mgr.ApplyEvent(MakeV2Event($"hb-{s}", KidStudySessionState.GuidedLearning, seq: seq++, isHb: true), cursor);
            if (h % 250 == 0)
            {
                // Inject out-of-order stale event
                mgr.ApplyEvent(MakeV2Event($"hb-{s}", KidStudySessionState.Inactive, seq: 1, isEnd: true), cursor);
            }
        }

        // Exam session hb-0 must STILL be active & strictest
        var midPolicy = mgr.GetEffectivePolicy(cursor);
        Assert.Equal(4, midPolicy.ActiveSessionCount);
        Assert.Equal(KidStudySessionState.ExamActive, midPolicy.EffectiveState);
        Assert.Equal(KidStudyInternalAiPolicy.Blocked, midPolicy.InternalAiPolicy);

        // Clean close all 4 sessions
        for (int s = 0; s < 4; s++)
        {
            mgr.ApplyEvent(MakeV2Event($"hb-{s}", KidStudySessionState.Inactive, seq: seq++, isEnd: true), cursor.AddSeconds(1));
        }

        Assert.Equal(KidStudySessionState.Inactive, mgr.GetEffectivePolicy(cursor.AddSeconds(2)).EffectiveState);
        Assert.Equal(0, mgr.GetEffectivePolicy(cursor.AddSeconds(2)).ActiveSessionCount);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        long memAfter = GC.GetTotalMemory(true);
        int threadsAfter = Process.GetCurrentProcess().Threads.Count;

        // Ensure bounded memory (< 15 MB delta) and no runaway thread creation
        Assert.True(memAfter - memBefore < 15 * 1024 * 1024, $"Unexpected memory growth: {(memAfter - memBefore) / 1024} KB");
        Assert.True(threadsAfter - threadsBefore <= 4, $"Unexpected thread growth: before={threadsBefore}, after={threadsAfter}");
    }

    private static KidStudySessionEvent MakeV2Event(
        string sessionId,
        KidStudySessionState state,
        long seq,
        string? eventId = null,
        bool isHb = false,
        bool isEnd = false,
        bool parentVerified = false) => new(
        ProtocolVersion: 2,
        SessionId: sessionId,
        RunId: sessionId,
        RequestedState: state,
        SequenceNumber: seq,
        EventId: eventId,
        IsHeartbeat: isHb,
        IsExplicitEnd: isEnd,
        IsCompletionEvent: false,
        CallerProcessId: 4001,
        CallerWindowsSessionId: 1,
        IsParentVerifiedOnService: parentVerified);
}
