using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using KidGuard.Shared.Constants;

namespace KidGuard.Service.Services;

/// <summary>
/// Represents a Windows Terminal Services session returned by <c>WTSEnumerateSessions</c>.
/// </summary>
public readonly record struct WindowsSessionInfo(
    int SessionId,
    string WinStationName,
    WtsConnectState State);

/// <summary>
/// Mirrors Win32 <c>WTS_CONNECTSTATE_CLASS</c>.
/// </summary>
public enum WtsConnectState
{
    WTSActive = 0,
    WTSConnected = 1,
    WTSConnectQuery = 2,
    WTSShadow = 3,
    WTSDisconnected = 4,
    WTSIdle = 5,
    WTSListen = 6,
    WTSReset = 7,
    WTSDown = 8,
    WTSInit = 9
}

/// <summary>
/// Outcome of attempting to ensure <c>KidGuard.Tray.exe</c> is running in active interactive user sessions.
/// </summary>
public enum TrayLaunchOutcome
{
    NoActiveSession,
    AlreadyRunning,
    Launched,
    NoUserToken,
    Failed
}

/// <summary>
/// Abstraction over Win32 session enumeration, process inspection, and <c>CreateProcessAsUser</c>
/// so <see cref="UserSessionTrayLauncher"/> can be unit-tested without touching the host OS.
/// </summary>
public interface IUserSessionInterop
{
    IReadOnlyList<WindowsSessionInfo> EnumerateSessions();
    bool IsProcessRunningInSession(string processName, int sessionId);
    TrayLaunchOutcome LaunchProcessInSession(int sessionId, string exePath, string arguments, string workingDirectory, out int win32Error);
}

/// <summary>
/// Service-side launcher that starts <c>KidGuard.Tray.exe</c> inside active interactive user sessions
/// across the Session 0 boundary without registering any Startup Apps / Registry Run entries.
/// </summary>
public interface IUserSessionLauncher
{
    TrayLaunchOutcome EnsureTrayRunningInActiveSessions(string? trayExePath = null);
}

/// <summary>
/// Launches <c>KidGuard.Tray.exe</c> from <c>KidGuardService</c> (Session 0, <c>SYSTEM</c>) into active
/// desktop sessions (<c>WTSActive</c>, <c>SessionId &gt; 0</c>) using <c>WTSQueryUserToken</c> +
/// <c>DuplicateTokenEx</c> + <c>CreateEnvironmentBlock</c> + <c>CreateProcessAsUser</c>.
/// </summary>
public sealed class UserSessionTrayLauncher : IUserSessionLauncher
{
    private readonly IUserSessionInterop _interop;
    private readonly string _defaultTrayExePath;
    private readonly Action<string>? _logInfo;
    private readonly Action<string>? _logDebug;

    public UserSessionTrayLauncher(
        IUserSessionInterop? interop = null,
        string? defaultTrayExePath = null,
        Action<string>? logInfo = null,
        Action<string>? logDebug = null)
    {
        _interop = interop ?? new Win32UserSessionInterop();
        _defaultTrayExePath = string.IsNullOrWhiteSpace(defaultTrayExePath)
            ? Path.Combine(AppContext.BaseDirectory, $"{KidGuardConstants.TrayProcessName}.exe")
            : defaultTrayExePath;
        _logInfo = logInfo;
        _logDebug = logDebug;
    }

    /// <summary>
    /// Filters out Session 0 and non-active sessions, returning only interactive <c>WTSActive</c> sessions.
    /// </summary>
    public static IReadOnlyList<int> SelectActiveInteractiveSessionIds(IEnumerable<WindowsSessionInfo> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        var activeIds = new List<int>();
        foreach (WindowsSessionInfo session in sessions)
        {
            if (session.SessionId <= 0)
            {
                continue;
            }

            if (session.State != WtsConnectState.WTSActive)
            {
                continue;
            }

            if (!activeIds.Contains(session.SessionId))
            {
                activeIds.Add(session.SessionId);
            }
        }

        return activeIds;
    }

    public TrayLaunchOutcome EnsureTrayRunningInActiveSessions(string? trayExePath = null)
    {
        string resolvedPath = string.IsNullOrWhiteSpace(trayExePath) ? _defaultTrayExePath : trayExePath;
        if (!File.Exists(resolvedPath) && _interop is Win32UserSessionInterop)
        {
            _logDebug?.Invoke($"KidGuard.Tray.exe not found at '{resolvedPath}'.");
            return TrayLaunchOutcome.Failed;
        }

        IReadOnlyList<WindowsSessionInfo> sessions;
        try
        {
            sessions = _interop.EnumerateSessions();
        }
        catch (Exception ex)
        {
            _logDebug?.Invoke($"WTSEnumerateSessions failed: {ex.Message}");
            return TrayLaunchOutcome.Failed;
        }

        IReadOnlyList<int> activeSessionIds = SelectActiveInteractiveSessionIds(sessions);
        if (activeSessionIds.Count == 0)
        {
            return TrayLaunchOutcome.NoActiveSession;
        }

        string workingDir = Path.GetDirectoryName(resolvedPath) ?? AppContext.BaseDirectory;
        var overallOutcome = TrayLaunchOutcome.AlreadyRunning;

        foreach (int sessionId in activeSessionIds)
        {
            if (_interop.IsProcessRunningInSession(KidGuardConstants.TrayProcessName, sessionId))
            {
                continue;
            }

            TrayLaunchOutcome outcome = _interop.LaunchProcessInSession(
                sessionId,
                resolvedPath,
                "--autostart",
                workingDir,
                out int win32Error);

            if (outcome == TrayLaunchOutcome.Launched)
            {
                overallOutcome = TrayLaunchOutcome.Launched;
                _logInfo?.Invoke($"Launched KidGuard.Tray.exe in active session {sessionId} via CreateProcessAsUser.");
            }
            else if (outcome == TrayLaunchOutcome.NoUserToken)
            {
                // Login/lock screen without user token yet — silently ignore.
                if (overallOutcome == TrayLaunchOutcome.AlreadyRunning)
                {
                    overallOutcome = TrayLaunchOutcome.NoUserToken;
                }
            }
            else if (outcome == TrayLaunchOutcome.Failed)
            {
                overallOutcome = TrayLaunchOutcome.Failed;
                _logDebug?.Invoke($"Failed to launch KidGuard.Tray.exe in session {sessionId} (Win32 error {win32Error}).");
            }
        }

        return overallOutcome;
    }
}

/// <summary>
/// Production Win32 P/Invoke implementation using <c>wtsapi32.dll</c>, <c>advapi32.dll</c>, and <c>userenv.dll</c>.
/// </summary>
public sealed class Win32UserSessionInterop : IUserSessionInterop
{
    private const int ErrorNoToken = 1008;
    private const int WtsCurrentServerHandle = 0;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const uint CreateNoWindow = 0x08000000;
    private const int SecurityImpersonation = 2;
    private const int TokenPrimary = 1;
    private const uint MaximumAllowed = 0x02000000;

    public IReadOnlyList<WindowsSessionInfo> EnumerateSessions()
    {
        var results = new List<WindowsSessionInfo>();
        IntPtr pSessionInfo = IntPtr.Zero;
        int count = 0;

        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, ref pSessionInfo, ref count))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            int structSize = Marshal.SizeOf<WTS_SESSION_INFO>();
            for (int i = 0; i < count; i++)
            {
                IntPtr current = IntPtr.Add(pSessionInfo, i * structSize);
                WTS_SESSION_INFO raw = Marshal.PtrToStructure<WTS_SESSION_INFO>(current);
                string station = raw.pWinStationName != IntPtr.Zero
                    ? Marshal.PtrToStringAuto(raw.pWinStationName) ?? string.Empty
                    : string.Empty;
                results.Add(new WindowsSessionInfo(raw.SessionID, station, raw.State));
            }
        }
        finally
        {
            if (pSessionInfo != IntPtr.Zero)
            {
                WTSFreeMemory(pSessionInfo);
            }
        }

        return results;
    }

    public bool IsProcessRunningInSession(string processName, int sessionId)
    {
        Process[] processes = Process.GetProcessesByName(processName);
        try
        {
            foreach (Process proc in processes)
            {
                try
                {
                    if (!proc.HasExited && proc.SessionId == sessionId)
                    {
                        return true;
                    }
                }
                catch
                {
                    // Ignore inaccessible or exiting process races
                }
            }

            return false;
        }
        finally
        {
            foreach (Process proc in processes)
            {
                proc.Dispose();
            }
        }
    }

    public TrayLaunchOutcome LaunchProcessInSession(
        int sessionId,
        string exePath,
        string arguments,
        string workingDirectory,
        out int win32Error)
    {
        win32Error = 0;
        IntPtr hUserToken = IntPtr.Zero;
        IntPtr hPrimaryToken = IntPtr.Zero;
        IntPtr lpEnvironment = IntPtr.Zero;
        var processInfo = new PROCESS_INFORMATION();

        try
        {
            if (!WTSQueryUserToken(sessionId, out hUserToken))
            {
                win32Error = Marshal.GetLastWin32Error();
                return win32Error == ErrorNoToken
                    ? TrayLaunchOutcome.NoUserToken
                    : TrayLaunchOutcome.Failed;
            }

            if (!DuplicateTokenEx(
                hUserToken,
                MaximumAllowed,
                IntPtr.Zero,
                SecurityImpersonation,
                TokenPrimary,
                out hPrimaryToken))
            {
                win32Error = Marshal.GetLastWin32Error();
                return TrayLaunchOutcome.Failed;
            }

            if (!CreateEnvironmentBlock(out lpEnvironment, hPrimaryToken, false))
            {
                win32Error = Marshal.GetLastWin32Error();
                return TrayLaunchOutcome.Failed;
            }

            var startupInfo = new STARTUPINFO
            {
                cb = Marshal.SizeOf<STARTUPINFO>(),
                lpDesktop = @"winsta0\default"
            };

            string commandLine = string.IsNullOrWhiteSpace(arguments)
                ? $"\"{exePath}\""
                : $"\"{exePath}\" {arguments}";

            bool created = CreateProcessAsUser(
                hPrimaryToken,
                exePath,
                commandLine,
                IntPtr.Zero,
                IntPtr.Zero,
                false,
                CreateUnicodeEnvironment | CreateNoWindow,
                lpEnvironment,
                workingDirectory,
                ref startupInfo,
                out processInfo);

            if (!created)
            {
                win32Error = Marshal.GetLastWin32Error();
                return TrayLaunchOutcome.Failed;
            }

            return TrayLaunchOutcome.Launched;
        }
        finally
        {
            if (processInfo.hThread != IntPtr.Zero)
            {
                CloseHandle(processInfo.hThread);
            }

            if (processInfo.hProcess != IntPtr.Zero)
            {
                CloseHandle(processInfo.hProcess);
            }

            if (lpEnvironment != IntPtr.Zero)
            {
                DestroyEnvironmentBlock(lpEnvironment);
            }

            if (hPrimaryToken != IntPtr.Zero)
            {
                CloseHandle(hPrimaryToken);
            }

            if (hUserToken != IntPtr.Zero)
            {
                CloseHandle(hUserToken);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WTS_SESSION_INFO
    {
        public int SessionID;
        public IntPtr pWinStationName;
        public WtsConnectState State;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public int dwProcessId;
        public int dwThreadId;
    }

    [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool WTSEnumerateSessions(
        IntPtr hServer,
        int reserved,
        int version,
        ref IntPtr ppSessionInfo,
        ref int pCount);

    [DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr pMemory);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    private static extern bool WTSQueryUserToken(int sessionId, out IntPtr phToken);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(
        IntPtr hExistingToken,
        uint dwDesiredAccess,
        IntPtr lpTokenAttributes,
        int impersonationLevel,
        int tokenType,
        out IntPtr phNewToken);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool CreateEnvironmentBlock(
        out IntPtr lpEnvironment,
        IntPtr hToken,
        bool bInherit);

    [DllImport("userenv.dll", SetLastError = true)]
    private static extern bool DestroyEnvironmentBlock(IntPtr lpEnvironment);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(
        IntPtr hToken,
        string? lpApplicationName,
        string? lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref STARTUPINFO lpStartupInfo,
        out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}
