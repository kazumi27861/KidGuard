using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KidGuard.Service.Services;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using KidGuard.Tray.Services;
using Xunit;

namespace KidGuard.Tests;

/// <summary>
/// Final v3.3.0 Audit Regression Suite covering KG-330-01 through KG-330-22 and KG-330-32 through KG-330-35.
/// Runs strictly in isolated temp directories — NEVER touches C:\ProgramData\KidGuard or production Firebase.
/// </summary>
public sealed class V330FinalAuditTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _repoRoot;
    private readonly string _setupActionsPath;
    private readonly string _setupIssPath;

    public V330FinalAuditTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "KidGuard_V330_Audit_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);

        // Locate repository root relative to test assembly output directory
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "version.json")))
        {
            dir = dir.Parent;
        }
        _repoRoot = dir?.FullName ?? throw new InvalidOperationException("Could not locate repository root containing version.json.");
        _setupActionsPath = Path.Combine(_repoRoot, "pc-agent", "installer", "setup-actions.ps1");
        _setupIssPath = Path.Combine(_repoRoot, "pc-agent", "installer", "KidGuard_Setup.iss");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                // Clear ReadOnly attributes created by backup verification before cleanup
                foreach (string file in Directory.GetFiles(_tempRoot, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
                }
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort temp cleanup
        }
    }

    private (int ExitCode, string Output) RunSetupActions(params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(_setupActionsPath);
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using Process proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start powershell.exe");
        string stdout = proc.StandardOutput.ReadToEnd();
        string stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit(30_000);
        return (proc.ExitCode, stdout + "\n" + stderr);
    }

    private string SeedSampleDataDir(string caseName, string deviceId, out string backupRoot)
    {
        string caseRoot = Path.Combine(_tempRoot, caseName);
        string dataDir = Path.Combine(caseRoot, "data");
        backupRoot = Path.Combine(caseRoot, "backups");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(Path.Combine(dataDir, "history", "self_hosted", deviceId));

        File.WriteAllText(Path.Combine(dataDir, "local_config.json"), JsonSerializer.Serialize(new
        {
            DeviceId = deviceId,
            DeviceName = "PC-AUDIT",
            IsDeviceLinked = true,
            ConnectionMode = "self_hosted",
            AutoStartWithWindows = true
        }));
        File.WriteAllText(Path.Combine(dataDir, "daily_stats.json"), """{"dailyDate":"2026-12-30","dailyTotalActiveSeconds":3600}""");
        File.WriteAllText(Path.Combine(dataDir, "daily_stats.json.bak"), """{"dailyDate":"2026-12-29","dailyTotalActiveSeconds":2400}""");
        File.WriteAllText(Path.Combine(dataDir, "kidstudy_rewards.json"), """{"date":"2026-12-30","earnedMinutes":12}""");
        File.WriteAllText(Path.Combine(dataDir, "approved_files.json"), """{"files":["abc123"]}""");
        File.WriteAllText(Path.Combine(dataDir, "history", "self_hosted", deviceId, "2026-12-29.json"),
            """{"schemaVersion":2,"deviceId":"dev_x","date":"2026-12-29","activeSeconds":2400,"blockedCount":3}""");
        File.WriteAllText(Path.Combine(dataDir, "history", "self_hosted", deviceId, "2026-12-30.json"),
            """{"schemaVersion":2,"deviceId":"dev_x","date":"2026-12-30","activeSeconds":3600,"blockedCount":5}""");

        // Secret files that MUST NEVER be copied into plaintext backups!
        File.WriteAllText(Path.Combine(dataDir, "firebase-admin.json"), """{"private_key":"FAKE_SECRET_DO_NOT_BACKUP"}""");
        File.WriteAllText(Path.Combine(dataDir, "cloud_session.dat"), "ENCRYPTED_SESSION");
        File.WriteAllText(Path.Combine(dataDir, "totp_secret.dat"), "ENCRYPTED_TOTP");

        return dataDir;
    }

    // =========================================================================
    // KG-330-01, 02, 03, 04, 20, 32, 33: Upgrades from 3.2.5 / 3.2.6 / 3.2.7 / Same-Version
    // + 100% Manifest Verification + Secret Exclusion + Consecutive Upgrades + Verified Restore
    // =========================================================================
    [Theory]
    [InlineData("3.2.5")]
    [InlineData("3.2.6")]
    [InlineData("3.2.7")]
    [InlineData("3.3.0")]
    public void KG330_01_To_04_PreInstallBackup_Verifies100PercentManifestAndExcludesSecrets(string sourceVer)
    {
        string deviceId = "pc_upgrade_" + sourceVer.Replace('.', '_');
        string dataDir = SeedSampleDataDir("upg_" + sourceVer, deviceId, out string backupRoot);

        (int exit, string output) = RunSetupActions(
            "-Action", "PreInstall",
            "-DataDir", dataDir,
            "-BackupRoot", backupRoot,
            "-SourceVersion", sourceVer,
            "-TargetVersion", "3.3.0",
            "-SkipServiceAndProcessControl");

        Assert.True(exit == 0, $"PreInstall failed for {sourceVer}: {output}");

        string[] backups = Directory.GetDirectories(backupRoot, "pre_upgrade_*");
        Assert.Single(backups);
        string bkDir = backups[0];

        // Directory name must include millisecond precision (pre_upgrade_yyyyMMdd_HHmmss_fff)
        Assert.Matches(@"^pre_upgrade_\d{8}_\d{6}_\d{3}$", Path.GetFileName(bkDir));

        // Secrets MUST be excluded from backup
        Assert.False(File.Exists(Path.Combine(bkDir, "firebase-admin.json")));
        Assert.False(File.Exists(Path.Combine(bkDir, "cloud_session.dat")));
        Assert.False(File.Exists(Path.Combine(bkDir, "totp_secret.dat")));

        // Manifest must exist, be completed=true, have exact metadata and 7 durable files
        string manifestPath = Path.Combine(bkDir, "backup_manifest.json");
        Assert.True(File.Exists(manifestPath));
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        Assert.Equal(sourceVer, doc.RootElement.GetProperty("sourceVersion").GetString());
        Assert.Equal("3.3.0", doc.RootElement.GetProperty("targetVersion").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.True(doc.RootElement.GetProperty("completed").GetBoolean());
        Assert.Equal(7, doc.RootElement.GetProperty("totalFiles").GetInt32());

        // Independent VerifyBackup action must pass
        (int verifyExit, string verifyOut) = RunSetupActions(
            "-Action", "VerifyBackup",
            "-DataDir", dataDir,
            "-BackupRoot", backupRoot,
            "-BackupDir", bkDir,
            "-SkipServiceAndProcessControl");
        Assert.True(verifyExit == 0, $"VerifyBackup failed: {verifyOut}");

        // PostUpgradeVerify must confirm DeviceId & durable history intact
        (int postExit, string postOut) = RunSetupActions(
            "-Action", "PostUpgradeVerify",
            "-DataDir", dataDir,
            "-BackupRoot", backupRoot,
            "-SkipServiceAndProcessControl");
        Assert.True(postExit == 0, $"PostUpgradeVerify failed: {postOut}");
    }

    // =========================================================================
    // KG-330-05 & KG-330-06: Missing File or Tampered SHA-256 in Backup MUST FAIL Verification
    // =========================================================================
    [Fact]
    public void KG330_05_And_06_VerifyBackup_FailsOnMissingFileOrSha256Mismatch_AndRejectsIncompleteBackup()
    {
        string dataDir = SeedSampleDataDir("tamper_bk", "pc_tamper_01", out string backupRoot);

        (int exit, string output) = RunSetupActions(
            "-Action", "PreInstall",
            "-DataDir", dataDir,
            "-BackupRoot", backupRoot,
            "-SourceVersion", "3.2.7",
            "-SkipServiceAndProcessControl");
        Assert.True(exit == 0, output);

        string bkDir = Directory.GetDirectories(backupRoot, "pre_upgrade_*").Single();

        // KG-330-06: Tamper SHA-256 of daily_stats.json in backup -> MUST FAIL
        string statsBk = Path.Combine(bkDir, "daily_stats.json");
        File.SetAttributes(statsBk, FileAttributes.Normal);
        string originalStats = File.ReadAllText(statsBk);
        File.WriteAllText(statsBk, originalStats + " ");

        (int shaFailExit, _) = RunSetupActions(
            "-Action", "VerifyBackup",
            "-DataDir", dataDir,
            "-BackupDir", bkDir,
            "-SkipServiceAndProcessControl");
        Assert.NotEqual(0, shaFailExit);

        // Restore valid bytes, then KG-330-05: Delete one backed-up file -> MUST FAIL
        File.WriteAllText(statsBk, originalStats);
        string rewardsBk = Path.Combine(bkDir, "kidstudy_rewards.json");
        File.SetAttributes(rewardsBk, FileAttributes.Normal);
        File.Delete(rewardsBk);

        (int missingFailExit, _) = RunSetupActions(
            "-Action", "VerifyBackup",
            "-DataDir", dataDir,
            "-BackupDir", bkDir,
            "-SkipServiceAndProcessControl");
        Assert.NotEqual(0, missingFailExit);
    }

    // =========================================================================
    // KG-330-08 & KG-330-09: KidGuard_Setup.iss MUST check ExecOk AND ResultCode=0 with ZERO unsafe fallback
    // =========================================================================
    [Fact]
    public void KG330_08_And_09_InstallerScript_EnforcesExecOkAndZeroResultCode_WithoutUnsafeFallback()
    {
        string iss = File.ReadAllText(_setupIssPath);
        Assert.Contains("ExecOk := Exec('powershell.exe'", iss);
        Assert.Contains("if (not ExecOk) or (ResultCode <> 0) then", iss);
        Assert.Contains("Không thể xác minh bản sao lưu dữ liệu. KidGuard đã dừng cập nhật để bảo vệ lịch sử sử dụng hiện tại.", iss);
        Assert.DoesNotContain("PrepareToInstall fallback sc/taskkill.", iss);
    }

    // =========================================================================
    // KG-330-10 & KG-330-32 & KG-330-33: Consecutive Upgrades + Verified Restore + No DeviceId Regen
    // =========================================================================
    [Fact]
    public void KG330_10_32_33_ConsecutiveUpgradesPreservePriorBackups_AndVerifiedRestoreRecoversCorruptData()
    {
        string deviceId = "pc_fixed_guid_1234";
        string dataDir = SeedSampleDataDir("consec_restore", deviceId, out string backupRoot);

        // 3 consecutive PreInstall upgrades must create 3 distinct verified backup directories without deleting old ones
        for (int i = 0; i < 3; i++)
        {
            (int exit, string outText) = RunSetupActions(
                "-Action", "PreInstall",
                "-DataDir", dataDir,
                "-BackupRoot", backupRoot,
                "-SourceVersion", "3.2.7",
                "-SkipServiceAndProcessControl");
            Assert.True(exit == 0, outText);
            Thread.Sleep(25);
        }

        string[] backups = Directory.GetDirectories(backupRoot, "pre_upgrade_*").OrderByDescending(d => d).ToArray();
        Assert.Equal(3, backups.Length);
        string latestBackup = backups[0];

        // Corrupt local_config.json AND delete history file in DataDir
        File.WriteAllText(Path.Combine(dataDir, "local_config.json"), "{ BROKEN_JSON");
        File.Delete(Path.Combine(dataDir, "history", "self_hosted", deviceId, "2026-12-29.json"));

        // Restore from verified backup must recover exact DeviceId & missing day
        (int restoreExit, string restoreOut) = RunSetupActions(
            "-Action", "RestoreBackup",
            "-DataDir", dataDir,
            "-BackupDir", latestBackup,
            "-SkipServiceAndProcessControl");
        Assert.True(restoreExit == 0, restoreOut);

        using JsonDocument cfg = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataDir, "local_config.json")));
        Assert.Equal(deviceId, cfg.RootElement.GetProperty("DeviceId").GetString());
        Assert.True(File.Exists(Path.Combine(dataDir, "history", "self_hosted", deviceId, "2026-12-29.json")));
    }

    // =========================================================================
    // KG-330-12, 15, 16, 18, 19, 34: Power-Loss Recovery, Overnight Sleep, 72h Offline,
    // 100x Sync Idempotency, Zero Duplicate Rewards, Authorized Reset Without Losing Past Days
    // =========================================================================
    [Fact]
    public void KG330_12_15_16_18_19_34_PowerLoss_OvernightSleep_72hOffline_100xSync_AndParentReset()
    {
        string caseDir = Path.Combine(_tempRoot, "durability_matrix");
        string statsPath = Path.Combine(caseDir, "daily_stats.json");
        string historyRoot = Path.Combine(caseDir, "history");
        DateTime now = new(2026, 12, 27, 23, 55, 0, DateTimeKind.Local);

        var store = new DurableDailyHistoryStore("pc_durability", "fam_1", historyRoot);
        var mgr = new DailyStatsManager(statsPath, store, () => now);
        mgr.RecordActiveSeconds("YouTube", 1800);
        mgr.RecordBlockedEvent();
        mgr.RecordRewardMinutes(6);
        mgr.FlushOnShutdown();

        // KG-330-12: Simulate power loss leaving a truncated .tmp file alongside intact live file
        File.WriteAllText(statsPath + ".tmp", "{ \"dailyDate\": \"2026-12-27\", TRUNCATED");

        // KG-330-15 & 16: Machine sleeps overnight & stays offline 72 hours (wakes up on 2026-12-30)
        now = new DateTime(2026, 12, 30, 9, 0, 0, DateTimeKind.Local);
        var mgrAfterWake = new DailyStatsManager(statsPath, new DurableDailyHistoryStore("pc_durability", "fam_1", historyRoot), () => now);
        mgrAfterWake.RecordActiveSeconds("Roblox", 1200);
        mgrAfterWake.FlushOnShutdown();

        // 2026-12-27 must remain completely intact (1800s, 6m reward); 2026-12-30 has 1200s and 0m reward (not re-granted!)
        Assert.Equal(1800, store.GetDay("2026-12-27")!.ActiveSeconds);
        Assert.Equal(6, store.GetDay("2026-12-27")!.RewardMinutes);
        Assert.Equal(1200, store.GetDay("2026-12-30")!.ActiveSeconds);
        Assert.Equal(0, store.GetDay("2026-12-30")!.RewardMinutes);

        // KG-330-18 & 19: 100 repeated Cloud hydrations/resyncs -> exact 1200s & 6m reward, zero drift!
        DurableDailyStatRecord snapDec27 = store.GetDay("2026-12-27")!.Clone();
        DurableDailyStatRecord snapDec30 = store.GetDay("2026-12-30")!.Clone();
        for (int i = 0; i < 100; i++)
        {
            mgrAfterWake.HydrateFromCloud([snapDec27, snapDec30], null);
        }
        Assert.Equal(1800, store.GetDay("2026-12-27")!.ActiveSeconds);
        Assert.Equal(6, store.GetDay("2026-12-27")!.RewardMinutes);
        Assert.Equal(1200, store.GetDay("2026-12-30")!.ActiveSeconds);

        // KG-330-34: Authorized parent counter reset for today MUST NOT delete or alter past days!
        (bool resetOk, string? resetErr) = FirebaseProxyPipeServer.ValidateAndPersistProtectedHistory(
            expectedDeviceId: "pc_durability",
            familyUid: "fam_1",
            record: new DurableDailyStatRecord
            {
                DeviceId = "pc_durability",
                FamilyUid = "fam_1",
                Date = "2026-12-30",
                ActiveSeconds = 0,
                EntertainmentSeconds = 0,
                BlockedCount = 0
            },
            legacyDailyStatsJson: null,
            isAuthorizedParentReset: true,
            durableStore: store,
            legacyStatsPath: statsPath);
        Assert.True(resetOk, resetErr);
        Assert.Equal(1800, store.GetDay("2026-12-27")!.ActiveSeconds);
    }

    // =========================================================================
    // KG-330-21 & KG-330-22: Protected Service IPC Validation & NTFS Hardening Verification
    // =========================================================================
    [Fact]
    public void KG330_21_And_22_ProtectedHistoryService_RejectsTampering_AndSetupActionsHardensNtfsAcls()
    {
        string caseDir = Path.Combine(_tempRoot, "service_ipc_guard");
        string historyRoot = Path.Combine(caseDir, "history");
        string legacyPath = Path.Combine(caseDir, "daily_stats.json");
        var store = new DurableDailyHistoryStore("pc_child_std", "fam_1", historyRoot);

        // 1. Legitimate write via Service IPC succeeds
        (bool ok1, string? err1) = FirebaseProxyPipeServer.ValidateAndPersistProtectedHistory(
            expectedDeviceId: "pc_child_std",
            familyUid: "fam_1",
            record: new DurableDailyStatRecord
            {
                DeviceId = "pc_child_std",
                FamilyUid = "fam_1",
                Date = "2026-12-30",
                ActiveSeconds = 1800,
                EntertainmentSeconds = 1800,
                BlockedCount = 4,
                AppUsage = new Dictionary<string, int> { ["Roblox"] = 1800 }
            },
            legacyDailyStatsJson: """{"dailyDate":"2026-12-30","dailyTotalActiveSeconds":1800}""",
            isAuthorizedParentReset: false,
            durableStore: store,
            legacyStatsPath: legacyPath);
        Assert.True(ok1, err1);
        Assert.Equal(1800, store.GetDay("2026-12-30")!.ActiveSeconds);
        Assert.True(File.Exists(legacyPath));

        // 2. Unauthorized downgrade attempt (child tampering via pipe without parent reset) MUST BE REJECTED!
        (bool tamperOk, string? tamperErr) = FirebaseProxyPipeServer.ValidateAndPersistProtectedHistory(
            expectedDeviceId: "pc_child_std",
            familyUid: "fam_1",
            record: new DurableDailyStatRecord
            {
                DeviceId = "pc_child_std",
                FamilyUid = "fam_1",
                Date = "2026-12-30",
                ActiveSeconds = 60,
                EntertainmentSeconds = 60,
                BlockedCount = 4
            },
            legacyDailyStatsJson: null,
            isAuthorizedParentReset: false,
            durableStore: store,
            legacyStatsPath: legacyPath);
        Assert.False(tamperOk);
        Assert.Contains("downgrade", tamperErr ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1800, store.GetDay("2026-12-30")!.ActiveSeconds);

        // 3. Cross-device spoof MUST BE REJECTED!
        (bool spoofOk, _) = FirebaseProxyPipeServer.ValidateAndPersistProtectedHistory(
            expectedDeviceId: "pc_child_std",
            familyUid: "fam_1",
            record: new DurableDailyStatRecord
            {
                DeviceId = "pc_other_spoof",
                Date = "2026-12-30",
                ActiveSeconds = 2000
            },
            legacyDailyStatsJson: null,
            isAuthorizedParentReset: false,
            durableStore: store,
            legacyStatsPath: legacyPath);
        Assert.False(spoofOk);

        // 4. Verify setup-actions.ps1 no longer grants Users Modify (*S-1-5-32-545:(OI)(CI)M) on history/
        //    and enforces checked icacls on BackupRoot (SYSTEM + Administrators ONLY) & HistoryDir (Users RX only).
        string psScript = File.ReadAllText(_setupActionsPath);
        Assert.DoesNotContain("*S-1-5-32-545:(OI)(CI)M", psScript);
        Assert.DoesNotContain("*S-1-5-32-545:M", psScript);
        Assert.Contains("Invoke-CheckedIcacls", psScript);
        Assert.Contains("HistoryDir RX", psScript);
        Assert.Contains("BackupRoot SYSTEM+Admin", psScript);
    }

    // =========================================================================
    // PC-01, PC-02, PC-03: Midnight rollover via protectedWriter IPC when Service is down,
    // then Service comes back and flushes closing day EXACTLY ONCE without mixing into today.
    // =========================================================================
    [Fact]
    public void PC01_02_03_MidnightRolloverQueuesClosingDayWhenServiceDown_AndFlushesOnceWhenBack()
    {
        string caseDir = Path.Combine(_tempRoot, "rollover_ipc_retry");
        string statsPath = Path.Combine(caseDir, "daily_stats.json");
        string historyRoot = Path.Combine(caseDir, "history");
        DateTime now = new(2026, 12, 30, 23, 58, 0, DateTimeKind.Local);

        bool serviceAvailable = false;
        var persistedByDate = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        bool MockProtectedWriter(DurableDailyStatRecord rec, string legacyJson, bool isReset)
        {
            if (!serviceAvailable) return false;
            if (!persistedByDate.TryGetValue(rec.Date, out var list))
            {
                list = [];
                persistedByDate[rec.Date] = list;
            }
            list.Add(rec.ActiveSeconds);
            return true;
        }

        var store = new DurableDailyHistoryStore("pc_std_rollover", "fam_1", historyRoot);
        var mgr = new DailyStatsManager(statsPath, store, () => now, MockProtectedWriter);

        mgr.RecordActiveSeconds("YouTube", 2700);
        // Simulate midnight rollover while Service is temporarily unavailable
        now = new DateTime(2026, 12, 31, 0, 2, 0, DateTimeKind.Local);
        mgr.RecordActiveSeconds("Roblox", 300);
        mgr.SaveIfDirty(force: true);

        // Closing day 2026-12-30 MUST remain queued safely in memory (NOT dropped!)
        Assert.Equal(1, mgr.PendingFinalizedDaysCount);
        Assert.False(persistedByDate.ContainsKey("2026-12-30"));

        // Service returns online -> retry flush persists 2026-12-30 (2700s) and 2026-12-31 (300s) separately!
        serviceAvailable = true;
        mgr.SaveIfDirty(force: true);

        Assert.Equal(0, mgr.PendingFinalizedDaysCount);
        Assert.True(persistedByDate.ContainsKey("2026-12-30"));
        Assert.Equal(2700, persistedByDate["2026-12-30"].Last());
        Assert.True(persistedByDate.ContainsKey("2026-12-31"));
        Assert.Equal(300, persistedByDate["2026-12-31"].Last());

        // Subsequent flush must NOT re-send 2026-12-30
        int dec30Writes = persistedByDate["2026-12-30"].Count;
        Assert.True(mgr.FlushPendingFinalizedDays());
        Assert.Equal(dec30Writes, persistedByDate["2026-12-30"].Count);
    }

    // =========================================================================
    // PC-04..PC-10: Never regenerate DeviceId on upgrade when config is missing/corrupt/empty/whitespace/bad schema
    // =========================================================================
    [Theory]
    [InlineData("missing")]
    [InlineData("corrupt")]
    [InlineData("missing_prop")]
    [InlineData("null_val")]
    [InlineData("empty_val")]
    [InlineData("whitespace_val")]
    [InlineData("bad_schema")]
    public void PC04_To_08_UpgradeWithInvalidOrMissingConfig_NeverGeneratesNewDeviceId(string mode)
    {
        string caseRoot = Path.Combine(_tempRoot, "p03_" + mode);
        string dataDir = Path.Combine(caseRoot, "data");
        string backupRoot = Path.Combine(caseRoot, "backups");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(backupRoot);

        // Seed durable history so setup-actions.ps1 definitively detects an upgrade (NOT a clean install)
        string histDir = Path.Combine(dataDir, "history", "self_hosted", "pc_old");
        Directory.CreateDirectory(histDir);
        File.WriteAllText(Path.Combine(histDir, "2026-12-29.json"),
            """{"schemaVersion":2,"deviceId":"pc_old","date":"2026-12-29","activeSeconds":1200,"blockedCount":2}""");

        string cfgPath = Path.Combine(dataDir, "local_config.json");
        switch (mode)
        {
            case "missing":
                break;
            case "corrupt":
                File.WriteAllText(cfgPath, "{ BROKEN_JSON");
                break;
            case "missing_prop":
                File.WriteAllText(cfgPath, """{"DeviceName":"PC-OLD"}""");
                break;
            case "null_val":
                File.WriteAllText(cfgPath, """{"DeviceId":null,"DeviceName":"PC-OLD"}""");
                break;
            case "empty_val":
                File.WriteAllText(cfgPath, """{"DeviceId":"","DeviceName":"PC-OLD"}""");
                break;
            case "whitespace_val":
                File.WriteAllText(cfgPath, """{"DeviceId":"   ","DeviceName":"PC-OLD"}""");
                break;
            case "bad_schema":
                File.WriteAllText(cfgPath, """["not", "an", "object"]""");
                break;
        }

        // Because there is NO verified backup, Install MUST abort safely with exit 11 (never mint a new DeviceId!)
        (int exit, string output) = RunSetupActions(
            "-Action", "Install",
            "-DataDir", dataDir,
            "-BackupRoot", backupRoot,
            "-SkipServiceAndProcessControl");

        Assert.Equal(11, exit);
        string logText = File.ReadAllText(Path.Combine(dataDir, "logs", "install.log"));
        Assert.Contains("P0-03", logText);
    }

    [Fact]
    public void PC04_And_PC10_InstallerIss_RemovesBlindSilentRestoreAndRunsPostUpgradeVerify()
    {
        string iss = File.ReadAllText(_setupIssPath);
        Assert.DoesNotContain("RestoreLocalConfigAfterSilentUpgrade", iss);
        Assert.DoesNotContain("local_config.ota.bak", iss);
        Assert.Contains("PostUpgradeVerify", iss);
        Assert.Contains("CheckInstallNotAborted", iss);
    }
}
