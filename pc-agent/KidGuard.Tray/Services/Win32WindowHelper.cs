using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KidGuard.Shared.Helpers;

namespace KidGuard.Tray.Services;

public sealed record ForegroundWindowInfo(string ProcessName, string WindowTitle, int ProcessId, IntPtr WindowHandle);

/// <summary>
/// Wraps Win32 APIs to inspect the active foreground window (skipping KidGuard's own windows),
/// check idle time, and close blocked browser tabs cleanly via Ctrl+W.
/// </summary>
internal static class Win32WindowHelper
{
    internal static readonly HashSet<string> BrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "firefox",
        "brave",
        "coccoc",
        "opera"
    };

    private static readonly HashSet<string> ProtectedSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer",
        "csrss",
        "winlogon",
        "dwm",
        "lsass",
        "services",
        "smss",
        "svchost",
        "system",
        "idle",
        "taskmgr",
        "applicationframehost",
        "shellexperiencehost",
        "startmenuexperiencehost",
        "searchhost",
        "kidguard.tray",
        "kidguard.service"
    };

    private const uint GwHwndNext = 2;
    private const uint InputKeyboard = 1;
    private const uint KeyEventFKeyUp = 0x0002;
    private const ushort VkControl = 0x11;
    private const ushort VkW = 0x57;

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;

        [FieldOffset(0)]
        public KEYBDINPUT ki;

        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hwndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    /// <summary>
    /// Gets the foreground application's process name (without .exe), window title, and handle.
    /// When KidGuard's own AlertWindow is focused, inspects the top-most visible non-minimized window beneath it.
    /// </summary>
    public static ForegroundWindowInfo GetActiveExternalWindowInfo()
    {
        IntPtr hWnd = GetForegroundWindow();
        if (hWnd == IntPtr.Zero)
        {
            return new ForegroundWindowInfo(string.Empty, string.Empty, 0, IntPtr.Zero);
        }

        int currentPid = Environment.ProcessId;
        _ = GetWindowThreadProcessId(hWnd, out uint pid);

        if ((int)pid == currentPid)
        {
            hWnd = FindNextExternalWindow(hWnd, currentPid);
            if (hWnd == IntPtr.Zero)
            {
                return new ForegroundWindowInfo(string.Empty, string.Empty, 0, IntPtr.Zero);
            }

            _ = GetWindowThreadProcessId(hWnd, out pid);
        }

        string title = ReadWindowTitle(hWnd);
        int resolvedPid = ResolveEffectiveProcessId(hWnd, (int)pid);
        string processName = ReadProcessName(resolvedPid);

        return new ForegroundWindowInfo(processName, title, resolvedPid, hWnd);
    }

    /// <summary>
    /// Returns true if <paramref name="processName"/> is one of the supported browser processes.
    /// </summary>
    public static bool IsBrowserProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        string normalized = processName.Trim();
        if (normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^4];
        }

        return BrowserProcesses.Contains(normalized);
    }

    /// <summary>
    /// Sends Ctrl+W to the active browser window only if it is still the foreground window and belongs to a valid browser process.
    /// </summary>
    public static bool CloseActiveBrowserTab(IntPtr expectedWindowHandle)
    {
        if (expectedWindowHandle == IntPtr.Zero)
        {
            return false;
        }

        IntPtr foregroundHwnd = GetForegroundWindow();
        if (foregroundHwnd != expectedWindowHandle)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(foregroundHwnd, out uint pid);
        int resolvedPid = ResolveEffectiveProcessId(foregroundHwnd, (int)pid);
        string processName = ReadProcessName(resolvedPid);
        if (!IsBrowserProcess(processName))
        {
            return false;
        }

        var inputs = new INPUT[]
        {
            CreateKeyInput(VkControl, keyUp: false),
            CreateKeyInput(VkW, keyUp: false),
            CreateKeyInput(VkW, keyUp: true),
            CreateKeyInput(VkControl, keyUp: true)
        };

        // Final verification right before SendInput to prevent sending Ctrl+W to an Alt-Tabbed window
        if (GetForegroundWindow() != expectedWindowHandle)
        {
            return false;
        }

        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        return sent == inputs.Length;
    }

    /// <summary>
    /// Attempts to gracefully close ONLY the specified application process, falling back to force kill if it does not exit promptly.
    /// Never terminates critical Windows system processes or KidGuard itself.
    /// </summary>
    public static void CloseAppProcessBestEffort(int processId, string? expectedProcessName)
    {
        string normalizedExpected = AppQuotaEvaluator.NormalizeProcessName(expectedProcessName);
        if (processId <= 0
            || processId == Environment.ProcessId
            || normalizedExpected.Length == 0
            || ProtectedSystemProcesses.Contains(normalizedExpected))
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                using Process process = Process.GetProcessById(processId);
                string actualNormalized = AppQuotaEvaluator.NormalizeProcessName(process.ProcessName);
                if (!string.Equals(actualNormalized, normalizedExpected, StringComparison.Ordinal)
                    || ProtectedSystemProcesses.Contains(actualNormalized))
                {
                    return;
                }

                try
                {
                    if (process.CloseMainWindow() && process.WaitForExit(1500))
                    {
                        return;
                    }
                }
                catch
                {
                    // Fall through to Kill if CloseMainWindow is unsupported or fails
                }

                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: false);
                }
            }
            catch
            {
                // Process may have already exited or denied access
            }
        });
    }

    /// <summary>
    /// Returns seconds elapsed since the last mouse or keyboard input on the desktop session.
    /// </summary>
    public static double GetIdleSeconds()
    {
        var lastInput = new LASTINPUTINFO
        {
            cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()
        };

        if (!GetLastInputInfo(ref lastInput))
        {
            return 0;
        }

        uint elapsedMs = unchecked((uint)Environment.TickCount - lastInput.dwTime);
        return elapsedMs / 1000.0;
    }

    private static INPUT CreateKeyInput(ushort virtualKey, bool keyUp)
    {
        return new INPUT
        {
            type = InputKeyboard,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = virtualKey,
                    wScan = 0,
                    dwFlags = keyUp ? KeyEventFKeyUp : 0,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        };
    }

    private static IntPtr FindNextExternalWindow(IntPtr startingHwnd, int selfPid)
    {
        IntPtr candidate = GetWindow(startingHwnd, GwHwndNext);
        int guard = 0;

        while (candidate != IntPtr.Zero && guard++ < 512)
        {
            if (IsWindowVisible(candidate) && !IsIconic(candidate) && GetWindowTextLength(candidate) > 0)
            {
                _ = GetWindowThreadProcessId(candidate, out uint candidatePid);
                if (candidatePid != 0 && (int)candidatePid != selfPid)
                {
                    return candidate;
                }
            }

            candidate = GetWindow(candidate, GwHwndNext);
        }

        return IntPtr.Zero;
    }

    private static int ResolveEffectiveProcessId(IntPtr hWnd, int hostPid)
    {
        if (hostPid <= 0)
        {
            return 0;
        }

        string hostName = ReadProcessName(hostPid);
        if (!string.Equals(hostName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            return hostPid;
        }

        int childPid = 0;
        EnumChildWindows(
            hWnd,
            (childHwnd, lParam) =>
            {
                _ = GetWindowThreadProcessId(childHwnd, out uint rawChildPid);
                if (rawChildPid != 0 && (int)rawChildPid != hostPid)
                {
                    childPid = (int)rawChildPid;
                    return false;
                }

                return true;
            },
            IntPtr.Zero);

        return childPid > 0 ? childPid : hostPid;
    }

    private static string ReadWindowTitle(IntPtr hWnd)
    {
        int length = GetWindowTextLength(hWnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        _ = GetWindowText(hWnd, buffer, buffer.Capacity);
        return buffer.ToString().Trim();
    }

    private static string ReadProcessName(int pid)
    {
        if (pid <= 0)
        {
            return string.Empty;
        }

        try
        {
            using Process process = Process.GetProcessById(pid);
            string name = process.ProcessName;
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? name[..^4]
                : name;
        }
        catch
        {
            return string.Empty;
        }
    }
}
