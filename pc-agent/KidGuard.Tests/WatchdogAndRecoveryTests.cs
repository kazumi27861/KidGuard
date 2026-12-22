using KidGuard.Service.Services;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class WatchdogAndRecoveryTests
{
    private sealed class FakeLauncher : IUserSessionLauncher
    {
        public TrayLaunchOutcome NextOutcome { get; set; } = TrayLaunchOutcome.AlreadyRunning;
        public int CallCount { get; private set; }

        public TrayLaunchOutcome EnsureTrayRunningInActiveSessions(string? trayExePath = null)
        {
            CallCount++;
            return NextOutcome;
        }
    }

    private sealed class FakeServiceFacade : IServiceControllerFacade
    {
        public ServiceStartModeKind StartMode { get; set; } = ServiceStartModeKind.Automatic;
        public ServiceRunStateKind RunState { get; set; } = ServiceRunStateKind.Running;
        public bool SetAutoCalled { get; private set; }
        public bool StartCalled { get; private set; }

        public ServiceStartModeKind GetStartMode(string serviceName) => StartMode;
        public ServiceRunStateKind GetRunState(string serviceName) => RunState;

        public bool SetStartModeAutomatic(string serviceName)
        {
            SetAutoCalled = true;
            StartMode = ServiceStartModeKind.Automatic;
            return true;
        }

        public bool StartService(string serviceName)
        {
            StartCalled = true;
            RunState = ServiceRunStateKind.Running;
            return true;
        }
    }

    [Fact]
    public void TrayWatchdogMonitor_RelaunchesAndDeduplicatesAlertWithin60Seconds()
    {
        DateTimeOffset now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        var launcher = new FakeLauncher { NextOutcome = TrayLaunchOutcome.AlreadyRunning };
        int alertsSent = 0;

        var monitor = new TrayWatchdogMonitor(
            launcher,
            utcNow: () => now,
            isSuppressed: () => false,
            onTrayKilledAlert: () => alertsSent++);

        // Initial tick: Tray is running -> establishes active session baseline
        Assert.Equal(TrayLaunchOutcome.AlreadyRunning, monitor.Tick());
        Assert.Equal(0, alertsSent);

        // 1st kill: relaunches and sends FCM alert once
        now = now.AddSeconds(4);
        launcher.NextOutcome = TrayLaunchOutcome.Launched;
        Assert.Equal(TrayLaunchOutcome.Launched, monitor.Tick());
        Assert.Equal(1, alertsSent);

        // 2nd kill 10s later: still relaunches, but suppresses FCM alert due to 60s cooldown
        now = now.AddSeconds(10);
        launcher.NextOutcome = TrayLaunchOutcome.Launched;
        Assert.Equal(TrayLaunchOutcome.Launched, monitor.Tick());
        Assert.Equal(3, launcher.CallCount);
        Assert.Equal(1, alertsSent);

        // 3rd kill after 61s: sends FCM alert again
        now = now.AddSeconds(61);
        launcher.NextOutcome = TrayLaunchOutcome.Launched;
        Assert.Equal(TrayLaunchOutcome.Launched, monitor.Tick());
        Assert.Equal(2, alertsSent);
    }

    [Fact]
    public void TrayWatchdogMonitor_DoesNotRelaunchOrAlertDuringMaintenanceOrLogoff()
    {
        bool suppressed = false;
        var launcher = new FakeLauncher { NextOutcome = TrayLaunchOutcome.AlreadyRunning };
        int alertsSent = 0;

        var monitor = new TrayWatchdogMonitor(
            launcher,
            isSuppressed: () => suppressed,
            onTrayKilledAlert: () => alertsSent++);

        monitor.Tick();
        suppressed = true;
        launcher.NextOutcome = TrayLaunchOutcome.Launched;

        TrayLaunchOutcome outcome = monitor.Tick();

        Assert.Equal(TrayLaunchOutcome.NoActiveSession, outcome);
        Assert.Equal(1, launcher.CallCount);
        Assert.Equal(0, alertsSent);
    }

    [Fact]
    public void WatchdogCheckRunner_RestoresAutomaticAndStartsStoppedServiceWhenLocked()
    {
        DateTimeOffset now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        string tempFile = Path.Combine(Path.GetTempPath(), $"kidguard_wd_locked_{Guid.NewGuid():N}.json");
        try
        {
            var unlockState = new MaintenanceUnlockState(tempFile, () => now);
            var facade = new FakeServiceFacade
            {
                StartMode = ServiceStartModeKind.Disabled,
                RunState = ServiceRunStateKind.Stopped
            };

            int exitCode = WatchdogCheckRunner.Run(facade, unlockState);

            Assert.Equal(0, exitCode);
            Assert.True(facade.SetAutoCalled);
            Assert.True(facade.StartCalled);
            Assert.Equal(ServiceStartModeKind.Automatic, facade.StartMode);
            Assert.Equal(ServiceRunStateKind.Running, facade.RunState);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void WatchdogCheckRunner_DoesNothingDuringActiveMaintenanceUnlock()
    {
        DateTimeOffset now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
        string tempFile = Path.Combine(Path.GetTempPath(), $"kidguard_wd_maint_{Guid.NewGuid():N}.json");
        try
        {
            var unlockState = new MaintenanceUnlockState(tempFile, () => now);
            Assert.True(unlockState.TryBeginUnlock(TimeSpan.FromMinutes(15), MaintenanceUnlockState.ReasonParentMaintenance, out _));

            var facade = new FakeServiceFacade
            {
                StartMode = ServiceStartModeKind.Manual,
                RunState = ServiceRunStateKind.Stopped
            };

            int exitCode = WatchdogCheckRunner.Run(facade, unlockState);

            Assert.Equal(0, exitCode);
            Assert.False(facade.SetAutoCalled);
            Assert.False(facade.StartCalled);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
