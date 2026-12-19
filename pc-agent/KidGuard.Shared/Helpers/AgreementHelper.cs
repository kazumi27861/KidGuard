using System.Text.Json.Serialization;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Pure helper logic for experimental Agreement Mode (<c>experimentalAgreementMode</c>).
/// Proposals are submitted by the child without a PIN and reviewed by parents for 24h temporary
/// adjustments or polite refusal. Server-side 15-minute anti-spam cooldown is enforced by the
/// Cloudflare Worker (<c>cloud-relay/</c>).
/// </summary>
public static class AgreementHelper
{
    public const int ServerCooldownMinutes = 15;
    public const int MaxNoteLength = 240;

    public static readonly IReadOnlyList<string> AllowedProposalTypes =
    [
        "quota_adjust",
        "bedtime_extend",
        "allow_app"
    ];

    public static bool IsValidProposalType(string? proposalType) =>
        !string.IsNullOrWhiteSpace(proposalType) &&
        AllowedProposalTypes.Contains(proposalType.Trim(), StringComparer.OrdinalIgnoreCase);

    public static AgreementProposal BuildProposal(
        string proposalType,
        string? note,
        DateTimeOffset? createdAtUtc = null)
    {
        if (!IsValidProposalType(proposalType))
        {
            throw new ArgumentException($"Invalid proposal type: {proposalType}", nameof(proposalType));
        }

        string trimmedNote = (note ?? string.Empty).Trim();
        if (trimmedNote.Length > MaxNoteLength)
        {
            trimmedNote = trimmedNote[..MaxNoteLength];
        }

        return new AgreementProposal
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Type = proposalType.Trim().ToLowerInvariant(),
            Note = trimmedNote,
            Status = "PENDING",
            CreatedAtUtc = (createdAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O")
        };
    }

    public static bool ShouldShowAgreementUi(bool experimentalAgreementModeEnabled) =>
        experimentalAgreementModeEnabled;
}

public sealed class AgreementProposal
{
    [JsonPropertyName("requestId")]
    public string RequestId { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = "PENDING";

    [JsonPropertyName("createdAtUtc")]
    public string CreatedAtUtc { get; set; } = string.Empty;
}
