using System.ComponentModel;
using System.Runtime.InteropServices;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Lawful Win32 DACL guard running under <c>NT AUTHORITY\SYSTEM</c> in <c>KidGuardService</c>.
/// Applies SDDL descriptors from <see cref="TamperProtectionPolicy"/> to the Windows Service object
/// and the current <c>KidGuard.Service.exe</c> process handle without any rootkit or DLL injection.
/// </summary>
public sealed class SystemDaclGuard : ISystemDaclGuard
{
    private const uint ScManagerAllAccess = 0xF003F;
    private const uint ServiceWriteDac = 0x00040000;
    private const uint ServiceReadControl = 0x00020000;
    private const uint DaclSecurityInformation = 0x00000004;
    private const uint SddlRevision1 = 1;

    private readonly string _serviceName;

    public SystemDaclGuard(string? serviceName = null)
    {
        _serviceName = string.IsNullOrWhiteSpace(serviceName)
            ? KidGuardConstants.ServiceName
            : serviceName;
    }

    public bool IsLocked { get; private set; }

    public bool LockAll(out string? error)
    {
        if (!OperatingSystem.IsWindows())
        {
            error = "Not running on Windows.";
            return false;
        }

        bool svcOk = ApplyServiceSddl(TamperProtectionPolicy.LockedServiceSddl, out string? svcErr);
        bool procOk = ApplyCurrentProcessSddl(TamperProtectionPolicy.LockedProcessSddl, out string? procErr);
        IsLocked = svcOk || procOk;
        error = CombineErrors(svcErr, procErr);
        return svcOk && procOk;
    }

    public bool UnlockAll(out string? error)
    {
        if (!OperatingSystem.IsWindows())
        {
            error = "Not running on Windows.";
            return false;
        }

        bool svcOk = ApplyServiceSddl(TamperProtectionPolicy.UnlockedServiceSddl, out string? svcErr);
        bool procOk = ApplyCurrentProcessSddl(TamperProtectionPolicy.UnlockedProcessSddl, out string? procErr);
        if (svcOk && procOk)
        {
            IsLocked = false;
        }
        error = CombineErrors(svcErr, procErr);
        return svcOk && procOk;
    }

    private bool ApplyServiceSddl(string sddl, out string? error)
    {
        error = null;
        IntPtr scManager = IntPtr.Zero;
        IntPtr service = IntPtr.Zero;
        IntPtr securityDescriptor = IntPtr.Zero;

        try
        {
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor(
                sddl,
                SddlRevision1,
                out securityDescriptor,
                out _))
            {
                error = $"ConvertStringSecurityDescriptorToSecurityDescriptor(Service) failed: {Marshal.GetLastWin32Error()}";
                return false;
            }

            scManager = OpenSCManager(null, null, ScManagerAllAccess);
            if (scManager == IntPtr.Zero)
            {
                error = $"OpenSCManager failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}";
                return false;
            }

            service = OpenService(scManager, _serviceName, ServiceWriteDac | ServiceReadControl);
            if (service == IntPtr.Zero)
            {
                error = $"OpenService('{_serviceName}') failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}";
                return false;
            }

            if (!SetServiceObjectSecurity(service, DaclSecurityInformation, securityDescriptor))
            {
                error = $"SetServiceObjectSecurity('{_serviceName}') failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}";
                return false;
            }

            return true;
        }
        finally
        {
            if (service != IntPtr.Zero)
            {
                CloseServiceHandle(service);
            }

            if (scManager != IntPtr.Zero)
            {
                CloseServiceHandle(scManager);
            }

            if (securityDescriptor != IntPtr.Zero)
            {
                LocalFree(securityDescriptor);
            }
        }
    }

    private static bool ApplyCurrentProcessSddl(string sddl, out string? error)
    {
        error = null;
        IntPtr securityDescriptor = IntPtr.Zero;

        try
        {
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor(
                sddl,
                SddlRevision1,
                out securityDescriptor,
                out _))
            {
                error = $"ConvertStringSecurityDescriptorToSecurityDescriptor(Process) failed: {Marshal.GetLastWin32Error()}";
                return false;
            }

            IntPtr processHandle = GetCurrentProcess();
            if (!SetKernelObjectSecurity(processHandle, DaclSecurityInformation, securityDescriptor))
            {
                error = $"SetKernelObjectSecurity(Process) failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}";
                return false;
            }

            return true;
        }
        finally
        {
            if (securityDescriptor != IntPtr.Zero)
            {
                LocalFree(securityDescriptor);
            }
        }
    }

    private static string? CombineErrors(string? err1, string? err2)
    {
        if (string.IsNullOrWhiteSpace(err1)) return err2;
        if (string.IsNullOrWhiteSpace(err2)) return err1;
        return $"{err1}; {err2}";
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(string? lpMachineName, string? lpDatabaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenService(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetServiceObjectSecurity(
        IntPtr hService,
        uint dwSecurityInformation,
        IntPtr lpSecurityDescriptor);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetKernelObjectSecurity(
        IntPtr handle,
        uint securityInformation,
        IntPtr securityDescriptor);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(
        string stringSecurityDescriptor,
        uint stringRevision,
        out IntPtr securityDescriptor,
        out uint securityDescriptorSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
