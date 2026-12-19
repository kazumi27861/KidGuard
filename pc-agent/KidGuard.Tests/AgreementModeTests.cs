// Dùng mock/fake dữ liệu, không kết nối Firebase/Firestore production thật.
using KidGuard.Shared.Helpers;
using KidGuard.Shared.Models;
using Xunit;

namespace KidGuard.Tests;

public sealed class AgreementModeTests
{
    [Fact]
    public void GlobalConfig_DefaultsExperimentalAgreementModeToFalse()
    {
        var config = GlobalConfig.CreateDefault();
        Assert.False(config.ExperimentalAgreementMode);
        Assert.False(AgreementHelper.ShouldShowAgreementUi(config.ExperimentalAgreementMode));
    }

    [Fact]
    public void CloneWithoutSecrets_PreservesExperimentalAgreementMode()
    {
        var config = GlobalConfig.CreateDefault();
        config.ExperimentalAgreementMode = true;

        var cloned = config.CloneWithoutSecrets();
        Assert.True(cloned.ExperimentalAgreementMode);
    }

    [Theory]
    [InlineData("quota_adjust", true)]
    [InlineData("bedtime_extend", true)]
    [InlineData("allow_app", true)]
    [InlineData("disable_everything", false)]
    [InlineData("", false)]
    public void IsValidProposalType_ValidatesSupportedTypes(string type, bool expected)
    {
        Assert.Equal(expected, AgreementHelper.IsValidProposalType(type));
    }

    [Fact]
    public void BuildProposal_TrimsAndCapsNoteLength()
    {
        var ts = new DateTimeOffset(2026, 12, 19, 5, 0, 0, TimeSpan.Zero);
        string longNote = new('a', 300);

        var proposal = AgreementHelper.BuildProposal("quota_adjust", "  " + longNote + "  ", ts);

        Assert.Equal("quota_adjust", proposal.Type);
        Assert.Equal(AgreementHelper.MaxNoteLength, proposal.Note.Length);
        Assert.Equal("PENDING", proposal.Status);
        Assert.False(string.IsNullOrWhiteSpace(proposal.RequestId));
        Assert.Equal("2026-12-19T05:00:00.0000000+00:00", proposal.CreatedAtUtc);
    }
}
