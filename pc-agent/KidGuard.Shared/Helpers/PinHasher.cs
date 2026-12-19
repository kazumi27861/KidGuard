using System.Security.Cryptography;
using System.Text;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Provides SHA-256 hashing and constant-time verification for the parent PIN.
/// </summary>
public static class PinHasher
{
    /// <summary>
    /// Computes the lowercase hexadecimal SHA-256 hash of the supplied input string.
    /// </summary>
    public static string ComputeSha256(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// Verifies a plaintext PIN against an expected lowercase/uppercase hex SHA-256 hash in constant time.
    /// </summary>
    public static bool VerifyPin(string? pin, string? expectedHash)
    {
        if (string.IsNullOrEmpty(pin) || string.IsNullOrWhiteSpace(expectedHash))
        {
            return false;
        }

        string actualHash = ComputeSha256(pin);
        byte[] actualBytes = Encoding.UTF8.GetBytes(actualHash);
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expectedHash.Trim().ToLowerInvariant());

        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}
