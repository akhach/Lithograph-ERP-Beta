using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class PersonalContributionRules
{
    public const string Command = "finance.confirm_personal_contribution";

    public const string Resource = "personal-contribution";

    public const string PermissionMessage =
        "Confirming a personal contribution requires an active Director, permission to confirm it, permission to view employee money, and permission to read the purchase.";

    public const string EmployeeMessage = "Choose an active employee.";

    public const string NotFoundMessage = "This personal contribution could not be matched.";

    public const string OverPayableMessage = "This contribution is more than the amount still owed.";

    public const string AgreementMessage = "A personal contribution does not match its reimbursement.";

    public const string TargetMessage = "A personal contribution must name that purchase payable.";
}

/// <summary>
/// One employee's own money applied to one purchase payable. It posts no movement.
/// The linked reimbursement is the same act and the same amount (A-FIN-63).
/// </summary>
public sealed class PersonalContribution : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public Guid PurchaseId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>The approved reimbursement due created with one personal contribution. Paying it is a later command.</summary>
public sealed class ApprovedReimbursement : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? ContributionId { get; set; }

    public Guid EmployeeId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public Guid ActorUserId { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
