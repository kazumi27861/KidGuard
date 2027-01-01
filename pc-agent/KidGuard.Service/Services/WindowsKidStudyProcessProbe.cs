using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Runtime.InteropServices;
using KidGuard.Shared.Helpers;

namespace KidGuard.Service.Services;

/// <summary>
/// Abstraction for probing live KidStudy OS processes and authenticating Named Pipe callers (mockable in xUnit).
/// </summary>
public interface IKidStudyProcessProbe
{
    KidStudyProcessSnapshot Probe(KidStudyVerificationPolicy? policy = null);

    bool TryAuthenticatePipeClient(
        NamedPipeServerStream pipe,
        out int clientPid,
        out int clientSessionId,
        out string reasonCode);
}

/// <summary>
/// Lightweight Windows OS probe for verified KidStudy launcher/runtime processes (KG-AI-05, KG-AI-08, KG-AI-09).
/// Inspects only the exact TCP listener on <c>127.0.0.1:8756</c> and <c>KidStudy</c> launcher processes —
/// never scans all system processes at high frequency.
/// </summary>
public sealed class WindowsKidStudyProcessProbe : IKidStudyProcessProbe
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidListener = 3;
    private const uint ErrorInsufficientBuffer = 122;

    private readonly ILogger? _logger;
    private readonly KidStudyVerificationPolicy? _policy;

    public WindowsKidStudyProcessProbe(
        ILogger? logger = null,
        KidStudyVerificationPolicy? policy = null)
    {
        _logger = logger;
        _policy = policy;
    }

    public KidStudyProcessSnapshot Probe(KidStudyVerificationPolicy? policy = null)
    {
        KidStudyVerificationPolicy? effectivePolicy = policy ?? _policy;
        var verifiedPids = new List<int>();
        string? installDir = null;
        int activeSessionId = -1;
        bool hasVisibleWindow = false;
        bool hasSuspicious = false;

        int listenerPid = TryGetLoopbackListenerPid(KidStudyIdentityVerifier.KidStudyPort);
        var inspectedPids = new HashSet<int>();

        void InspectPid(int pid, bool isListeningOnPort)
        {
            if (pid <= 0 || !inspectedPids.Add(pid))
            {
                return;
            }

            try
            {
                using Process proc = Process.GetProcessById(pid);
                if (proc.HasExited)
                {
                    return;
                }

                string procName = proc.ProcessName;
                string exePath = TryGetMainModulePath(proc);
                bool hasLayout = KidStudyIdentityVerifier.VerifyInstallDirectoryLayout(exePath, out string? root);
                DateTime startUtc = TryGetStartTimeUtc(proc);

                var candidate = new KidStudyProcessCandidate(
                    ProcessId: proc.Id,
                    ParentProcessId: 0,
                    SessionId: proc.SessionId,
                    ProcessName: procName,
                    ExecutablePath: exePath,
                    StartTimeUtc: startUtc,
                    HasVerifiedRuntimeLayout: hasLayout,
                    IsListeningOnKidStudyPort: isListeningOnPort);

                if (KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(candidate, effectivePolicy))
                {
                    verifiedPids.Add(proc.Id);
                    installDir ??= root;
                    if (activeSessionId < 0)
                    {
                        activeSessionId = proc.SessionId;
                    }

                    if (proc.MainWindowHandle != IntPtr.Zero || isListeningOnPort)
                    {
                        hasVisibleWindow = true;
                    }
                }
                else if (string.Equals(
                    KidStudyIdentityVerifier.NormalizeProcessName(procName),
                    "kidstudy",
                    StringComparison.Ordinal))
                {
                    hasSuspicious = true;
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Process exited or access restricted while probing
            }
        }

        if (listenerPid > 0)
        {
            InspectPid(listenerPid, isListeningOnPort: true);
        }

        try
        {
            Process[] launchers = Process.GetProcessesByName("KidStudy");
            foreach (Process p in launchers)
            {
                using (p)
                {
                    InspectPid(p.Id, isListeningOnPort: p.Id == listenerPid);
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Could not enumerate KidStudy launcher processes.");
        }

        bool hasBackend = verifiedPids.Count > 0 && listenerPid > 0 && verifiedPids.Contains(listenerPid);
        return new KidStudyProcessSnapshot(
            HasVerifiedKidStudyBackend: hasBackend,
            HasActiveUserWindow: hasBackend && hasVisibleWindow,
            ActiveWindowsSessionId: activeSessionId,
            VerifiedProcessIds: verifiedPids,
            VerifiedInstallDirectory: installDir,
            HasUnverifiedSuspiciousProcess: hasSuspicious);
    }

    public bool TryAuthenticatePipeClient(
        NamedPipeServerStream pipe,
        out int clientPid,
        out int clientSessionId,
        out string reasonCode)
    {
        clientPid = 0;
        clientSessionId = -1;
        reasonCode = "CALLER_UNVERIFIED";

        try
        {
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out uint rawPid) || rawPid == 0)
            {
                reasonCode = "PIPE_PID_UNAVAILABLE";
                return false;
            }

            clientPid = unchecked((int)rawPid);
            using Process proc = Process.GetProcessById(clientPid);
            if (proc.HasExited)
            {
                reasonCode = "CALLER_EXITED";
                return false;
            }

            clientSessionId = proc.SessionId;
            string exePath = TryGetMainModulePath(proc);
            bool hasLayout = KidStudyIdentityVerifier.VerifyInstallDirectoryLayout(exePath, out _);
            int listenerPid = TryGetLoopbackListenerPid(KidStudyIdentityVerifier.KidStudyPort);

            var candidate = new KidStudyProcessCandidate(
                ProcessId: proc.Id,
                ParentProcessId: 0,
                SessionId: proc.SessionId,
                ProcessName: proc.ProcessName,
                ExecutablePath: exePath,
                StartTimeUtc: TryGetStartTimeUtc(proc),
                HasVerifiedRuntimeLayout: hasLayout,
                IsListeningOnKidStudyPort: proc.Id == listenerPid);

            if (!KidStudyIdentityVerifier.IsVerifiedKidStudyProcess(candidate, _policy))
            {
                reasonCode = "CALLER_PROCESS_REJECTED";
                return false;
            }

            reasonCode = "CALLER_VERIFIED";
            return true;
        }
        catch (Exception ex)
        {
            _logger?.LogDebug(ex, "Failed to authenticate StudyBridgePipeServer client PID.");
            reasonCode = "CALLER_AUTH_ERROR";
            return false;
        }
    }

    internal static int TryGetLoopbackListenerPid(int port)
    {
        if (port is <= 0 or > 65535)
        {
            return 0;
        }

        int bufferSize = 0;
        uint firstResult = GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, sort: false, AfInet, TcpTableOwnerPidListener, 0);
        if (firstResult != ErrorInsufficientBuffer || bufferSize <= 0)
        {
            return 0;
        }

        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
        try
        {
            uint result = GetExtendedTcpTable(buffer, ref bufferSize, sort: false, AfInet, TcpTableOwnerPidListener, 0);
            if (result != 0)
            {
                return 0;
            }

            int rowCount = Marshal.ReadInt32(buffer);
            IntPtr rowPtr = IntPtr.Add(buffer, sizeof(int));
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            uint loopbackIpv4 = BitConverter.ToUInt32(IPAddress.Loopback.GetAddressBytes(), 0);

            for (int i = 0; i < rowCount; i++)
            {
                MibTcpRowOwnerPid row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowPtr);
                rowPtr = IntPtr.Add(rowPtr, rowSize);

                int localPort = (int)(((row.LocalPort & 0xFF) << 8) | ((row.LocalPort >> 8) & 0xFF));
                if (localPort != port)
                {
                    continue;
                }

                // Only accept loopback 127.0.0.1 (or 0.0.0.0 if bound locally)
                if (row.LocalAddr == loopbackIpv4 || row.LocalAddr == 0)
                {
                    return unchecked((int)row.OwningPid);
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return 0;
    }

    private static string TryGetMainModulePath(Process proc)
    {
        try
        {
            return proc.MainModule?.FileName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static DateTime TryGetStartTimeUtc(Process proc)
    {
        try
        {
            return proc.StartTime.ToUniversalTime();
        }
        catch
        {
            return DateTime.UtcNow;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int pdwSize,
        bool sort,
        int ipVersion,
        int tblClass,
        uint reserved);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(
        IntPtr pipeHandle,
        out uint clientProcessId);
}
