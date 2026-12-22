using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using KidGuard.Shared.Constants;

namespace KidGuard.Shared.Services;

/// <summary>
/// Local JSONL audit logger for experimental audit-only mode (<c>experimentalAuditOnlyMode</c>).
///
/// Design &amp; Known Limitations:
/// - (a) Does NOT implement <c>uninstall_attempted</c> in Phase C1 because Windows has no native
///   pre-uninstall hook for arbitrary external uninstallers.
/// - (b) <c>service_stopped</c> detection uses the <c>healthy_stop.flag</c> pattern instead of
///   Windows Event Log (which produces frequent false positives on OS crashes):
///     * On graceful stop (<c>StopAsync</c>), writes <c>C:\ProgramData\KidGuard\healthy_stop.flag</c>.
///     * On start, if the flag exists, deletes it and treats the previous stop as healthy.
///     * On start, if the flag is missing while auto-start is configured, emits a
///       <c>service_stopped</c> event with severity <c>warn</c>.
///   Known limitation: Cannot distinguish between a child manually deleting
///   <c>healthy_stop.flag</c> and a sudden system crash/power loss — small false positive rate accepted.
/// - Data flow: <c>bypass_events.jsonl</c> stays local on the PC for diagnostics/audit trail;
///   real-time parent alerts continue flowing through <c>KidGuard.Service</c>'s existing alert channel.
/// </summary>
public sealed class BypassEventLogger
{
    public const long DefaultMaxFileSizeBytes = 5L * 1024L * 1024L; // 5 MB
    public const string DefaultLogFileName = "bypass_events.jsonl";
    public const string DefaultHealthyStopFlagFileName = "healthy_stop.flag";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly HashSet<string> AllowedTypes = new(StringComparer.Ordinal)
    {
        "service_stopped",
        "dns_changed",
        "vpn_detected",
        "doh_attempt",
        "tray_killed"
    };

    private static readonly HashSet<string> AllowedSeverities = new(StringComparer.Ordinal)
    {
        "info",
        "warn",
        "critical"
    };

    private readonly string _logFilePath;
    private readonly string _healthyStopFlagPath;
    private readonly long _maxFileSizeBytes;
    private readonly object _writeLock = new();

    public BypassEventLogger(
        string? logFilePath = null,
        string? healthyStopFlagPath = null,
        long maxFileSizeBytes = DefaultMaxFileSizeBytes)
    {
        _logFilePath = string.IsNullOrWhiteSpace(logFilePath)
            ? Path.Combine(KidGuardConstants.DataDirectory, DefaultLogFileName)
            : logFilePath;
        _healthyStopFlagPath = string.IsNullOrWhiteSpace(healthyStopFlagPath)
            ? Path.Combine(KidGuardConstants.DataDirectory, DefaultHealthyStopFlagFileName)
            : healthyStopFlagPath;
        _maxFileSizeBytes = maxFileSizeBytes > 0 ? maxFileSizeBytes : DefaultMaxFileSizeBytes;
    }

    public string LogFilePath => _logFilePath;
    public string HealthyStopFlagPath => _healthyStopFlagPath;

    /// <summary>
    /// Logs a single bypass event as one JSON line if <paramref name="auditOnlyModeEnabled"/> is true.
    /// When false, does nothing and never creates any file on disk.
    /// </summary>
    public bool TryLog(
        bool auditOnlyModeEnabled,
        string type,
        string detail,
        string severity = "warn",
        DateTimeOffset? timestampUtc = null)
    {
        if (!auditOnlyModeEnabled)
        {
            return false;
        }

        string normalizedType = NormalizeType(type);
        string normalizedSeverity = NormalizeSeverity(severity);
        var entry = new BypassEventEntry
        {
            Ts = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O"),
            Type = normalizedType,
            Detail = detail ?? string.Empty,
            Severity = normalizedSeverity
        };

        string line = JsonSerializer.Serialize(entry, JsonOptions) + Environment.NewLine;
        byte[] bytes = Encoding.UTF8.GetBytes(line);

        lock (_writeLock)
        {
            string? dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            RotateIfNeeded(bytes.Length);
            File.AppendAllText(_logFilePath, line, Encoding.UTF8);
        }

        return true;
    }

    /// <summary>
    /// Writes <c>healthy_stop.flag</c> during graceful service shutdown so the next startup knows
    /// the previous exit was intentional.
    /// </summary>
    public void MarkHealthyStop(int? processId = null, DateTimeOffset? timestampUtc = null)
    {
        var payload = new HealthyStopFlag
        {
            Ts = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O"),
            Pid = processId ?? Environment.ProcessId
        };

        string? dir = Path.GetDirectoryName(_healthyStopFlagPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(payload, JsonOptions);
        File.WriteAllText(_healthyStopFlagPath, json, Encoding.UTF8);
    }

    /// <summary>
    /// Evaluates <c>healthy_stop.flag</c> on service startup.
    /// If the flag exists, deletes it and returns false (healthy stop).
    /// If missing and <paramref name="isAutoStartConfigured"/> is true, logs a <c>service_stopped</c>
    /// warning when <paramref name="auditOnlyModeEnabled"/> is true and returns true.
    /// </summary>
    public bool HandleServiceStart(
        bool auditOnlyModeEnabled,
        bool isAutoStartConfigured,
        DateTimeOffset? timestampUtc = null)
    {
        if (File.Exists(_healthyStopFlagPath))
        {
            try
            {
                File.Delete(_healthyStopFlagPath);
            }
            catch
            {
                // Best-effort cleanup
            }
            return false;
        }

        if (!isAutoStartConfigured)
        {
            return false;
        }

        TryLog(
            auditOnlyModeEnabled,
            "service_stopped",
            "Service started without healthy_stop.flag (unexpected stop, crash, or manual flag removal).",
            "warn",
            timestampUtc);

        return true;
    }

    /// <summary>
    /// Reads all valid entries from the specified JSONL file (or the active log file).
    /// </summary>
    public IReadOnlyList<BypassEventEntry> ReadEntries(string? path = null)
    {
        string target = path ?? _logFilePath;
        if (!File.Exists(target))
        {
            return [];
        }

        var list = new List<BypassEventEntry>();
        foreach (string line in File.ReadAllLines(target, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            BypassEventEntry? parsed = JsonSerializer.Deserialize<BypassEventEntry>(line, JsonOptions);
            if (parsed is not null)
            {
                list.Add(parsed);
            }
        }
        return list;
    }

    public static string NormalizeType(string type) =>
        AllowedTypes.Contains(type) ? type : "dns_changed";

    public static string NormalizeSeverity(string severity) =>
        AllowedSeverities.Contains(severity) ? severity : "warn";

    private void RotateIfNeeded(int incomingByteCount)
    {
        if (!File.Exists(_logFilePath))
        {
            return;
        }

        long currentLength = new FileInfo(_logFilePath).Length;
        if (currentLength + incomingByteCount <= _maxFileSizeBytes)
        {
            return;
        }

        string rot1 = _logFilePath + ".1";
        string rot2 = _logFilePath + ".2";

        if (File.Exists(rot2))
        {
            File.Delete(rot2);
        }

        if (File.Exists(rot1))
        {
            File.Move(rot1, rot2);
        }

        File.Move(_logFilePath, rot1);
    }
}

public sealed class BypassEventEntry
{
    [JsonPropertyName("ts")]
    public string Ts { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = string.Empty;
}

public sealed class HealthyStopFlag
{
    [JsonPropertyName("ts")]
    public string Ts { get; set; } = string.Empty;

    [JsonPropertyName("pid")]
    public int Pid { get; set; }
}
