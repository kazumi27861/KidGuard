using Google.Cloud.Firestore;

namespace KidGuard.Shared.Models;

/// <summary>
/// Represents a blocked web access record stored in Firestore collection "blocked_logs".
/// </summary>
[FirestoreData]
public sealed class BlockedLog
{
    [FirestoreProperty("deviceId")]
    public string DeviceId { get; set; } = string.Empty;

    [FirestoreProperty("deviceName")]
    public string DeviceName { get; set; } = string.Empty;

    [FirestoreProperty("domain")]
    public string Domain { get; set; } = string.Empty;

    [FirestoreProperty("category")]
    public string Category { get; set; } = string.Empty;

    [FirestoreProperty("timestamp")]
    public Timestamp Timestamp { get; set; }
}
