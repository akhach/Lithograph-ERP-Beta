using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class ReceiptRules
{
    public const string Command = "finance.record_customer_receipt";

    public const string Resource = "customer-receipt";

    public const string Purpose = "customer_receipt";

    public const string Source = "receipt";

    public const string Label = "Customer receipt";

    public const string Unapplied = "Unapplied";

    public const string RefundCommitment = "Refund commitment";

    public const string Declaration = "The money was received into this account on this date.";

    public const int NoteMax = 500;

    public const string ConfirmationMessage = "Confirm that the money was received into this account on this date.";

    public const string CustomerMessage = "Choose the company or the personal client.";

    public const string RepresentativeMessage = "A representative is not a personal customer unless that contact is also a client.";

    public const string AccountMessage = "Choose an existing account.";

    public const string NotFoundMessage = "This receipt could not be matched.";

    public const string BelowZeroMessage = "This receipt would take the account below zero.";

    public const string AboveCeilingMessage = "This receipt would take the account above 9,999,999,999,999,999 AMD.";

    public const string OpeningDateMessage = "Enter a business date on or after the account's opening date.";
}

public static class ReceiptCorrectionRules
{
    public const string Command = "finance.correct_customer_receipt";

    public const string Resource = "receipt-correction";

    public const string Purpose = "receipt_correction";

    public const string Offset = "offset";

    public const string NotFoundMessage = "This receipt correction could not be matched.";

    public const string AllocatedMessage = "An allocated receipt cannot be corrected on this path.";

    public const string BelowZeroMessage = "This correction would take the account below zero.";

    public const string AboveCeilingMessage = "This correction would take the account above 9,999,999,999,999,999 AMD.";

    public const string AllocationRemainsMessage = "Release the allocations on this receipt before correcting it.";

    /// <summary>
    /// A caller that has not loaded the allocation plan still fails closed.
    /// The receipt correction command restates the real net instead of calling this with zero.
    /// </summary>
    public const int M4aNetAllocation = 0;

    public static void RejectAllocated(int netAllocation)
    {
        if (netAllocation != 0)
        {
            throw new InvalidOperationException(AllocatedMessage);
        }
    }
}

/// <summary>Money already received from one customer into one account. Allocation is separate history.</summary>
public sealed class CustomerReceipt : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? AccountId { get; set; }

    public Guid? CustomerCompanyId { get; set; }

    public Guid? CustomerContactId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public string? Note { get; set; }

    public string Declaration { get; set; } = ReceiptRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>
/// One immutable correction of an unallocated receipt. A replacement is a new receipt row.
/// The offset is bookkeeping for the recording mistake. It is not a refund.
/// </summary>
public sealed class ReceiptCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid TargetReceiptId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string Declaration { get; set; } = CorrectionRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    public Guid? ReplacementReceiptId { get; set; }

    public Guid? ReplacementAccountId { get; set; }

    public Guid? ReplacementCustomerCompanyId { get; set; }

    public Guid? ReplacementCustomerContactId { get; set; }

    public decimal? ReplacementAmount { get; set; }

    public DateOnly? ReplacementBusinessOn { get; set; }

    public string? ReplacementNote { get; set; }

    public bool FinishedWorkLeftOutstanding { get; set; }
}
