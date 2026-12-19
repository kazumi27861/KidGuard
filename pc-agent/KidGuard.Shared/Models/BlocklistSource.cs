using System.Text.Json.Serialization;
using Google.Cloud.Firestore;

namespace KidGuard.Shared.Models;

/// <summary>
/// Represents an external DNS/hosts blocklist feed entry stored in Firestore.
/// </summary>
[FirestoreData]
public sealed class BlocklistSource
{
    [FirestoreProperty("category")]
    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [FirestoreProperty("url")]
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;
}
