using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class TamperProtectionTests
{
    private sealed class FakeDaclGuard : ISystemDaclGuard
    {
        public bool IsLocked { get; private set; }
        public int LockCallCount { get; private set; }
        public int UnlockCallCount { get; private set; }

        public bool LockAll(out string? error)
        {
            error = null;
            IsLocked = true;
            LockCallCount++;
            return true;
        }

        public bool UnlockAll(out string? error)
        {
            error = null;
            IsLocked = false;
            UnlockCallCount++;
            return true;
        }
    }

    [Fact]
    public void LockedServiceSddl_GrantsSystemFullControlAndDeniesAdminStopChangeDelete()
    {
        string sddl = TamperProtectionPolicy.LockedServiceSddl;

        Assert.Contains("(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)", sddl);
        Assert.Contains("(A;;CCLCSWRPLOCRRC;;;BA)", sddl);

        // Extract BA ACE and ensure WP (Stop), DC (ChangeConfig), SD (Delete), WD (WriteDac), WO (WriteOwner) are absent
        string baAce = sddl.Split(')').First(part => part.EndsWith(";;;BA", StringComparison.Ordinal)) + ")";
        Assert.DoesNotContain("WP", baAce);
        Assert.DoesNotContain("DC", baAce);
        Assert.DoesNotContain("SD", baAce);
        Assert.DoesNotContain("WD", baAce);
        Assert.DoesNotContain("WO", baAce);
    }

    [Fact]
    public void UnlockedServiceSddl_RestoresAdminFullControlIncludingStopAndDelete()
    {
        string sddl = TamperProtectionPolicy.UnlockedServiceSddl;

        Assert.Contains("(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)", sddl);
        Assert.Contains("(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)", sddl);
    }

    [Fact]
    public void MaintenanceUnlockLifecycle_UnlocksFor15MinutesAndRelocksAfterExpiration()
    {
        DateTimeOffset now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        string tempFile = Path.Combine(Path.GetTempPath(), $"kidguard_maint_{Guid.NewGuid():N}.json");
        try
        {
            var state = new MaintenanceUnlockState(tempFile, () => now);
            var dacl = new FakeDaclGuard();
            bool watchdogPaused = false;
            var coordinator = new TamperProtectionCoordinator(
                dacl,
                state,
                setWatchdogPaused: paused => watchdogPaused = paused);

            coordinator.InitializeOnStartup();
            Assert.True(dacl.IsLocked);
            Assert.False(watchdogPaused);

            Assert.True(coordinator.ActivateMaintenanceUnlock(TimeSpan.FromMinutes(15)));
            Assert.False(dacl.IsLocked);
            Assert.True(watchdogPaused);
            Assert.True(coordinator.IsMaintenanceUnlocked);

            // Still within 15m window
            now = now.AddMinutes(14);
            coordinator.EnforceLockIfExpired();
            Assert.False(dacl.IsLocked);
            Assert.True(watchdogPaused);

            // Past 15m window -> automatically clears file & re-locks
            now = now.AddMinutes(2);
            coordinator.EnforceLockIfExpired();
            Assert.True(dacl.IsLocked);
            Assert.False(watchdogPaused);
            Assert.False(File.Exists(tempFile));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void PrepareAndLaunchOtaUpdate_ExecutesUnlockThenHealthyStopThenInstallerInOrder()
    {
        DateTimeOffset now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        string tempFile = Path.Combine(Path.GetTempPath(), $"kidguard_ota_{Guid.NewGuid():N}.json");
        try
        {
            var state = new MaintenanceUnlockState(tempFile, () => now);
            var dacl = new FakeDaclGuard();
            var events = new List<string>();
            dacl.LockAll(out _);

            var coordinator = new TamperProtectionCoordinator(
                dacl,
                state,
                markHealthyStop: () => events.Add($"healthy_stop:locked={dacl.IsLocked}"),
                setWatchdogPaused: paused => events.Add($"watchdog_paused={paused}"));

            bool launched = coordinator.PrepareAndLaunchOtaUpdate(() =>
            {
                events.Add($"installer:locked={dacl.IsLocked}:maint={File.Exists(tempFile)}");
                return true;
            });

            Assert.True(launched);
            Assert.False(dacl.IsLocked);
            Assert.Equal(
                [
                    "watchdog_paused=True",
                    "healthy_stop:locked=False",
                    "installer:locked=False:maint=True"
                ],
                events);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
