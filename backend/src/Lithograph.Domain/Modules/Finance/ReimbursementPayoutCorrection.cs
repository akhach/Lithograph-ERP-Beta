namespace Lithograph.Domain.Modules.Finance;

public static class ReimbursementPayoutCorrectionRules
{
    public const string Command = "finance.correct_reimbursement_payout";

    public const string Resource = "reimbursement-payout-correction";

    public const string Purpose = "reimbursement_payout_correction";

    public const string Offset = "offset";

    public const string Replacement = "replacement";

    public const string PermissionMessage =
        "Correcting a reimbursement payout requires the Director role, permission to view accounts, and permission to view employee money.";

    public const string TargetMessage = "Choose the current reimbursement-payout record.";

    public const string ReimbursementMessage = "A reimbursement-payout correction cannot change the approved reimbursement.";

    public const string VoidFactsMessage = "A void has no replacement facts.";

    public const string OverRemainingMessage = "This replacement is more than the unpaid reimbursement.";

    public const string NotFoundMessage = "This reimbursement-payout correction could not be matched.";

    public const string ShapeMessage = "A reimbursement-payout correction does not match its movements.";

    public const string StaleTargetMessage = "This reimbursement payout was already corrected.";
}

/// <summary>
/// One append-only correction of an employee reimbursement payout. The original payout stays sealed.
/// The offset is not an economic entry. Real money returned by an employee is not this correction.
/// </summary>
public sealed class ReimbursementPayoutCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? TargetPayoutId { get; set; }

    public Guid? TargetCorrectionId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string Declaration { get; set; } = CorrectionRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    public Guid? ReplacementAccountId { get; set; }

    public decimal? ReplacementAmount { get; set; }

    public string? ReplacementCurrency { get; set; }

    public DateOnly? ReplacementBusinessOn { get; set; }
}
