namespace KidGuard.Shared.Services;

/// <summary>
/// Defines lawful Windows SDDL security descriptors for protecting <c>KidGuardService</c>
/// and the <c>KidGuard.Service.exe</c> process while keeping safe Administrator unlock paths
/// for parent maintenance and SHA256-verified OTA updates.
/// </summary>
public static class TamperProtectionPolicy
{
    public const string SystemFullControlAce = "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;SY)";
    public const string AdminLockedServiceAce = "(A;;CCLCSWRPLOCRRC;;;BA)";
    public const string AdminUnlockedServiceAce = "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)";
    public const string UsersQueryServiceAce = "(A;;CCLCSWLOCRRC;;;BU)";
    public const string InteractiveQueryServiceAce = "(A;;CCLCSWLOCRRC;;;IU)";

    /// <summary>
    /// Locked Service DACL:
    /// - <c>SY</c> (SYSTEM): Full Control
    /// - <c>BA</c> (Administrators): Read/Query only (no Stop <c>WP</c>, Pause <c>RP</c>, ChangeConfig <c>DC</c>, WriteDac <c>WD</c>, WriteOwner <c>WO</c>, Delete <c>SD</c>)
    /// - <c>BU</c>/<c>IU</c>: Basic query status
    /// </summary>
    public static readonly string LockedServiceSddl =
        $"D:{SystemFullControlAce}{AdminLockedServiceAce}{UsersQueryServiceAce}{InteractiveQueryServiceAce}";

    /// <summary>
    /// Unlocked Service DACL: restores full control for <c>BA</c> (Administrators) and <c>SY</c> (SYSTEM)
    /// so parent maintenance or uninstall can stop and remove the service cleanly.
    /// </summary>
    public static readonly string UnlockedServiceSddl =
        $"D:{SystemFullControlAce}{AdminUnlockedServiceAce}{UsersQueryServiceAce}{InteractiveQueryServiceAce}";

    /// <summary>
    /// Locked Process DACL:
    /// - <c>SY</c>: Generic All (<c>GA</c>)
    /// - <c>BA</c>/<c>BU</c>: <c>SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION</c> (<c>0x00101000</c>),
    ///   revoking <c>PROCESS_TERMINATE</c>, <c>PROCESS_VM_WRITE</c>, <c>WRITE_DAC</c>, and <c>WRITE_OWNER</c>.
    /// </summary>
    public const string LockedProcessSddl = "D:(A;;GA;;;SY)(A;;0x00101000;;;BA)(A;;0x00101000;;;BU)";

    /// <summary>
    /// Unlocked Process DACL: restores Generic All (<c>GA</c>) for <c>SY</c> and <c>BA</c>.
    /// </summary>
    public const string UnlockedProcessSddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)";

    public static string GetServiceSddl(bool locked) => locked ? LockedServiceSddl : UnlockedServiceSddl;

    public static string GetProcessSddl(bool locked) => locked ? LockedProcessSddl : UnlockedProcessSddl;
}

/// <summary>
/// Abstraction over Service + Process DACL locking so unit tests never mutate the dev OS.
/// </summary>
public interface ISystemDaclGuard
{
    bool IsLocked { get; }
    bool LockAll(out string? error);
    bool UnlockAll(out string? error);
}
