using KidGuard.Service.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class UserSessionTrayLauncherTests
{
    private sealed class FakeUserSessionInterop : IUserSessionInterop
    {
        public List<WindowsSessionInfo> Sessions { get; } = [];
        public HashSet<(string Name, int SessionId)> RunningProcesses { get; } = [];
        public List<(int SessionId, string ExePath, string Args, string WorkingDir)> LaunchCalls { get; } = [];
        public TrayLaunchOutcome NextLaunchOutcome { get; set; } = TrayLaunchOutcome.Launched;
        public int NextWin32Error { get; set; }

        public IReadOnlyList<WindowsSessionInfo> EnumerateSessions() => Sessions;

        public bool IsProcessRunningInSession(string processName, int sessionId)
            => RunningProcesses.Contains((processName, sessionId));

        public TrayLaunchOutcome LaunchProcessInSession(
            int sessionId,
            string exePath,
            string arguments,
            string workingDirectory,
            out int win32Error)
        {
            LaunchCalls.Add((sessionId, exePath, arguments, workingDirectory));
            win32Error = NextWin32Error;
            return NextLaunchOutcome;
        }
    }

    [Fact]
    public void SelectActiveInteractiveSessionIds_FiltersOutSession0AndNonActiveSessions()
    {
        var sessions = new[]
        {
            new WindowsSessionInfo(0, "Services", WtsConnectState.WTSDisconnected),
            new WindowsSessionInfo(0, "Services", WtsConnectState.WTSActive),
            new WindowsSessionInfo(1, "Console", WtsConnectState.WTSDisconnected),
            new WindowsSessionInfo(2, "Console", WtsConnectState.WTSActive),
            new WindowsSessionInfo(3, "RDP-Tcp#0", WtsConnectState.WTSIdle),
            new WindowsSessionInfo(4, "RDP-Tcp#1", WtsConnectState.WTSActive),
            new WindowsSessionInfo(2, "Console", WtsConnectState.WTSActive)
        };

        IReadOnlyList<int> selected = UserSessionTrayLauncher.SelectActiveInteractiveSessionIds(sessions);

        Assert.Equal([2, 4], selected);
    }

    [Fact]
    public void EnsureTrayRunningInActiveSessions_SkipsSessionWhenTrayAlreadyRunning()
    {
        var fake = new FakeUserSessionInterop();
        fake.Sessions.Add(new WindowsSessionInfo(0, "Services", WtsConnectState.WTSDisconnected));
        fake.Sessions.Add(new WindowsSessionInfo(1, "Console", WtsConnectState.WTSActive));
        fake.RunningProcesses.Add(("KidGuard.Tray", 1));

        var launcher = new UserSessionTrayLauncher(fake, @"C:\Program Files\KidGuard\KidGuard.Tray.exe");
        TrayLaunchOutcome outcome = launcher.EnsureTrayRunningInActiveSessions();

        Assert.Equal(TrayLaunchOutcome.AlreadyRunning, outcome);
        Assert.Empty(fake.LaunchCalls);
    }

    [Fact]
    public void EnsureTrayRunningInActiveSessions_LaunchesTrayIntoActiveSessionWithoutDuplicate()
    {
        var fake = new FakeUserSessionInterop();
        fake.Sessions.Add(new WindowsSessionInfo(0, "Services", WtsConnectState.WTSDisconnected));
        fake.Sessions.Add(new WindowsSessionInfo(1, "Console", WtsConnectState.WTSActive));

        var launcher = new UserSessionTrayLauncher(fake, @"C:\Program Files\KidGuard\KidGuard.Tray.exe");
        TrayLaunchOutcome outcome = launcher.EnsureTrayRunningInActiveSessions();

        Assert.Equal(TrayLaunchOutcome.Launched, outcome);
        var call = Assert.Single(fake.LaunchCalls);
        Assert.Equal(1, call.SessionId);
        Assert.Equal(@"C:\Program Files\KidGuard\KidGuard.Tray.exe", call.ExePath);
        Assert.Equal("--autostart", call.Args);
        Assert.Equal(@"C:\Program Files\KidGuard", call.WorkingDir);
    }

    [Fact]
    public void EnsureTrayRunningInActiveSessions_HandlesLoginScreenNoActiveSessionSafely()
    {
        var fake = new FakeUserSessionInterop();
        fake.Sessions.Add(new WindowsSessionInfo(0, "Services", WtsConnectState.WTSDisconnected));
        fake.Sessions.Add(new WindowsSessionInfo(1, "Console", WtsConnectState.WTSConnected));

        var warnings = new List<string>();
        var launcher = new UserSessionTrayLauncher(
            fake,
            @"C:\Program Files\KidGuard\KidGuard.Tray.exe",
            logDebug: warnings.Add);

        TrayLaunchOutcome outcome = launcher.EnsureTrayRunningInActiveSessions();

        Assert.Equal(TrayLaunchOutcome.NoActiveSession, outcome);
        Assert.Empty(fake.LaunchCalls);
        Assert.Empty(warnings);
    }

    [Fact]
    public void EnsureTrayRunningInActiveSessions_HandlesErrorNoTokenGracefullyWithoutWarning()
    {
        var fake = new FakeUserSessionInterop
        {
            NextLaunchOutcome = TrayLaunchOutcome.NoUserToken,
            NextWin32Error = 1008
        };
        fake.Sessions.Add(new WindowsSessionInfo(1, "Console", WtsConnectState.WTSActive));

        var warnings = new List<string>();
        var launcher = new UserSessionTrayLauncher(
            fake,
            @"C:\Program Files\KidGuard\KidGuard.Tray.exe",
            logDebug: warnings.Add);

        TrayLaunchOutcome outcome = launcher.EnsureTrayRunningInActiveSessions();

        Assert.Equal(TrayLaunchOutcome.NoUserToken, outcome);
        Assert.Empty(warnings);
    }
}
