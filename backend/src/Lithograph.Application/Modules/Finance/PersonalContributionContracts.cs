using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface IPersonalContributions
{
    Task<PersonalContributionResponse> ConfirmAsync(
        Caller actor,
        PersonalContributionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PersonalContributionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<PersonalContributionResponse> ReadAsync(
        Caller actor,
        Guid contributionId,
        CancellationToken cancellationToken = default);

    Task<PersonalContributionEmployeePage> ListEmployeesAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw after the contribution and before the reimbursement leaves neither.</summary>
public interface IPersonalContributionFault
{
    void AfterContribution();
}

public sealed class NoPersonalContributionFault : IPersonalContributionFault
{
    public void AfterContribution()
    {
    }
}

public sealed record PersonalContributionInput(Guid? EmployeeId, Guid? PurchaseId, string? Amount);

public sealed record PersonalContributionResponse(
    Guid ContributionId,
    Guid ReimbursementId,
    Guid EmployeeId,
    Guid PurchaseId,
    string Amount,
    string Currency,
    string PayableRemaining,
    string ReimbursementDue);

public static class PersonalContributionValidation
{
    public static bool CanConfirm(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ConfirmPersonalContributionsCode)
        && actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode)
        && PurchaseValidation.CanRead(actor);

    public static bool CanRead(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewEmployeeMoneyCode);

    public static PersonalContributionDraft Normalize(PersonalContributionInput input)
    {
        if (input.EmployeeId is not Guid employeeId || employeeId == Guid.Empty)
        {
            throw RequestException.Validation("employeeId", PersonalContributionRules.EmployeeMessage);
        }

        if (input.PurchaseId is not Guid purchaseId || purchaseId == Guid.Empty)
        {
            throw RequestException.Validation("purchaseId", PersonalContributionRules.NotFoundMessage);
        }

        return new PersonalContributionDraft(
            employeeId,
            purchaseId,
            PurchaseValidation.RequirePositiveWhole(input.Amount, "amount"));
    }

    public static IdempotencyScope Scope(Guid actorId, Guid idempotencyKey, PersonalContributionDraft draft) =>
        new(
            actorId,
            PersonalContributionRules.Command,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["employeeId"] = draft.EmployeeId.ToString("D"),
                ["purchaseId"] = draft.PurchaseId.ToString("D"),
                ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            }),
            IdempotencyRecord.Financial);
}

public sealed record PersonalContributionDraft(Guid EmployeeId, Guid PurchaseId, decimal Amount);

public sealed record PersonalContributionEmployeeOption(Guid Id, string FullName);

public sealed record PersonalContributionEmployeePage(
    IReadOnlyList<PersonalContributionEmployeeOption> Items,
    int Page,
    int PageSize,
    int Total);
