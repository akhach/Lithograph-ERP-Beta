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

/// <summary>Serializes payouts of one authorization. The cancellation decision stays sealed.</summary>
public sealed class CustomerRefundEpoch
{
    public Guid DecisionId { get; set; }

    public int Epoch { get; set; }
}
