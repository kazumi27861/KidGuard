using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Services;

/// <summary>
/// Persistent maintenance / OTA unlock state stored in <c>C:\ProgramData\KidGuard\maintenance_unlock.json</c>
/// with ACL restricted to <c>SYSTEM</c> and <c>Administrators</c>.
/// </summary>
public sealed class MaintenanceUnlockState
{
    public const string ReasonParentMaintenance = "parent_maintenance";
    public const string ReasonOtaUpdate = "ota_update";

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath;
    private readonly Func<DateTimeOffset> _utcNow;

    public sealed class MaintenanceUnlockRecord
    {
        public DateTimeOffset UnlockedUntilUtc { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    public MaintenanceUnlockState(string? filePath = null, Func<DateTimeOffset>? utcNow = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath)
            ? Path.Combine(KidGuardConstants.DataDirectory, "maintenance_unlock.json")
            : filePath;
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    public string FilePath => _filePath;

    public bool TryBeginUnlock(TimeSpan duration, string reason, out DateTimeOffset unlockedUntilUtc)
    {
        TimeSpan safeDuration = duration <= TimeSpan.Zero ? TimeSpan.FromMinutes(1) : duration;
        unlockedUntilUtc = _utcNow().Add(safeDuration);

        try
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var record = new MaintenanceUnlockRecord
            {
                UnlockedUntilUtc = unlockedUntilUtc,
                Reason = string.IsNullOrWhiteSpace(reason) ? ReasonParentMaintenance : reason.Trim()
            };

            string json = JsonSerializer.Serialize(record, JsonOptions);
            File.WriteAllText(_filePath, json, Utf8NoBom);
            TryApplyRestrictedFileAcl(_filePath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool TryReadRecord(out MaintenanceUnlockRecord? record)
    {
        record = null;
        try
        {
            if (!File.Exists(_filePath))
            {
                return false;
            }

            string json = File.ReadAllText(_filePath, Utf8NoBom);
            record = JsonSerializer.Deserialize<MaintenanceUnlockRecord>(json, JsonOptions);
            return record is not null;
        }
        catch
        {
            return false;
        }
    }

    public bool IsCurrentlyUnlocked(out DateTimeOffset? unlockedUntilUtc, out string? reason)
    {
        unlockedUntilUtc = null;
        reason = null;

        if (!TryReadRecord(out MaintenanceUnlockRecord? record) || record is null)
        {
            return false;
        }

        if (record.UnlockedUntilUtc <= _utcNow())
        {
            Clear();
            return false;
        }

        unlockedUntilUtc = record.UnlockedUntilUtc;
        reason = record.Reason;
        return true;
    }

    public bool Clear()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Delete(_filePath);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public void ClearIfOtaReason()
    {
        if (TryReadRecord(out MaintenanceUnlockRecord? record)
            && record is not null
            && string.Equals(record.Reason, ReasonOtaUpdate, StringComparison.OrdinalIgnoreCase))
        {
            Clear();
        }
    }

    private static void TryApplyRestrictedFileAcl(string filePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            if (!identity.IsSystem && !principal.IsInRole(WindowsBuiltInRole.Administrator))
            {
                return;
            }

            var fileInfo = new FileInfo(filePath);
            FileSecurity security = fileInfo.GetAccessControl();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

            var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                security.RemoveAccessRule(rule);
            }

            security.AddAccessRule(new FileSystemAccessRule(systemSid, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(adminSid, FileSystemRights.FullControl, AccessControlType.Allow));
            fileInfo.SetAccessControl(security);
        }
        catch
        {
            // Non-fatal in non-elevated unit test contexts
        }
    }
}

/// <summary>
/// Coordinates <see cref="ISystemDaclGuard"/>, <see cref="MaintenanceUnlockState"/>, and OTA safe shutdown
/// so maintenance windows and OTA updates never get deadlocked by Service/Process DACL locks.
/// </summary>
public sealed class TamperProtectionCoordinator
{
    private readonly ISystemDaclGuard _daclGuard;
    private readonly MaintenanceUnlockState _unlockState;
    private readonly Action? _markHealthyStop;
    private readonly Action<bool>? _setWatchdogPaused;

    public TamperProtectionCoordinator(
        ISystemDaclGuard daclGuard,
        MaintenanceUnlockState unlockState,
        Action? markHealthyStop = null,
        Action<bool>? setWatchdogPaused = null)
    {
        _daclGuard = daclGuard ?? throw new ArgumentNullException(nameof(daclGuard));
        _unlockState = unlockState ?? throw new ArgumentNullException(nameof(unlockState));
        _markHealthyStop = markHealthyStop;
        _setWatchdogPaused = setWatchdogPaused;
    }

    public bool IsMaintenanceUnlocked => _unlockState.IsCurrentlyUnlocked(out _, out _);

    public void InitializeOnStartup()
    {
        _unlockState.ClearIfOtaReason();
        if (_unlockState.IsCurrentlyUnlocked(out _, out _))
        {
            _setWatchdogPaused?.Invoke(true);
            _ = _daclGuard.UnlockAll(out _);
            return;
        }

        _setWatchdogPaused?.Invoke(false);
        _ = _daclGuard.LockAll(out _);
    }

    public bool ActivateMaintenanceUnlock(TimeSpan duration, string reason = MaintenanceUnlockState.ReasonParentMaintenance)
    {
        bool ok = _unlockState.TryBeginUnlock(duration, reason, out _);
        _setWatchdogPaused?.Invoke(true);
        _ = _daclGuard.UnlockAll(out _);
        return ok;
    }

    public void ClearAndRelock()
    {
        _unlockState.Clear();
        _setWatchdogPaused?.Invoke(false);
        _ = _daclGuard.LockAll(out _);
    }

    public void EnforceLockIfExpired()
    {
        if (_unlockState.IsCurrentlyUnlocked(out _, out _))
        {
            _setWatchdogPaused?.Invoke(true);
            if (_daclGuard.IsLocked)
            {
                _ = _daclGuard.UnlockAll(out _);
            }
            return;
        }

        _setWatchdogPaused?.Invoke(false);
        if (!_daclGuard.IsLocked)
        {
            _ = _daclGuard.LockAll(out _);
        }
    }

    public bool PrepareAndLaunchOtaUpdate(Func<bool> launchInstaller)
    {
        ArgumentNullException.ThrowIfNull(launchInstaller);

        ActivateMaintenanceUnlock(TimeSpan.FromMinutes(5), MaintenanceUnlockState.ReasonOtaUpdate);
        _markHealthyStop?.Invoke();
        return launchInstaller();
    }
}
