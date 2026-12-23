using System.Security.Cryptography;
using System.Text;
using KidGuard.Service.Services;
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class DpapiMigrationTests : IDisposable
{
    private readonly string _tempDir;

    public DpapiMigrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"KidGuard_DpapiTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup
        }
    }

    [Fact]
    public void CloudSessionStore_SavesWithCurrentUserScope_AndMigratesLegacyLocalMachine()
    {
        string path = Path.Combine(_tempDir, "cloud_session.dat");
        var protectScopes = new List<DataProtectionScope>();
        var unprotectScopes = new List<DataProtectionScope>();
        int aclCalls = 0;

        byte[] FakeProtect(byte[] data, DataProtectionScope scope)
        {
            protectScopes.Add(scope);
            byte tag = scope == DataProtectionScope.CurrentUser ? (byte)0x01 : (byte)0x02;
            var result = new byte[data.Length + 1];
            result[0] = tag;
            Buffer.BlockCopy(data, 0, result, 1, data.Length);
            return result;
        }

        byte[] FakeUnprotect(byte[] data, DataProtectionScope scope)
        {
            unprotectScopes.Add(scope);
            byte expected = scope == DataProtectionScope.CurrentUser ? (byte)0x01 : (byte)0x02;
            if (data.Length == 0 || data[0] != expected)
            {
                throw new CryptographicException("Scope mismatch");
            }
            return data[1..];
        }

        var store = new CloudSessionStore(path, FakeProtect, FakeUnprotect, _ => aclCalls++);

        // Seed a legacy LocalMachine-encrypted session file
        string legacyJson = """{"email":"parent@example.com","localId":"uid_1","refreshToken":"rt_1","projectId":"p1","apiKey":"k1"}""";
        File.WriteAllBytes(path, FakeProtect(Encoding.UTF8.GetBytes(legacyJson), DataProtectionScope.LocalMachine));
        protectScopes.Clear();

        // First Load() falls back to LocalMachine and re-encrypts with CurrentUser + ACL
        CloudSession? loaded = store.Load();
        Assert.NotNull(loaded);
        Assert.Equal("uid_1", loaded!.LocalId);
        Assert.Equal([DataProtectionScope.CurrentUser, DataProtectionScope.LocalMachine], unprotectScopes);
        Assert.Equal([DataProtectionScope.CurrentUser], protectScopes);
        Assert.Equal(1, aclCalls);

        // Second Load() succeeds directly with CurrentUser
        unprotectScopes.Clear();
        protectScopes.Clear();
        CloudSession? reloaded = store.Load();
        Assert.NotNull(reloaded);
        Assert.Equal("rt_1", reloaded!.RefreshToken);
        Assert.Equal([DataProtectionScope.CurrentUser], unprotectScopes);
        Assert.Empty(protectScopes);
    }

    [Fact]
    public void TotpSecretStore_SavesWithCurrentUserScope_AndMigratesLegacyLocalMachine()
    {
        string path = Path.Combine(_tempDir, "totp_secret.dat");
        var protectScopes = new List<DataProtectionScope>();
        var unprotectScopes = new List<DataProtectionScope>();
        int aclCalls = 0;

        byte[] FakeProtect(byte[] data, DataProtectionScope scope)
        {
            protectScopes.Add(scope);
            byte tag = scope == DataProtectionScope.CurrentUser ? (byte)0x11 : (byte)0x12;
            var result = new byte[data.Length + 1];
            result[0] = tag;
            Buffer.BlockCopy(data, 0, result, 1, data.Length);
            return result;
        }

        byte[] FakeUnprotect(byte[] data, DataProtectionScope scope)
        {
            unprotectScopes.Add(scope);
            byte expected = scope == DataProtectionScope.CurrentUser ? (byte)0x11 : (byte)0x12;
            if (data.Length == 0 || data[0] != expected)
            {
                throw new CryptographicException("Scope mismatch");
            }
            return data[1..];
        }

        var store = new TotpSecretStore(path, FakeProtect, FakeUnprotect, _ => aclCalls++);

        // Seed legacy LocalMachine secret
        File.WriteAllBytes(path, FakeProtect(Encoding.UTF8.GetBytes("JBSWY3DPEHPK3PXP"), DataProtectionScope.LocalMachine));
        protectScopes.Clear();

        string? secret = store.LoadSecret();
        Assert.Equal("JBSWY3DPEHPK3PXP", secret);
        Assert.Equal([DataProtectionScope.CurrentUser, DataProtectionScope.LocalMachine], unprotectScopes);
        Assert.Equal([DataProtectionScope.CurrentUser], protectScopes);
        Assert.Equal(1, aclCalls);

        // Subsequent load uses CurrentUser only
        unprotectScopes.Clear();
        protectScopes.Clear();
        Assert.Equal("JBSWY3DPEHPK3PXP", store.LoadSecret());
        Assert.Equal([DataProtectionScope.CurrentUser], unprotectScopes);
        Assert.Empty(protectScopes);
    }

    [Fact]
    public void PinHasher_RejectsWeakPinsOnNewSetup_WhileVerifyingLegacyHashes()
    {
        Assert.True(PinHasher.IsWeakPin("1234"));
        Assert.True(PinHasher.IsWeakPin("0000"));
        Assert.True(PinHasher.IsWeakPin("1111"));
        Assert.False(PinHasher.IsValidNewParentPin("1234", out string? err1));
        Assert.NotNull(err1);
        Assert.False(PinHasher.IsValidNewParentPin("0000", out _));
        Assert.False(PinHasher.IsValidNewParentPin("123", out _));
        Assert.True(PinHasher.IsValidNewParentPin("2580", out string? errOk));
        Assert.Null(errOk);

        // Legacy family PIN verification continues to work without breaking old users
        string legacyHash = PinHasher.ComputeSha256("1234");
        Assert.True(PinHasher.VerifyPin("1234", legacyHash));
    }
}
