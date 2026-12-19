using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using KidGuard.Shared.Constants;

namespace KidGuard.Service.Services;

/// <summary>
/// DPAPI (<see cref="DataProtectionScope.LocalMachine"/>) encrypted store for the parent TOTP Base32 secret
/// persisted at <see cref="KidGuardConstants.TotpSecretPath"/> with NTFS ACL locked to SYSTEM and Administrators.
/// Secrets are never logged.
/// </summary>
public sealed class TotpSecretStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly string _secretPath;
    private readonly object _fileLock = new();

    public TotpSecretStore(string? secretPath = null)
    {
        _secretPath = string.IsNullOrWhiteSpace(secretPath)
            ? KidGuardConstants.TotpSecretPath
            : secretPath;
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
            encryptedBytes = ProtectedData.Protect(plainBytes, optionalEntropy: null, DataProtectionScope.LocalMachine);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }

        lock (_fileLock)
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

                TryApplyLockedFileAcl(_secretPath);
            }
            finally
            {
                TryDeleteSilent(tempPath);
            }
        }
    }

    /// <summary>
    /// Decrypts and returns the persisted Base32 TOTP secret, or <c>null</c> if missing, unreadable, or corrupted.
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

                byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, optionalEntropy: null, DataProtectionScope.LocalMachine);
                try
                {
                    string secret = Utf8NoBom.GetString(plainBytes).Trim();
                    return string.IsNullOrWhiteSpace(secret) ? null : secret;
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

    /// <summary>
    /// Best-effort NTFS ACL hardening restricting file access to LocalSystem and BuiltinAdministrators.
    /// Only applied when running elevated (SYSTEM or Administrator) so unprivileged unit test runs do not lock themselves out.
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
            var principal = new WindowsPrincipal(identity);
            bool isSystem = identity.User?.IsWellKnown(WellKnownSidType.LocalSystemSid) == true;
            bool isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            if (!isSystem && !isAdmin)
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
            security.AddAccessRule(new FileSystemAccessRule(
                new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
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
