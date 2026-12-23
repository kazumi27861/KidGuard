using System.Security.Cryptography;
using System.Text;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Provides SHA-256 hashing and constant-time verification for the parent PIN.
/// </summary>
public static class PinHasher
{
    private static readonly HashSet<string> WeakPins = new(StringComparer.Ordinal)
    {
        "1234", "0000", "1111", "2222", "3333", "4444", "5555",
        "6666", "7777", "8888", "9999", "4321", "123456", "000000", "111111", "654321"
    };

    /// <summary>
    /// Returns true if the supplied PIN is a known weak/default PIN (e.g. "1234", "0000", "1111").
    /// </summary>
    public static bool IsWeakPin(string? pin)
    {
        if (string.IsNullOrWhiteSpace(pin))
        {
            return true;
        }

        string trimmed = pin.Trim();
        return WeakPins.Contains(trimmed);
    }

    /// <summary>
    /// Validates a newly configured parent PIN: 4-6 ASCII digits and not in the weak PIN blocklist.
    /// Existing legacy families are verified via <see cref="VerifyPin"/> without being locked out.
    /// </summary>
    public static bool IsValidNewParentPin(string? pin, out string? errorMessage)
    {
        string trimmed = pin?.Trim() ?? string.Empty;
        if (trimmed.Length is < 4 or > 6 || !trimmed.All(char.IsAsciiDigit))
        {
            errorMessage = "Mã PIN phụ huynh mới phải gồm từ 4 đến 6 chữ số.";
            return false;
        }

        if (WeakPins.Contains(trimmed))
        {
            errorMessage = "Mã PIN này quá dễ đoán (không dùng 1234, 0000, 1111...). Vui lòng chọn mã PIN riêng khó đoán hơn.";
            return false;
        }

        errorMessage = null;
        return true;
    }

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
