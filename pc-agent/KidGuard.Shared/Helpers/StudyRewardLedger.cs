using System.Globalization;
using System.Security.Cryptography;
using System.Text;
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
    DuplicateExam,
    SubjectDailyCapReached,
    TotalDailyCapReached,
    InvalidSubject,
    ProtectionUnverified,
    StorageCorrupted,
    PersistenceError
}

public sealed record StudyRewardDecision(
    int GrantedMinutes,
    StudyRewardOutcome Outcome,
    int MathGrantedToday,
    int VietnameseGrantedToday,
    int TotalMinutesGrantedToday);

public sealed class StudyCompletionPayload
{
    [JsonPropertyName("protocolVersion")]
    public int ProtocolVersion { get; set; } = 1;

    [JsonPropertyName("eventKey")]
    public string EventKey { get; set; } = string.Empty;

    [JsonPropertyName("eventId")]
    public string EventId { get; set; } = string.Empty;

    [JsonPropertyName("attemptId")]
    public string AttemptId { get; set; } = string.Empty;

    [JsonPropertyName("issueId")]
    public string IssueId { get; set; } = string.Empty;

    [JsonPropertyName("snapshotId")]
    public string SnapshotId { get; set; } = string.Empty;

    [JsonPropertyName("examCode")]
    public string ExamCode { get; set; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "exam";

    [JsonPropertyName("activityType")]
    public string ActivityType { get; set; } = string.Empty;

    /// <summary>0 = Toán, 1 = Tiếng Việt.</summary>
    [JsonPropertyName("subject")]
    public int Subject { get; set; }

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("runId")]
    public string RunId { get; set; } = string.Empty;

    [JsonPropertyName("score")]
    public double? Score { get; set; }

    [JsonPropertyName("rawScoreExact")]
    public string RawScoreExact { get; set; } = string.Empty;

    [JsonPropertyName("maxScoreExact")]
    public string MaxScoreExact { get; set; } = string.Empty;

    [JsonPropertyName("isExactPerfect")]
    public bool? IsExactPerfect { get; set; }

    [JsonPropertyName("pending")]
    public int Pending { get; set; }

    [JsonPropertyName("totalQuestions")]
    public int TotalQuestions { get; set; }

    [JsonPropertyName("answeredQuestions")]
    public int AnsweredQuestions { get; set; }

    [JsonPropertyName("correctQuestions")]
    public int CorrectQuestions { get; set; }

    [JsonPropertyName("incorrectQuestions")]
    public int IncorrectQuestions { get; set; }

    [JsonPropertyName("blankQuestions")]
    public int BlankQuestions { get; set; }

    [JsonPropertyName("usedHint")]
    public bool UsedHint { get; set; }

    [JsonPropertyName("usedAi")]
    public bool UsedAi { get; set; }

    [JsonPropertyName("isRetake")]
    public bool IsRetake { get; set; }

    [JsonPropertyName("matrixValid")]
    public bool? MatrixValid { get; set; }

    [JsonPropertyName("protectionStatus")]
    public string ProtectionStatus { get; set; } = string.Empty;

    [JsonPropertyName("completedAt")]
    public string CompletedAt { get; set; } = string.Empty;

    [JsonPropertyName("gradedAt")]
    public string GradedAt { get; set; } = string.Empty;
}

/// <summary>
/// Authoritative per-day reward ledger for KidStudy -> KidGuard Internal integration (v3.2.8).
/// Enforces:
/// - Exact Decimal 10/10 (NO 9.995 rounding loophole — KS-A09).
/// - Strict anti-farming: matrix-valid >= 5 questions, allowed activityType, no hint, no AI, no retake (KS-A05).
/// - +2 minutes (120s) per qualifying run, max 3 Math + 3 Vietnamese = max 6/day = 720s/day, non-rollover.
/// - Durable dedup across eventId/eventKey/attemptId/issueId/snapshotId/examCode that SURVIVES day rollover (KS-A05/A10).
/// - Crash-safe SHA-256 integrity envelope, .bak recovery, fail-closed on corruption, clock-rollback guard,
///   atomic write-through persistence with in-memory rollback on write error (KS-A10).
/// </summary>
public sealed class StudyRewardLedger
{
    public const int SchemaVersion = 2;
    public const int SubjectMath = 0;
    public const int SubjectVietnamese = 1;
    public const int DefaultRewardMinutesPerPerfectRun = 2;
    public const int DefaultRewardSecondsPerPerfectRun = 120;
    public const int DefaultMaxMathPerDay = 3;
    public const int DefaultMaxVietnamesePerDay = 3;
    public const int DefaultMaxTotalPerDay = 6;
    public const int DefaultMaxSecondsPerDay = 720;
    public const int DefaultMinPracticeQuestions = 5;
    public const decimal ExactPerfectScore = 10m;

    private static readonly HashSet<string> EligibleActivityTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "independent_exam",
        "paper_exam",
        "parent_assignment"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string? _storagePath;
    private readonly string? _backupPath;
    private readonly Action<string>? _applyAcl;
    private readonly object _syncLock = new();
    private LedgerState _state;
    private bool _storageCorrupted;

    public StudyRewardLedger(string? storagePath = null, Action<string>? applyAcl = null)
    {
        _storagePath = string.IsNullOrWhiteSpace(storagePath) ? null : storagePath;
        _backupPath = _storagePath is null ? null : _storagePath + ".bak";
        _applyAcl = applyAcl;
        (_state, _storageCorrupted) = LoadFromDisk(_storagePath, _backupPath);
    }

    public bool IsStorageCorrupted
    {
        get
        {
            lock (_syncLock)
            {
                return _storageCorrupted;
            }
        }
    }

    public StudyRewardDecision EvaluateAndRecord(StudyCompletionPayload payload, DateTime localNow)
    {
        ArgumentNullException.ThrowIfNull(payload);

        string rawTodayKey = localNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        lock (_syncLock)
        {
            // KS-A10: Fail-closed when both primary and backup ledger files are corrupted/tampered
            if (_storageCorrupted)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.StorageCorrupted);
            }

            // KS-A10: Clock rollback guard — never reset daily caps if Windows clock moves backwards
            string effectiveDateKey = RolloverIfNeededLocked(rawTodayKey);

            if (payload.Subject is not (SubjectMath or SubjectVietnamese))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.InvalidSubject);
            }

            string evKey = NormalizeKey(string.IsNullOrWhiteSpace(payload.EventId) ? payload.EventKey : payload.EventId);
            if (evKey.Length > 0 && _state.AwardedEventKeys.Contains(evKey))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.DuplicateEvent);
            }

            // Dedup across all stable exam/attempt/snapshot/code identifiers (never wiped on day rollover!)
            foreach (string dupKey in BuildExamDedupKeys(payload))
            {
                if (_state.AwardedExamKeys.Contains(dupKey))
                {
                    return BuildDecisionLocked(0, StudyRewardOutcome.DuplicateExam);
                }
            }

            if (payload.Pending > 0 || !payload.Score.HasValue && string.IsNullOrWhiteSpace(payload.RawScoreExact))
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.PendingParentReview);
            }

            // KS-A13: Reject unverified exam protection status
            string prot = (payload.ProtectionStatus ?? string.Empty).Trim().ToLowerInvariant();
            if (prot is "unverified_blocked" or "bypassed")
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.ProtectionUnverified);
            }

            // KS-A05: Strict anti-farming rules apply to ALL kinds (including exam & paper!)
            string kind = (payload.Kind ?? string.Empty).Trim().ToLowerInvariant();
            string actType = (payload.ActivityType ?? string.Empty).Trim().ToLowerInvariant();
            bool isAllowedKind = kind is "exam" or "paper";
            bool isAllowedActivity = actType.Length == 0 ? isAllowedKind : EligibleActivityTypes.Contains(actType);
            bool hasValidCount = payload.TotalQuestions >= DefaultMinPracticeQuestions;
            bool matrixOk = payload.MatrixValid ?? true;

            if (!isAllowedKind || !isAllowedActivity || !hasValidCount || !matrixOk || payload.UsedHint || payload.UsedAi || payload.IsRetake || payload.BlankQuestions > 0)
            {
                return BuildDecisionLocked(0, StudyRewardOutcome.NotEligibleForReward);
            }

            // KS-A09: Exact Decimal 10/10 verification (NO 9.995 rounding loophole!)
            if (!IsExactPerfectScore(payload))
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

            // Snapshot prior in-memory state so any disk persistence error rolls back cleanly (KS-A10)
            LedgerState prevSnapshot = CloneState(_state);

            if (payload.Subject == SubjectMath)
            {
                _state.MathCount++;
            }
            else
            {
                _state.VietnameseCount++;
            }

            if (evKey.Length > 0)
            {
                _state.AwardedEventKeys.Add(evKey);
            }
            foreach (string dupKey in BuildExamDedupKeys(payload))
            {
                _state.AwardedExamKeys.Add(dupKey);
            }
            _state.HighWaterDateKey = effectiveDateKey;

            if (!SaveToDiskLocked())
            {
                _state = prevSnapshot;
                return BuildDecisionLocked(0, StudyRewardOutcome.PersistenceError);
            }

            return BuildDecisionLocked(DefaultRewardMinutesPerPerfectRun, StudyRewardOutcome.Granted);
        }
    }

    public static bool IsExactPerfectScore(StudyCompletionPayload payload)
    {
        if (payload.IsExactPerfect == false)
        {
            return false;
        }
        if (payload.Pending > 0 || payload.BlankQuestions > 0)
        {
            return false;
        }
        if (!string.IsNullOrWhiteSpace(payload.RawScoreExact))
        {
            string raw = payload.RawScoreExact.Trim().Replace(',', '.');
            string maxStr = string.IsNullOrWhiteSpace(payload.MaxScoreExact)
                ? "10"
                : payload.MaxScoreExact.Trim().Replace(',', '.');
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal rawDec)
                || !decimal.TryParse(maxStr, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal maxDec)
                || maxDec <= 0m)
            {
                return false;
            }
            return rawDec == maxDec;
        }
        if (!payload.Score.HasValue)
        {
            return false;
        }
        decimal scoreDec = Convert.ToDecimal(payload.Score.Value, CultureInfo.InvariantCulture);
        return scoreDec == ExactPerfectScore;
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
        if (payload.Pending > 0 || (!payload.Score.HasValue && string.IsNullOrWhiteSpace(payload.RawScoreExact)))
        {
            scoreText = $"còn {Math.Max(1, payload.Pending)} câu tự luận chờ bố/mẹ chấm";
        }
        else if (!string.IsNullOrWhiteSpace(payload.RawScoreExact))
        {
            scoreText = $"{payload.RawScoreExact.Replace('.', ',')}/10đ";
        }
        else
        {
            string formatted = payload.Score!.Value.ToString("0.00", new CultureInfo("vi-VN"));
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
            StudyRewardOutcome.DuplicateExam or StudyRewardOutcome.DuplicateEvent =>
                " (đề này đã xét thưởng trước đó)",
            StudyRewardOutcome.PersistenceError or StudyRewardOutcome.StorageCorrupted =>
                " (cảnh báo: chưa ghi được sổ thưởng, cần bố/mẹ kiểm tra)",
            _ => string.Empty
        };

        string verb = isErrorDrill
            ? "vừa hoàn thành"
            : (payload.Pending > 0 ? "vừa nộp" : "vừa hoàn thành");

        string body = $"{devicePrefix}: Con {verb} {label} — {scoreText}{rewardSuffix}.";
        return (title, body);
    }

    private string RolloverIfNeededLocked(string rawTodayKey)
    {
        string effective = rawTodayKey;
        if (!string.IsNullOrWhiteSpace(_state.HighWaterDateKey)
            && string.CompareOrdinal(rawTodayKey, _state.HighWaterDateKey) < 0)
        {
            // Clock was rolled back -> keep high-water date so daily caps cannot reset!
            effective = _state.HighWaterDateKey;
        }

        if (!string.Equals(_state.DateKey, effective, StringComparison.Ordinal))
        {
            // Only reset daily counts; NEVER wipe AwardedEventKeys or AwardedExamKeys (prevents replay/clock-shift abuse!)
            _state.DateKey = effective;
            _state.HighWaterDateKey = effective;
            _state.MathCount = 0;
            _state.VietnameseCount = 0;
        }
        return effective;
    }

    private static IEnumerable<string> BuildExamDedupKeys(StudyCompletionPayload payload)
    {
        string attempt = NormalizeKey(payload.AttemptId);
        if (attempt.Length > 0) yield return "att:" + attempt;
        string issue = NormalizeKey(payload.IssueId);
        if (issue.Length > 0) yield return "iss:" + issue;
        string snap = NormalizeKey(payload.SnapshotId);
        if (snap.Length > 0) yield return "snp:" + snap;
        string code = NormalizeKey(payload.ExamCode).ToUpperInvariant();
        if (code.Length > 0) yield return "code:" + code;
    }

    private StudyRewardDecision BuildDecisionLocked(int grantedMinutes, StudyRewardOutcome outcome) =>
        new(
            GrantedMinutes: grantedMinutes,
            Outcome: outcome,
            MathGrantedToday: _state.MathCount,
            VietnameseGrantedToday: _state.VietnameseCount,
            TotalMinutesGrantedToday: (_state.MathCount + _state.VietnameseCount) * DefaultRewardMinutesPerPerfectRun);

    private static string NormalizeKey(string? key) =>
        string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();

    private static LedgerState CloneState(LedgerState src) => new()
    {
        DateKey = src.DateKey,
        HighWaterDateKey = src.HighWaterDateKey,
        MathCount = src.MathCount,
        VietnameseCount = src.VietnameseCount,
        AwardedEventKeys = new HashSet<string>(src.AwardedEventKeys, StringComparer.Ordinal),
        AwardedExamKeys = new HashSet<string>(src.AwardedExamKeys, StringComparer.Ordinal)
    };

    private static string ComputeSha256Hex(string content)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static (LedgerState? State, bool Valid) TryReadLedgerFile(string path)
    {
        try
        {
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return (null, false);
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, false);
            }

            // Schema v2 integrity envelope
            if (root.TryGetProperty("schemaVersion", out JsonElement sv) && sv.GetInt32() == SchemaVersion)
            {
                if (!root.TryGetProperty("stateJson", out JsonElement sj)
                    || !root.TryGetProperty("sha256", out JsonElement h))
                {
                    return (null, false);
                }
                string stateJson = sj.GetString() ?? string.Empty;
                string expectedHash = h.GetString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(stateJson)
                    || !string.Equals(ComputeSha256Hex(stateJson), expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    return (null, false);
                }
                LedgerState? parsed = JsonSerializer.Deserialize<LedgerState>(stateJson, JsonOptions);
                if (parsed is null) return (null, false);
                parsed.AwardedEventKeys ??= new HashSet<string>(StringComparer.Ordinal);
                parsed.AwardedExamKeys ??= new HashSet<string>(StringComparer.Ordinal);
                parsed.HighWaterDateKey ??= parsed.DateKey;
                return (parsed, true);
            }

            // Backward-compatible migration from legacy v1 plain JSON
            LedgerState? legacy = JsonSerializer.Deserialize<LedgerState>(json, JsonOptions);
            if (legacy is null) return (null, false);
            legacy.AwardedEventKeys ??= new HashSet<string>(StringComparer.Ordinal);
            legacy.AwardedExamKeys ??= new HashSet<string>(StringComparer.Ordinal);
            legacy.HighWaterDateKey = legacy.DateKey;
            return (legacy, true);
        }
        catch
        {
            return (null, false);
        }
    }

    private static (LedgerState State, bool Corrupted) LoadFromDisk(string? path, string? backupPath)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return (new LedgerState(), false);
        }

        bool primaryExists = File.Exists(path);
        bool backupExists = !string.IsNullOrWhiteSpace(backupPath) && File.Exists(backupPath);

        // True first-run initialization
        if (!primaryExists && !backupExists)
        {
            return (new LedgerState(), false);
        }

        if (primaryExists)
        {
            (LedgerState? primaryState, bool ok) = TryReadLedgerFile(path);
            if (ok && primaryState is not null)
            {
                return (primaryState, false);
            }
        }

        if (backupExists && backupPath is not null)
        {
            (LedgerState? bakState, bool ok) = TryReadLedgerFile(backupPath);
            if (ok && bakState is not null)
            {
                return (bakState, false);
            }
        }

        // Both primary and backup exist/failed -> fail closed (NEVER silently grant fresh daily cap!)
        return (new LedgerState(), true);
    }

    private bool SaveToDiskLocked()
    {
        if (string.IsNullOrWhiteSpace(_storagePath))
        {
            return true;
        }

        try
        {
            string? dir = Path.GetDirectoryName(_storagePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string stateJson = JsonSerializer.Serialize(_state, JsonOptions);
            var envelope = new LedgerEnvelope
            {
                SchemaVersion = SchemaVersion,
                Sha256 = ComputeSha256Hex(stateJson),
                StateJson = stateJson
            };
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope, JsonOptions));

            string tempPath = _storagePath + ".tmp";
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(_storagePath) && !string.IsNullOrWhiteSpace(_backupPath))
            {
                (_, bool prevOk) = TryReadLedgerFile(_storagePath);
                if (prevOk)
                {
                    File.Copy(_storagePath, _backupPath, overwrite: true);
                    _applyAcl?.Invoke(_backupPath);
                }
            }

            File.Move(tempPath, _storagePath, overwrite: true);
            _applyAcl?.Invoke(_storagePath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class LedgerEnvelope
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = StudyRewardLedger.SchemaVersion;

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;

        [JsonPropertyName("stateJson")]
        public string StateJson { get; set; } = string.Empty;
    }

    private sealed class LedgerState
    {
        [JsonPropertyName("dateKey")]
        public string DateKey { get; set; } = string.Empty;

        [JsonPropertyName("highWaterDateKey")]
        public string HighWaterDateKey { get; set; } = string.Empty;

        [JsonPropertyName("mathCount")]
        public int MathCount { get; set; }

        [JsonPropertyName("vietnameseCount")]
        public int VietnameseCount { get; set; }

        [JsonPropertyName("awardedEventKeys")]
        public HashSet<string> AwardedEventKeys { get; set; } = new(StringComparer.Ordinal);

        [JsonPropertyName("awardedExamKeys")]
        public HashSet<string> AwardedExamKeys { get; set; } = new(StringComparer.Ordinal);
    }
}
