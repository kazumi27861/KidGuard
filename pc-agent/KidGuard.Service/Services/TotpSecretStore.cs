using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using KidGuard.Shared.Constants;

namespace KidGuard.Service.Services;

/// <summary>
/// DPAPI (<see cref="DataProtectionScope.CurrentUser"/> under <c>NT AUTHORITY\SYSTEM</c>) encrypted store
/// for the parent TOTP Base32 secret persisted at <see cref="KidGuardConstants.TotpSecretPath"/>
/// with NTFS ACL locked exclusively to SYSTEM. Secrets are never logged.
/// </summary>
public sealed class TotpSecretStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _secretPath;
    private readonly Func<byte[], DataProtectionScope, byte[]> _protect;
    private readonly Func<byte[], DataProtectionScope, byte[]> _unprotect;
    private readonly Action<string> _applyAcl;
    private readonly object _fileLock = new();

    public TotpSecretStore(
        string? secretPath = null,
        Func<byte[], DataProtectionScope, byte[]>? protect = null,
        Func<byte[], DataProtectionScope, byte[]>? unprotect = null,
        Action<string>? applyAcl = null)
    {
        _secretPath = string.IsNullOrWhiteSpace(secretPath)
            ? KidGuardConstants.TotpSecretPath
            : secretPath;
        _protect = protect ?? DefaultProtect;
        _unprotect = unprotect ?? DefaultUnprotect;
        _applyAcl = applyAcl ?? TryApplyLockedFileAcl;
    }

    public string SecretPath => _secretPath;

    public bool Exists => File.Exists(_secretPath);

    /// <summary>
    /// Encrypts and atomically persists <paramref name="base32Secret"/> using Windows DPAPI (LocalMachine)
    /// and restricts NTFS file permissions to SYSTEM and Administrators.
    /// </summary>
    public void SaveSecret(string base32Secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base32Secret);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("TotpSecretStore requires Windows DPAPI (ProtectedData).");
        }

        string normalized = base32Secret.Trim();
        byte[] plainBytes = Utf8NoBom.GetBytes(normalized);
        byte[] encryptedBytes;
        try
        {
            encryptedBytes = _protect(plainBytes, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }

        lock (_fileLock)
        {
            WriteAtomicAndLock(encryptedBytes);
        }
    }

    /// <summary>
    /// Decrypts and returns the persisted Base32 TOTP secret, transparently migrating legacy
    /// <see cref="DataProtectionScope.LocalMachine"/> files (from &lt;= v3.2.0) to CurrentUser + SYSTEM-only ACL.
    /// </summary>
    public string? LoadSecret()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        lock (_fileLock)
        {
            if (!File.Exists(_secretPath))
            {
                return null;
            }

            try
            {
                byte[] encryptedBytes = File.ReadAllBytes(_secretPath);
                if (encryptedBytes.Length == 0)
                {
                    return null;
                }

                byte[] plainBytes;
                bool migratedFromLegacy = false;
                try
                {
                    plainBytes = _unprotect(encryptedBytes, DataProtectionScope.CurrentUser);
                }
                catch (CryptographicException)
                {
                    plainBytes = _unprotect(encryptedBytes, DataProtectionScope.LocalMachine);
                    migratedFromLegacy = true;
                }

                try
                {
                    string secret = Utf8NoBom.GetString(plainBytes).Trim();
                    if (string.IsNullOrWhiteSpace(secret))
                    {
                        return null;
                    }

                    if (migratedFromLegacy)
                    {
                        try
                        {
                            byte[] reencrypted = _protect(plainBytes, DataProtectionScope.CurrentUser);
                            WriteAtomicAndLock(reencrypted);
                        }
                        catch
                        {
                            // Best-effort migration; still return decrypted secret
                        }
                    }

                    return secret;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plainBytes);
                }
            }
            catch (CryptographicException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Deletes the persisted DPAPI secret file if present.
    /// </summary>
    public void Clear()
    {
        lock (_fileLock)
        {
            TryDeleteSilent(_secretPath);
        }
    }

    private void WriteAtomicAndLock(byte[] encryptedBytes)
    {
        string? directory = Path.GetDirectoryName(_secretPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = $"{_secretPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(tempPath, encryptedBytes);
            try
            {
                File.Move(tempPath, _secretPath, overwrite: true);
            }
            catch (IOException)
            {
                if (File.Exists(_secretPath))
                {
                    File.Replace(tempPath, _secretPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    throw;
                }
            }

            _applyAcl(_secretPath);
        }
        finally
        {
            TryDeleteSilent(tempPath);
        }
    }

    private static byte[] DefaultProtect(byte[] plainBytes, DataProtectionScope scope) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Protect(plainBytes, optionalEntropy: null, scope)
            : throw new PlatformNotSupportedException("TotpSecretStore requires Windows DPAPI (ProtectedData).");

    private static byte[] DefaultUnprotect(byte[] encryptedBytes, DataProtectionScope scope) =>
        OperatingSystem.IsWindows()
            ? ProtectedData.Unprotect(encryptedBytes, optionalEntropy: null, scope)
            : throw new PlatformNotSupportedException("TotpSecretStore requires Windows DPAPI (ProtectedData).");

    /// <summary>
    /// Best-effort NTFS ACL hardening restricting file access exclusively to LocalSystem.
    /// Only applied when running as LocalSystem so dev/test runs never lock themselves out.
    /// </summary>
    internal static void TryApplyLockedFileAcl(string filePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return;
        }

        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            bool isSystem = identity.User?.IsWellKnown(WellKnownSidType.LocalSystemSid) == true;
            if (!isSystem)
            {
                return;
            }

            var fileInfo = new FileInfo(filePath);
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                FileSystemRights.FullControl,
                AccessControlType.Allow));
            fileInfo.SetAccessControl(security);
        }
        catch
        {
            // Best-effort ACL hardening (e.g. non-NTFS volumes or restricted environments)
        }
    }

    private static void TryDeleteSilent(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup
        }
    }
}
