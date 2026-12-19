using System.Text;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;
using KidGuard.Shared.Services;

namespace KidGuard.Service.Services;

/// <summary>
/// Persists blocked DNS domain events and security tamper alerts to monthly CSV logs,
/// Firestore "blocked_logs", and FCM push notifications.
/// </summary>
public sealed class BlockedLogService
{
    private readonly LocalConfig _localConfig;
    private readonly FirebaseBridge _firebaseBridge;
    private readonly ILogger<BlockedLogService> _logger;
    private readonly string _logsDirectory;
    private readonly OfflineQueueService? _offlineQueue;
    private readonly BlockedAccessRecorder _recorder;
    private readonly object _csvLock = new();

    public BlockedLogService(
        LocalConfig localConfig,
        FirebaseBridge firebaseBridge,
        ILogger<BlockedLogService> logger,
        string? logsDirectory = null,
        OfflineQueueService? offlineQueue = null)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        _firebaseBridge = firebaseBridge ?? throw new ArgumentNullException(nameof(firebaseBridge));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _logsDirectory = string.IsNullOrWhiteSpace(logsDirectory)
            ? KidGuardConstants.LogsDirectory
            : logsDirectory;
        _offlineQueue = offlineQueue;

        _recorder = new BlockedAccessRecorder(
            _localConfig,
            _firebaseBridge,
            TimeSpan.FromSeconds(60),
            _logsDirectory,
            (message, ex) => _logger.LogWarning(ex, "{Message}", message),
            _offlineQueue);
    }

    /// <summary>
    /// Records a blocked domain event if it has not already been logged within the last 60 seconds.
    /// </summary>
    public void RecordBlockedAccess(string domain, string category)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return;
        }

        string normalized = domain.Trim().TrimEnd('.').ToLowerInvariant();
        _recorder.RecordBlockedAccess(normalized, category, normalized);
    }

    /// <summary>
    /// Writes a security alert entry to the monthly local CSV log and, when online/initialized,
    /// appends a matching document to Firestore "blocked_logs" (falling back to OfflineQueueService on failure).
    /// Returns true if written directly to Firestore, false if queued/skipped.
    /// </summary>
    public async Task<bool> RecordSecurityAlertAsync(
        string message,
        string category,
        CancellationToken cancellationToken = default,
        string? pushTitle = null,
        string? pushBody = null,
        Dictionary<string, string>? pushData = null)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return false;
        }

        string normalizedMessage = message.Trim();
        string normalizedCategory = string.IsNullOrWhiteSpace(category)
            ? KidGuardConstants.SecurityAlertCategory
            : category.Trim();
        DateTime eventUtc = DateTime.UtcNow;

        try
        {
            AppendSecurityCsvLine(normalizedMessage, normalizedCategory);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to write local CSV log for security alert '{Message}'.", normalizedMessage);
        }

        if (!_firebaseBridge.IsInitialized)
        {
            EnqueueOffline(normalizedMessage, normalizedCategory, eventUtc, pushTitle, pushBody, pushData);
            return false;
        }

        try
        {
            var logEntry = new BlockedLog
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = normalizedMessage,
                Category = normalizedCategory,
                Timestamp = Timestamp.FromDateTime(eventUtc)
            };

            await _firebaseBridge.AddBlockedLogAsync(logEntry, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Failed to write Firestore blocked_logs entry for security alert '{Message}'.", normalizedMessage);
            EnqueueOffline(normalizedMessage, normalizedCategory, eventUtc, pushTitle, pushBody, pushData);
            return false;
        }
    }

    private void EnqueueOffline(
        string message,
        string category,
        DateTime eventUtc,
        string? pushTitle,
        string? pushBody,
        Dictionary<string, string>? pushData)
    {
        _offlineQueue?.Enqueue(new OfflineQueueEntry
        {
            DeviceId = _localConfig.DeviceId,
            DeviceName = _localConfig.DeviceName,
            Domain = message,
            Category = category,
            TimestampUtc = eventUtc,
            PushTitle = pushTitle,
            PushBody = pushBody,
            PushData = pushData
        });
    }

    private void AppendSecurityCsvLine(string message, string category)
    {
        DateTime nowLocal = DateTime.Now;
        string filePath = Path.Combine(_logsDirectory, $"blocked_{nowLocal:yyyy-MM}.csv");

        lock (_csvLock)
        {
            Directory.CreateDirectory(_logsDirectory);
            bool writeHeader = !File.Exists(filePath) || new FileInfo(filePath).Length == 0;

            using var writer = new StreamWriter(filePath, append: true, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            if (writeHeader)
            {
                writer.WriteLine("Timestamp,DeviceName,Domain,Category,Action");
            }

            writer.WriteLine(string.Join(",",
                EscapeCsv(nowLocal.ToString("yyyy-MM-dd HH:mm:ss")),
                EscapeCsv(_localConfig.DeviceName),
                EscapeCsv(message),
                EscapeCsv(category),
                "BLOCKED"));
        }
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
        }

        return value;
    }
}
