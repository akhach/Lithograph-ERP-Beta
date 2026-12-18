using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Finance;
using Npgsql;

namespace Lithograph.Infrastructure.Platform;

/// <summary>
/// Translates the finance trigger messages this installation raises.
/// An unrecognized P0001 stays a database rejection. The response never includes the driver text.
/// </summary>
internal static class FinanceTriggerRejections
{
    public static Exception Translate(PostgresException postgres) =>
        postgres.MessageText switch
        {
            ReimbursementPayoutRules.OverRemaining =>
                RequestException.Validation("amount", ReimbursementPayoutRules.OverRemaining),
            "A cancellation-pending receivable accepts no new allocation." =>
                RequestException.Validation("keptAllocations", AllocationRules.PendingMessage),
            "Receipt allocations exceed the receipt." =>
                RequestException.Validation("allocations", AllocationRules.OverReceiptMessage),
            "Receivable allocations exceed the obligation." =>
                RequestException.Validation("allocations", AllocationRules.OverObligationMessage),
            "A receipt cannot release more than it allocated to one receivable." =>
                RequestException.Validation("allocations", AllocationRules.PairFloorMessage),
            "An allocation must use the same customer." =>
                RequestException.Validation("allocations", AllocationRules.CustomerMessage),
            "A superseded receipt cannot keep an allocation." =>
                RequestException.Validation("targetReceiptId", AllocationRules.CurrentMessage),
            "A receipt correction cannot leave an allocation on the corrected receipt." =>
                RequestException.Validation("targetReceiptId", ReceiptCorrectionRules.AllocationRemainsMessage),
            "A receivable cannot fall below its allocations or below zero." =>
                RequestException.Validation("amount", AllocationRules.BelowAllocatedMessage),
            "Supplier payments exceed the payable." =>
                RequestException.Validation("amount", SupplierPaymentRules.ExceedsPayableMessage),
            "Historical payments exceed the original document total." =>
                RequestException.Validation("amount", postgres.MessageText),
            "Opening amount is below effective settlements." or "Principal payment exceeds remaining principal." =>
                RequestException.Validation("amount", postgres.MessageText),
            "Supplier advance applications exceed the advance." =>
                RequestException.Validation("amount", SupplierAdvanceRules.ExceedsAdvanceMessage),
            "This correction would reduce the advance below the amount still applied." =>
                RequestException.Validation("amount", SupplierAdvanceRules.BelowAppliedMessage),
            "This correction would reduce the advance below the amount still applied and already refunded." =>
                RequestException.Validation("amount", SupplierAdvanceRules.BelowClaimsMessage),
            "This refund is more than the advance still available." =>
                RequestException.Validation("amount", SupplierRefundRules.OverAvailableMessage),
            "This replacement is more than the advance still available." =>
                RequestException.Validation("amount", SupplierRefundCorrectionRules.OverAvailableMessage),
            "This release is more than the amount still applied from this application." =>
                RequestException.Validation("amount", SupplierAdvanceReleaseRules.OverApplicationMessage),
            _ => postgres,
        };
}
