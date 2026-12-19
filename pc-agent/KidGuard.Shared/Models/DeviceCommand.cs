using Google.Cloud.Firestore;

namespace KidGuard.Shared.Models;

/// <summary>
/// Represents a remote parent command stored under "devices/{deviceId}/commands/{commandId}".
/// </summary>
[FirestoreData]
public sealed class DeviceCommand
{
    [FirestoreDocumentId]
    public string Id { get; set; } = string.Empty;

    [FirestoreProperty("type")]
    public string Type { get; set; } = string.Empty;

    [FirestoreProperty("status")]
    public string Status { get; set; } = string.Empty;

    [FirestoreProperty("createdAt")]
    public Timestamp? CreatedAt { get; set; }

    [FirestoreProperty("minutes")]
    public int? Minutes { get; set; }

    [FirestoreProperty("message")]
    public string? Message { get; set; }

    [FirestoreProperty("requireClose")]
    public bool? RequireClose { get; set; }

    [FirestoreProperty("delaySeconds")]
    public int? DelaySeconds { get; set; }

    [FirestoreProperty("actedBy")]
    public string? ActedBy { get; set; }

    [FirestoreProperty("useRewardBank")]
    public bool? UseRewardBank { get; set; }

    [FirestoreProperty("requestId")]
    public string? RequestId { get; set; }

    [FirestoreProperty("decision")]
    public string? Decision { get; set; }

    [FirestoreProperty("fileSha256")]
    public string? FileSha256 { get; set; }

    [FirestoreProperty("target")]
    public string? Target { get; set; }
}
