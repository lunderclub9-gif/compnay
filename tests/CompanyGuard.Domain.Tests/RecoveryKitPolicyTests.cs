using CompanyGuard.Domain;
using Xunit;

namespace CompanyGuard.Domain.Tests;

public sealed class OwnerDecisionRegisterTests
{
    [Fact]
    public void TheOwnerDecisionRegisterHasSevenEntriesWithTheDecisionsMadeOn20261212()
    {
        Assert.Equal(7, OwnerDecisions.All.Count);

        Assert.Equal(OwnerDecisionStatus.Approved, OwnerDecisions.StatusOf(OwnerDecisions.PairingOverride));
        Assert.Equal(OwnerDecisionStatus.Pending, OwnerDecisions.StatusOf(OwnerDecisions.RecoveryKitMandatory));
        Assert.Equal(OwnerDecisionStatus.Approved, OwnerDecisions.StatusOf(OwnerDecisions.AutomaticIdleLock));
        Assert.Equal(OwnerDecisionStatus.Approved, OwnerDecisions.StatusOf(OwnerDecisions.AndroidPlatform));
        Assert.Equal(OwnerDecisionStatus.Approved, OwnerDecisions.StatusOf(OwnerDecisions.AdministratorPasswordReset));
        Assert.Equal(OwnerDecisionStatus.Approved, OwnerDecisions.StatusOf(OwnerDecisions.OfficialPalette));
        Assert.Equal(OwnerDecisionStatus.Refused, OwnerDecisions.StatusOf(OwnerDecisions.AdvancedSynchronisation));
    }

    [Fact]
    public void TheRegisterRefusesAnUnknownDecisionId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OwnerDecisions.StatusOf("D8"));
    }
}

/// <summary>
/// D2 stays undecided in M1. These tests fail if the pending state is ever silently read as
/// an approval or as a refusal.
/// </summary>
public sealed class RecoveryKitPolicyTests
{
    [Fact]
    public void PendingIsNeitherApprovedNorRefused()
    {
        Assert.Equal(OwnerDecisionStatus.Pending, RecoveryKitPolicy.Decision);
        Assert.Equal(RecoveryKitGate.PendingOwnerDecision, RecoveryKitPolicy.Gate);
        Assert.True(RecoveryKitPolicy.AwaitsDecision);

        Assert.False(RecoveryKitPolicy.RequiresVerifiedKit);
        Assert.False(RecoveryKitPolicy.BlocksNextStep);
        Assert.False(RecoveryKitPolicy.AllowsSkip);

        Assert.NotEqual(RecoveryKitStepState.MandatoryNoSkip, RecoveryKitPolicy.State);
        Assert.NotEqual(RecoveryKitStepState.SkipAllowedWithWarning, RecoveryKitPolicy.State);
    }

    [Fact]
    public void ThePendingGateIsDistinctFromBothDecidedGates()
    {
        Assert.NotEqual(RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Approved), RecoveryKitPolicy.Gate);
        Assert.NotEqual(RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Refused), RecoveryKitPolicy.Gate);
    }

    [Fact]
    public void OnlyAnApprovalTurnsTheMandatoryRuleOn()
    {
        var approved = RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Approved);

        Assert.Equal(RecoveryKitGate.VerifyBeforeContinuing, approved);
        Assert.NotEqual(RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Pending), approved);
    }

    [Fact]
    public void OnlyARefusalTurnsTheSkipPathOn()
    {
        var refused = RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Refused);

        Assert.Equal(RecoveryKitGate.SkippableWithWarning, refused);
        Assert.NotEqual(RecoveryKitPolicy.GateFor(OwnerDecisionStatus.Pending), refused);
    }

    [Fact]
    public void AnUndefinedStatusNeverSelectsAPolicy()
    {
        Assert.Equal(RecoveryKitGate.PendingOwnerDecision, RecoveryKitPolicy.GateFor((OwnerDecisionStatus)99));
    }
}
