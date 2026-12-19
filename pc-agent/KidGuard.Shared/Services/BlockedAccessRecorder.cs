using System.Collections.Concurrent;
using System.Text;
using Google.Cloud.Firestore;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Services;

/// <summary>
/// Thread-safe helper that deduplicates blocked web events and writes monthly CSV logs,
/// Firestore "blocked_logs" documents, and FCM push notifications.
/// </summary>
public sealed class BlockedAccessRecorder
{
    private readonly LocalConfig _localConfig;
    private readonly FirebaseBridge _firebaseBridge;
    private readonly TimeSpan _deduplicationWindow;
    private readonly string _logsDirectory;
    private readonly Action<string, Exception?>? _onWarning;
    private readonly OfflineQueueService? _offlineQueue;
    private readonly ConcurrentDictionary<string, DateTime> _recentKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _csvLock = new();

    public BlockedAccessRecorder(
        LocalConfig localConfig,
        FirebaseBridge firebaseBridge,
        TimeSpan? deduplicationWindow = null,
        string? logsDirectory = null,
        Action<string, Exception?>? onWarning = null,
        OfflineQueueService? offlineQueue = null)
    {
        _localConfig = localConfig ?? throw new ArgumentNullException(nameof(localConfig));
        _firebaseBridge = firebaseBridge ?? throw new ArgumentNullException(nameof(firebaseBridge));
        _deduplicationWindow = deduplicationWindow ?? TimeSpan.FromSeconds(60);
        _logsDirectory = string.IsNullOrWhiteSpace(logsDirectory)
            ? KidGuardConstants.LogsDirectory
            : logsDirectory;
        _onWarning = onWarning;
        _offlineQueue = offlineQueue;
    }

    /// <summary>
    /// Records a blocked domain/title event if not already recorded within the deduplication window.
    /// </summary>
    public bool RecordBlockedAccess(string domainOrTitle, string category, string? deduplicationKey = null)
    {
        if (string.IsNullOrWhiteSpace(domainOrTitle))
        {
            return false;
        }

        string normalizedDisplay = domainOrTitle.Trim();
        string normalizedKey = string.IsNullOrWhiteSpace(deduplicationKey)
            ? normalizedDisplay.TrimEnd('.').ToLowerInvariant()
            : deduplicationKey.Trim().ToLowerInvariant();
        string normalizedCategory = string.IsNullOrWhiteSpace(category) ? "blocked" : category.Trim();
        DateTime nowUtc = DateTime.UtcNow;

        bool shouldRecord = false;
        _recentKeys.AddOrUpdate(
            normalizedKey,
            _ =>
            {
                shouldRecord = true;
                return nowUtc;
            },
            (_, previousUtc) =>
            {
                if (nowUtc - previousUtc >= _deduplicationWindow)
                {
                    shouldRecord = true;
                    return nowUtc;
                }

                return previousUtc;
            });

        if (!shouldRecord)
        {
            return false;
        }

        if (_recentKeys.Count > 1000)
        {
            PruneStaleEntries(nowUtc);
        }

        _ = PersistAndNotifyAsync(normalizedDisplay, normalizedCategory);
        return true;
    }

    private async Task PersistAndNotifyAsync(string domainOrTitle, string category)
    {
        try
        {
            AppendCsvLine(domainOrTitle, category);
        }
        catch (Exception ex)
        {
            _onWarning?.Invoke($"Failed to write local CSV log for blocked entry '{domainOrTitle}'.", ex);
        }

        DateTime eventUtc = DateTime.UtcNow;
        string pushTitle = $"🚨 [{_localConfig.DeviceName}] Chặn web {category}";
        string pushBody = $"Vừa cố truy cập: {domainOrTitle}";
        var pushData = new Dictionary<string, string>
        {
            ["type"] = KidGuardConstants.NotificationTypeBlockedWeb,
            ["deviceId"] = _localConfig.DeviceId,
            ["domain"] = domainOrTitle,
            ["category"] = category
        };

        if (!_firebaseBridge.IsInitialized)
        {
            _offlineQueue?.Enqueue(new OfflineQueueEntry
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = domainOrTitle,
                Category = category,
                TimestampUtc = eventUtc,
                PushTitle = pushTitle,
                PushBody = pushBody,
                PushData = pushData
            });
            return;
        }

        try
        {
            var logEntry = new BlockedLog
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = domainOrTitle,
                Category = category,
                Timestamp = Timestamp.FromDateTime(eventUtc)
            };

            await _firebaseBridge.AddBlockedLogAsync(logEntry).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _onWarning?.Invoke($"Failed to write Firestore blocked_logs entry for '{domainOrTitle}'.", ex);
            _offlineQueue?.Enqueue(new OfflineQueueEntry
            {
                DeviceId = _localConfig.DeviceId,
                DeviceName = _localConfig.DeviceName,
                Domain = domainOrTitle,
                Category = category,
                TimestampUtc = eventUtc,
                PushTitle = pushTitle,
                PushBody = pushBody,
                PushData = pushData
            });
            return;
        }

        try
        {
            await _firebaseBridge.SendPushNotificationAsync(
                pushTitle,
                pushBody,
                pushData).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _onWarning?.Invoke($"Failed to send FCM notification for blocked entry '{domainOrTitle}'.", ex);
        }
    }

    private void AppendCsvLine(string domainOrTitle, string category)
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
                EscapeCsv(domainOrTitle),
                EscapeCsv(category),
                "BLOCKED"));
        }
    }

    private void PruneStaleEntries(DateTime nowUtc)
    {
        foreach ((string key, DateTime lastUtc) in _recentKeys)
        {
            if (nowUtc - lastUtc >= _deduplicationWindow)
            {
                _recentKeys.TryRemove(key, out _);
            }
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
