using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Authoritative per-day historical usage record persisted atomically on disk
/// and mirrored to Cloud <c>devices/{deviceId}/dailyStats/{date}</c>.
/// Unknown JSON properties from newer versions are preserved via <see cref="ExtraFields"/>.
/// </summary>
public sealed class DurableDailyStatRecord
{
    public const int CurrentSchemaVersion = 2;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("familyUid")]
    public string? FamilyUid { get; set; }

    /// <summary>
    /// Immutable local calendar date label (<c>yyyy-MM-dd</c>) captured when the day bucket was created.
    /// Changing OS timezone later never renames historical date keys.
    /// </summary>
    [JsonPropertyName("date")]
    public string Date { get; set; } = string.Empty;

    [JsonPropertyName("timeZoneId")]
    public string TimeZoneId { get; set; } = TimeZoneInfo.Local.Id;

    [JsonPropertyName("revision")]
    public long Revision { get; set; } = 1;

    [JsonPropertyName("syncedRevision")]
    public long SyncedRevision { get; set; }

    [JsonPropertyName("authoritativeSource")]
    public string AuthoritativeSource { get; set; } = "pc";

    [JsonPropertyName("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [JsonPropertyName("entertainmentSeconds")]
    public int EntertainmentSeconds { get; set; }

    [JsonPropertyName("bonusSeconds")]
    public int BonusSeconds { get; set; }

    [JsonPropertyName("blockedCount")]
    public int BlockedCount { get; set; }

    [JsonPropertyName("securityAlertCount")]
    public int SecurityAlertCount { get; set; }

    [JsonPropertyName("rewardMinutes")]
    public int RewardMinutes { get; set; }

    [JsonPropertyName("appUsage")]
    public Dictionary<string, int> AppUsage { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("deletedAtUtc")]
    public DateTime? DeletedAtUtc { get; set; }

    [JsonPropertyName("deletedBy")]
    public string? DeletedBy { get; set; }

    [JsonPropertyName("checksumSha256")]
    public string? ChecksumSha256 { get; set; }

    [JsonPropertyName("unresolvedConflicts")]
    public List<DailyStatConflictSnapshot>? UnresolvedConflicts { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtraFields { get; set; }

    [JsonIgnore]
    public bool IsDeleted => DeletedAtUtc.HasValue;

    public DurableDailyStatRecord Clone()
    {
        return new DurableDailyStatRecord
        {
            SchemaVersion = SchemaVersion,
            DeviceId = DeviceId,
            FamilyUid = FamilyUid,
            Date = Date,
            TimeZoneId = TimeZoneId,
            Revision = Revision,
            SyncedRevision = SyncedRevision,
            AuthoritativeSource = AuthoritativeSource,
            ActiveSeconds = ActiveSeconds,
            EntertainmentSeconds = EntertainmentSeconds,
            BonusSeconds = BonusSeconds,
            BlockedCount = BlockedCount,
            SecurityAlertCount = SecurityAlertCount,
            RewardMinutes = RewardMinutes,
            AppUsage = new Dictionary<string, int>(AppUsage ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
            UpdatedAtUtc = UpdatedAtUtc,
            DeletedAtUtc = DeletedAtUtc,
            DeletedBy = DeletedBy,
            ChecksumSha256 = ChecksumSha256,
            UnresolvedConflicts = UnresolvedConflicts?.Select(c => c.Clone()).ToList(),
            ExtraFields = ExtraFields is null
                ? null
                : ExtraFields.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
        };
    }

    public DailyHistoryEntry ToLegacyWeeklyHistoryEntry(int maxApps = 12)
    {
        var apps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (AppUsage is not null)
        {
            foreach (KeyValuePair<string, int> kv in AppUsage
                .Where(k => !string.IsNullOrWhiteSpace(k.Key) && k.Value > 0)
                .OrderByDescending(k => k.Value)
                .ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
                .Take(Math.Max(1, maxApps)))
            {
                apps[kv.Key] = kv.Value;
            }
        }

        return new DailyHistoryEntry
        {
            ActiveSeconds = Math.Max(0, ActiveSeconds),
            BlockedCount = Math.Max(0, BlockedCount),
            AppUsage = apps
        };
    }

    public string ComputeIntegritySha256()
    {
        var sb = new StringBuilder(256);
        sb.Append(SchemaVersion).Append('|')
            .Append(DeviceId ?? string.Empty).Append('|')
            .Append(FamilyUid ?? string.Empty).Append('|')
            .Append(Date ?? string.Empty).Append('|')
            .Append(TimeZoneId ?? string.Empty).Append('|')
            .Append(Revision).Append('|')
            .Append(AuthoritativeSource ?? string.Empty).Append('|')
            .Append(ActiveSeconds).Append('|')
            .Append(EntertainmentSeconds).Append('|')
            .Append(BonusSeconds).Append('|')
            .Append(BlockedCount).Append('|')
            .Append(SecurityAlertCount).Append('|')
            .Append(RewardMinutes).Append('|')
            .Append(DeletedAtUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? string.Empty).Append('|');

        if (AppUsage is not null)
        {
            foreach (KeyValuePair<string, int> kv in AppUsage.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append(kv.Key.Trim().ToLowerInvariant()).Append('=').Append(kv.Value).Append(';');
            }
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed class DailyStatConflictSnapshot
{
    [JsonPropertyName("source")]
    public string Source { get; set; } = string.Empty;

    [JsonPropertyName("detectedAtUtc")]
    public DateTime DetectedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("revision")]
    public long Revision { get; set; }

    [JsonPropertyName("activeSeconds")]
    public int ActiveSeconds { get; set; }

    [JsonPropertyName("blockedCount")]
    public int BlockedCount { get; set; }

    [JsonPropertyName("rewardMinutes")]
    public int RewardMinutes { get; set; }

    [JsonPropertyName("appUsage")]
    public Dictionary<string, int> AppUsage { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; }

    public DailyStatConflictSnapshot Clone() => new()
    {
        Source = Source,
        DetectedAtUtc = DetectedAtUtc,
        Revision = Revision,
        ActiveSeconds = ActiveSeconds,
        BlockedCount = BlockedCount,
        RewardMinutes = RewardMinutes,
        AppUsage = new Dictionary<string, int>(AppUsage ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase),
        UpdatedAtUtc = UpdatedAtUtc
    };
}

public sealed class HistoryBackupDocument
{
    public const string ExpectedBackupType = "kidguard_history_backup";

    [JsonPropertyName("backupType")]
    public string BackupType { get; set; } = ExpectedBackupType;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DurableDailyStatRecord.CurrentSchemaVersion;

    [JsonPropertyName("exportedAtUtc")]
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;

    [JsonPropertyName("familyUid")]
    public string? FamilyUid { get; set; }

    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("recordCount")]
    public int RecordCount { get; set; }

    [JsonPropertyName("records")]
    public List<DurableDailyStatRecord> Records { get; set; } = [];

    [JsonPropertyName("checksumSha256")]
    public string ChecksumSha256 { get; set; } = string.Empty;
}

public sealed class HistoryRestorePreview
{
    public bool IsValid { get; set; }
    public string? ErrorMessage { get; set; }
    public string SourceDeviceId { get; set; } = string.Empty;
    public string? SourceFamilyUid { get; set; }
    public List<string> RestorableDates { get; } = [];
    public List<string> DuplicateDates { get; } = [];
    public List<string> ConflictDates { get; } = [];
    public List<string> SkippedOutOfScopeDates { get; } = [];
    public List<string> MissingDatesInRange { get; } = [];
}

public sealed class HistoryMigrationResult
{
    public int SchemaVersion { get; set; } = DurableDailyStatRecord.CurrentSchemaVersion;
    public int ImportedFromLegacyCount { get; set; }
    public int ImportedFromCloudCount { get; set; }
    public int AlreadyUpToDateCount { get; set; }
    public int ConflictPreservedCount { get; set; }
    public int QuarantinedCorruptCount { get; set; }
    public bool Completed { get; set; }
    public List<string> Warnings { get; } = [];
}

public sealed class HistoryDiagnosticSummary
{
    public string StoreRoot { get; set; } = string.Empty;
    public string DeviceId { get; set; } = string.Empty;
    public int TotalDaysStored { get; set; }
    public int PendingCloudSyncDays { get; set; }
    public int TombstoneDays { get; set; }
    public int UnresolvedConflictDays { get; set; }
    public int QuarantinedFileCount { get; set; }
    public string? EarliestDate { get; set; }
    public string? LatestDate { get; set; }
    public List<string> RecentWarnings { get; } = [];
}

internal sealed class MigrationCheckpoint
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DurableDailyStatRecord.CurrentSchemaVersion;

    [JsonPropertyName("completed")]
    public bool Completed { get; set; }

    [JsonPropertyName("lastProcessedDate")]
    public string? LastProcessedDate { get; set; }

    [JsonPropertyName("completedAtUtc")]
    public DateTime? CompletedAtUtc { get; set; }

    [JsonPropertyName("migrationRuns")]
    public int MigrationRuns { get; set; }
}

/// <summary>
/// Atomic, cross-process-safe, per-day durable storage for KidGuard usage history.
/// Never prunes old days by age, never overwrites valid data with empty snapshots,
/// preserves unknown fields across version rollbacks, quarantines corrupt JSON files
/// without deleting them, and supports resumable idempotent migration and scoped backups.
/// </summary>
public sealed class DurableDailyHistoryStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _rootDirectory;
    private readonly string _deviceDirectory;
    private readonly string _quarantineDirectory;
    private readonly string _checkpointPath;
    private readonly string _deviceId;
    private readonly string? _familyUid;
    private readonly string _mutexName;
    private readonly object _inProcessLock = new();
    private readonly List<string> _recentWarnings = [];

    public DurableDailyHistoryStore(
        string deviceId,
        string? familyUid = null,
        string? rootDirectory = null)
    {
        _deviceId = string.IsNullOrWhiteSpace(deviceId) ? "default_device" : deviceId.Trim();
        _familyUid = string.IsNullOrWhiteSpace(familyUid) ? null : familyUid.Trim();
        _rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? KidGuardConstants.DurableHistoryDirectory
            : rootDirectory.Trim();

        string safeScope = BuildScopeFolderName(_familyUid, _deviceId);
        _deviceDirectory = Path.Combine(_rootDirectory, safeScope);
        _quarantineDirectory = Path.Combine(_deviceDirectory, "quarantine");
        _checkpointPath = Path.Combine(_deviceDirectory, "migration_checkpoint.json");

        byte[] nameHash = SHA256.HashData(Encoding.UTF8.GetBytes(_deviceDirectory.ToLowerInvariant()));
        _mutexName = @"Local\KidGuard_Hist_" + Convert.ToHexString(nameHash)[..16];
    }

    public string DeviceId => _deviceId;
    public string? FamilyUid => _familyUid;
    public string DeviceDirectory => _deviceDirectory;
    public string QuarantineDirectory => _quarantineDirectory;

    public static bool IsValidDateKey(string? dateKey)
    {
        return !string.IsNullOrWhiteSpace(dateKey)
            && dateKey.Length == 10
            && DateOnly.TryParseExact(dateKey, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    /// <summary>
    /// Reads a single day's durable record. If the primary file is corrupt, quarantines a copy
    /// without deleting the original and attempts recovery from the verified <c>.bak</c> copy.
    /// Returns <c>null</c> only if no valid record exists for that date.
    /// </summary>
    public DurableDailyStatRecord? GetDay(string dateKey)
    {
        if (!IsValidDateKey(dateKey))
        {
            return null;
        }

        return ExecuteWithCrossProcessLock(() => ReadDayLocked(dateKey));
    }

    /// <summary>
    /// Reads all valid durable records (excluding tombstones unless <paramref name="includeDeleted"/> is true),
    /// optionally bounded by inclusive <paramref name="fromDate"/> and <paramref name="toDate"/> (<c>yyyy-MM-dd</c>).
    /// </summary>
    public List<DurableDailyStatRecord> GetRange(
        string? fromDate = null,
        string? toDate = null,
        bool includeDeleted = false)
    {
        return ExecuteWithCrossProcessLock(() =>
        {
            var results = new List<DurableDailyStatRecord>();
            if (!Directory.Exists(_deviceDirectory))
            {
                return results;
            }

            foreach (string filePath in Directory.EnumerateFiles(_deviceDirectory, "????-??-??.json"))
            {
                string dateKey = Path.GetFileNameWithoutExtension(filePath);
                if (!IsValidDateKey(dateKey))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(fromDate) && string.CompareOrdinal(dateKey, fromDate) < 0)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(toDate) && string.CompareOrdinal(dateKey, toDate) > 0)
                {
                    continue;
                }

                DurableDailyStatRecord? rec = ReadDayLocked(dateKey);
                if (rec is null)
                {
                    continue;
                }

                if (!includeDeleted && rec.IsDeleted)
                {
                    continue;
                }

                results.Add(rec);
            }

            results.Sort((a, b) => string.CompareOrdinal(a.Date, b.Date));
            return results;
        });
    }

    /// <summary>
    /// Returns all records whose <see cref="DurableDailyStatRecord.Revision"/> exceeds
    /// <see cref="DurableDailyStatRecord.SyncedRevision"/> and need Cloud synchronization.
    /// </summary>
    public List<DurableDailyStatRecord> GetPendingCloudSyncRecords(int maxCount = 50)
    {
        return ExecuteWithCrossProcessLock(() =>
        {
            var pending = new List<DurableDailyStatRecord>();
            if (!Directory.Exists(_deviceDirectory))
            {
                return pending;
            }

            foreach (string filePath in Directory.EnumerateFiles(_deviceDirectory, "????-??-??.json"))
            {
                string dateKey = Path.GetFileNameWithoutExtension(filePath);
                if (!IsValidDateKey(dateKey))
                {
                    continue;
                }

                DurableDailyStatRecord? rec = ReadDayLocked(dateKey);
                if (rec is not null && rec.Revision > rec.SyncedRevision)
                {
                    pending.Add(rec);
                }
            }

            return pending
                .OrderByDescending(r => r.Date, StringComparer.Ordinal)
                .Take(Math.Max(1, maxCount))
                .ToList();
        });
    }

    /// <summary>
    /// Authoritatively updates or creates a day record from this PC's live monitoring state.
    /// Refuses to overwrite an existing non-zero record with an all-zero/empty record unless
    /// explicitly marked as a parent tombstone. Preserves unknown extension fields and original TimeZoneId.
    /// </summary>
    public DurableDailyStatRecord UpsertAuthoritativePcDay(
        string dateKey,
        int activeSeconds,
        int entertainmentSeconds,
        int bonusSeconds,
        int blockedCount,
        int securityAlertCount,
        int rewardMinutes,
        IReadOnlyDictionary<string, int>? appUsage,
        string? timeZoneId = null,
        DateTime? utcNow = null)
    {
        if (!IsValidDateKey(dateKey))
        {
            throw new ArgumentException($"Invalid date key '{dateKey}'. Expected yyyy-MM-dd.", nameof(dateKey));
        }

        DateTime nowUtc = (utcNow ?? DateTime.UtcNow).Kind == DateTimeKind.Utc
            ? (utcNow ?? DateTime.UtcNow)
            : (utcNow ?? DateTime.UtcNow).ToUniversalTime();

        return ExecuteWithCrossProcessLock(() =>
        {
            DurableDailyStatRecord? existing = ReadDayLocked(dateKey);

            // Never resurrect a day deliberately deleted by the parent after it was recorded.
            if (existing is not null && existing.IsDeleted && existing.DeletedAtUtc >= nowUtc.AddMinutes(-1))
            {
                return existing.Clone();
            }

            int safeActive = Math.Max(0, activeSeconds);
            int safeEntertainment = Math.Max(0, entertainmentSeconds);
            int safeBonus = Math.Max(0, bonusSeconds);
            int safeBlocked = Math.Max(0, blockedCount);
            int safeSecurity = Math.Max(0, securityAlertCount);
            int safeReward = Math.Max(0, rewardMinutes);

            var cleanApps = NormalizeAppUsage(appUsage);

            // Guard against accidental blank/empty overwrite of an existing confirmed day!
            bool incomingIsAllEmpty = safeActive == 0
                && safeEntertainment == 0
                && safeBonus == 0
                && safeBlocked == 0
                && safeSecurity == 0
                && safeReward == 0
                && cleanApps.Count == 0;

            if (existing is not null && !existing.IsDeleted && incomingIsAllEmpty && HasAnyMetrics(existing))
            {
                AddWarning($"Skipped empty PC overwrite for date {dateKey} (existing active={existing.ActiveSeconds}s).");
                return existing.Clone();
            }

            // If existing record is non-deleted, keep original TimeZoneId (changing timezone never relabels history)
            // and never regress counters if same-day state was partially reset on an unhydrated restart.
            bool unchanged = existing is not null
                && !existing.IsDeleted
                && existing.ActiveSeconds == safeActive
                && existing.EntertainmentSeconds == safeEntertainment
                && existing.BonusSeconds == safeBonus
                && existing.BlockedCount == safeBlocked
                && existing.SecurityAlertCount == safeSecurity
                && existing.RewardMinutes == safeReward
                && DictionaryEquals(existing.AppUsage, cleanApps);

            if (unchanged)
            {
                return existing!.Clone();
            }

            var next = new DurableDailyStatRecord
            {
                SchemaVersion = DurableDailyStatRecord.CurrentSchemaVersion,
                DeviceId = _deviceId,
                FamilyUid = _familyUid,
                Date = dateKey,
                TimeZoneId = !string.IsNullOrWhiteSpace(existing?.TimeZoneId)
                    ? existing.TimeZoneId
                    : (!string.IsNullOrWhiteSpace(timeZoneId) ? timeZoneId : TimeZoneInfo.Local.Id),
                Revision = (existing?.Revision ?? 0) + 1,
                SyncedRevision = existing?.SyncedRevision ?? 0,
                AuthoritativeSource = "pc",
                ActiveSeconds = safeActive,
                EntertainmentSeconds = safeEntertainment,
                BonusSeconds = safeBonus,
                BlockedCount = safeBlocked,
                SecurityAlertCount = safeSecurity,
                RewardMinutes = safeReward,
                AppUsage = cleanApps,
                UpdatedAtUtc = nowUtc,
                DeletedAtUtc = null,
                DeletedBy = null,
                UnresolvedConflicts = existing?.UnresolvedConflicts?.Select(c => c.Clone()).ToList(),
                ExtraFields = existing?.ExtraFields?.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal)
            };

            WriteDayAtomicLocked(next);
            return next.Clone();
        });
    }

    /// <summary>
    /// Marks a durable record as synced up to <paramref name="confirmedRevision"/> ONLY after
    /// Cloud Firestore confirms the write.
    /// </summary>
    public bool MarkCloudSynced(string dateKey, long confirmedRevision)
    {
        if (!IsValidDateKey(dateKey) || confirmedRevision <= 0)
        {
            return false;
        }

        return ExecuteWithCrossProcessLock(() =>
        {
            DurableDailyStatRecord? existing = ReadDayLocked(dateKey);
            if (existing is null)
            {
                return false;
            }

            long target = Math.Min(existing.Revision, confirmedRevision);
            if (target <= existing.SyncedRevision)
            {
                return true;
            }

            existing.SyncedRevision = target;
            WriteDayAtomicLocked(existing);
            return true;
        });
    }

    /// <summary>
    /// Marks a deliberate parent deletion tombstone for <paramref name="dateKey"/> so an offline PC
    /// will NOT resurrect the deleted day when it reconnects.
    /// </summary>
    public DurableDailyStatRecord MarkDayDeleted(string dateKey, string deletedBy, DateTime? deletedAtUtc = null)
    {
        if (!IsValidDateKey(dateKey))
        {
            throw new ArgumentException($"Invalid date key '{dateKey}'.", nameof(dateKey));
        }

        DateTime nowUtc = (deletedAtUtc ?? DateTime.UtcNow).ToUniversalTime();
        return ExecuteWithCrossProcessLock(() =>
        {
            DurableDailyStatRecord? existing = ReadDayLocked(dateKey);
            var tombstone = existing?.Clone() ?? new DurableDailyStatRecord
            {
                DeviceId = _deviceId,
                FamilyUid = _familyUid,
                Date = dateKey,
                TimeZoneId = TimeZoneInfo.Local.Id
            };

            tombstone.SchemaVersion = DurableDailyStatRecord.CurrentSchemaVersion;
            tombstone.ActiveSeconds = 0;
            tombstone.EntertainmentSeconds = 0;
            tombstone.BonusSeconds = 0;
            tombstone.BlockedCount = 0;
            tombstone.SecurityAlertCount = 0;
            tombstone.RewardMinutes = 0;
            tombstone.AppUsage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            tombstone.DeletedAtUtc = nowUtc;
            tombstone.DeletedBy = string.IsNullOrWhiteSpace(deletedBy) ? "parent" : deletedBy.Trim();
            tombstone.UpdatedAtUtc = nowUtc;
            tombstone.Revision = (existing?.Revision ?? 0) + 1;
            tombstone.SyncedRevision = existing?.SyncedRevision ?? 0;

            WriteDayAtomicLocked(tombstone);
            return tombstone.Clone();
        });
    }

    /// <summary>
    /// Merges an external/cloud record into the local durable store without double-counting,
    /// without blindly taking <c>max</c> across incompatible sources, and honoring tombstones.
    /// </summary>
    public DurableDailyStatRecord? MergeExternalRecord(
        DurableDailyStatRecord incoming,
        bool markAsSyncedIfAdopted = false)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        if (!IsValidDateKey(incoming.Date))
        {
            return null;
        }

        // Strict device/family scope guard so two families or devices never bleed into each other.
        if (!string.IsNullOrWhiteSpace(incoming.DeviceId)
            && !string.Equals(incoming.DeviceId.Trim(), _deviceId, StringComparison.Ordinal))
        {
            AddWarning($"Rejected cross-device merge: incoming device '{incoming.DeviceId}' != '{_deviceId}' on {incoming.Date}.");
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_familyUid)
            && !string.IsNullOrWhiteSpace(incoming.FamilyUid)
            && !string.Equals(incoming.FamilyUid.Trim(), _familyUid, StringComparison.Ordinal))
        {
            AddWarning($"Rejected cross-family merge on {incoming.Date}.");
            return null;
        }

        return ExecuteWithCrossProcessLock(() => MergeExternalRecordLocked(incoming, markAsSyncedIfAdopted));
    }

    /// <summary>
    /// Versioned, idempotent, resumable migration reading BOTH legacy local <c>daily_stats.json</c>
    /// snapshots and Cloud records, merging per-day without deleting any source files.
    /// Running multiple times produces identical totals and never double-counts.
    /// </summary>
    public HistoryMigrationResult RunIdempotentMigration(
        IReadOnlyDictionary<string, DailyHistoryEntry>? legacyWeeklyHistory,
        IReadOnlyDictionary<string, int>? legacyWeeklyUsage,
        IReadOnlyList<DurableDailyStatRecord>? cloudDailyStats = null,
        IReadOnlyDictionary<string, DailyHistoryEntry>? cloudWeeklyHistory = null,
        Func<string, bool>? abortBeforeDateForTest = null)
    {
        return ExecuteWithCrossProcessLock(() =>
        {
            var result = new HistoryMigrationResult();
            MigrationCheckpoint checkpoint = LoadCheckpointLocked();

            var candidateDates = new SortedSet<string>(StringComparer.Ordinal);
            if (legacyWeeklyHistory is not null)
            {
                foreach (string k in legacyWeeklyHistory.Keys)
                {
                    if (IsValidDateKey(k)) candidateDates.Add(k);
                }
            }

            if (legacyWeeklyUsage is not null)
            {
                foreach (string k in legacyWeeklyUsage.Keys)
                {
                    if (IsValidDateKey(k)) candidateDates.Add(k);
                }
            }

            if (cloudDailyStats is not null)
            {
                foreach (DurableDailyStatRecord rec in cloudDailyStats)
                {
                    if (IsValidDateKey(rec.Date)) candidateDates.Add(rec.Date);
                }
            }

            if (cloudWeeklyHistory is not null)
            {
                foreach (string k in cloudWeeklyHistory.Keys)
                {
                    if (IsValidDateKey(k)) candidateDates.Add(k);
                }
            }

            var cloudMap = (cloudDailyStats ?? [])
                .Where(r => IsValidDateKey(r.Date))
                .GroupBy(r => r.Date, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Revision).ThenByDescending(x => x.UpdatedAtUtc).First(), StringComparer.Ordinal);

            foreach (string dateKey in candidateDates)
            {
                if (abortBeforeDateForTest is not null && abortBeforeDateForTest(dateKey))
                {
                    checkpoint.Completed = false;
                    SaveCheckpointLocked(checkpoint);
                    result.Completed = false;
                    result.Warnings.Add($"Migration interrupted cleanly before {dateKey}; checkpoint saved.");
                    return result;
                }

                // 1. Legacy local source
                DurableDailyStatRecord? legacyRec = BuildLegacyRecord(dateKey, legacyWeeklyHistory, legacyWeeklyUsage, "legacy_local");
                if (legacyRec is not null)
                {
                    DurableDailyStatRecord? before = ReadDayLocked(dateKey);
                    DurableDailyStatRecord? after = MergeExternalRecordLocked(legacyRec, markAsSyncedIfAdopted: false);
                    if (before is null && after is not null)
                    {
                        result.ImportedFromLegacyCount++;
                    }
                    else if (after?.UnresolvedConflicts?.Count > (before?.UnresolvedConflicts?.Count ?? 0))
                    {
                        result.ConflictPreservedCount++;
                    }
                    else
                    {
                        result.AlreadyUpToDateCount++;
                    }
                }

                // 2. Cloud durable dailyStats source (preferred over cloud weeklyHistory)
                if (cloudMap.TryGetValue(dateKey, out DurableDailyStatRecord? cloudRec))
                {
                    DurableDailyStatRecord? before = ReadDayLocked(dateKey);
                    DurableDailyStatRecord? after = MergeExternalRecordLocked(cloudRec, markAsSyncedIfAdopted: true);
                    if (before is null && after is not null)
                    {
                        result.ImportedFromCloudCount++;
                    }
                    else if (after?.UnresolvedConflicts?.Count > (before?.UnresolvedConflicts?.Count ?? 0))
                    {
                        result.ConflictPreservedCount++;
                    }
                    else
                    {
                        result.AlreadyUpToDateCount++;
                    }
                }
                else if (cloudWeeklyHistory is not null && cloudWeeklyHistory.TryGetValue(dateKey, out DailyHistoryEntry? cloudLegacy))
                {
                    var cloudLegacyRec = BuildLegacyRecord(dateKey, cloudWeeklyHistory, null, "cloud_weekly_legacy");
                    if (cloudLegacyRec is not null)
                    {
                        DurableDailyStatRecord? before = ReadDayLocked(dateKey);
                        DurableDailyStatRecord? after = MergeExternalRecordLocked(cloudLegacyRec, markAsSyncedIfAdopted: true);
                        if (before is null && after is not null)
                        {
                            result.ImportedFromCloudCount++;
                        }
                        else if (after?.UnresolvedConflicts?.Count > (before?.UnresolvedConflicts?.Count ?? 0))
                        {
                            result.ConflictPreservedCount++;
                        }
                        else
                        {
                            result.AlreadyUpToDateCount++;
                        }
                    }
                }

                checkpoint.LastProcessedDate = dateKey;
                SaveCheckpointLocked(checkpoint);
            }

            checkpoint.Completed = true;
            checkpoint.CompletedAtUtc = DateTime.UtcNow;
            checkpoint.MigrationRuns++;
            SaveCheckpointLocked(checkpoint);
            result.Completed = true;
            return result;
        });
    }

    /// <summary>
    /// Exports a dedicated, checksummed History Backup document scoped to this family/device.
    /// Completely separate from GlobalConfig backup.
    /// </summary>
    public HistoryBackupDocument ExportHistoryBackup(
        string deviceName,
        string? fromDate = null,
        string? toDate = null)
    {
        List<DurableDailyStatRecord> records = GetRange(fromDate, toDate, includeDeleted: false);
        var doc = new HistoryBackupDocument
        {
            BackupType = HistoryBackupDocument.ExpectedBackupType,
            SchemaVersion = DurableDailyStatRecord.CurrentSchemaVersion,
            ExportedAtUtc = DateTime.UtcNow,
            FamilyUid = _familyUid,
            DeviceId = _deviceId,
            DeviceName = string.IsNullOrWhiteSpace(deviceName) ? _deviceId : deviceName.Trim(),
            RecordCount = records.Count,
            Records = records
        };
        doc.ChecksumSha256 = ComputeBackupChecksum(doc);
        return doc;
    }

    /// <summary>
    /// Previews restoring a History Backup without mutating any data on disk.
    /// Reports restorable days, duplicates, conflicts, out-of-scope records, and missing calendar gaps.
    /// </summary>
    public HistoryRestorePreview PreviewHistoryRestore(
        HistoryBackupDocument? backup,
        bool allowRelinkedDeviceInSameFamily = false,
        string? fromDate = null,
        string? toDate = null)
    {
        var preview = new HistoryRestorePreview();
        if (backup is null || !string.Equals(backup.BackupType, HistoryBackupDocument.ExpectedBackupType, StringComparison.Ordinal))
        {
            preview.IsValid = false;
            preview.ErrorMessage = "Tệp không phải bản sao lưu lịch sử KidGuard hợp lệ.";
            return preview;
        }

        string expectedHash = ComputeBackupChecksum(backup);
        if (!string.IsNullOrWhiteSpace(backup.ChecksumSha256)
            && !string.Equals(backup.ChecksumSha256.Trim(), expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            preview.IsValid = false;
            preview.ErrorMessage = "Mã kiểm tra SHA-256 của bản sao lưu lịch sử không khớp (tệp có thể bị hỏng).";
            return preview;
        }

        preview.SourceDeviceId = backup.DeviceId ?? string.Empty;
        preview.SourceFamilyUid = backup.FamilyUid;

        // Enforce strict family scope isolation.
        if (!string.Equals(_familyUid ?? string.Empty, backup.FamilyUid ?? string.Empty, StringComparison.Ordinal))
        {
            preview.IsValid = false;
            preview.ErrorMessage = "Bản sao lưu lịch sử thuộc tài khoản gia đình khác, không thể khôi phục chéo gia đình.";
            return preview;
        }

        bool sameDevice = string.Equals(_deviceId, backup.DeviceId?.Trim(), StringComparison.Ordinal);
        if (!sameDevice && !allowRelinkedDeviceInSameFamily)
        {
            preview.IsValid = false;
            preview.ErrorMessage = $"Bản sao lưu thuộc thiết bị '{backup.DeviceId}' khác với thiết bị hiện tại '{_deviceId}'. Hãy xác nhận khôi phục liên kết trong cùng gia đình để tiếp tục.";
            return preview;
        }

        preview.IsValid = true;
        var validDates = new SortedSet<string>(StringComparer.Ordinal);
        ExecuteWithCrossProcessLock(() =>
        {
            foreach (DurableDailyStatRecord rec in backup.Records ?? [])
            {
                if (!IsValidDateKey(rec.Date))
                {
                    continue;
                }

                if ((!string.IsNullOrWhiteSpace(fromDate) && string.CompareOrdinal(rec.Date, fromDate) < 0)
                    || (!string.IsNullOrWhiteSpace(toDate) && string.CompareOrdinal(rec.Date, toDate) > 0))
                {
                    preview.SkippedOutOfScopeDates.Add(rec.Date);
                    continue;
                }

                validDates.Add(rec.Date);
                DurableDailyStatRecord? existing = ReadDayLocked(rec.Date);
                if (existing is null || existing.IsDeleted)
                {
                    preview.RestorableDates.Add(rec.Date);
                }
                else if (RecordsMatchMetrics(existing, rec))
                {
                    preview.DuplicateDates.Add(rec.Date);
                }
                else
                {
                    preview.ConflictDates.Add(rec.Date);
                }
            }

            if (validDates.Count >= 2
                && DateOnly.TryParseExact(validDates.Min, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly minDate)
                && DateOnly.TryParseExact(validDates.Max, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly maxDate))
            {
                for (DateOnly d = minDate; d <= maxDate; d = d.AddDays(1))
                {
                    string key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    if (!validDates.Contains(key))
                    {
                        preview.MissingDatesInRange.Add(key);
                    }
                }
            }

            return true;
        });

        return preview;
    }

    /// <summary>
    /// Restores a validated History Backup scoped to family/device/date range.
    /// Deduplicates identical days, preserves conflicts instead of silently overwriting, and never touches GlobalConfig.
    /// </summary>
    public HistoryRestorePreview RestoreHistoryBackup(
        HistoryBackupDocument backup,
        bool allowRelinkedDeviceInSameFamily = false,
        string? fromDate = null,
        string? toDate = null)
    {
        HistoryRestorePreview preview = PreviewHistoryRestore(backup, allowRelinkedDeviceInSameFamily, fromDate, toDate);
        if (!preview.IsValid)
        {
            return preview;
        }

        ExecuteWithCrossProcessLock(() =>
        {
            foreach (DurableDailyStatRecord raw in backup.Records ?? [])
            {
                if (!IsValidDateKey(raw.Date))
                {
                    continue;
                }

                if ((!string.IsNullOrWhiteSpace(fromDate) && string.CompareOrdinal(raw.Date, fromDate) < 0)
                    || (!string.IsNullOrWhiteSpace(toDate) && string.CompareOrdinal(raw.Date, toDate) > 0))
                {
                    continue;
                }

                DurableDailyStatRecord scoped = raw.Clone();
                scoped.DeviceId = _deviceId;
                scoped.FamilyUid = _familyUid;
                scoped.AuthoritativeSource = "backup_restore";
                MergeExternalRecordLocked(scoped, markAsSyncedIfAdopted: false);
            }

            return true;
        });

        return preview;
    }

    /// <summary>
    /// Returns privacy-safe technical diagnostics (no child names, titles, PINs, tokens, or credentials).
    /// </summary>
    public HistoryDiagnosticSummary GetDiagnosticSummary()
    {
        return ExecuteWithCrossProcessLock(() =>
        {
            var summary = new HistoryDiagnosticSummary
            {
                StoreRoot = _deviceDirectory,
                DeviceId = _deviceId
            };

            List<DurableDailyStatRecord> all = GetRange(includeDeleted: true);
            var active = all.Where(r => !r.IsDeleted).ToList();
            summary.TotalDaysStored = active.Count;
            summary.TombstoneDays = all.Count - active.Count;
            summary.PendingCloudSyncDays = all.Count(r => r.Revision > r.SyncedRevision);
            summary.UnresolvedConflictDays = active.Count(r => r.UnresolvedConflicts is { Count: > 0 });
            summary.EarliestDate = active.Count > 0 ? active[0].Date : null;
            summary.LatestDate = active.Count > 0 ? active[^1].Date : null;
            summary.QuarantinedFileCount = Directory.Exists(_quarantineDirectory)
                ? Directory.EnumerateFiles(_quarantineDirectory).Count()
                : 0;
            lock (_inProcessLock)
            {
                summary.RecentWarnings.AddRange(_recentWarnings);
            }
            return summary;
        });
    }

    private DurableDailyStatRecord? MergeExternalRecordLocked(
        DurableDailyStatRecord incoming,
        bool markAsSyncedIfAdopted)
    {
        DurableDailyStatRecord? existing = ReadDayLocked(incoming.Date);
        DurableDailyStatRecord cleanIncoming = incoming.Clone();
        cleanIncoming.DeviceId = _deviceId;
        cleanIncoming.FamilyUid = _familyUid;
        cleanIncoming.AppUsage = NormalizeAppUsage(cleanIncoming.AppUsage);
        if (string.IsNullOrWhiteSpace(cleanIncoming.TimeZoneId))
        {
            cleanIncoming.TimeZoneId = existing?.TimeZoneId ?? TimeZoneInfo.Local.Id;
        }

        // Case 1: Incoming is a tombstone (parent intentionally deleted this date).
        if (cleanIncoming.IsDeleted)
        {
            if (existing is null || existing.IsDeleted || cleanIncoming.DeletedAtUtc >= existing.UpdatedAtUtc)
            {
                cleanIncoming.Revision = Math.Max(cleanIncoming.Revision, (existing?.Revision ?? 0) + 1);
                cleanIncoming.SyncedRevision = markAsSyncedIfAdopted ? cleanIncoming.Revision : (existing?.SyncedRevision ?? 0);
                WriteDayAtomicLocked(cleanIncoming);
                return cleanIncoming.Clone();
            }

            return existing.Clone();
        }

        // Case 2: Existing is a tombstone — never let an older/offline snapshot resurrect deleted data.
        if (existing is not null && existing.IsDeleted)
        {
            if (cleanIncoming.UpdatedAtUtc <= existing.DeletedAtUtc && !string.Equals(cleanIncoming.AuthoritativeSource, "backup_restore", StringComparison.Ordinal))
            {
                return existing.Clone();
            }
        }

        // Case 3: No existing record — adopt incoming if it has valid data (or even explicit 0s from an authoritative record).
        if (existing is null || existing.IsDeleted)
        {
            if (!HasAnyMetrics(cleanIncoming) && string.Equals(cleanIncoming.AuthoritativeSource, "legacy_local", StringComparison.Ordinal))
            {
                // Ignore empty legacy placeholder rows when nothing exists.
                return existing?.Clone();
            }

            cleanIncoming.Revision = Math.Max(1, cleanIncoming.Revision);
            cleanIncoming.SyncedRevision = markAsSyncedIfAdopted ? cleanIncoming.Revision : 0;
            WriteDayAtomicLocked(cleanIncoming);
            return cleanIncoming.Clone();
        }

        // Case 4: Incoming is completely empty while existing has confirmed data -> NEVER overwrite!
        if (!HasAnyMetrics(cleanIncoming) && HasAnyMetrics(existing))
        {
            return existing.Clone();
        }

        // Case 5: Identical metrics -> idempotent no-op (only advance SyncedRevision if cloud confirmed).
        if (RecordsMatchMetrics(existing, cleanIncoming))
        {
            bool changed = false;
            if (markAsSyncedIfAdopted && existing.SyncedRevision < existing.Revision)
            {
                existing.SyncedRevision = existing.Revision;
                changed = true;
            }

            // Preserve any extra fields from newer schema versions.
            if (MergeUnknownExtraFields(existing, cleanIncoming))
            {
                changed = true;
            }

            if (changed)
            {
                WriteDayAtomicLocked(existing);
            }

            return existing.Clone();
        }

        // Case 6: Strictly newer authoritative revision from same source lineage (monotonic progression).
        bool isMonotonicSupersede =
            cleanIncoming.Revision > existing.Revision
            && cleanIncoming.ActiveSeconds >= existing.ActiveSeconds
            && cleanIncoming.BlockedCount >= existing.BlockedCount
            && cleanIncoming.RewardMinutes >= existing.RewardMinutes
            && IsAppUsageSupersetOrEqual(cleanIncoming.AppUsage, existing.AppUsage);

        if (isMonotonicSupersede)
        {
            cleanIncoming.TimeZoneId = !string.IsNullOrWhiteSpace(existing.TimeZoneId)
                ? existing.TimeZoneId
                : cleanIncoming.TimeZoneId;
            cleanIncoming.SyncedRevision = markAsSyncedIfAdopted
                ? cleanIncoming.Revision
                : existing.SyncedRevision;
            MergeUnknownExtraFields(cleanIncoming, existing);
            WriteDayAtomicLocked(cleanIncoming);
            return cleanIncoming.Clone();
        }

        // Case 7: Existing strictly supersedes incoming (e.g., older out-of-order replay or legacy 12-app subset).
        bool existingStrictlyBetter =
            existing.ActiveSeconds >= cleanIncoming.ActiveSeconds
            && existing.BlockedCount >= cleanIncoming.BlockedCount
            && existing.RewardMinutes >= cleanIncoming.RewardMinutes
            && IsAppUsageSupersetOrEqual(existing.AppUsage, cleanIncoming.AppUsage);

        if (existingStrictlyBetter)
        {
            // Out-of-order older replay -> keep existing untouched!
            return existing.Clone();
        }

        // Case 8: True unresolved conflict between two sources (e.g., one has higher ActiveSeconds, other has higher BlockedCount or distinct app data).
        // Per v3.3.0 spec: DO NOT blindly apply max() to all fields and lose provenance; retain BOTH sources!
        existing.UnresolvedConflicts ??= [];
        bool alreadyRecorded = existing.UnresolvedConflicts.Any(c =>
            string.Equals(c.Source, cleanIncoming.AuthoritativeSource, StringComparison.Ordinal)
            && c.ActiveSeconds == cleanIncoming.ActiveSeconds
            && c.BlockedCount == cleanIncoming.BlockedCount
            && c.RewardMinutes == cleanIncoming.RewardMinutes
            && DictionaryEquals(c.AppUsage, cleanIncoming.AppUsage));

        if (!alreadyRecorded)
        {
            existing.UnresolvedConflicts.Add(new DailyStatConflictSnapshot
            {
                Source = cleanIncoming.AuthoritativeSource,
                DetectedAtUtc = DateTime.UtcNow,
                Revision = cleanIncoming.Revision,
                ActiveSeconds = cleanIncoming.ActiveSeconds,
                BlockedCount = cleanIncoming.BlockedCount,
                RewardMinutes = cleanIncoming.RewardMinutes,
                AppUsage = new Dictionary<string, int>(cleanIncoming.AppUsage, StringComparer.OrdinalIgnoreCase),
                UpdatedAtUtc = cleanIncoming.UpdatedAtUtc
            });
            MergeUnknownExtraFields(existing, cleanIncoming);
            existing.Revision++;
            WriteDayAtomicLocked(existing);
            AddWarning($"Preserved unresolved conflict on {existing.Date} between '{existing.AuthoritativeSource}' and '{cleanIncoming.AuthoritativeSource}'.");
        }

        return existing.Clone();
    }

    private DurableDailyStatRecord? ReadDayLocked(string dateKey)
    {
        string primaryPath = GetDayFilePath(dateKey);
        string backupPath = primaryPath + ".bak";
        string tempPath = primaryPath + ".tmp";

        if (File.Exists(primaryPath))
        {
            if (TryReadVerifiedFile(primaryPath, out DurableDailyStatRecord? primaryRecord))
            {
                return primaryRecord;
            }

            // Primary file is corrupt! Preserve original by copying to quarantine (NEVER delete original before recovery).
            QuarantineCorruptFileLocked(primaryPath, dateKey);
            AddWarning($"Corrupt primary history file detected for {dateKey}; quarantined and attempting backup recovery.");
        }

        if (File.Exists(backupPath) && TryReadVerifiedFile(backupPath, out DurableDailyStatRecord? backupRecord))
        {
            return backupRecord;
        }

        if (File.Exists(tempPath) && TryReadVerifiedFile(tempPath, out DurableDailyStatRecord? tempRecord))
        {
            return tempRecord;
        }

        return null;
    }

    private static bool TryReadVerifiedFile(string filePath, out DurableDailyStatRecord? record)
    {
        record = null;
        try
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return false;
            }

            DurableDailyStatRecord? parsed = JsonSerializer.Deserialize<DurableDailyStatRecord>(json, JsonOptions);
            if (parsed is null || !IsValidDateKey(parsed.Date))
            {
                return false;
            }

            parsed.AppUsage = NormalizeAppUsage(parsed.AppUsage);

            if (!string.IsNullOrWhiteSpace(parsed.ChecksumSha256))
            {
                string computed = parsed.ComputeIntegritySha256();
                if (!string.Equals(parsed.ChecksumSha256.Trim(), computed, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            record = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void WriteDayAtomicLocked(DurableDailyStatRecord record)
    {
        Directory.CreateDirectory(_deviceDirectory);
        record.SchemaVersion = Math.Max(record.SchemaVersion, DurableDailyStatRecord.CurrentSchemaVersion);
        record.AppUsage = NormalizeAppUsage(record.AppUsage);
        record.ChecksumSha256 = record.ComputeIntegritySha256();

        string primaryPath = GetDayFilePath(record.Date);
        string tempPath = primaryPath + ".tmp";
        string backupPath = primaryPath + ".bak";

        string json = JsonSerializer.Serialize(record, JsonOptions);

        // 1. Write temp file and flush through OS file buffers.
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        using (var writer = new StreamWriter(fs, Utf8NoBom))
        {
            writer.Write(json);
            writer.Flush();
            fs.Flush(flushToDisk: true);
        }

        // 2. Verify read-back before replacing primary!
        if (!TryReadVerifiedFile(tempPath, out _))
        {
            throw new IOException($"Read-back verification failed after writing temp history file '{tempPath}'.");
        }

        // 3. Preserve valid previous primary as .bak before atomic swap.
        if (File.Exists(primaryPath) && TryReadVerifiedFile(primaryPath, out _))
        {
            File.Copy(primaryPath, backupPath, overwrite: true);
        }

        // 4. Atomic replace primary.
        if (File.Exists(primaryPath))
        {
            try
            {
                File.Replace(tempPath, primaryPath, backupPath, ignoreMetadataErrors: true);
                return;
            }
            catch (IOException)
            {
                // Fall through to File.Move overwrite
            }
            catch (PlatformNotSupportedException)
            {
                // Fall through to File.Move overwrite
            }
        }

        File.Move(tempPath, primaryPath, overwrite: true);
    }

    private void QuarantineCorruptFileLocked(string corruptPath, string dateKey)
    {
        try
        {
            Directory.CreateDirectory(_quarantineDirectory);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            string dest = Path.Combine(_quarantineDirectory, $"{dateKey}_{stamp}.corrupt.json");
            File.Copy(corruptPath, dest, overwrite: false);
        }
        catch
        {
            // Best-effort quarantine copy; never delete the original corrupt file.
        }
    }

    private MigrationCheckpoint LoadCheckpointLocked()
    {
        try
        {
            if (File.Exists(_checkpointPath))
            {
                string json = File.ReadAllText(_checkpointPath, Encoding.UTF8);
                MigrationCheckpoint? parsed = JsonSerializer.Deserialize<MigrationCheckpoint>(json, JsonOptions);
                if (parsed is not null)
                {
                    return parsed;
                }
            }
        }
        catch
        {
            // Start fresh checkpoint if corrupt
        }

        return new MigrationCheckpoint();
    }

    private void SaveCheckpointLocked(MigrationCheckpoint checkpoint)
    {
        Directory.CreateDirectory(_deviceDirectory);
        string temp = _checkpointPath + ".tmp";
        string json = JsonSerializer.Serialize(checkpoint, JsonOptions);
        File.WriteAllText(temp, json, Utf8NoBom);
        File.Move(temp, _checkpointPath, overwrite: true);
    }

    private DurableDailyStatRecord? BuildLegacyRecord(
        string dateKey,
        IReadOnlyDictionary<string, DailyHistoryEntry>? history,
        IReadOnlyDictionary<string, int>? usage,
        string sourceLabel)
    {
        int active = 0;
        int blocked = 0;
        Dictionary<string, int> apps = new(StringComparer.OrdinalIgnoreCase);

        bool found = false;
        if (history is not null && history.TryGetValue(dateKey, out DailyHistoryEntry? entry) && entry is not null)
        {
            found = true;
            active = Math.Max(0, entry.ActiveSeconds);
            blocked = Math.Max(0, entry.BlockedCount);
            apps = NormalizeAppUsage(entry.AppUsage);
        }

        if (usage is not null && usage.TryGetValue(dateKey, out int usageSec) && usageSec > active)
        {
            found = true;
            active = usageSec;
        }

        if (!found)
        {
            return null;
        }

        return new DurableDailyStatRecord
        {
            SchemaVersion = DurableDailyStatRecord.CurrentSchemaVersion,
            DeviceId = _deviceId,
            FamilyUid = _familyUid,
            Date = dateKey,
            TimeZoneId = TimeZoneInfo.Local.Id,
            Revision = 1,
            AuthoritativeSource = sourceLabel,
            ActiveSeconds = active,
            EntertainmentSeconds = active,
            BlockedCount = blocked,
            AppUsage = apps,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    private string GetDayFilePath(string dateKey) => Path.Combine(_deviceDirectory, $"{dateKey}.json");

    private T ExecuteWithCrossProcessLock<T>(Func<T> action)
    {
        lock (_inProcessLock)
        {
            using var mutex = new Mutex(initiallyOwned: false, _mutexName);
            bool acquired = false;
            try
            {
                try
                {
                    acquired = mutex.WaitOne(TimeSpan.FromSeconds(10));
                }
                catch (AbandonedMutexException)
                {
                    acquired = true;
                }

                return action();
            }
            finally
            {
                if (acquired)
                {
                    try
                    {
                        mutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                        // Ignore
                    }
                }
            }
        }
    }

    private void AddWarning(string message)
    {
        lock (_inProcessLock)
        {
            _recentWarnings.Add($"[{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}] {message}");
            if (_recentWarnings.Count > 30)
            {
                _recentWarnings.RemoveAt(0);
            }
        }
    }

    private static string BuildScopeFolderName(string? familyUid, string deviceId)
    {
        string scope = string.IsNullOrWhiteSpace(familyUid) ? "self_hosted" : familyUid.Trim();
        return $"{SanitizeSegment(scope)}__{SanitizeSegment(deviceId)}";
    }

    private static string SanitizeSegment(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (char ch in value.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.')
            {
                sb.Append(ch);
            }
            else
            {
                sb.Append('_');
            }
        }

        return sb.Length > 0 ? sb.ToString() : "default";
    }

    private static Dictionary<string, int> NormalizeAppUsage(IReadOnlyDictionary<string, int>? raw)
    {
        var normalized = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (raw is null)
        {
            return normalized;
        }

        foreach (KeyValuePair<string, int> kv in raw)
        {
            string key = kv.Key?.Trim() ?? string.Empty;
            if (key.Length == 0 || kv.Value <= 0)
            {
                continue;
            }

            if (normalized.TryGetValue(key, out int existing))
            {
                normalized[key] = Math.Max(existing, kv.Value);
            }
            else
            {
                normalized[key] = kv.Value;
            }
        }

        return normalized;
    }

    private static bool HasAnyMetrics(DurableDailyStatRecord rec)
    {
        return rec.ActiveSeconds > 0
            || rec.EntertainmentSeconds > 0
            || rec.BonusSeconds > 0
            || rec.BlockedCount > 0
            || rec.SecurityAlertCount > 0
            || rec.RewardMinutes > 0
            || (rec.AppUsage is not null && rec.AppUsage.Values.Any(v => v > 0));
    }

    private static bool RecordsMatchMetrics(DurableDailyStatRecord a, DurableDailyStatRecord b)
    {
        return a.ActiveSeconds == b.ActiveSeconds
            && a.BlockedCount == b.BlockedCount
            && a.RewardMinutes == b.RewardMinutes
            && a.SecurityAlertCount == b.SecurityAlertCount
            && a.BonusSeconds == b.BonusSeconds
            && DictionaryEquals(a.AppUsage, b.AppUsage);
    }

    private static bool DictionaryEquals(
        IReadOnlyDictionary<string, int>? a,
        IReadOnlyDictionary<string, int>? b)
    {
        int aCount = a?.Count ?? 0;
        int bCount = b?.Count ?? 0;
        if (aCount != bCount)
        {
            return false;
        }

        if (a is null || b is null)
        {
            return true;
        }

        foreach (KeyValuePair<string, int> kv in a)
        {
            if (!b.TryGetValue(kv.Key, out int otherVal) || otherVal != kv.Value)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAppUsageSupersetOrEqual(
        IReadOnlyDictionary<string, int> superset,
        IReadOnlyDictionary<string, int> subset)
    {
        foreach (KeyValuePair<string, int> kv in subset)
        {
            if (kv.Value <= 0)
            {
                continue;
            }

            if (!superset.TryGetValue(kv.Key, out int val) || val < kv.Value)
            {
                return false;
            }
        }

        return true;
    }

    private static bool MergeUnknownExtraFields(DurableDailyStatRecord target, DurableDailyStatRecord source)
    {
        if (source.ExtraFields is null || source.ExtraFields.Count == 0)
        {
            return false;
        }

        target.ExtraFields ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        bool changed = false;
        foreach (KeyValuePair<string, JsonElement> kv in source.ExtraFields)
        {
            if (!target.ExtraFields.ContainsKey(kv.Key))
            {
                target.ExtraFields[kv.Key] = kv.Value.Clone();
                changed = true;
            }
        }

        return changed;
    }

    private static string ComputeBackupChecksum(HistoryBackupDocument doc)
    {
        var sb = new StringBuilder(512);
        sb.Append(doc.BackupType).Append('|')
            .Append(doc.SchemaVersion).Append('|')
            .Append(doc.FamilyUid ?? string.Empty).Append('|')
            .Append(doc.DeviceId ?? string.Empty).Append('|');

        foreach (DurableDailyStatRecord rec in (doc.Records ?? []).OrderBy(r => r.Date, StringComparer.Ordinal))
        {
            sb.Append(rec.Date).Append(':').Append(rec.ComputeIntegritySha256()).Append('\n');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
