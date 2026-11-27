using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class AllocationRules
{
    public const string Command = "finance.allocate_customer_receipt";

    public const string Allocate = "allocate";

    public const string Release = "release";

    public const string Correction = "correction";

    public const string PriceChange = "price_change";

    public const string RefundCommitment = "refund_commitment";

    public const string DecisionCommand = "finance.decide_cancellation";

    public const string DecisionResource = "cancellation_decision";

    public const string RetainedMessage = "Enter a whole AMD amount from zero through the current receivable.";

    public const string ConfirmMessage = "Confirm the cancellation decision.";

    public const string StaleMessage = "This cancellation decision changed. Review it again.";

    public const string NotCancelledMessage = "This work is not cancelled.";

    public const string NotPendingMessage = "This cancellation has no pending treatment.";

    public const string ChildMessage = "A project order has no cancellation decision.";

    public const string NoReceivableMessage = "This work has no receivable.";

    public const string AlreadyDecidedMessage = "This cancellation treatment is already decided.";

    public const string CommittedReceiptMessage = "This receipt is committed to a customer refund.";

    public const string NoMovementMessage = "No money moves.";

    public const string RefundNotPaidMessage = "This refund has not been paid.";

    public const string NoRefundAuthorizedMessage = "No refund was authorized.";

    public const string NotCreditMessage = "The excess is due to the customer. It is not unapplied credit.";

    public const string BelowAllocatedMessage = "This price is below the amount already allocated to this work.";

    public const string CreditRequiredMessage = "Confirm the unapplied credit before approving this price.";

    public const string CreditStaleMessage = "This credit release changed. Review it again before approving the price.";

    public const string CreditStatement = "The excess will remain as unapplied credit for this customer. No refund will be recorded.";

    public const string CreditNoMovement = "No money moves.";

    public const string OverReceiptMessage = "This allocation is more than the unapplied receipt.";

    public const string OverObligationMessage = "This allocation is more than the remaining obligation.";

    public const string CustomerMessage = "This receipt and this obligation are not for the same customer.";

    public const string PendingMessage = "This obligation is waiting for cancellation treatment.";

    public const string PairFloorMessage = "A receipt cannot release more than it allocated to one receivable.";

    public const string CurrentMessage = "Only the current receipt can be allocated.";

    public const string ObligationMessage = "Choose a receivable for this customer.";

    public const string NameAllocationsMessage = "Name the allocations this amount still covers.";

    public const string CustomerChangeMessage = "A customer change releases the original allocations. It does not move them.";

    public const string OutstandingMessage = "Confirm that finished work would be left outstanding. This does not mark the work unpaid or reopen production.";

    public const string NoCustomerMessage = "This work has no customer.";

    public const string LinesMessage = "Name at least one allocation.";
}

/// <summary>
/// One append-only allocation effect. A later change adds another row.
/// The net on a receipt and obligation is the sum of these deltas.
/// </summary>
public sealed class ReceiptAllocation : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ReceiptId { get; set; }

    public Guid ObligationId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public decimal Delta { get; set; }

    public long PostingSequence { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
