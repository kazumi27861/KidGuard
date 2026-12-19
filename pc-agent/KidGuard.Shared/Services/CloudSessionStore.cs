using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Services;

/// <summary>
/// Persisted Cloud Shared session metadata encrypted at rest using Windows DPAPI (<see cref="DataProtectionScope.LocalMachine"/>).
/// </summary>
public sealed class CloudSession
{
    [JsonPropertyName("email")]
    public string Email { get; set; } = string.Empty;

    [JsonPropertyName("localId")]
    public string LocalId { get; set; } = string.Empty;

    [JsonPropertyName("refreshToken")]
    public string RefreshToken { get; set; } = string.Empty;

    [JsonPropertyName("projectId")]
    public string ProjectId { get; set; } = string.Empty;

    [JsonPropertyName("apiKey")]
    public string ApiKey { get; set; } = string.Empty;

    [JsonPropertyName("pushRelayUrl")]
    public string PushRelayUrl { get; set; } = string.Empty;

    [JsonPropertyName("updatedAtUtc")]
    public DateTime UpdatedAtUtc { get; set; }

    [JsonIgnore]
    public bool IsValid =>
        !string.IsNullOrWhiteSpace(LocalId)
        && !string.IsNullOrWhiteSpace(RefreshToken)
        && !string.IsNullOrWhiteSpace(ProjectId)
        && !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// Reads, writes, and clears the DPAPI-protected Cloud Shared session file (<c>cloud_session.dat</c>)
/// using atomic temp-file write + replace/move so <c>KidGuard.Service</c> never leaves half-written credentials.
/// </summary>
public sealed class CloudSessionStore
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _sessionPath;
    private readonly object _fileLock = new();

    public CloudSessionStore(string? sessionPath = null)
    {
        _sessionPath = string.IsNullOrWhiteSpace(sessionPath)
            ? KidGuardConstants.CloudSessionPath
            : sessionPath;
    }

    public string SessionPath => _sessionPath;

    public bool Exists => File.Exists(_sessionPath);

    /// <summary>
    /// Encrypts and atomically saves <paramref name="session"/> to <see cref="SessionPath"/>
    /// using <see cref="ProtectedData"/> with <see cref="DataProtectionScope.LocalMachine"/>.
    /// </summary>
    public void Save(CloudSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("CloudSessionStore requires Windows DPAPI (ProtectedData).");
        }

        var normalized = new CloudSession
        {
            Email = session.Email?.Trim() ?? string.Empty,
            LocalId = session.LocalId?.Trim() ?? string.Empty,
            RefreshToken = session.RefreshToken?.Trim() ?? string.Empty,
            ProjectId = session.ProjectId?.Trim() ?? string.Empty,
            ApiKey = session.ApiKey?.Trim() ?? string.Empty,
            PushRelayUrl = session.PushRelayUrl?.Trim().TrimEnd('/') ?? string.Empty,
            UpdatedAtUtc = session.UpdatedAtUtc == default
                ? DateTime.UtcNow
                : NormalizeToUtc(session.UpdatedAtUtc)
        };

        string json = JsonSerializer.Serialize(normalized, JsonOptions);
        byte[] plainBytes = Utf8NoBom.GetBytes(json);
        byte[] encryptedBytes = ProtectedData.Protect(plainBytes, optionalEntropy: null, DataProtectionScope.LocalMachine);

        lock (_fileLock)
        {
            string? directory = Path.GetDirectoryName(_sessionPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = $"{_sessionPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(tempPath, encryptedBytes);
                try
                {
                    File.Move(tempPath, _sessionPath, overwrite: true);
                }
                catch (IOException)
                {
                    if (File.Exists(_sessionPath))
                    {
                        File.Replace(tempPath, _sessionPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    }
                    else
                    {
                        throw;
                    }
                }
            }
            finally
            {
                TryDeleteSilent(tempPath);
            }
        }
    }

    /// <summary>
    /// Decrypts and loads <see cref="CloudSession"/> from <see cref="SessionPath"/>,
    /// returning <c>null</c> if the file is missing, unreadable, or fails DPAPI/JSON validation.
    /// </summary>
    public CloudSession? Load()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        lock (_fileLock)
        {
            if (!File.Exists(_sessionPath))
            {
                return null;
            }

            try
            {
                byte[] encryptedBytes = File.ReadAllBytes(_sessionPath);
                if (encryptedBytes.Length == 0)
                {
                    return null;
                }

                byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, optionalEntropy: null, DataProtectionScope.LocalMachine);
                string json = Utf8NoBom.GetString(plainBytes);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return null;
                }

                CloudSession? loaded = JsonSerializer.Deserialize<CloudSession>(json, JsonOptions);
                if (loaded is null)
                {
                    return null;
                }

                loaded.Email ??= string.Empty;
                loaded.LocalId ??= string.Empty;
                loaded.RefreshToken ??= string.Empty;
                loaded.ProjectId ??= string.Empty;
                loaded.ApiKey ??= string.Empty;
                loaded.PushRelayUrl ??= string.Empty;
                return loaded;
            }
            catch (CryptographicException)
            {
                return null;
            }
            catch (JsonException)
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
    /// Deletes the persisted DPAPI session file if present.
    /// </summary>
    public void Clear()
    {
        lock (_fileLock)
        {
            TryDeleteSilent(_sessionPath);
        }
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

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
