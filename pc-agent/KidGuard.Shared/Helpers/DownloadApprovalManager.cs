using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Persisted entry for a permanently approved executable SHA-256 hash.
/// </summary>
public sealed class ApprovedFileEntry
{
    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("approvedAtUtc")]
    public DateTime ApprovedAtUtc { get; set; }
}

/// <summary>
/// Manages temporary ("Approve Once") and persisted permanent ("Approve Always") SHA-256 approvals
/// for blocked Downloads/USB executables, plus rate-limiting for child approval requests.
/// </summary>
public sealed class DownloadApprovalManager
{
    public const long MaxHashableFileBytes = 500L * 1024L * 1024L; // 500 MB
    public const int DefaultMaxPendingRequests = 5;
    public static readonly TimeSpan DefaultApproveOnceDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan DefaultRequestCooldown = TimeSpan.FromSeconds(30);

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _approvedFilesPath;
    private readonly TimeSpan _requestCooldown;
    private readonly int _maxPendingRequests;
    private readonly object _syncLock = new();

    private readonly Dictionary<string, DateTime> _onceApprovals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApprovedFileEntry> _permanentApprovals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> _lastSubmittedByTarget = new(StringComparer.Ordinal);

    public DownloadApprovalManager(
        string? approvedFilesPath = null,
        TimeSpan? requestCooldown = null,
        int maxPendingRequests = DefaultMaxPendingRequests)
    {
        _approvedFilesPath = string.IsNullOrWhiteSpace(approvedFilesPath)
            ? KidGuardConstants.ApprovedFilesPath
            : approvedFilesPath;
        _requestCooldown = requestCooldown.HasValue && requestCooldown.Value >= TimeSpan.Zero
            ? requestCooldown.Value
            : DefaultRequestCooldown;
        _maxPendingRequests = maxPendingRequests > 0 ? maxPendingRequests : DefaultMaxPendingRequests;

        LoadPermanentApprovalsSafe();
    }

    /// <summary>
    /// Computes the lowercase hex SHA-256 hash of <paramref name="filePath"/>.
    /// Safely skips files larger than 500 MB or unreadable/locked files without throwing.
    /// </summary>
    public static bool TryComputeFileSha256(string? filePath, out string sha256)
    {
        sha256 = string.Empty;
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length > MaxHashableFileBytes)
            {
                return false;
            }

            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            byte[] hash = SHA256.HashData(stream);
            sha256 = Convert.ToHexString(hash).ToLowerInvariant();
            return true;
        }
        catch
        {
            sha256 = string.Empty;
            return false;
        }
    }

    /// <summary>
    /// Returns true if <paramref name="sha256"/> is permanently approved or has an unexpired one-time approval at <paramref name="utcNow"/>.
    /// </summary>
    public bool IsSha256Approved(string? sha256, DateTime utcNow)
    {
        string normalized = NormalizeKey(sha256);
        if (normalized.Length == 0)
        {
            return false;
        }

        DateTime normalizedUtc = NormalizeUtc(utcNow);
        lock (_syncLock)
        {
            if (_permanentApprovals.ContainsKey(normalized))
            {
                return true;
            }

            if (_onceApprovals.TryGetValue(normalized, out DateTime expiresAtUtc))
            {
                if (normalizedUtc < expiresAtUtc)
                {
                    return true;
                }

                _onceApprovals.Remove(normalized);
            }

            return false;
        }
    }

    /// <summary>
    /// Grants a temporary approval for <paramref name="sha256"/> (default 15 minutes from <paramref name="utcNow"/>).
    /// </summary>
    public void ApproveOnce(string sha256, DateTime utcNow, TimeSpan? duration = null)
    {
        string normalized = NormalizeKey(sha256);
        if (normalized.Length == 0)
        {
            return;
        }

        TimeSpan effectiveDuration = duration.HasValue && duration.Value > TimeSpan.Zero
            ? duration.Value
            : DefaultApproveOnceDuration;
        DateTime expiresAtUtc = NormalizeUtc(utcNow) + effectiveDuration;

        lock (_syncLock)
        {
            if (!_onceApprovals.TryGetValue(normalized, out DateTime existing) || expiresAtUtc > existing)
            {
                _onceApprovals[normalized] = expiresAtUtc;
            }
        }
    }

    /// <summary>
    /// Permanently approves <paramref name="sha256"/> and persists the approval list to disk as JSON.
    /// </summary>
    public void ApproveAlways(string sha256, string? fileName = null)
    {
        string normalized = NormalizeKey(sha256);
        if (normalized.Length == 0)
        {
            return;
        }

        lock (_syncLock)
        {
            _permanentApprovals[normalized] = new ApprovedFileEntry
            {
                Sha256 = normalized,
                FileName = fileName?.Trim() ?? string.Empty,
                ApprovedAtUtc = DateTime.UtcNow
            };
            SavePermanentApprovalsSafe();
        }
    }

    /// <summary>
    /// Returns a snapshot of all permanently approved file entries.
    /// </summary>
    public IReadOnlyList<ApprovedFileEntry> GetPermanentApprovals()
    {
        lock (_syncLock)
        {
            return _permanentApprovals.Values.ToList();
        }
    }

    /// <summary>
    /// Enforces a per-target cooldown (default 30s) and maximum concurrent <c>PENDING</c> request cap (default 5).
    /// </summary>
    public bool CanSubmitRequest(
        string? targetKey,
        IEnumerable<ApprovalRequest>? currentRequests,
        DateTime utcNow)
    {
        string normalizedTarget = NormalizeKey(targetKey);
        if (normalizedTarget.Length == 0)
        {
            return false;
        }

        if (currentRequests is not null)
        {
            int pendingCount = 0;
            foreach (ApprovalRequest req in currentRequests)
            {
                if (req is not null
                    && string.Equals(req.Status, ApprovalRequest.StatusPending, StringComparison.OrdinalIgnoreCase))
                {
                    pendingCount++;
                    if (pendingCount >= _maxPendingRequests)
                    {
                        return false;
                    }
                }
            }
        }

        DateTime normalizedUtc = NormalizeUtc(utcNow);
        lock (_syncLock)
        {
            if (_lastSubmittedByTarget.TryGetValue(normalizedTarget, out DateTime lastSubmitted))
            {
                if ((normalizedUtc - lastSubmitted) < _requestCooldown)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Records the submission timestamp for <paramref name="targetKey"/> to enforce the per-target cooldown window.
    /// </summary>
    public void RecordRequestSubmitted(string? targetKey, DateTime utcNow)
    {
        string normalizedTarget = NormalizeKey(targetKey);
        if (normalizedTarget.Length == 0)
        {
            return;
        }

        DateTime normalizedUtc = NormalizeUtc(utcNow);
        lock (_syncLock)
        {
            _lastSubmittedByTarget[normalizedTarget] = normalizedUtc;
        }
    }

    private void LoadPermanentApprovalsSafe()
    {
        try
        {
            if (!File.Exists(_approvedFilesPath))
            {
                return;
            }

            string json = File.ReadAllText(_approvedFilesPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            List<ApprovedFileEntry>? entries = JsonSerializer.Deserialize<List<ApprovedFileEntry>>(json, JsonOptions);
            if (entries is null)
            {
                return;
            }

            lock (_syncLock)
            {
                _permanentApprovals.Clear();
                foreach (ApprovedFileEntry entry in entries)
                {
                    string key = NormalizeKey(entry?.Sha256);
                    if (key.Length > 0)
                    {
                        entry!.Sha256 = key;
                        _permanentApprovals[key] = entry;
                    }
                }
            }
        }
        catch
        {
            // Ignore unreadable or corrupted approval cache; start clean
        }
    }

    private void SavePermanentApprovalsSafe()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_approvedFilesPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempPath = _approvedFilesPath + $".{Environment.ProcessId}.tmp";
            string json = JsonSerializer.Serialize(_permanentApprovals.Values.ToList(), JsonOptions);
            File.WriteAllText(tempPath, json, Utf8NoBom);

            try
            {
                File.Move(tempPath, _approvedFilesPath, overwrite: true);
            }
            catch (IOException)
            {
                if (File.Exists(_approvedFilesPath))
                {
                    File.Replace(tempPath, _approvedFilesPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    throw;
                }
            }
        }
        catch
        {
            // Best-effort persistence
        }
    }

    private static string NormalizeKey(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Trim().ToLowerInvariant();

    private static DateTime NormalizeUtc(DateTime dt) => dt.Kind switch
    {
        DateTimeKind.Utc => dt,
        DateTimeKind.Local => dt.ToUniversalTime(),
        _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
    };
}
