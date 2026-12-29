using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using Xunit;

namespace KidGuard.Tests;

public sealed class KidStudyIntegrationTests
{
    private static StudyCompletionPayload ValidExam(
        string key,
        int subject,
        string label,
        decimal score = 10m,
        int totalQuestions = 10,
        string kind = "exam",
        string activityType = "independent_exam",
        bool usedHint = false,
        bool usedAi = false,
        bool isRetake = false,
        bool matrixValid = true) => new()
        {
            ProtocolVersion = KidGuardConstants.StudyBridgeProtocolVersion,
            EventKey = key,
            EventId = key,
            AttemptId = $"att:{key}",
            IssueId = $"iss:{key}",
            SnapshotId = $"snp:{key}",
            ExamCode = $"EX-{key}",
            Kind = kind,
            ActivityType = activityType,
            Subject = subject,
            Label = label,
            Score = (double)score,
            RawScoreExact = score.ToString(System.Globalization.CultureInfo.InvariantCulture),
            MaxScoreExact = "10",
            IsExactPerfect = score == 10m,
            Pending = 0,
            TotalQuestions = totalQuestions,
            AnsweredQuestions = totalQuestions,
            CorrectQuestions = score == 10m ? totalQuestions : Math.Max(0, totalQuestions - 1),
            IncorrectQuestions = score == 10m ? 0 : 1,
            BlankQuestions = 0,
            UsedHint = usedHint,
            UsedAi = usedAi,
            IsRetake = isRetake,
            MatrixValid = matrixValid,
            ProtectionStatus = "verified"
        };

    [Fact]
    public void StudyRewardLedger_GrantsTwoMinutesOnExactPerfectMatrixExam_AndEnforcesCaps()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"kg_study_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string ledgerPath = Path.Combine(tempDir, "kidstudy_rewards.json");

        try
        {
            var ledger = new StudyRewardLedger(ledgerPath);
            var day1 = new DateTime(2026, 12, 29, 9, 0, 0, DateTimeKind.Local);

            // KS-A05: 1-question exam, 5-question non-matrix, practice, error_drill, hint, AI, retake -> ALL rejected!
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("1q", 0, "Thi 1 câu", totalQuestions: 1), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("nomat", 0, "5 câu tự chọn", totalQuestions: 5, matrixValid: false), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("prac", 0, "Tự luyện", kind: "practice", activityType: "free_practice"), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("drill", 0, "Sổ lỗi", kind: "error_drill", activityType: "error_review"), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("hint", 0, "Có gợi ý", usedHint: true), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("ai", 0, "Có AI", usedAi: true), day1).Outcome);
            Assert.Equal(StudyRewardOutcome.NotEligibleForReward,
                ledger.EvaluateAndRecord(ValidExam("retake", 0, "Làm lại", isRetake: true), day1).Outcome);

            // KS-A09: 9.99, 9.994, 9.995, 9.996, 9.999 -> ALL rejected! (NO rounding loophole!)
            foreach (decimal badScore in new[] { 9.99m, 9.994m, 9.995m, 9.996m, 9.999m })
            {
                StudyRewardDecision d = ledger.EvaluateAndRecord(new StudyCompletionPayload
                {
                    EventId = $"near:{badScore}",
                    Kind = "exam",
                    ActivityType = "independent_exam",
                    Subject = 0,
                    Score = (double)badScore,
                    RawScoreExact = badScore.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    MaxScoreExact = "10",
                    IsExactPerfect = null,
                    TotalQuestions = 10,
                    MatrixValid = true
                }, day1);
                Assert.Equal(0, d.GrantedMinutes);
                Assert.Equal(StudyRewardOutcome.ScoreBelowPerfect, d.Outcome);
            }

            // 3 perfect Math exams -> +2 min each (6 min = 360s)
            for (int i = 1; i <= 3; i++)
            {
                StudyRewardDecision d = ledger.EvaluateAndRecord(ValidExam($"m{i}", 0, $"Đề Toán #{i}"), day1);
                Assert.Equal(2, d.GrantedMinutes);
                Assert.Equal(StudyRewardOutcome.Granted, d.Outcome);
                Assert.Equal(i, d.MathGrantedToday);
            }

            // Replay same event OR same issueId under new eventId -> blocked!
            Assert.Equal(StudyRewardOutcome.DuplicateEvent,
                ledger.EvaluateAndRecord(ValidExam("m2", 0, "Đề Toán #2 replay"), day1).Outcome);
            StudyCompletionPayload onlinePaperDup = ValidExam("m2_paper", 0, "Đề Toán #2 bản giấy", kind: "paper", activityType: "paper_exam");
            onlinePaperDup.IssueId = "iss:m2";
            Assert.Equal(StudyRewardOutcome.DuplicateExam,
                ledger.EvaluateAndRecord(onlinePaperDup, day1).Outcome);

            // 4th Math exam on same day -> blocked by subject cap (3/3)
            Assert.Equal(StudyRewardOutcome.SubjectDailyCapReached,
                ledger.EvaluateAndRecord(ValidExam("m4", 0, "Đề Toán #4"), day1).Outcome);

            // 3 perfect Vietnamese exams -> reaches 6 total = 12 min (720s)/day
            for (int i = 1; i <= 3; i++)
            {
                StudyRewardDecision d = ledger.EvaluateAndRecord(ValidExam($"v{i}", 1, $"Đề TV #{i}"), day1);
                Assert.Equal(2, d.GrantedMinutes);
                Assert.Equal(StudyRewardOutcome.Granted, d.Outcome);
                Assert.Equal(i, d.VietnameseGrantedToday);
                Assert.Equal((3 + i) * 2, d.TotalMinutesGrantedToday);
            }

            // Reload from disk -> 7th still blocked at 12 min/day
            var reloaded = new StudyRewardLedger(ledgerPath);
            StudyRewardDecision seventh = reloaded.EvaluateAndRecord(ValidExam("v4", 1, "Đề TV #4"), day1);
            Assert.Equal(0, seventh.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.TotalDailyCapReached, seventh.Outcome);
            Assert.Equal(12, seventh.TotalMinutesGrantedToday);

            // KS-A10: Clock rollback to previous day MUST NOT reset daily cap!
            StudyRewardDecision rollback = reloaded.EvaluateAndRecord(ValidExam("rollback", 0, "Lùi giờ"), day1.AddDays(-1));
            Assert.Equal(0, rollback.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.SubjectDailyCapReached, rollback.Outcome);

            // Next day resets daily count, but STILL rejects replay of day1's issueId!
            var day2 = day1.AddDays(1);
            StudyCompletionPayload replayDay2 = ValidExam("m1_day2_replay", 0, "Replay qua ngày");
            replayDay2.IssueId = "iss:m1";
            Assert.Equal(StudyRewardOutcome.DuplicateExam, reloaded.EvaluateAndRecord(replayDay2, day2).Outcome);

            StudyRewardDecision freshDay2 = reloaded.EvaluateAndRecord(ValidExam("m_day2", 0, "Đề Toán hôm sau"), day2);
            Assert.Equal(2, freshDay2.GrantedMinutes);
            Assert.Equal(1, freshDay2.MathGrantedToday);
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
    public void StudyRewardLedger_RecoversFromBackupAndFailsClosedWhenBothCorrupted()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"kg_corrupt_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string ledgerPath = Path.Combine(tempDir, "kidstudy_rewards.json");
        string bakPath = ledgerPath + ".bak";

        try
        {
            var day = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Local);
            var ledger = new StudyRewardLedger(ledgerPath);
            Assert.Equal(StudyRewardOutcome.Granted, ledger.EvaluateAndRecord(ValidExam("c1", 0, "Đề 1"), day).Outcome);
            Assert.Equal(StudyRewardOutcome.Granted, ledger.EvaluateAndRecord(ValidExam("c2", 0, "Đề 2"), day).Outcome);
            Assert.True(File.Exists(bakPath));

            // Corrupt primary only -> recovers from .bak (c1 still deduped!)
            File.WriteAllText(ledgerPath, "{corrupted-json!!!");
            var recovered = new StudyRewardLedger(ledgerPath);
            Assert.False(recovered.IsStorageCorrupted);
            Assert.Equal(StudyRewardOutcome.DuplicateEvent, recovered.EvaluateAndRecord(ValidExam("c1", 0, "Đề 1 replay"), day).Outcome);

            // Corrupt BOTH primary and backup -> fail closed! (NEVER grants fresh daily cap!)
            File.WriteAllText(ledgerPath, "{bad");
            File.WriteAllText(bakPath, "{also-bad");
            var broken = new StudyRewardLedger(ledgerPath);
            Assert.True(broken.IsStorageCorrupted);
            StudyRewardDecision blocked = broken.EvaluateAndRecord(ValidExam("c3", 1, "Đề mới"), day);
            Assert.Equal(0, blocked.GrantedMinutes);
            Assert.Equal(StudyRewardOutcome.StorageCorrupted, blocked.Outcome);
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
        var payload10 = ValidExam("101", 0, "Đề Toán Cuối HK1", score: 10m);
        var granted = new StudyRewardDecision(2, StudyRewardOutcome.Granted, 1, 0, 2);
        (string title10, string body10) = StudyRewardLedger.FormatParentNotification("PC-KEM", payload10, granted);
        Assert.Contains("KidStudy", title10);
        Assert.Contains("PC-KEM", body10);
        Assert.Contains("+2 phút thưởng", body10);
        Assert.Contains("1/3 Toán", body10);

        var payload9 = ValidExam("102", 0, "Đề Toán Cuối HK1", score: 9m);
        var noReward = new StudyRewardDecision(0, StudyRewardOutcome.ScoreBelowPerfect, 1, 0, 2);
        (_, string body9) = StudyRewardLedger.FormatParentNotification("PC-KEM", payload9, noReward);
        Assert.Contains("9/10đ", body9);
        Assert.DoesNotContain("+2 phút", body9);
    }

    [Fact]
    public void ServiceBlockCatalog_StrictKidStudyOriginAndAiBlocking()
    {
        // KS-A14: KidStudy defaults strictly gated to Internal-Only builds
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

        // KS-A12: Verified process or exact http://127.0.0.1:8756 / localhost:8756 ONLY; title spoofing rejected!
        Assert.True(ServiceBlockCatalog.IsKidStudyActivity("KidStudy.exe", "", null));
        Assert.True(ServiceBlockCatalog.IsKidStudyActivity("chrome", "Góc học lớp 5", "http://127.0.0.1:8756/"));
        Assert.True(ServiceBlockCatalog.IsKidStudyActivity("msedge", "Góc học lớp 5", "http://localhost:8756/"));
        Assert.False(ServiceBlockCatalog.IsKidStudyActivity("msedge", "KidStudy 2.1 • Lớp 5 - Microsoft Edge", null));
        Assert.False(ServiceBlockCatalog.IsKidStudyActivity("chrome", "KidStudy hack - YouTube", "https://youtube.com/watch?v=123"));
        Assert.False(ServiceBlockCatalog.IsKidStudyActivity("chrome", "KidStudy", "https://evil.com/?r=http://127.0.0.1:8756"));

        // AI domain & tab blocking
        Assert.True(ServiceBlockCatalog.TryMatchBlockedService("chatgpt.com", [ServiceBlockCatalog.ServiceAiChat], out _));
        Assert.False(ServiceBlockCatalog.TryMatchBlockedService("google.com", [ServiceBlockCatalog.ServiceAiChat], out _));
        Assert.True(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "ChatGPT - Google Chrome", "https://chatgpt.com/", out _));
        Assert.False(ServiceBlockCatalog.IsAiAssistantTabOrApp("chrome", "KidStudy • Gia sư AI", "http://127.0.0.1:8756/", out _));
    }
}
