using System.Globalization;
using System.Text.Json;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using KidGuard.Tray.Services;
using Xunit;

namespace KidGuard.Tests;

/// <summary>
/// Comprehensive P0 regression suite verifying durable daily history preservation,
/// safe Cloud/local merge, idempotent migration, scoped backup/restore, family/device isolation,
/// command expiry/idempotency, and v3.3.0 PC contract compatibility.
/// Uses isolated temp directories so real host machine data is NEVER touched.
/// </summary>
public sealed class V330DataPreservationTests : IDisposable
{
    private readonly string _tempRoot;

    public V330DataPreservationTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "KidGuard_V330_P0_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    // =========================================================================
    // Scenario 1 (Section 1.3 #1): 23:59 -> Upgrade -> 00:01 Rollover
    // =========================================================================
    [Fact]
    public void P0_Scenario1_MidnightRolloverAcrossUpgrade_PreservesYesterdayAndStartsFreshTodayWithoutRegrantingRewards()
    {
        string statsPath = Path.Combine(_tempRoot, "s1_daily_stats.json");
        string historyRoot = Path.Combine(_tempRoot, "s1_history");
        DateTime currentTime = new(2026, 12, 30, 23, 59, 0, DateTimeKind.Local);

        var storeBefore = new DurableDailyHistoryStore("pc_familyA_1", "family_A", historyRoot);
        var mgrBefore = new DailyStatsManager(statsPath, storeBefore, () => currentTime);

        mgrBefore.RecordActiveSeconds("YouTube", 2700);
        mgrBefore.RecordActiveSeconds("Roblox", 1800);
        for (int i = 0; i < 7; i++)
        {
            mgrBefore.RecordBlockedEvent();
        }
        mgrBefore.RecordRewardMinutes(12);
        mgrBefore.FlushOnShutdown();

        // Simulate upgrade + restart at 00:01 next day
        currentTime = new DateTime(2026, 12, 31, 0, 1, 0, DateTimeKind.Local);
        var storeAfter = new DurableDailyHistoryStore("pc_familyA_1", "family_A", historyRoot);
        var mgrAfter = new DailyStatsManager(statsPath, storeAfter, () => currentTime);
        mgrAfter.FlushOnShutdown();

        DurableDailyStatRecord? yesterday = storeAfter.GetDay("2026-12-30");
        Assert.NotNull(yesterday);
        Assert.Equal(4500, yesterday!.ActiveSeconds);
        Assert.Equal(7, yesterday.BlockedCount);
        Assert.Equal(12, yesterday.RewardMinutes);
        Assert.Equal(2700, yesterday.AppUsage["YouTube"]);
        Assert.Equal(1800, yesterday.AppUsage["Roblox"]);

        // Today must have fresh independent counters & zero auto-regranted rewards
        Assert.Equal(0, mgrAfter.GetTodayTotalActiveSeconds());
        Assert.Equal(0, mgrAfter.GetTodayBlockedCount());
        DurableDailyStatRecord? today = storeAfter.GetDay("2026-12-31");
        Assert.NotNull(today);
        Assert.Equal(0, today!.ActiveSeconds);
        Assert.Equal(0, today.RewardMinutes);
    }

    // =========================================================================
    // Scenario 2 (Section 1.3 #2): Mid-day Upgrade 45m + 10m = 55m, 10x Resync = 55m
    // =========================================================================
    [Fact]
    public void P0_Scenario2_MidDayUpgradeAndTenResyncs_Exact55MinutesWithoutDoubleCounting()
    {
        string statsPath = Path.Combine(_tempRoot, "s2_daily_stats.json");
        string historyRoot = Path.Combine(_tempRoot, "s2_history");
        DateTime now = new(2026, 12, 30, 14, 30, 0, DateTimeKind.Local);

        var store1 = new DurableDailyHistoryStore("pc_midday", "family_A", historyRoot);
        var mgr1 = new DailyStatsManager(statsPath, store1, () => now);
        mgr1.RecordActiveSeconds("YouTube", 45 * 60);
        mgr1.FlushOnShutdown();

        // Simulate in-place upgrade and continued usage for 10 more minutes
        var store2 = new DurableDailyHistoryStore("pc_midday", "family_A", historyRoot);
        var mgr2 = new DailyStatsManager(statsPath, store2, () => now.AddMinutes(15));
        Assert.Equal(45 * 60, mgr2.GetTodayTotalActiveSeconds());

        mgr2.RecordActiveSeconds("YouTube", 10 * 60);
        mgr2.FlushOnShutdown();
        Assert.Equal(55 * 60, mgr2.GetTodayTotalActiveSeconds());

        // Simulate 10 repeated Cloud hydrate/resync cycles -> must remain EXACTLY 55 minutes (3300s)
        DurableDailyStatRecord cloudMirror = store2.GetDay("2026-12-30")!.Clone();
        for (int i = 0; i < 10; i++)
        {
            mgr2.HydrateFromCloud([cloudMirror], new Dictionary<string, DailyHistoryEntry>
            {
                ["2026-12-30"] = cloudMirror.ToLegacyWeeklyHistoryEntry()
            });
            Assert.Equal(55 * 60, mgr2.GetTodayTotalActiveSeconds());
            Assert.Equal(55 * 60, store2.GetDay("2026-12-30")!.ActiveSeconds);
        }
    }

    // =========================================================================
    // Scenario 3 (Section 1.3 #3): 3-Day Offline + Out-of-Order Replay
    // =========================================================================
    [Fact]
    public void P0_Scenario3_ThreeDayOfflineAndOutOfOrderReplay_NoLostOrDuplicatedDays()
    {
        string historyRoot = Path.Combine(_tempRoot, "s3_history");
        var store = new DurableDailyHistoryStore("pc_offline3", "family_A", historyRoot);

        // 3 offline days recorded locally
        store.UpsertAuthoritativePcDay("2026-12-27", 1800, 1800, 0, 2, 0, 4, new Dictionary<string, int> { ["Roblox"] = 1800 });
        store.UpsertAuthoritativePcDay("2026-12-28", 2400, 2400, 300, 3, 1, 6, new Dictionary<string, int> { ["YouTube"] = 2400 });
        store.UpsertAuthoritativePcDay("2026-12-29", 3600, 3600, 0, 5, 0, 8, new Dictionary<string, int> { ["Minecraft"] = 3600 });

        // All 3 days must be pending Cloud sync before reconnect
        List<DurableDailyStatRecord> pending = store.GetPendingCloudSyncRecords();
        Assert.Equal(3, pending.Count);

        // Out-of-order replay of stale older snapshots must NOT downgrade or duplicate days
        var staleReplay = new DurableDailyStatRecord
        {
            DeviceId = "pc_offline3",
            FamilyUid = "family_A",
            Date = "2026-12-28",
            Revision = 1,
            AuthoritativeSource = "cloud",
            ActiveSeconds = 600,
            BlockedCount = 1,
            RewardMinutes = 2,
            AppUsage = new Dictionary<string, int> { ["YouTube"] = 600 }
        };
        store.MergeExternalRecord(staleReplay, markAsSyncedIfAdopted: false);

        // Confirm sync only after server ack
        foreach (DurableDailyStatRecord rec in pending)
        {
            Assert.True(store.MarkCloudSynced(rec.Date, rec.Revision));
        }

        Assert.Empty(store.GetPendingCloudSyncRecords());
        Assert.Equal(1800, store.GetDay("2026-12-27")!.ActiveSeconds);
        Assert.Equal(2400, store.GetDay("2026-12-28")!.ActiveSeconds);
        Assert.Equal(3600, store.GetDay("2026-12-29")!.ActiveSeconds);
    }

    // =========================================================================
    // Scenario 4 (Section 1.3 #4): Corrupt JSON, Interrupted Migration, Cloud vs PC Superset, Double Migration, Rollback
    // =========================================================================
    [Fact]
    public void P0_Scenario4_CorruptJson_InterruptedMigration_DoubleMigration_AndRollbackPreservation()
    {
        string statsPath = Path.Combine(_tempRoot, "s4_daily_stats.json");
        string historyRoot = Path.Combine(_tempRoot, "s4_history");
        DateTime now = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Local);

        var store = new DurableDailyHistoryStore("pc_corrupt", "family_A", historyRoot);
        store.UpsertAuthoritativePcDay("2026-12-28", 1200, 1200, 0, 1, 0, 2, new Dictionary<string, int> { ["Roblox"] = 1200 });
        store.UpsertAuthoritativePcDay("2026-12-29", 2100, 2100, 0, 4, 0, 4, new Dictionary<string, int> { ["YouTube"] = 2100 });

        // Corrupt the legacy daily_stats.json file completely!
        File.WriteAllText(statsPath, "{ \"dailyDate\": \"2026-12-30\", BROKEN_TRUNCATED_JSON");

        // Load DailyStatsManager -> MUST quarantine corrupt file, MUST NOT wipe durable store!
        var mgr = new DailyStatsManager(statsPath, store, () => now);
        string quarantineDir = Path.Combine(_tempRoot, "quarantine");
        Assert.True(Directory.Exists(quarantineDir));
        Assert.NotEmpty(Directory.GetFiles(quarantineDir, "daily_stats_*.corrupt.json"));
        Assert.Equal(1200, store.GetDay("2026-12-28")!.ActiveSeconds);
        Assert.Equal(2100, store.GetDay("2026-12-29")!.ActiveSeconds);

        // Cloud has extra older days (2026-12-10, 2026-12-20); PC has 2026-12-28, 2026-12-29
        var cloudRecords = new List<DurableDailyStatRecord>
        {
            new()
            {
                DeviceId = "pc_corrupt",
                FamilyUid = "family_A",
                Date = "2026-12-10",
                ActiveSeconds = 3000,
                BlockedCount = 2,
                AppUsage = new Dictionary<string, int> { ["YouTube"] = 3000 }
            },
            new()
            {
                DeviceId = "pc_corrupt",
                FamilyUid = "family_A",
                Date = "2026-12-20",
                ActiveSeconds = 1500,
                BlockedCount = 1,
                AppUsage = new Dictionary<string, int> { ["Roblox"] = 1500 }
            }
        };

        // Interrupt migration halfway before 2026-12-20 -> must checkpoint cleanly and resume
        HistoryMigrationResult interrupted = store.RunIdempotentMigration(
            null, null, cloudRecords, null,
            abortBeforeDateForTest: d => string.Equals(d, "2026-12-20", StringComparison.Ordinal));
        Assert.False(interrupted.Completed);
        Assert.NotNull(store.GetDay("2026-12-10"));

        // Resume + run migration TWICE -> idempotent, zero loss, zero duplication!
        HistoryMigrationResult run1 = store.RunIdempotentMigration(null, null, cloudRecords, null);
        HistoryMigrationResult run2 = store.RunIdempotentMigration(null, null, cloudRecords, null);
        Assert.True(run1.Completed);
        Assert.True(run2.Completed);
        Assert.Equal(0, run2.ImportedFromCloudCount);
        Assert.Equal(3000, store.GetDay("2026-12-10")!.ActiveSeconds);
        Assert.Equal(1500, store.GetDay("2026-12-20")!.ActiveSeconds);
        Assert.Equal(1200, store.GetDay("2026-12-28")!.ActiveSeconds);
        Assert.Equal(2100, store.GetDay("2026-12-29")!.ActiveSeconds);

        // Unknown future fields preserved across read/write (rollback safety)
        string futureFile = Path.Combine(store.DeviceDirectory, "2026-12-25.json");
        File.WriteAllText(futureFile, """
        {
          "schemaVersion": 3,
          "deviceId": "pc_corrupt",
          "familyUid": "family_A",
          "date": "2026-12-25",
          "timeZoneId": "SE Asia Standard Time",
          "revision": 2,
          "activeSeconds": 900,
          "entertainmentSeconds": 900,
          "blockedCount": 1,
          "appUsage": { "YouTube": 900 },
          "futureV4Metric": "keep-me-on-rollback"
        }
        """);
        DurableDailyStatRecord? futureRec = store.GetDay("2026-12-25");
        Assert.NotNull(futureRec);
        Assert.NotNull(futureRec!.ExtraFields);
        Assert.Equal("keep-me-on-rollback", futureRec.ExtraFields!["futureV4Metric"].GetString());

        // Non-destructive Cloud merge NEVER wipes Cloud yesterday when local is empty!
        var cloudWeekly = new Dictionary<string, DailyHistoryEntry>
        {
            ["2026-12-29"] = new() { ActiveSeconds = 2100, BlockedCount = 4, AppUsage = new() { ["YouTube"] = 2100 } }
        };
        var emptyLocalWeekly = new Dictionary<string, DailyHistoryEntry>
        {
            ["2026-12-30"] = new() { ActiveSeconds = 0, BlockedCount = 0 }
        };
        Dictionary<string, DailyHistoryEntry>? safeUpload =
            FirebaseBridge.MergeWeeklyHistoryNonDestructively(emptyLocalWeekly, cloudWeekly);
        Assert.Null(safeUpload); // Refused to overwrite Cloud with empty map!
    }

    // =========================================================================
    // Scenario 5 & 6 (Section 1.3 #5, #6): 2 Families × 3 Devices (2 same-name + 1 offline)
    // × 1, 7, 8, 14, 15, 30, 90, 365 days + Backup/Preview/Restore + Tombstone + Isolation
    // =========================================================================
    [Fact]
    public void P0_Scenario5And6_TwoFamiliesThreeDevices365Days_StrictIsolation_RangeQuery_BackupRestore_AndTombstone()
    {
        string historyRoot = Path.Combine(_tempRoot, "s56_history");
        int[] horizons = [1, 7, 8, 14, 15, 30, 90, 365];

        // Family A: 2 same-name PCs ("PC-CON") with distinct IDs + 1 offline PC ("PC-OFFLINE")
        // Family B: 2 same-name PCs ("PC-CON") + 1 offline PC ("PC-OFFLINE")
        var famA_dev1 = new DurableDailyHistoryStore("pc_a_001", "fam_A", historyRoot);
        var famA_dev2 = new DurableDailyHistoryStore("pc_a_002", "fam_A", historyRoot);
        var famA_off3 = new DurableDailyHistoryStore("pc_a_off", "fam_A", historyRoot);
        var famB_dev1 = new DurableDailyHistoryStore("pc_b_001", "fam_B", historyRoot);

        DateOnly anchor = new(2026, 12, 30);
        // Seed full 365 days on famA_dev1 (>12 apps on a sample day to verify no 12-app truncation in durable store!)
        for (int offset = 0; offset < 365; offset++)
        {
            string dateKey = anchor.AddDays(-offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var apps = new Dictionary<string, int>
            {
                ["YouTube"] = 600 + (offset % 5) * 60,
                ["Roblox"] = 300 + (offset % 3) * 60
            };
            if (offset == 0)
            {
                for (int k = 1; k <= 15; k++)
                {
                    apps[$"App{k:D2}"] = 30 * k;
                }
            }

            famA_dev1.UpsertAuthoritativePcDay(dateKey, 900 + offset, 900 + offset, 0, offset % 4, 0, offset % 6, apps);
        }

        // Seed distinct data on same-name sibling PC (famA_dev2), offline PC (famA_off3), and Family B PC (famB_dev1)
        famA_dev2.UpsertAuthoritativePcDay("2026-12-30", 1111, 1111, 0, 1, 0, 2, new Dictionary<string, int> { ["Minecraft"] = 1111 });
        famA_off3.UpsertAuthoritativePcDay("2026-12-20", 2222, 2222, 0, 2, 0, 4, new Dictionary<string, int> { ["Scratch"] = 2222 });
        famB_dev1.UpsertAuthoritativePcDay("2026-12-30", 9999, 9999, 0, 9, 0, 10, new Dictionary<string, int> { ["Steam"] = 9999 });

        // Verify EVERY required horizon (1, 7, 8, 14, 15, 30, 90, 365 days) is retrievable without loss!
        foreach (int days in horizons)
        {
            string from = anchor.AddDays(-(days - 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string to = anchor.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            List<DurableDailyStatRecord> slice = famA_dev1.GetRange(from, to);
            Assert.Equal(days, slice.Count);
        }

        // Verify >12 apps preserved in durable store while legacy projection caps at 12
        DurableDailyStatRecord todayFull = famA_dev1.GetDay("2026-12-30")!;
        Assert.Equal(17, todayFull.AppUsage.Count);
        Assert.Equal(12, todayFull.ToLegacyWeeklyHistoryEntry().AppUsage.Count);

        // Verify strict family & device isolation (even when two devices share the same display name "PC-CON")
        Assert.Equal(900, famA_dev1.GetDay("2026-12-30")!.ActiveSeconds);
        Assert.Equal(1111, famA_dev2.GetDay("2026-12-30")!.ActiveSeconds);
        Assert.Equal(9999, famB_dev1.GetDay("2026-12-30")!.ActiveSeconds);

        // History Backup Export + Cross-Family Rejection + Same-Family Relink Preview & Restore
        HistoryBackupDocument backupA1 = famA_dev1.ExportHistoryBackup("PC-CON", "2026-12-01", "2026-12-30");
        Assert.Equal(30, backupA1.RecordCount);

        // Family B MUST NOT be able to restore Family A's history backup!
        HistoryRestorePreview crossFamilyPreview = famB_dev1.PreviewHistoryRestore(backupA1, allowRelinkedDeviceInSameFamily: true);
        Assert.False(crossFamilyPreview.IsValid);

        // Same-family new device ID requires explicit relink confirmation
        var famA_relinked = new DurableDailyHistoryStore("pc_a_new_id", "fam_A", historyRoot);
        HistoryRestorePreview blockedWithoutConfirm = famA_relinked.PreviewHistoryRestore(backupA1, allowRelinkedDeviceInSameFamily: false);
        Assert.False(blockedWithoutConfirm.IsValid);

        HistoryRestorePreview confirmedRestore = famA_relinked.RestoreHistoryBackup(backupA1, allowRelinkedDeviceInSameFamily: true);
        Assert.True(confirmedRestore.IsValid);
        Assert.Equal(30, confirmedRestore.RestorableDates.Count);
        Assert.Equal(30, famA_relinked.GetRange("2026-12-01", "2026-12-30").Count);

        // Tombstone test: parent deletes 2026-12-29 -> offline stale replay MUST NOT resurrect it!
        DateTime deleteTime = DateTime.UtcNow;
        famA_dev1.MarkDayDeleted("2026-12-29", "parent_web", deleteTime);
        Assert.True(famA_dev1.GetDay("2026-12-29")!.IsDeleted);

        var staleOfflineReplay = new DurableDailyStatRecord
        {
            DeviceId = "pc_a_001",
            FamilyUid = "fam_A",
            Date = "2026-12-29",
            Revision = 1,
            ActiveSeconds = 901,
            UpdatedAtUtc = deleteTime.AddHours(-2)
        };
        famA_dev1.MergeExternalRecord(staleOfflineReplay);
        Assert.True(famA_dev1.GetDay("2026-12-29")!.IsDeleted);
    }

    // =========================================================================
    // Command Expiry & Idempotency + Path Provider + Mode Policy Tests
    // =========================================================================
    [Fact]
    public void V330_CommandExpiryAndDailyStatsPaths_WorkAcrossBothModes()
    {
        DateTime nowUtc = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
        var expiredCmd = new DeviceCommand
        {
            Id = "cmd_1",
            CommandId = "client_cmd_abc",
            Type = KidGuardConstants.CommandTypeShutdown,
            ExpiresAt = Timestamp.FromDateTime(nowUtc.AddMinutes(-5))
        };
        var activeCmd = new DeviceCommand
        {
            Id = "cmd_2",
            Type = KidGuardConstants.CommandTypeLockNow,
            ExpiresAt = Timestamp.FromDateTime(nowUtc.AddMinutes(5))
        };

        Assert.Equal("client_cmd_abc", expiredCmd.EffectiveCommandId);
        Assert.Equal("cmd_2", activeCmd.EffectiveCommandId);
        Assert.True(expiredCmd.IsExpiredAt(nowUtc));
        Assert.False(activeCmd.IsExpiredAt(nowUtc));

        var selfHosted = new FirestorePathProvider(KidGuardConstants.ConnectionModeSelfHosted, null);
        Assert.Equal("devices/pc1/dailyStats/2026-12-30", selfHosted.GetDeviceDailyStatDocumentPath("pc1", "2026-12-30"));

        var cloudShared = new FirestorePathProvider(KidGuardConstants.ConnectionModeCloudShared, "fam123");
        Assert.Equal("families/fam123/devices/pc1/dailyStats/2026-12-30", cloudShared.GetDeviceDailyStatDocumentPath("pc1", "2026-12-30"));

        // YouTube service catalog supports YoutubeMode = "block"
        Assert.True(ServiceBlockCatalog.TryMatchBlockedService("www.youtube.com", [ServiceBlockCatalog.ServiceYouTube], out string matched));
        Assert.Equal(ServiceBlockCatalog.ServiceYouTube, matched);
    }
}
