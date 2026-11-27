using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class FinanceRules
{
    public const string CustomerReceivable = "customer_receivable";

    public const string SupplierPayable = "supplier_payable";

    public const string CancellationNone = "none";

    public const string CancellationPending = "pending";

    public const string CancellationResolved = "resolved";

    public const string CancellationDecisionReason = "Cancellation treatment";

    public const string OpeningReason = "Opening agreed price";

    public const string OpeningPayableReason = "Opening supplier payable";
}

/// <summary>A customer receivable for one standalone order. Later kinds reuse this row (A-PRC-07).</summary>
public sealed class Obligation
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid OwnerId { get; set; }

    public Guid? CustomerCompanyId { get; set; }

    public Guid? CustomerContactId { get; set; }

    public string Currency { get; set; } = string.Empty;

    public string CancellationTreatment { get; set; } = FinanceRules.CancellationNone;

    public DateTimeOffset? CancellationMarkedAt { get; set; }

    /// <summary>Database serialization token. Writers bump it; the application does not.</summary>
    public long AllocationEpoch { get; set; }

    /// <summary>Database serialization token for supplier payments and supplier-total adjustments.</summary>
    public long PaymentEpoch { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>One immutable change to an obligation. The obligation amount is the sum of these rows.</summary>
public sealed class ObligationAdjustment : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Delta { get; set; }

    public string Reason { get; set; } = string.Empty;

    public Guid? PriceVersionId { get; set; }

    public Guid? CorrectionId { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTimeOffset AdjustedAt { get; set; }

    public Guid IdempotencyKey { get; set; }
}

/// <summary>
/// One Director decision for a pending cancellation. It is the refund-due record.
/// A payout is a separate sealed row and does not change this decision.
/// </summary>
public sealed class CancellationDecision
{
    public Guid Id { get; set; }

    public Guid ObligationId { get; set; }

    public decimal RetainedAmount { get; set; }

    public decimal ReceivableBefore { get; set; }

    public decimal AllocatedBefore { get; set; }

    public decimal RefundDue { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset DecidedAt { get; set; }
}
