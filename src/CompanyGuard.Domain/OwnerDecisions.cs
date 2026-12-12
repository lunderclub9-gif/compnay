namespace CompanyGuard.Domain;

public enum OwnerDecisionStatus
{
    Pending = 0,
    Approved = 1,
    Refused = 2,
}

/// <summary>A decision reserved to the owner (V1.2 §22.2). No default is assumed.</summary>
public sealed record OwnerDecision(string Id, string Title, OwnerDecisionStatus Status, string ConsequenceIfRefused);

/// <summary>
/// The single register of the seven owner decisions. Every one is PENDING. A feature that
/// depends on a decision reads this register and must not behave as if the decision were taken.
/// </summary>
public static class OwnerDecisions
{
    public const string PairingOverride = "D1";
    public const string RecoveryKitMandatory = "D2";
    public const string AutomaticIdleLock = "D3";
    public const string AndroidPlatform = "D4";
    public const string AdministratorPasswordReset = "D5";
    public const string OfficialPalette = "D6";
    public const string AdvancedSynchronisation = "D7";

    public static IReadOnlyList<OwnerDecision> All { get; } =
    [
        new(PairingOverride, "Un administrateur peut associer le téléphone d'un autre utilisateur", OwnerDecisionStatus.Pending, "L'association se fait uniquement avec le compte connecté."),
        new(RecoveryKitMandatory, "L'export du kit de récupération est obligatoire et ne peut pas être ignoré", OwnerDecisionStatus.Pending, "Une option « ignorer » existe, avec un avertissement rouge permanent."),
        new(AutomaticIdleLock, "Verrouillage automatique après inactivité", OwnerDecisionStatus.Pending, "Le verrouillage reste manuel."),
        new(AndroidPlatform, "Plateforme de l'application mobile (D4 doit être tranchée avant M2)", OwnerDecisionStatus.Pending, "L'authentification et l'appairage passent en version 1.1."),
        new(AdministratorPasswordReset, "Un administrateur peut réinitialiser le mot de passe d'un employé", OwnerDecisionStatus.Pending, "La réinitialisation exige le code de réinitialisation de l'employé."),
        new(OfficialPalette, "La palette Bleu Gardien devient l'identité officielle", OwnerDecisionStatus.Pending, "Une autre palette est adoptée. La structure des jetons ne change pas."),
        new(AdvancedSynchronisation, "Synchronisation avancée dans la version 1.0 (D7 doit être tranchée avant M5)", OwnerDecisionStatus.Pending, "La version 1.0 est repoussée de quatre semaines."),
    ];

    public static OwnerDecisionStatus StatusOf(string id) =>
        All.FirstOrDefault(decision => string.Equals(decision.Id, id, StringComparison.OrdinalIgnoreCase))?.Status
        ?? throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown owner decision.");

    public static bool IsApproved(string id) => StatusOf(id) == OwnerDecisionStatus.Approved;
}

/// <summary>State of the recovery-kit step in the first-run wizard.</summary>
public enum RecoveryKitStepState
{
    /// <summary>D2 is not decided, so neither the skip path nor the blocking path is built.</summary>
    PendingOwnerDecision = 0,
    SkipAllowedWithWarning = 1,
    MandatoryNoSkip = 2,
}

/// <summary>
/// How the first-run wizard may behave at the recovery-kit step. Three states, one per owner
/// decision outcome, and the pending state is a state of its own.
/// </summary>
public enum RecoveryKitGate
{
    /// <summary>D2 is not decided. Neither the blocking rule nor the skip rule is authorised.</summary>
    PendingOwnerDecision = 0,

    /// <summary>The owner approved a mandatory kit: the step does not continue until the kit is verified.</summary>
    VerifyBeforeContinuing = 1,

    /// <summary>The owner refused the mandatory kit: the step can be skipped, with a warning.</summary>
    SkippableWithWarning = 2,
}

/// <summary>
/// D2 isolation. The owner has not decided whether the recovery-kit export can be skipped.
/// This type is the only place that answers the question, and it answers "not decided" until
/// <see cref="OwnerDecisions"/> records a decision. The wizard therefore shows the step in a
/// neutral pending state instead of silently choosing a policy.
/// </summary>
public static class RecoveryKitPolicy
{
    public const string DecisionId = OwnerDecisions.RecoveryKitMandatory;

    public static OwnerDecisionStatus Decision => OwnerDecisions.StatusOf(DecisionId);

    public static RecoveryKitStepState State => Decision switch
    {
        OwnerDecisionStatus.Approved => RecoveryKitStepState.MandatoryNoSkip,
        OwnerDecisionStatus.Refused => RecoveryKitStepState.SkipAllowedWithWarning,
        _ => RecoveryKitStepState.PendingOwnerDecision,
    };

    public static RecoveryKitGate Gate => GateFor(Decision);

    /// <summary>Pure mapping from a decision to a gate. Only three inputs, no default.</summary>
    public static RecoveryKitGate GateFor(OwnerDecisionStatus status) => status switch
    {
        OwnerDecisionStatus.Approved => RecoveryKitGate.VerifyBeforeContinuing,
        OwnerDecisionStatus.Refused => RecoveryKitGate.SkippableWithWarning,
        _ => RecoveryKitGate.PendingOwnerDecision,
    };

    /// <summary>True only after the owner refused the mandatory export. Never true by default.</summary>
    public static bool AllowsSkip => Gate == RecoveryKitGate.SkippableWithWarning;

    /// <summary>True only after the owner approved the mandatory export. Never true by default.</summary>
    public static bool RequiresVerifiedKit => Gate == RecoveryKitGate.VerifyBeforeContinuing;

    /// <summary>True while D2 is undecided, so no step policy can be applied at all.</summary>
    public static bool AwaitsDecision => Gate == RecoveryKitGate.PendingOwnerDecision;

    /// <summary>True only when the owner approved the mandatory export. Never true by default.</summary>
    public static bool BlocksNextStep => RequiresVerifiedKit;
}
