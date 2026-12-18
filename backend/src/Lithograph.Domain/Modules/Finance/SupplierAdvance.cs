using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class SupplierAdvanceRules
{
    public const string Command = "finance.record_supplier_advance";

    public const string Resource = "supplier-advance";

    public const string Purpose = "supplier_advance";

    public const string Source = "supplier_advance";

    public const string Label = "Supplier advance";

    public const string PermissionMessage =
        "Recording a supplier advance requires permission to record it, to view accounts, and to read purchases.";

    public const string SupplierMessage = "Choose an active supplier company.";

    public const string NotFoundMessage = "This supplier advance could not be matched.";

    public const string AgreementMessage = "A supplier advance does not match its movement.";

    public const string BelowAppliedMessage =
        "This correction would reduce the advance below the amount still applied.";

    public const string BelowClaimsMessage =
        "This correction would reduce the advance below the amount still applied and already refunded.";

    public const string ExceedsAdvanceMessage = "Supplier advance applications exceed the advance.";
}

public static class SupplierAdvanceApplicationRules
{
    public const string Command = "finance.apply_supplier_advance";

    public const string Resource = "supplier-advance-application";

    public const string PermissionMessage =
        "Applying a supplier advance requires permission to apply it and to read the purchase.";

    public const string OverAdvanceMessage = "This application is more than the advance still available.";

    public const string OverPayableMessage = "This application is more than the amount still owed.";

    public const string UnrelatedMessage = "This purchase belongs to a different supplier.";

    public const string NotFoundMessage = "This supplier-advance application could not be matched.";
}

public static class SupplierAdvanceReleaseRules
{
    public const string Command = "finance.release_supplier_advance_application";

    public const string Resource = "supplier-advance-release";

    public const string PermissionMessage =
        "Releasing a supplier-advance application requires the Director role and permission to read the purchase.";

    public const string AlreadyReleasedMessage = "This application is already released.";

    public const string OverApplicationMessage =
        "This release is more than the amount still applied from this application.";
}

public static class SupplierAdvanceCorrectionRules
{
    public const string Command = "finance.correct_supplier_advance";

    public const string Resource = "supplier-advance-correction";

    public const string Purpose = "supplier_advance_correction";

    public const string Offset = "offset";

    public const string Replacement = "replacement";

    public const string PermissionMessage =
        "Correcting a supplier advance requires the Director role, permission to view accounts, and permission to read purchases.";

    public const string TargetMessage = "Choose the current supplier-advance record.";

    public const string PurchaseMessage = "A supplier-advance correction cannot name a purchase.";

    public const string SupplierMessage = "A supplier-advance correction cannot name a supplier.";

    public const string VoidFactsMessage = "A void has no replacement facts.";

    public const string NotFoundMessage = "This supplier-advance correction could not be matched.";

    public const string ShapeMessage = "A supplier-advance correction does not match its movements.";
}

/// <summary>
/// Money already paid to a supplier company before a purchase exists.
/// The row is sealed. Applying it is a separate record and posts no movement.
/// </summary>
public sealed class SupplierAdvance : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid SupplierId { get; set; }

    public Guid? AccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Serializes applications of one advance. The advance row itself stays sealed.</summary>
public sealed class SupplierAdvanceEpoch
{
    public Guid AdvanceId { get; set; }

    public int Epoch { get; set; }
}

/// <summary>One application of an existing advance to one purchase. It is sealed and posts no movement.</summary>
public sealed class SupplierAdvanceApplication : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AdvanceId { get; set; }

    public Guid PurchaseId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>A release of part or all of one application. It posts no movement.</summary>
public sealed class SupplierAdvanceRelease : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid ApplicationId { get; set; }

    public Guid AdvanceId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string Declaration { get; set; } = CorrectionRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>
/// One immutable correction of a supplier advance. The original advance stays sealed.
/// A void or replacement is not a supplier refund.
/// </summary>
public sealed class SupplierAdvanceCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? TargetAdvanceId { get; set; }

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
