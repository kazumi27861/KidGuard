using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Cloud.Firestore;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Represents a pending blocked log and optional push notification queued while offline or when Firestore fails.
/// </summary>
public sealed class OfflineQueueEntry
{
    [JsonPropertyName("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [JsonPropertyName("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [JsonPropertyName("domain")]
    public string Domain { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("timestampUtc")]
    public DateTime TimestampUtc { get; set; }

    [JsonPropertyName("pushTitle")]
    public string? PushTitle { get; set; }

    [JsonPropertyName("pushBody")]
    public string? PushBody { get; set; }

    [JsonPropertyName("pushData")]
    public Dictionary<string, string>? PushData { get; set; }
}

/// <summary>
/// Process-dedicated disk-backed offline queue for Firestore "blocked_logs" and FCM push notifications.
/// Each process (Service vs. Tray) MUST use its own dedicated queue file path.
/// </summary>
public sealed class OfflineQueueService : IDisposable
{
    private const int DefaultMaxEntries = 200;
    private const int MaxBatchSizePerFlush = 20;
    private static readonly TimeSpan StalePushThreshold = TimeSpan.FromMinutes(10);
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _queueFilePath;
    private readonly int _maxEntries;
    private readonly Action<string, Exception?>? _onWarning;
    private readonly object _fileLock = new();
    private readonly SemaphoreSlim _flushGate = new(1, 1);
    private bool _disposed;

    public OfflineQueueService(
        string queueFilePath,
        int maxEntries = DefaultMaxEntries,
        Action<string, Exception?>? onWarning = null)
    {
        if (string.IsNullOrWhiteSpace(queueFilePath))
        {
            throw new ArgumentException("Queue file path is required.", nameof(queueFilePath));
        }

        _queueFilePath = queueFilePath;
        _maxEntries = Math.Max(1, maxEntries);
        _onWarning = onWarning;
    }

    /// <summary>
    /// Appends an entry to the process-local queue file, capping at the 200 most recent entries via atomic write.
    /// </summary>
    public void Enqueue(OfflineQueueEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (entry.TimestampUtc == default)
        {
            entry.TimestampUtc = DateTime.UtcNow;
        }
        else if (entry.TimestampUtc.Kind != DateTimeKind.Utc)
        {
            entry.TimestampUtc = entry.TimestampUtc.ToUniversalTime();
        }

        lock (_fileLock)
        {
            List<OfflineQueueEntry> entries = ReadEntriesLocked();
            entries.Add(entry);

            if (entries.Count > _maxEntries)
            {
                entries.RemoveRange(0, entries.Count - _maxEntries);
            }

            WriteEntriesAtomicLocked(entries);
        }
    }

    /// <summary>
    /// Flushes up to 20 queued entries to Firestore "blocked_logs" (preserving original TimestampUtc).
    /// Entries older than 10 minutes are written to "blocked_logs" only and skip Push Notifications.
    /// </summary>
    public async Task<int> FlushAsync(FirebaseBridge bridge, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bridge);

        if (_disposed || !bridge.IsInitialized)
        {
            return 0;
        }

        if (!await _flushGate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        try
        {
            List<OfflineQueueEntry> batch;
            lock (_fileLock)
            {
                List<OfflineQueueEntry> current = ReadEntriesLocked();
                if (current.Count == 0)
                {
                    return 0;
                }

                batch = current.Take(MaxBatchSizePerFlush).ToList();
            }

            int succeededCount = 0;

            foreach (OfflineQueueEntry entry in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();

                DateTime originalUtc = entry.TimestampUtc == default
                    ? DateTime.UtcNow
                    : DateTime.SpecifyKind(entry.TimestampUtc.ToUniversalTime(), DateTimeKind.Utc);

                var logEntry = new BlockedLog
                {
                    DeviceId = entry.DeviceId ?? string.Empty,
                    DeviceName = entry.DeviceName ?? string.Empty,
                    Domain = entry.Domain ?? string.Empty,
                    Category = entry.Category ?? string.Empty,
                    Timestamp = Timestamp.FromDateTime(originalUtc)
                };

                try
                {
                    await bridge.AddBlockedLogAsync(logEntry, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _onWarning?.Invoke($"OfflineQueue flush stopped at entry '{entry.Domain}'; will retry later.", ex);
                    break;
                }

                succeededCount++;

                bool isOlderThanTenMinutes = (DateTime.UtcNow - originalUtc) > StalePushThreshold;
                if (!isOlderThanTenMinutes
                    && !string.IsNullOrWhiteSpace(entry.PushTitle)
                    && !string.IsNullOrWhiteSpace(entry.PushBody))
                {
                    try
                    {
                        await bridge.SendPushNotificationAsync(
                            entry.PushTitle,
                            entry.PushBody,
                            entry.PushData,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        _onWarning?.Invoke($"OfflineQueue flushed blocked_logs for '{entry.Domain}' but push failed.", ex);
                    }
                }
            }

            if (succeededCount > 0)
            {
                lock (_fileLock)
                {
                    List<OfflineQueueEntry> current = ReadEntriesLocked();
                    int toRemove = Math.Min(succeededCount, current.Count);
                    if (toRemove > 0)
                    {
                        current.RemoveRange(0, toRemove);
                        WriteEntriesAtomicLocked(current);
                    }
                }
            }

            return succeededCount;
        }
        finally
        {
            _flushGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _flushGate.Dispose();
    }

    private List<OfflineQueueEntry> ReadEntriesLocked()
    {
        try
        {
            if (!File.Exists(_queueFilePath))
            {
                return [];
            }

            string json = File.ReadAllText(_queueFilePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<OfflineQueueEntry>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex)
        {
            _onWarning?.Invoke($"Failed to read offline queue file '{_queueFilePath}'; resetting queue.", ex);
            return [];
        }
    }

    private void WriteEntriesAtomicLocked(List<OfflineQueueEntry> entries)
    {
        try
        {
            string? directory = Path.GetDirectoryName(_queueFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = _queueFilePath + ".tmp";
            string json = JsonSerializer.Serialize(entries, JsonOptions);
            File.WriteAllText(tempPath, json, Utf8NoBom);

            try
            {
                File.Move(tempPath, _queueFilePath, overwrite: true);
            }
            catch (IOException)
            {
                if (File.Exists(_queueFilePath))
                {
                    File.Replace(tempPath, _queueFilePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
                }
                else
                {
                    throw;
                }
            }
        }
        catch (Exception ex)
        {
            _onWarning?.Invoke($"Failed to write offline queue file '{_queueFilePath}'.", ex);
        }
    }
}
