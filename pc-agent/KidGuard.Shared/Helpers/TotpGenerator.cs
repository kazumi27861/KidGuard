using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Pure RFC 6238 TOTP (HMAC-SHA1) generator and verifier for KidGuard one-time parent access codes.
/// Uses a 15-minute (900s) time step by default so codes match across PC, Android, and Web offline.
/// </summary>
public static class TotpGenerator
{
    public const int DefaultStepSeconds = 900;
    public const int DefaultDigits = 6;
    public const int DefaultSecretByteLength = 20;

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>
    /// Generates a cryptographically random Base32-encoded secret (RFC 4648, unpadded uppercase).
    /// </summary>
    public static string GenerateBase32Secret(int byteLength = DefaultSecretByteLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(byteLength);
        byte[] secretBytes = RandomNumberGenerator.GetBytes(byteLength);
        return EncodeBase32(secretBytes);
    }

    /// <summary>
    /// Encodes raw bytes into uppercase unpadded RFC 4648 Base32.
    /// </summary>
    public static string EncodeBase32(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            return string.Empty;
        }

        int outputLength = ((data.Length * 8) + 4) / 5;
        var sb = new StringBuilder(outputLength);

        int buffer = 0;
        int bitsLeft = 0;

        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;

            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                int index = (buffer >> bitsLeft) & 0x1F;
                sb.Append(Base32Alphabet[index]);
            }
        }

        if (bitsLeft > 0)
        {
            int index = (buffer << (5 - bitsLeft)) & 0x1F;
            sb.Append(Base32Alphabet[index]);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Decodes an RFC 4648 Base32 string (case-insensitive, ignoring whitespace, hyphens, and '=' padding).
    /// </summary>
    public static byte[] DecodeBase32(string base32)
    {
        if (string.IsNullOrWhiteSpace(base32))
        {
            return [];
        }

        var output = new List<byte>((base32.Length * 5) / 8);
        int buffer = 0;
        int bitsLeft = 0;

        foreach (char rawChar in base32)
        {
            if (char.IsWhiteSpace(rawChar) || rawChar == '-' || rawChar == '=')
            {
                continue;
            }

            char c = char.ToUpperInvariant(rawChar);
            int val = c switch
            {
                >= 'A' and <= 'Z' => c - 'A',
                >= '2' and <= '7' => (c - '2') + 26,
                _ => throw new FormatException($"Invalid Base32 character '{rawChar}'.")
            };

            buffer = (buffer << 5) | val;
            bitsLeft += 5;

            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output.Add((byte)((buffer >> bitsLeft) & 0xFF));
            }
        }

        return output.ToArray();
    }

    /// <summary>
    /// Generates a zero-padded RFC 6238 TOTP code using HMAC-SHA1 and dynamic truncation.
    /// </summary>
    public static string GenerateCode(
        string base32Secret,
        DateTime utcNow,
        int stepSeconds = DefaultStepSeconds,
        int digits = DefaultDigits)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        if (digits is < 1 or > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(digits), "Digits must be between 1 and 9.");
        }

        byte[] key = DecodeBase32(base32Secret);
        if (key.Length == 0)
        {
            throw new ArgumentException("TOTP secret must not be empty.", nameof(base32Secret));
        }

        long counter = GetTimeStep(utcNow, stepSeconds);
        return GenerateCodeForCounter(key, counter, digits);
    }

    /// <summary>
    /// Verifies a user-supplied TOTP code in constant time within <c>±toleranceSteps</c>.
    /// </summary>
    public static bool VerifyCode(
        string base32Secret,
        string code,
        DateTime utcNow,
        int stepSeconds = DefaultStepSeconds,
        int toleranceSteps = 1)
    {
        if (string.IsNullOrWhiteSpace(base32Secret)
            || string.IsNullOrWhiteSpace(code)
            || stepSeconds <= 0
            || toleranceSteps < 0)
        {
            return false;
        }

        string cleaned = CleanCodeInput(code);
        if (cleaned.Length != DefaultDigits)
        {
            return false;
        }

        byte[] key;
        try
        {
            key = DecodeBase32(base32Secret);
        }
        catch (FormatException)
        {
            return false;
        }

        if (key.Length == 0)
        {
            return false;
        }

        byte[] suppliedBytes = Encoding.ASCII.GetBytes(cleaned);
        long baseCounter = GetTimeStep(utcNow, stepSeconds);
        bool matched = false;

        for (int delta = -toleranceSteps; delta <= toleranceSteps; delta++)
        {
            string expected = GenerateCodeForCounter(key, baseCounter + delta, DefaultDigits);
            byte[] expectedBytes = Encoding.ASCII.GetBytes(expected);
            if (expectedBytes.Length == suppliedBytes.Length
                && CryptographicOperations.FixedTimeEquals(suppliedBytes, expectedBytes))
            {
                matched = true;
            }
        }

        return matched;
    }

    /// <summary>
    /// Returns the number of whole seconds remaining in the current TOTP step (1..stepSeconds).
    /// </summary>
    public static int RemainingSecondsInStep(DateTime utcNow, int stepSeconds = DefaultStepSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepSeconds);
        DateTime normalizedUtc = NormalizeUtc(utcNow);
        long unixSeconds = new DateTimeOffset(normalizedUtc).ToUnixTimeSeconds();
        long elapsed = ((unixSeconds % stepSeconds) + stepSeconds) % stepSeconds;
        return (int)(stepSeconds - elapsed);
    }

    private static string GenerateCodeForCounter(byte[] key, long counter, int digits)
    {
        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counterBytes, counter);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counterBytes, hash);

        int offset = hash[19] & 0x0F;
        int binaryCode = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);

        int modulo = Pow10(digits);
        int otp = binaryCode % modulo;
        return otp.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
    }

    private static long GetTimeStep(DateTime utcNow, int stepSeconds)
    {
        DateTime normalizedUtc = NormalizeUtc(utcNow);
        long unixSeconds = new DateTimeOffset(normalizedUtc).ToUnixTimeSeconds();
        return unixSeconds >= 0
            ? unixSeconds / stepSeconds
            : ((unixSeconds + 1) / stepSeconds) - 1;
    }

    private static DateTime NormalizeUtc(DateTime dt) => dt.Kind switch
    {
        DateTimeKind.Utc => dt,
        DateTimeKind.Local => dt.ToUniversalTime(),
        _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
    };

    private static string CleanCodeInput(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            if (char.IsWhiteSpace(c) || c == '-')
            {
                continue;
            }

            if (c is < '0' or > '9')
            {
                return string.Empty;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private static int Pow10(int exponent)
    {
        int result = 1;
        for (int i = 0; i < exponent; i++)
        {
            result *= 10;
        }

        return result;
    }
}
