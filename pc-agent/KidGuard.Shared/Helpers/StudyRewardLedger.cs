using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Helpers;

public enum StudyRewardOutcome
{
    Granted,
    NotEligibleForReward,
    ScoreBelowPerfect,
    PendingParentReview,
    DuplicateEvent,
    SubjectDailyCapReached,
    TotalDailyCapReached,
    InvalidSubject
}

public sealed record StudyRewardDecision(
    int GrantedMinutes,
    StudyRewardOutcome Outcome,
    int MathGrantedToday,
    int VietnameseGrantedToday,
    int TotalMinutesGrantedToday);

public sealed class StudyCompletionPayload
{
    [JsonPropertyName("eventKey")]
    public string EventKey { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "exam";

    /// <summary>0 = Toán, 1 = Tiếng Việt.</summary>
    [JsonPropertyName("subject")]
    public int Subject { get; set; }

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("score")]
    public double? Score { get; set; }

    [JsonPropertyName("pending")]
    public int Pending { get; set; }

    [JsonPropertyName("totalQuestions")]
    public int TotalQuestions { get; set; }

    [JsonPropertyName("usedHint")]
    public bool UsedHint { get; set; }
}

/// <summary>
/// Authoritative per-day reward ledger for KidStudy -> KidGuard integration.
/// Enforces exact 10/10 perfect score, +2 minutes per qualifying completion,
/// max 3 Math + 3 Vietnamese per day (max 6 completions = 12 minutes/day), and event deduplication.
/// </summary>
public sealed class StudyRewardLedger
{
    public const int SubjectMath = 0;
    public const int SubjectVietnamese = 1;
    public const int DefaultRewardMinutesPerPerfectRun = 2;
    public const int DefaultMaxMathPerDay = 3;
    public const int DefaultMaxVietnamesePerDay = 3;
    public const int DefaultMaxTotalPerDay = 6;
    public const int DefaultMinPracticeQuestions = 5;
    public const double PerfectScoreThreshold = 9.995;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string? _storagePath;
    private readonly Action<string>? _applyAcl;
    private readonly object _syncLock = new();
    private LedgerState _state;

    public StudyRewardLedger(string? storagePath = null, Action<string>? applyAcl = null)
    {
        _storagePath = string.IsNullOrWhiteSpace(storagePath) ? null : storagePath;
        _applyAcl = applyAcl;
        _state = LoadFromDisk(_storagePath);
    }

    public StudyRewardDecision EvaluateAndRecord(StudyCompletionPayload payload, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(payload);

        string todayKey = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        lock (_syncLock)
        {
            RolloverIfNeededLocked(todayKey);

            if (payload.Subject is not (SubjectMath or SubjectVietnamese))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.InvalidSubject);
            }

            string normalizedKey = NormalizeEventKey(payload.EventKey);
            if (normalizedKey.Length > 0 && _state.AwardedEventKeys.Contains(normalizedKey))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.DuplicateEvent);
            }

            if (payload.Pending > 0 || !payload.Score.HasValue)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.PendingParentReview);
            }

            string kind = (payload.Kind ?? string.Empty).Trim().ToLowerInvariant();
            bool isExamOrPaper = kind is "exam" or "paper";
            if (!isExamOrPaper && (payload.TotalQuestions < DefaultMinPracticeQuestions || payload.UsedHint))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.NotEligibleForReward);
            }

            if (payload.Score.Value < PerfectScoreThreshold)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.ScoreBelowPerfect);
            }

            int totalCount = _state.MathCount + _state.VietnameseCount;
            if (totalCount >= DefaultMaxTotalPerDay)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.TotalDailyCapReached);
            }

            if (payload.Subject == SubjectMath && _state.MathCount >= DefaultMaxMathPerDay)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.SubjectDailyCapReached);
            }

            if (payload.Subject == SubjectVietnamese && _state.VietnameseCount >= DefaultMaxVietnamesePerDay)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.SubjectDailyCapReached);
            }

            if (payload.Subject == SubjectMath)
            {
                _state.MathCount++;
            }
            else
            {
                _state.VietnameseCount++;
            }

            if (normalizedKey.Length > 0)
            {
                _state.AwardedEventKeys.Add(normalizedKey);
            }

            SaveToDiskLocked();
            return BuildDecisionLocked(DefaultRewardMinutesPerPerfectRun, StudyRewardOutcome.Granted);
        }
    }

    public (int MathCount, int VietnameseCount, int TotalMinutes) GetTodaySummary(DateTime localNow)
    {
        string todayKey = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        lock (_syncLock)
        {
            RolloverIfNeededLocked(todayKey);
            int total = (_state.MathCount + _state.VietnameseCount) * DefaultRewardMinutesPerPerfectRun;
            return (_state.MathCount, _state.VietnameseCount, total);
        }
    }

    public static (string Title, string Body) FormatParentNotification(
        string? deviceName,
        StudyCompletionPayload payload,
        StudyRewardDecision decision)
    {
        string devicePrefix = string.IsNullOrWhiteSpace(deviceName) ? "Máy của con" : deviceName.Trim();
        string subjectName = payload.Subject == SubjectVietnamese ? "Tiếng Việt" : "Toán";
        string label = string.IsNullOrWhiteSpace(payload.Label)
            ? $"bài {subjectName}"
            : payload.Label.Trim();
        string kind = (payload.Kind ?? string.Empty).Trim().ToLowerInvariant();
        bool isErrorDrill = kind == "error_drill";

        string title = isErrorDrill
            ? "✅ KidStudy • Hoàn thành Sổ lỗi"
            : "📚 KidStudy • Báo cáo học tập";

        string scoreText;
        if (payload.Pending > 0 || !payload.Score.HasValue)
        {
            scoreText = $"còn {Math.Max(1, payload.Pending)} câu tự luận chờ bố/mẹ chấm";
        }
        else
        {
            string formatted = payload.Score.Value.ToString("0.0", new CultureInfo("vi-VN"));
            scoreText = $"{formatted}/10đ";
        }

        string rewardSuffix = decision.Outcome switch
        {
            StudyRewardOutcome.Granted =>
                $" ⭐ (+{decision.GrantedMinutes} phút thưởng • Hôm nay: {decision.MathGrantedToday}/{DefaultMaxMathPerDay} Toán, {decision.VietnameseGrantedToday}/{DefaultMaxVietnamesePerDay} TV)",
            StudyRewardOutcome.SubjectDailyCapReached =>
                $" ⭐ (đã đủ giới hạn thưởng {DefaultMaxMathPerDay}/3 bài {subjectName} hôm nay)",
            StudyRewardOutcome.TotalDailyCapReached =>
                $" ⭐ (đã đủ giới hạn {DefaultMaxTotalPerDay} bài = {DefaultMaxTotalPerDay * DefaultRewardMinutesPerPerfectRun} phút thưởng hôm nay)",
            _ => string.Empty
        };

        string verb = isErrorDrill
            ? "vừa hoàn thành"
            : (payload.Pending > 0 ? "vừa nộp" : "vừa hoàn thành");

        string body = $"{devicePrefix}: Con {verb} {label} — {scoreText}{rewardSuffix}.";
        return (title, body);
    }

    private void RolloverIfNeededLocked(string todayKey)
    {
        if (!string.Equals(_state.DateKey, todayKey, StringComparison.Ordinal))
        {
            _state = new LedgerState { DateKey = todayKey };
        }
    }

    private StudyRewardDecision BuildDecisionLocked(int grantedMinutes, StudyRewardOutcome outcome) =>
        new(
            GrantedMinutes: grantedMinutes,
            Outcome: outcome,
            MathGrantedToday: _state.MathCount,
            VietnameseGrantedToday: _state.VietnameseCount,
            TotalMinutesGrantedToday: (_state.MathCount + _state.VietnameseCount) * DefaultRewardMinutesPerPerfectRun);

    private static string NormalizeEventKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();

    private static LedgerState LoadFromDisk(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return new LedgerState();
        }

        try
        {
            string json = File.ReadAllText(path);
            LedgerState? parsed = JsonSerializer.Deserialize<LedgerState>(json, JsonOptions);
            if (parsed is not null)
            {
                parsed.AwardedEventKeys ??= new HashSet<string>(StringComparer.Ordinal);
                return parsed;
            }
        }
        catch
        {
            // Ignore corrupted state file and start fresh for current day
        }

        return new LedgerState();
    }

    private void SaveToDiskLocked()
    {
        if (string.IsNullOrWhiteSpace(_storagePath))
        {
            return;
        }

        try
        {
            string? dir = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(_state, JsonOptions);
            string tempPath = _storagePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _storagePath, overwrite: true);
            _applyAcl?.Invoke(_storagePath);
        }
        catch
        {
            // Best-effort persistence; in-memory state remains authoritative for service lifetime
        }
    }

    private sealed class LedgerState
    {
        [JsonPropertyName("dateKey")]
        public string DateKey { get; set; } = string.Empty;

        [JsonPropertyName("mathCount")]
        public int MathCount { get; set; }

        [JsonPropertyName("vietnameseCount")]
        public int VietnameseCount { get; set; }

        [JsonPropertyName("awardedEventKeys")]
        public HashSet<string> AwardedEventKeys { get; set; } = new(StringComparer.Ordinal);
    }
}
