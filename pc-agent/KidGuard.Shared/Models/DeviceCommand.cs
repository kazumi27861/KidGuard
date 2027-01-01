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

    /// <summary>
    /// Client-generated idempotency key for deduplicating duplicate command sends/executions.
    /// Falls back to <see cref="Id"/> when omitted by older clients.
    /// </summary>
    [FirestoreProperty("commandId")]
    public string? CommandId { get; set; }

    /// <summary>
    /// Optional UTC expiration timestamp. Instant commands whose expiration has passed must be
    /// marked <c>EXPIRED</c> and never executed when a device wakes up later.
    /// </summary>
    [FirestoreProperty("expiresAt")]
    public Timestamp? ExpiresAt { get; set; }

    /// <summary>
    /// Optional target scope for GRANT_TIME: <c>use_now</c> (default) or <c>today_quota</c>.
    /// </summary>
    [FirestoreProperty("grantTarget")]
    public string? GrantTarget { get; set; }

    [FirestoreProperty("result")]
    public string? Result { get; set; }

    [FirestoreProperty("executedAt")]
    public Timestamp? ExecutedAt { get; set; }

    public string EffectiveCommandId =>
        !string.IsNullOrWhiteSpace(CommandId) ? CommandId.Trim() : Id;

    public bool IsExpiredAt(DateTime utcNow)
    {
        if (!ExpiresAt.HasValue)
        {
            return false;
        }

        DateTime normalized = utcNow.Kind == DateTimeKind.Local
            ? utcNow.ToUniversalTime()
            : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        return normalized > ExpiresAt.Value.ToDateTime();
    }
}
