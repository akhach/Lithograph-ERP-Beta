namespace Lithograph.Domain.Modules.Finance;

public static class CustomerRefundRules
{
    public const string Command = "finance.record_customer_refund";

    public const string Resource = "customer-refund";

    public const string Purpose = "customer_refund";

    public const string Source = "customer_refund";

    public const string Label = "Customer refund";

    public const string RecordedMessage =
        "This records money already paid back. It does not instruct a bank to send money.";

    public const string PermissionMessage =
        "Recording a customer refund requires permission to record it, to view accounts, to view customer money, and to view the work.";

    public const string DecisionMessage = "Choose a cancellation decision.";

    public const string OverRemainingMessage = "This refund is more than the amount still to refund.";

    public const string NotBackedMessage = "A customer refund must be backed by the committed receipts.";

    public const string NotFoundMessage = "This customer refund could not be matched.";

    public const string AgreementMessage = "A customer refund does not match its movement.";

    public const string ExceedsAuthorizationMessage = "A customer refund cannot exceed the amount still to refund.";

    public const string MissingSerialMessage = "A customer refund has no authorization serial.";
}

/// <summary>
/// Money already paid back to the customer against one sealed cancellation decision.
/// The decision stays unchanged. This is not a supplier refund.
/// </summary>
public sealed class CustomerRefund : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid DecisionId { get; set; }

    public Guid AccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

public static class CustomerRefundCorrectionRules
{
    public const string Command = "finance.correct_customer_refund";

    public const string Resource = "customer-refund-correction";

    public const string Purpose = "customer_refund_correction";

    public const string Offset = "offset";

    public const string Replacement = "replacement";

    public const string PermissionMessage =
        "Correcting a customer refund requires the Director role, permission to view accounts, permission to view customer money, and permission to view the work.";

    public const string TargetMessage = "Choose the current customer-refund record.";

    public const string DecisionMessage = "A customer-refund correction cannot change the cancellation decision.";

    public const string VoidFactsMessage = "A void has no replacement facts.";

    public const string OverRemainingMessage = "This replacement is more than the amount still to refund.";

    public const string NotFoundMessage = "This customer-refund correction could not be matched.";

    public const string ShapeMessage = "A customer-refund correction does not match its movements.";
}

/// <summary>
/// One append-only correction of a customer-refund payout. The original payout stays sealed.
/// The offset is not an economic entry. Money the customer sends back later is not this correction.
/// </summary>
public sealed class CustomerRefundCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? TargetRefundId { get; set; }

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

/// <summary>Serializes payouts of one authorization. The cancellation decision stays sealed.</summary>
public sealed class CustomerRefundEpoch
{
    public Guid DecisionId { get; set; }

    public int Epoch { get; set; }
}
