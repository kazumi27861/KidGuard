using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Manages cryptographically signed temporary unlock tokens that allow parent-authorized maintenance or uninstallation.
/// </summary>
public static class ProtectionUnlockTokenManager
{
    private const string InternalSalt = "KG_ANTI_UNINSTALL_SALT_v1_9f4c2e7a";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Creates a signed 3-line token valid for the specified duration.
    /// </summary>
    public static string CreateSignedToken(
        string deviceId,
        TimeSpan duration,
        out long expiresUnixSeconds,
        out string signature)
    {
        string normalizedDeviceId = string.IsNullOrWhiteSpace(deviceId) ? "unknown" : deviceId.Trim();
        expiresUnixSeconds = DateTimeOffset.UtcNow.Add(duration).ToUnixTimeSeconds();
        signature = ComputeSignature(normalizedDeviceId, expiresUnixSeconds);
        return string.Join('\n', expiresUnixSeconds.ToString(CultureInfo.InvariantCulture), normalizedDeviceId, signature);
    }

    /// <summary>
    /// Writes the signed token file to disk. Returns false if the current process lacks write access (e.g. non-elevated Tray).
    /// </summary>
    public static bool TryWriteTokenFile(string deviceId, long expiresUnixSeconds, string signature)
    {
        if (!VerifyTokenSignature(deviceId, expiresUnixSeconds, signature))
        {
            return false;
        }

        try
        {
            string? directory = Path.GetDirectoryName(KidGuardConstants.UnlockTokenPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string normalizedDeviceId = string.IsNullOrWhiteSpace(deviceId) ? "unknown" : deviceId.Trim();
            string content = string.Join('\n', expiresUnixSeconds.ToString(CultureInfo.InvariantCulture), normalizedDeviceId, signature.Trim().ToLowerInvariant());
            File.WriteAllText(KidGuardConstants.UnlockTokenPath, content, Utf8NoBom);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Best-effort deletion of the unlock token file.
    /// </summary>
    public static bool TryDeleteTokenFile()
    {
        try
        {
            if (File.Exists(KidGuardConstants.UnlockTokenPath))
            {
                File.Delete(KidGuardConstants.UnlockTokenPath);
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Verifies expiry bounds and constant-time SHA-256 signature for an unlock token payload.
    /// </summary>
    public static bool VerifyTokenSignature(string? deviceId, long expiresUnixSeconds, string? signature)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (expiresUnixSeconds <= nowUnix || expiresUnixSeconds > nowUnix + (20 * 60))
        {
            return false;
        }

        string expected = ComputeSignature(deviceId.Trim(), expiresUnixSeconds);
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        byte[] actualBytes = Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant());

        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }

    /// <summary>
    /// Checks whether a valid, unexpired unlock token currently exists on disk; deletes invalid/expired tokens automatically.
    /// </summary>
    public static bool IsProtectionUnlocked(string? expectedDeviceId, out DateTime expiresUtc)
    {
        expiresUtc = DateTime.MinValue;

        try
        {
            if (!File.Exists(KidGuardConstants.UnlockTokenPath))
            {
                return false;
            }

            string[] lines = File.ReadAllLines(KidGuardConstants.UnlockTokenPath, Encoding.UTF8);
            if (lines.Length < 3
                || !long.TryParse(lines[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long expiresUnix))
            {
                TryDeleteTokenFile();
                return false;
            }

            string tokenDeviceId = lines[1].Trim();
            string signature = lines[2].Trim();

            if (!string.IsNullOrWhiteSpace(expectedDeviceId)
                && !string.Equals(expectedDeviceId.Trim(), tokenDeviceId, StringComparison.OrdinalIgnoreCase))
            {
                TryDeleteTokenFile();
                return false;
            }

            if (!VerifyTokenSignature(tokenDeviceId, expiresUnix, signature))
            {
                TryDeleteTokenFile();
                return false;
            }

            expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expiresUnix).UtcDateTime;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ComputeSignature(string deviceId, long expiresUnixSeconds)
    {
        return PinHasher.ComputeSha256($"{deviceId}|{expiresUnixSeconds.ToString(CultureInfo.InvariantCulture)}|{InternalSalt}");
    }
}
