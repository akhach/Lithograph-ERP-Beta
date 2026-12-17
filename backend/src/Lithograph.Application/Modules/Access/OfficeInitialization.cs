namespace Lithograph.Application.Modules.Access;

public enum ProvisioningEvidence
{
    Unknown,
    ConfirmedNew,
    Existing,
    Contradictory,
}

public enum AccessInitialization
{
    Unknown,
    RowAbsent,
    Uninitialized,
    Initialized,
    Partial,
}

public enum SetupCompletion
{
    Unknown,
    NoOutstandingAttempt,
    Committed,
    Uncertain,
}

public enum InstallationPrerequisites
{
    Unknown,
    Rejected,
    PairingFailed,
    VerifiedThroughSchema,
}

// A coherent read, not persistence or a public response. Count distinct active users
// assigned the system DIRECTOR role (DirectorMembership), never permission holders.
public sealed record OfficeInitializationFacts(
    ProvisioningEvidence Provisioning,
    AccessInitialization State,
    int? UserCount,
    int? ActiveProtectedDirectorCount,
    SetupCompletion Completion)
{
    public override string ToString() => nameof(OfficeInitializationFacts);
}

// No operational reader is registered in D3b. A future reader must supply authoritative
// evidence for the same installation, not the legacy RequiresSetup flag.
public interface IOfficeInitializationReader
{
    ValueTask<(InstallationPrerequisites Prerequisites, OfficeInitializationFacts? Facts)> ReadAsync(CancellationToken cancellationToken);
}

internal enum SetupContext
{
    Unknown,
    OrdinaryApplication,
    LocalTechnicalPreparation,
    SeparatelyAuthorizedLocalSetup,
}

internal enum InitializationDecision
{
    Unavailable,
    Blocked,
    ReconciliationRequired,
    ProtectedSetupRequired,
    EligibleForProtectedSetupOnly,
    Initialized,
}

public static class OfficeInitialization
{
    public static bool SatisfiesServicePrerequisite(InstallationPrerequisites prerequisites, OfficeInitializationFacts? facts) =>
        Evaluate(prerequisites, facts, SetupContext.OrdinaryApplication) == InitializationDecision.Initialized;

    public static bool EligibleForLocalSetup(InstallationPrerequisites prerequisites, OfficeInitializationFacts? facts) =>
        Evaluate(prerequisites, facts, SetupContext.SeparatelyAuthorizedLocalSetup) == InitializationDecision.EligibleForProtectedSetupOnly;

    // Classification only. Never invokes setup, grants authority, or authorizes a retry.
    internal static InitializationDecision Evaluate(
        InstallationPrerequisites prerequisites, OfficeInitializationFacts? facts, SetupContext context)
    {
        if (facts?.Completion == SetupCompletion.Uncertain)
        {
            // Includes cancellation or response loss after possible submission. Only a
            // separate authoritative reconciliation can establish a new set of facts.
            return InitializationDecision.ReconciliationRequired;
        }

        if (context is not (SetupContext.OrdinaryApplication or SetupContext.LocalTechnicalPreparation or SetupContext.SeparatelyAuthorizedLocalSetup)
            || prerequisites == InstallationPrerequisites.Unknown || facts is null
            || facts.Provisioning == ProvisioningEvidence.Unknown || facts.State == AccessInitialization.Unknown
            || facts.Completion == SetupCompletion.Unknown
            || facts.UserCount is not int users || facts.ActiveProtectedDirectorCount is not int directors)
        {
            return InitializationDecision.Unavailable;
        }

        if (prerequisites != InstallationPrerequisites.VerifiedThroughSchema || users < 0 || directors < 0 || directors > users)
        {
            return InitializationDecision.Blocked;
        }

        if (facts.Provisioning == ProvisioningEvidence.Existing && facts.State == AccessInitialization.Initialized
            && facts.Completion is SetupCompletion.NoOutstandingAttempt or SetupCompletion.Committed && directors > 0)
        {
            return InitializationDecision.Initialized;
        }

        if (facts.Provisioning == ProvisioningEvidence.ConfirmedNew
            && facts.State is AccessInitialization.RowAbsent or AccessInitialization.Uninitialized
            && facts.Completion == SetupCompletion.NoOutstandingAttempt && users == 0)
        {
            return context == SetupContext.SeparatelyAuthorizedLocalSetup
                ? InitializationDecision.EligibleForProtectedSetupOnly
                : InitializationDecision.ProtectedSetupRequired;
        }

        return InitializationDecision.Blocked;
    }
}
