using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Tray.Services;

/// <summary>
/// Immutable snapshot of daily entertainment screen time, bonus time, blocked count, top application usage,
/// and rolling 7-day history.
/// </summary>
public sealed record DailyStatsSnapshot(
    string DailyDate,
    int DailyTotalActiveSeconds,
    Dictionary<string, int> AppUsage,
    Dictionary<string, int> WeeklyUsage,
    int DailyBonusSeconds = 0,
    int DailyBlockedCount = 0,
    Dictionary<string, DailyHistoryEntry>? WeeklyHistory = null);

/// <summary>
/// Tracks and persists daily cumulative entertainment screen time, daily bonus seconds, blocked count,
/// per-app breakdown, and rolling 7-day history to disk.
/// Automatically rolls over at trusted local midnight ("yyyy-MM-dd").
/// </summary>
public sealed class DailyStatsManager
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _statsPath;
    private readonly object _stateLock = new();
    private readonly object _fileLock = new();

    private const int MaxWeeklyHistoryDays = 7;
    private const int MaxDigestHistoryDays = 14;

    private string _dailyDate = string.Empty;
    private int _dailyTotalActiveSeconds;
    private int _dailyBonusSeconds;
    private int _dailyBlockedCount;
    private int _dailySecurityAlertCount;
    private string _lastSentDigestWeekLabel = string.Empty;
    private int _lastSentDigestWeekActiveMinutes;
    private Dictionary<string, int> _dailyAppUsage = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int> _weeklyUsage = new(StringComparer.Ordinal);
    private Dictionary<string, DailyHistoryEntry> _weeklyHistory = new(StringComparer.Ordinal);
    private Dictionary<string, DigestDayStorageEntry> _digestHistory = new(StringComparer.Ordinal);
    private bool _dirty;

    public DailyStatsManager(string? statsPath = null)
    {
        _statsPath = string.IsNullOrWhiteSpace(statsPath)
            ? KidGuardConstants.DailyStatsPath
            : statsPath;

        LoadFromDisk();
    }

    /// <summary>
    /// Raised when trusted local date rolls over to a new day and yesterday's stats have been archived into weeklyHistory.
    /// </summary>
    public event Action<DailyStatsSnapshot>? DateRolledOver;

    public void RecordActiveSeconds(string appDisplayName, int seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        string key = appDisplayName?.Trim() ?? string.Empty;
        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            _dailyTotalActiveSeconds += seconds;
            SyncTodayIntoWeeklyLocked();

            if (!string.IsNullOrWhiteSpace(key))
            {
                _dailyAppUsage.TryGetValue(key, out int existing);
                _dailyAppUsage[key] = existing + seconds;
            }

            _dirty = true;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    /// <summary>
    /// Records active seconds for a specific application without incrementing total entertainment quota seconds
    /// (used for per-app daily limits on apps outside the general monitored games list).
    /// </summary>
    public void RecordAppUsageOnlySeconds(string appDisplayName, int seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        string key = appDisplayName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            _dailyAppUsage.TryGetValue(key, out int existing);
            _dailyAppUsage[key] = existing + seconds;
            _dirty = true;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    /// <summary>
    /// Returns today's cumulative usage seconds for <paramref name="processName"/> by matching normalized process names.
    /// </summary>
    public int GetTodayAppUsageSeconds(string? processName)
    {
        string normalized = AppQuotaEvaluator.NormalizeProcessName(processName);
        if (normalized.Length == 0)
        {
            return 0;
        }

        DailyStatsSnapshot? rolloverSnapshot = null;
        int totalSeconds = 0;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            foreach ((string key, int seconds) in _dailyAppUsage)
            {
                if (seconds > 0
                    && string.Equals(AppQuotaEvaluator.NormalizeProcessName(key), normalized, StringComparison.Ordinal))
                {
                    totalSeconds += seconds;
                }
            }
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        return totalSeconds;
    }

    public void AddDailyBonusSeconds(int seconds)
    {
        if (seconds <= 0)
        {
            return;
        }

        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            _dailyBonusSeconds += seconds;
            _dirty = true;
        }

        SaveIfDirty(force: true);

        if (rolloverSnapshot is not null)
        {
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    public void RecordBlockedEvent(int count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            _dailyBlockedCount += count;
            SyncTodayIntoWeeklyLocked();
            _dirty = true;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    public void RecordSecurityAlertEvent(int count = 1)
    {
        if (count <= 0)
        {
            return;
        }

        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            _dailySecurityAlertCount += count;
            SyncTodayIntoWeeklyLocked();
            _dirty = true;
        }

        SaveIfDirty(force: true);

        if (rolloverSnapshot is not null)
        {
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    public string GetLastSentDigestWeekLabel()
    {
        lock (_stateLock)
        {
            return _lastSentDigestWeekLabel;
        }
    }

    public WeeklyDigest BuildWeeklyDigest(DateTime trustedLocalNow, int rewardBankMinutes)
    {
        DateTime localDate = (trustedLocalNow.Kind == DateTimeKind.Utc ? trustedLocalNow.ToLocalTime() : trustedLocalNow).Date;
        string weekLabel = $"{ISOWeek.GetYear(localDate)}-W{ISOWeek.GetWeekOfYear(localDate):D2}";

        int daysSinceMonday = localDate.DayOfWeek == DayOfWeek.Sunday ? 6 : (int)localDate.DayOfWeek - 1;
        DateTime currentWeekMonday = localDate.AddDays(-daysSinceMonday);
        DateTime prevWeekMonday = currentWeekMonday.AddDays(-7);
        DateTime prevWeekSunday = currentWeekMonday.AddDays(-1);
        string prevWeekLabel = $"{ISOWeek.GetYear(prevWeekSunday)}-W{ISOWeek.GetWeekOfYear(prevWeekSunday):D2}";

        DailyStatsSnapshot? rolloverSnapshot = null;
        int currentActiveSeconds = 0;
        int currentBlockedCount = 0;
        int currentSecurityAlertCount = 0;
        int prevActiveSeconds = 0;
        string lastSentLabelCopy;
        int lastSentMinutesCopy;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            SyncTodayIntoWeeklyLocked();

            for (int i = 0; i < 7; i++)
            {
                string currentDayKey = currentWeekMonday.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (_digestHistory.TryGetValue(currentDayKey, out DigestDayStorageEntry? currentEntry))
                {
                    currentActiveSeconds += Math.Max(0, currentEntry.ActiveSeconds);
                    currentBlockedCount += Math.Max(0, currentEntry.BlockedCount);
                    currentSecurityAlertCount += Math.Max(0, currentEntry.SecurityAlertCount);
                }

                string prevDayKey = prevWeekMonday.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (_digestHistory.TryGetValue(prevDayKey, out DigestDayStorageEntry? prevEntry))
                {
                    prevActiveSeconds += Math.Max(0, prevEntry.ActiveSeconds);
                }
            }

            lastSentLabelCopy = _lastSentDigestWeekLabel;
            lastSentMinutesCopy = _lastSentDigestWeekActiveMinutes;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        int totalActiveMinutes = currentActiveSeconds / 60;
        int prevActiveMinutes = prevActiveSeconds / 60;
        if (prevActiveMinutes <= 0
            && string.Equals(lastSentLabelCopy, prevWeekLabel, StringComparison.Ordinal)
            && lastSentMinutesCopy > 0)
        {
            prevActiveMinutes = lastSentMinutesCopy;
        }

        int diffPercent = prevActiveMinutes > 0
            ? (int)Math.Round((totalActiveMinutes - prevActiveMinutes) * 100.0 / prevActiveMinutes, MidpointRounding.AwayFromZero)
            : 0;

        return new WeeklyDigest
        {
            WeekLabel = weekLabel,
            TotalActiveMinutes = totalActiveMinutes,
            DiffPercent = diffPercent,
            RewardBankMinutes = Math.Max(0, rewardBankMinutes),
            BlockedCount = currentBlockedCount,
            SecurityAlertCount = currentSecurityAlertCount,
            GeneratedAt = Timestamp.FromDateTime(NetworkTimeService.Instance.GetTrustedUtcNow())
        };
    }

    public void MarkDigestSent(string weekLabel, int totalActiveMinutes)
    {
        if (string.IsNullOrWhiteSpace(weekLabel))
        {
            return;
        }

        lock (_stateLock)
        {
            _lastSentDigestWeekLabel = weekLabel.Trim();
            _lastSentDigestWeekActiveMinutes = Math.Max(0, totalActiveMinutes);
            _dirty = true;
        }

        SaveIfDirty(force: true);
    }

    public int GetTodayTotalActiveSeconds()
    {
        DailyStatsSnapshot? rolloverSnapshot = null;
        int total;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            total = _dailyTotalActiveSeconds;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        return total;
    }

    public int GetTodayBonusSeconds()
    {
        DailyStatsSnapshot? rolloverSnapshot = null;
        int bonus;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            bonus = _dailyBonusSeconds;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        return bonus;
    }

    public int GetTodayBlockedCount()
    {
        DailyStatsSnapshot? rolloverSnapshot = null;
        int blocked;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            blocked = _dailyBlockedCount;
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        return blocked;
    }

    public DailyStatsSnapshot GetSnapshot(int topAppCount = 5)
    {
        DailyStatsSnapshot? rolloverSnapshot = null;
        DailyStatsSnapshot snapshot;

        lock (_stateLock)
        {
            bool rolled = EnsureCurrentDateLocked();
            snapshot = BuildSnapshotLocked(topAppCount);
            if (rolled)
            {
                rolloverSnapshot = snapshot;
            }
        }

        if (rolloverSnapshot is not null)
        {
            SaveIfDirty(force: true);
            DateRolledOver?.Invoke(rolloverSnapshot);
        }

        return snapshot;
    }

    public void SaveIfDirty(bool force = false)
    {
        DailyStatsStorageModel? payload = null;
        DailyStatsSnapshot? rolloverSnapshot = null;

        lock (_stateLock)
        {
            if (EnsureCurrentDateLocked())
            {
                rolloverSnapshot = BuildSnapshotLocked(5);
            }

            if (!_dirty && !force)
            {
                return;
            }

            SyncTodayIntoWeeklyLocked();
            payload = new DailyStatsStorageModel
            {
                DailyDate = _dailyDate,
                DailyTotalActiveSeconds = _dailyTotalActiveSeconds,
                DailyBonusSeconds = _dailyBonusSeconds,
                DailyBlockedCount = _dailyBlockedCount,
                DailySecurityAlertCount = _dailySecurityAlertCount,
                LastSentDigestWeekLabel = _lastSentDigestWeekLabel,
                LastSentDigestWeekActiveMinutes = _lastSentDigestWeekActiveMinutes,
                DailyAppUsage = new Dictionary<string, int>(_dailyAppUsage, StringComparer.OrdinalIgnoreCase),
                WeeklyUsage = new Dictionary<string, int>(_weeklyUsage, StringComparer.Ordinal),
                WeeklyHistory = _weeklyHistory.ToDictionary(
                    kv => kv.Key,
                    kv => new DailyHistoryStorageEntry
                    {
                        ActiveSeconds = kv.Value.ActiveSeconds,
                        BlockedCount = kv.Value.BlockedCount,
                        AppUsage = kv.Value.AppUsage is { Count: > 0 }
                            ? new Dictionary<string, int>(kv.Value.AppUsage, StringComparer.OrdinalIgnoreCase)
                            : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                    },
                    StringComparer.Ordinal),
                DigestHistory = _digestHistory.ToDictionary(
                    kv => kv.Key,
                    kv => new DigestDayStorageEntry
                    {
                        ActiveSeconds = kv.Value.ActiveSeconds,
                        BlockedCount = kv.Value.BlockedCount,
                        SecurityAlertCount = kv.Value.SecurityAlertCount
                    },
                    StringComparer.Ordinal)
            };
            _dirty = false;
        }

        WriteToDisk(payload);

        if (rolloverSnapshot is not null)
        {
            DateRolledOver?.Invoke(rolloverSnapshot);
        }
    }

    private DailyStatsSnapshot BuildSnapshotLocked(int topAppCount)
    {
        Dictionary<string, int> topApps = _dailyAppUsage
            .Where(kv => kv.Value > 0 && !string.IsNullOrWhiteSpace(kv.Key))
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, topAppCount))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        SyncTodayIntoWeeklyLocked();

        var weeklyUsageCopy = new Dictionary<string, int>(_weeklyUsage, StringComparer.Ordinal);
        var weeklyHistoryCopy = _weeklyHistory.ToDictionary(
            kv => kv.Key,
            kv => new DailyHistoryEntry
            {
                ActiveSeconds = kv.Value.ActiveSeconds,
                BlockedCount = kv.Value.BlockedCount,
                AppUsage = kv.Value.AppUsage is { Count: > 0 }
                    ? new Dictionary<string, int>(kv.Value.AppUsage, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            },
            StringComparer.Ordinal);

        return new DailyStatsSnapshot(
            _dailyDate,
            _dailyTotalActiveSeconds,
            topApps,
            weeklyUsageCopy,
            _dailyBonusSeconds,
            _dailyBlockedCount,
            weeklyHistoryCopy);
    }

    private void LoadFromDisk()
    {
        string today = GetTrustedLocalDateString();
        DailyStatsStorageModel? loaded = null;

        if (File.Exists(_statsPath))
        {
            try
            {
                string json = File.ReadAllText(_statsPath, Encoding.UTF8);
                loaded = JsonSerializer.Deserialize<DailyStatsStorageModel>(json, JsonOptions);
            }
            catch
            {
                loaded = null;
            }
        }

        lock (_stateLock)
        {
            _weeklyUsage = new Dictionary<string, int>(StringComparer.Ordinal);
            _weeklyHistory = new Dictionary<string, DailyHistoryEntry>(StringComparer.Ordinal);
            _digestHistory = new Dictionary<string, DigestDayStorageEntry>(StringComparer.Ordinal);
            _lastSentDigestWeekLabel = loaded?.LastSentDigestWeekLabel?.Trim() ?? string.Empty;
            _lastSentDigestWeekActiveMinutes = Math.Max(0, loaded?.LastSentDigestWeekActiveMinutes ?? 0);

            if (loaded?.WeeklyUsage is not null)
            {
                foreach ((string dateKey, int secs) in loaded.WeeklyUsage)
                {
                    string trimmedDate = dateKey?.Trim() ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(trimmedDate) && secs >= 0)
                    {
                        _weeklyUsage[trimmedDate] = secs;
                        _weeklyHistory[trimmedDate] = new DailyHistoryEntry
                        {
                            ActiveSeconds = secs,
                            BlockedCount = 0
                        };
                    }
                }
            }

            if (loaded?.WeeklyHistory is not null)
            {
                foreach ((string dateKey, DailyHistoryStorageEntry? entry) in loaded.WeeklyHistory)
                {
                    string trimmedDate = dateKey?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(trimmedDate) || entry is null)
                    {
                        continue;
                    }

                    int activeSecs = Math.Max(0, entry.ActiveSeconds);
                    int blockedCount = Math.Max(0, entry.BlockedCount);
                    var restoredAppUsage = NormalizeAppUsageMap(entry.AppUsage);
                    _weeklyHistory[trimmedDate] = new DailyHistoryEntry
                    {
                        ActiveSeconds = activeSecs,
                        BlockedCount = blockedCount,
                        AppUsage = restoredAppUsage
                    };
                    _weeklyUsage[trimmedDate] = activeSecs;
                }
            }

            foreach ((string dateKey, DailyHistoryEntry entry) in _weeklyHistory)
            {
                _digestHistory[dateKey] = new DigestDayStorageEntry
                {
                    ActiveSeconds = entry.ActiveSeconds,
                    BlockedCount = entry.BlockedCount,
                    SecurityAlertCount = 0
                };
            }

            if (loaded?.DigestHistory is not null)
            {
                foreach ((string dateKey, DigestDayStorageEntry? entry) in loaded.DigestHistory)
                {
                    string trimmedDate = dateKey?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(trimmedDate) || entry is null)
                    {
                        continue;
                    }

                    _digestHistory[trimmedDate] = new DigestDayStorageEntry
                    {
                        ActiveSeconds = Math.Max(0, entry.ActiveSeconds),
                        BlockedCount = Math.Max(0, entry.BlockedCount),
                        SecurityAlertCount = Math.Max(0, entry.SecurityAlertCount)
                    };
                }
            }

            if (loaded is not null && !string.IsNullOrWhiteSpace(loaded.DailyDate))
            {
                string loadedDate = loaded.DailyDate.Trim();
                int loadedSecs = Math.Max(0, loaded.DailyTotalActiveSeconds);
                int loadedBlocked = Math.Max(0, loaded.DailyBlockedCount);
                int loadedSecurity = Math.Max(0, loaded.DailySecurityAlertCount);
                if (!string.Equals(loadedDate, today, StringComparison.Ordinal))
                {
                    _weeklyHistory[loadedDate] = new DailyHistoryEntry
                    {
                        ActiveSeconds = loadedSecs,
                        BlockedCount = loadedBlocked,
                        AppUsage = NormalizeAppUsageMap(loaded.DailyAppUsage)
                    };
                    _weeklyUsage[loadedDate] = loadedSecs;
                    _digestHistory[loadedDate] = new DigestDayStorageEntry
                    {
                        ActiveSeconds = loadedSecs,
                        BlockedCount = loadedBlocked,
                        SecurityAlertCount = loadedSecurity
                    };
                }
            }

            if (loaded is not null && string.Equals(loaded.DailyDate?.Trim(), today, StringComparison.Ordinal))
            {
                _dailyDate = today;
                _dailyTotalActiveSeconds = Math.Max(0, loaded.DailyTotalActiveSeconds);
                _dailyBonusSeconds = Math.Max(0, loaded.DailyBonusSeconds);
                _dailyBlockedCount = Math.Max(0, loaded.DailyBlockedCount);
                _dailySecurityAlertCount = Math.Max(0, loaded.DailySecurityAlertCount);
                _dailyAppUsage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                if (loaded.DailyAppUsage is not null)
                {
                    foreach ((string app, int secs) in loaded.DailyAppUsage)
                    {
                        string trimmed = app?.Trim() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(trimmed) || secs <= 0)
                        {
                            continue;
                        }

                        _dailyAppUsage.TryGetValue(trimmed, out int current);
                        _dailyAppUsage[trimmed] = current + secs;
                    }
                }

                SyncTodayIntoWeeklyLocked();
                _dirty = false;
            }
            else
            {
                _dailyDate = today;
                _dailyTotalActiveSeconds = 0;
                _dailyBonusSeconds = 0;
                _dailyBlockedCount = 0;
                _dailySecurityAlertCount = 0;
                _dailyAppUsage = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                SyncTodayIntoWeeklyLocked();
                _dirty = true;
            }
        }
    }

    private bool EnsureCurrentDateLocked()
    {
        string today = GetTrustedLocalDateString();
        if (string.Equals(_dailyDate, today, StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(_dailyDate))
        {
            _weeklyHistory[_dailyDate] = new DailyHistoryEntry
            {
                ActiveSeconds = _dailyTotalActiveSeconds,
                BlockedCount = _dailyBlockedCount,
                AppUsage = BuildTopAppUsageSnapshotLocked()
            };
            _weeklyUsage[_dailyDate] = _dailyTotalActiveSeconds;
            _digestHistory[_dailyDate] = new DigestDayStorageEntry
            {
                ActiveSeconds = _dailyTotalActiveSeconds,
                BlockedCount = _dailyBlockedCount,
                SecurityAlertCount = _dailySecurityAlertCount
            };
        }

        _dailyDate = today;
        _dailyTotalActiveSeconds = 0;
        _dailyBonusSeconds = 0;
        _dailyBlockedCount = 0;
        _dailySecurityAlertCount = 0;
        _dailyAppUsage.Clear();

        SyncTodayIntoWeeklyLocked();
        _dirty = true;
        return true;
    }

    private void SyncTodayIntoWeeklyLocked()
    {
        if (!string.IsNullOrWhiteSpace(_dailyDate))
        {
            _weeklyUsage[_dailyDate] = _dailyTotalActiveSeconds;
            _weeklyHistory[_dailyDate] = new DailyHistoryEntry
            {
                ActiveSeconds = _dailyTotalActiveSeconds,
                BlockedCount = _dailyBlockedCount,
                AppUsage = BuildTopAppUsageSnapshotLocked()
            };
            _digestHistory[_dailyDate] = new DigestDayStorageEntry
            {
                ActiveSeconds = _dailyTotalActiveSeconds,
                BlockedCount = _dailyBlockedCount,
                SecurityAlertCount = _dailySecurityAlertCount
            };
        }

        PruneWeeklyDictionariesLocked();
    }

    private Dictionary<string, int> BuildTopAppUsageSnapshotLocked(int maxApps = 12)
    {
        return _dailyAppUsage
            .Where(kv => kv.Value > 0 && !string.IsNullOrWhiteSpace(kv.Key))
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, maxApps))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, int> NormalizeAppUsageMap(Dictionary<string, int>? raw, int maxApps = 12)
    {
        if (raw is null || raw.Count == 0)
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        var merged = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach ((string app, int secs) in raw)
        {
            string trimmed = app?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmed) || secs <= 0)
            {
                continue;
            }

            merged.TryGetValue(trimmed, out int current);
            merged[trimmed] = current + secs;
        }

        return merged
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Max(1, maxApps))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }

    private void PruneWeeklyDictionariesLocked()
    {
        if (_weeklyHistory.Count > MaxWeeklyHistoryDays)
        {
            List<string> keysToRemove = _weeklyHistory.Keys
                .OrderByDescending(k => k, StringComparer.Ordinal)
                .Skip(MaxWeeklyHistoryDays)
                .ToList();

            foreach (string oldKey in keysToRemove)
            {
                _weeklyHistory.Remove(oldKey);
            }
        }

        if (_weeklyUsage.Count > MaxWeeklyHistoryDays)
        {
            List<string> keysToRemove = _weeklyUsage.Keys
                .OrderByDescending(k => k, StringComparer.Ordinal)
                .Skip(MaxWeeklyHistoryDays)
                .ToList();

            foreach (string oldKey in keysToRemove)
            {
                _weeklyUsage.Remove(oldKey);
            }
        }

        if (_digestHistory.Count > MaxDigestHistoryDays)
        {
            List<string> keysToRemove = _digestHistory.Keys
                .OrderByDescending(k => k, StringComparer.Ordinal)
                .Skip(MaxDigestHistoryDays)
                .ToList();

            foreach (string oldKey in keysToRemove)
            {
                _digestHistory.Remove(oldKey);
            }
        }
    }

    private void WriteToDisk(DailyStatsStorageModel payload)
    {
        try
        {
            lock (_fileLock)
            {
                string? directory = Path.GetDirectoryName(_statsPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string tempPath = _statsPath + ".tmp";
                string json = JsonSerializer.Serialize(payload, JsonOptions);
                File.WriteAllText(tempPath, json, Utf8NoBom);

                try
                {
                    File.Move(tempPath, _statsPath, overwrite: true);
                }
                catch (IOException)
                {
                    if (File.Exists(_statsPath))
                    {
                        File.Replace(tempPath, _statsPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    }
                    else
                    {
                        throw;
                    }
                }
            }
        }
        catch
        {
            lock (_stateLock)
            {
                _dirty = true;
            }
        }
    }

    private static string GetTrustedLocalDateString() =>
        NetworkTimeService.Instance.GetTrustedLocalNow().ToString("yyyy-MM-dd");

    private sealed class DailyStatsStorageModel
    {
        [JsonPropertyName("dailyDate")]
        public string DailyDate { get; set; } = string.Empty;

        [JsonPropertyName("dailyTotalActiveSeconds")]
        public int DailyTotalActiveSeconds { get; set; }

        [JsonPropertyName("dailyBonusSeconds")]
        public int DailyBonusSeconds { get; set; }

        [JsonPropertyName("dailyBlockedCount")]
        public int DailyBlockedCount { get; set; }

        [JsonPropertyName("dailySecurityAlertCount")]
        public int DailySecurityAlertCount { get; set; }

        [JsonPropertyName("lastSentDigestWeekLabel")]
        public string LastSentDigestWeekLabel { get; set; } = string.Empty;

        [JsonPropertyName("lastSentDigestWeekActiveMinutes")]
        public int LastSentDigestWeekActiveMinutes { get; set; }

        [JsonPropertyName("dailyAppUsage")]
        public Dictionary<string, int> DailyAppUsage { get; set; } = new();

        [JsonPropertyName("weeklyUsage")]
        public Dictionary<string, int> WeeklyUsage { get; set; } = new();

        [JsonPropertyName("weeklyHistory")]
        public Dictionary<string, DailyHistoryStorageEntry> WeeklyHistory { get; set; } = new();

        [JsonPropertyName("digestHistory")]
        public Dictionary<string, DigestDayStorageEntry> DigestHistory { get; set; } = new();
    }

    private sealed class DailyHistoryStorageEntry
    {
        [JsonPropertyName("activeSeconds")]
        public int ActiveSeconds { get; set; }

        [JsonPropertyName("blockedCount")]
        public int BlockedCount { get; set; }

        [JsonPropertyName("appUsage")]
        public Dictionary<string, int>? AppUsage { get; set; }
    }

    private sealed class DigestDayStorageEntry
    {
        [JsonPropertyName("activeSeconds")]
        public int ActiveSeconds { get; set; }

        [JsonPropertyName("blockedCount")]
        public int BlockedCount { get; set; }

        [JsonPropertyName("securityAlertCount")]
        public int SecurityAlertCount { get; set; }
    }
}
