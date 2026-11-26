namespace Lithograph.Domain.Modules.Finance;

public static class SupplierRefundRules
{
    public const string Command = "finance.record_supplier_refund";

    public const string Resource = "supplier-refund";

    public const string Purpose = "supplier_refund";

    public const string Source = "supplier_refund";

    public const string Label = "Supplier refund";

    public const string PermissionMessage =
        "Recording a supplier refund requires permission to record it, to view accounts, and to read purchases.";

    public const string AdvanceMessage = "Choose a supplier advance.";

    public const string SupplierMessage = "A supplier refund cannot name a supplier.";

    public const string PurchaseMessage = "A supplier refund cannot name a purchase.";

    public const string OverAvailableMessage = "This refund is more than the advance still available.";

    public const string NotFoundMessage = "This supplier refund could not be matched.";

    public const string AgreementMessage = "A supplier refund does not match its movement.";
}

public static class SupplierRefundCorrectionRules
{
    public const string Command = "finance.correct_supplier_refund";

    public const string Resource = "supplier-refund-correction";

    public const string Purpose = "supplier_refund_correction";

    public const string Offset = "offset";

    public const string Replacement = "replacement";

    public const string PermissionMessage =
        "Correcting a supplier refund requires the Director role, permission to view accounts, and permission to read purchases.";

    public const string TargetMessage = "Choose the current supplier-refund record.";

    public const string OverAvailableMessage = "This replacement is more than the advance still available.";

    public const string VoidFactsMessage = "A void has no replacement facts.";

    public const string NotFoundMessage = "This supplier-refund correction could not be matched.";

    public const string ShapeMessage = "A supplier-refund correction does not match its movements.";
}

/// <summary>
/// Money a supplier has already sent back against one existing advance.
/// The row is sealed. The supplier stays the company stored on that advance.
/// </summary>
public sealed class SupplierRefund : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AdvanceId { get; set; }

    public Guid AccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>
/// One append-only correction of a supplier refund. The original refund stays sealed.
/// The offset is not an economic entry. This is not a customer refund.
/// </summary>
public sealed class SupplierRefundCorrection : IImmutablePosting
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
