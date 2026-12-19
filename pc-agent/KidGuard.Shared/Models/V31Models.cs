using System.Text.Json.Serialization;
using Google.Cloud.Firestore;

namespace KidGuard.Shared.Models;

/// <summary>
/// Single-day temporary override ("Chỉ hôm nay thôi") stored under "devices/{deviceId}.todayOverride".
/// Automatically expires when the local calendar date rolls past <see cref="Date"/> (yyyy-MM-dd).
/// </summary>
[FirestoreData]
public sealed class TodayOverride
{
    [FirestoreProperty("date")]
    [JsonPropertyName("date")]
    public string Date { get; set; } = string.Empty;

    [FirestoreProperty("extraQuotaMinutes")]
    [JsonPropertyName("extraQuotaMinutes")]
    public int ExtraQuotaMinutes { get; set; }

    [FirestoreProperty("bedtimeExtensionMinutes")]
    [JsonPropertyName("bedtimeExtensionMinutes")]
    public int BedtimeExtensionMinutes { get; set; }

    [FirestoreProperty("disableBedtimeToday")]
    [JsonPropertyName("disableBedtimeToday")]
    public bool DisableBedtimeToday { get; set; }

    [FirestoreProperty("updatedBy")]
    [JsonPropertyName("updatedBy")]
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// Child approval request ("Xin phép phụ huynh") for a blocked executable file or blocked web domain,
/// stored under "devices/{deviceId}.pendingApprovalRequests".
/// </summary>
[FirestoreData]
public sealed class ApprovalRequest
{
    public const string TypeFileExec = "FILE_EXEC";
    public const string TypeWebDomain = "WEB_DOMAIN";

    public const string StatusPending = "PENDING";
    public const string StatusApprovedOnce = "APPROVED_ONCE";
    public const string StatusApprovedAlways = "APPROVED_ALWAYS";
    public const string StatusDenied = "DENIED";

    [FirestoreProperty("requestId")]
    [JsonPropertyName("requestId")]
    public string RequestId { get; set; } = string.Empty;

    [FirestoreProperty("type")]
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [FirestoreProperty("target")]
    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;

    [FirestoreProperty("fileSha256")]
    [JsonPropertyName("fileSha256")]
    public string? FileSha256 { get; set; }

    [FirestoreProperty("reason")]
    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [FirestoreProperty("createdAtUtc")]
    [JsonPropertyName("createdAtUtc")]
    public Timestamp? CreatedAtUtc { get; set; }

    [FirestoreProperty("status")]
    [JsonPropertyName("status")]
    public string Status { get; set; } = StatusPending;

    [FirestoreProperty("resolvedBy")]
    [JsonPropertyName("resolvedBy")]
    public string? ResolvedBy { get; set; }

    [FirestoreProperty("resolvedAtUtc")]
    [JsonPropertyName("resolvedAtUtc")]
    public Timestamp? ResolvedAtUtc { get; set; }
}
