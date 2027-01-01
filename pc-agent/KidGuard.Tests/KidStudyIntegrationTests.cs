using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using Xunit;

namespace KidGuard.Tests;

public sealed class KidStudyIntegrationTests
{
    [Fact]
    public void StudyRewardLedger_GrantsTwoMinutesOnPerfectScore_AndEnforcesThreeMathThreeVietnameseDailyCap()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"kg_study_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string ledgerPath = Path.Combine(tempDir, "kidstudy_rewards.json");

        try
        {
            var ledger = new StudyRewardLedger(ledgerPath);
            var day1 = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Local);

            // 1-question practice with 10/10 -> rejected (anti-farming: practice must have >= 5 questions)
            StudyRewardDecision tinyPractice = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:tiny",
                Kind = "practice",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Luyện 1 câu",
                Score = 10.0,
                Pending = 0,
                TotalQuestions = 1,
                UsedHint = false
            }, day1);
            Assert.Equal(0, tinyPractice.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward, tinyPractice.Outcome);

            // 5-question practice with hint used -> rejected (no hints allowed for reward)
            StudyRewardDecision hintedPractice = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:hinted",
                Kind = "practice",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Luyện 5 câu có gợi ý",
                Score = 10.0,
                Pending = 0,
                TotalQuestions = 5,
                UsedHint = true
            }, day1);
            Assert.Equal(0, hintedPractice.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward, hintedPractice.Outcome);

            // 5-question error_drill without hints & 10/10 -> eligible (+2 minutes)
            StudyRewardDecision cleanDrill = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:drill_ok",
                Kind = "error_drill",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Ôn Sổ lỗi Toán",
                Score = 10.0,
                Pending = 0,
                TotalQuestions = 5,
                UsedHint = false
            }, day1);
            Assert.Equal(2, cleanDrill.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.Granted, cleanDrill.Outcome);
            Assert.Equal(1, cleanDrill.MathGrantedToday);

            // Below 10 -> no reward
            StudyRewardDecision nine = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:m0",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Đề Toán số 1",
                Score = 9.0,
                Pending = 0
            }, day1);
            Assert.Equal(0, nine.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.ScoreBelowPerfect, nine.Outcome);

            // Pending essay grading -> no reward yet
            StudyRewardDecision pending = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:v0",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectVietnamese,
                Label = "Đề Tiếng Việt số 1",
                Score = null,
                Pending = 1
            }, day1);
            Assert.Equal(0, pending.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.PendingParentReview, pending.Outcome);

            // 2 more perfect Math exams -> reaches 3/3 Math cap (6 min total)
            for (int i = 2; i <= 3; i++)
            {
                StudyRewardDecision d = ledger.EvaluateAndRecord(new StudyCompletionPayload
                {
                    EventKey = $"run:m{i}",
                    Kind = "exam",
                    Subject = StudyRewardLedger.SubjectMath,
                    Label = $"Đề Toán #{i}",
                    Score = 10.0,
                    Pending = 0
                }, day1);
                Assert.Equal(2, d.GrantedMinutes);
                Assert.Equal(StudyRewardOutcome.Granted, d.Outcome);
                Assert.Equal(i, d.MathGrantedToday);
            }

            // Duplicate replay of run:m2 -> rejected
            StudyRewardDecision dup = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:m2",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Đề Toán #2",
                Score = 10.0,
                Pending = 0
            }, day1);
            Assert.Equal(0, dup.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.DuplicateEvent, dup.Outcome);

            // 4th perfect Math run on same day -> blocked by per-subject cap (3/3)
            StudyRewardDecision math4 = ledger.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:m4",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Đề Toán #4",
                Score = 10.0,
                Pending = 0
            }, day1);
            Assert.Equal(0, math4.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.SubjectDailyCapReached, math4.Outcome);

            // 3 perfect Vietnamese runs -> +2 min each (reaches 6 total = 12 min/day)
            for (int i = 1; i <= 3; i++)
            {
                StudyRewardDecision d = ledger.EvaluateAndRecord(new StudyCompletionPayload
                {
                    EventKey = $"run:v{i}",
                    Kind = "exam",
                    Subject = StudyRewardLedger.SubjectVietnamese,
                    Label = $"Đề TV #{i}",
                    Score = 10.0,
                    Pending = 0
                }, day1);
                Assert.Equal(2, d.GrantedMinutes);
                Assert.Equal(StudyRewardOutcome.Granted, d.Outcome);
                Assert.Equal(i, d.VietnameseGrantedToday);
                Assert.Equal((3 + i) * 2, d.TotalMinutesGrantedToday);
            }

            // Reload from disk to verify persistence -> 7th run still blocked at 12 minutes/day
            var reloaded = new StudyRewardLedger(ledgerPath);
            StudyRewardDecision seventh = reloaded.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:v4",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectVietnamese,
                Label = "Đề TV #4",
                Score = 10.0,
                Pending = 0
            }, day1);
            Assert.Equal(0, seventh.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.TotalDailyCapReached, seventh.Outcome);
            Assert.Equal(12, seventh.TotalMinutesGrantedToday);

            // Next day rolls over cleanly -> grants +2 minutes again
            var day2 = day1.AddDays(1);
            StudyRewardDecision nextDay = reloaded.EvaluateAndRecord(new StudyCompletionPayload
            {
                EventKey = "run:m_day2",
                Kind = "exam",
                Subject = StudyRewardLedger.SubjectMath,
                Label = "Đề Toán hôm sau",
                Score = 10.0,
                Pending = 0
            }, day2);
            Assert.Equal(2, nextDay.GrantedMinutes);
            Assert.Equal(1, nextDay.MathGrantedToday);
            Assert.Equal(0, nextDay.VietnameseGrantedToday);
            Assert.Equal(2, nextDay.TotalMinutesGrantedToday);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void StudyRewardLedger_FormatsVietnameseParentNotificationsAccurately()
    {
        var payload10 = new StudyCompletionPayload
        {
            EventKey = "run:101",
            Kind = "exam",
            Subject = StudyRewardLedger.SubjectMath,
            Label = "Đề Toán Cuối HK1",
            Score = 10.0,
            Pending = 0
        };
        var granted = new StudyRewardDecision(2, StudyRewardOutcome.Granted, 1, 0, 2);
        (string title10, string body10) = StudyRewardLedger.FormatParentNotification("PC-KEM", payload10, granted);
        Assert.Contains("KidStudy", title10);
        Assert.Contains("PC-KEM", body10);
        Assert.Contains("Đề Toán Cuối HK1", body10);
        Assert.Contains("+2 phút thưởng", body10);
        Assert.Contains("1/3 Toán", body10);

        var payload9 = new StudyCompletionPayload
        {
            EventKey = "run:102",
            Kind = "exam",
            Subject = StudyRewardLedger.SubjectMath,
            Label = "Đề Toán Cuối HK1",
            Score = 9.0,
            Pending = 0
        };
        var noReward = new StudyRewardDecision(0, StudyRewardOutcome.ScoreBelowPerfect, 1, 0, 2);
        (_, string body9) = StudyRewardLedger.FormatParentNotification("PC-KEM", payload9, noReward);
        Assert.Contains("9,0/10đ", body9);
        Assert.DoesNotContain("+2 phút", body9);

        var errorDrill = new StudyCompletionPayload
        {
            EventKey = "run:103",
            Kind = "error_drill",
            Subject = StudyRewardLedger.SubjectVietnamese,
            Label = "Ôn Sổ lỗi Tiếng Việt",
            Score = 10.0,
            Pending = 0
        };
        (string drillTitle, string drillBody) = StudyRewardLedger.FormatParentNotification("PC-KEM", errorDrill, granted);
        Assert.Contains("Sổ lỗi", drillTitle);
        Assert.Contains("Ôn Sổ lỗi Tiếng Việt", drillBody);
    }

    [Fact]
    public void ServiceBlockCatalog_RecognizesKidStudyAndBlocksAllMajorAiTools()
    {
        // KidStudy defaults are strictly gated to Internal-Only builds (absent on Public builds)
        if (KidGuard.Shared.Constants.KidGuardConstants.IsInternalOnlyBuild)
        {
            Assert.Contains("kidstudy", GlobalConfig.DefaultAlwaysAllowedApps);
            Assert.Contains("kidstudy", GlobalConfig.DefaultWhitelistTitleKeywords);
        }
        else
        {
            Assert.DoesNotContain("kidstudy", GlobalConfig.DefaultAlwaysAllowedApps);
            Assert.DoesNotContain("kidstudy", GlobalConfig.DefaultWhitelistTitleKeywords);
        }

        // KidStudy recognition (process, strict loopback URL; title-only spoofing rejected per KG-AI-05)
        Assert.True(ServiceBlockCatalog.IsKidStudyActivity("KidStudy.exe", "", null));
        Assert.True(ServiceBlockCatalog.IsKidStudyActivity("chrome", "Góc học lớp 5", "http://127.0.0.1:8756/"));
        Assert.False(ServiceBlockCatalog.IsKidStudyActivity("msedge", "KidStudy 2.1 • Lớp 5 - Microsoft Edge", null));
        Assert.False(ServiceBlockCatalog.IsKidStudyActivity("chrome", "YouTube - Google Chrome", "https://youtube.com"));

        // Expanded DNS AI Chat catalog covers major AI assistants without blocking normal Google/Firebase
        string[] aiDomains =
        [
            "chatgpt.com", "api.openai.com", "claude.ai", "gemini.google.com",
            "aistudio.google.com", "copilot.microsoft.com", "chat.deepseek.com",
            "perplexity.ai", "grok.com", "poe.com", "chat.qwen.ai", "kimi.ai",
            "gauthmath.com", "qanda.ai", "photomath.com"
        ];
        foreach (string domain in aiDomains)
        {
            Assert.True(
                ServiceBlockCatalog.TryMatchBlockedService(domain, [ServiceBlockCatalog.ServiceAiChat], out string svc),
                $"Expected AI domain to be blocked: {domain}");
            Assert.Equal(ServiceBlockCatalog.ServiceAiChat, svc);
        }

        Assert.False(ServiceBlockCatalog.TryMatchBlockedService("google.com", [ServiceBlockCatalog.ServiceAiChat], out _));
        Assert.False(ServiceBlockCatalog.TryMatchBlockedService("firestore.googleapis.com", [ServiceBlockCatalog.ServiceAiChat], out _));

        // Tab/App AI detection catches open AI tabs & apps but NEVER false-triggers on KidStudy or harmless words
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "ChatGPT - Google Chrome", "https://chatgpt.com/", out _));
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("msedge", "Google Gemini - Microsoft Edge", "https://gemini.google.com/app", out _));
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "DeepSeek - Into the Unknown", null, out _));
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("ChatGPT.exe", "ChatGPT", null, out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "KidStudy • Gia sư AI - Google Chrome", "http://127.0.0.1:8756/", out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "Bài đọc Cici và Kimi đi học - Google Chrome", "https://olm.vn/bai-doc", out _));
    }
}
