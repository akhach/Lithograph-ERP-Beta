using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class SupplierPaymentRules
{
    public const string Command = "finance.record_supplier_payment";

    public const string Resource = "supplier-payment";

    public const string Purpose = "supplier_payment";

    public const string Source = "supplier_payment";

    public const string Label = "Supplier payment";

    public const string PermissionMessage =
        "Recording a supplier payment requires permission to record it, to view accounts, and to read the purchase.";

    public const string AccountMessage = "Choose an existing AMD cash or bank account.";

    public const string AmountMessage = "Enter a positive whole AMD amount.";

    public const string OverPaymentMessage = "This payment is more than the amount still owed.";

    public const string BelowAppliedMessage =
        "This correction would reduce the supplier total below the amount already paid.";

    public const string BelowZeroMessage = "This payment would take the account below zero.";

    public const string AboveCeilingMessage = "This payment would take the account above 9,999,999,999,999,999 AMD.";

    public const string NotFoundMessage = "This supplier payment could not be matched.";

    public const string AgreementMessage = "A supplier payment, its application and its movement must agree.";

    public const string ExceedsPayableMessage = "Supplier payments exceed the payable.";

    public const string SealedMessage = "A supplier payment cannot be changed.";
}

/// <summary>Money already paid from one AMD account. The row is not a bank instruction and cannot be edited.</summary>
public sealed class SupplierPayment : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public Guid PurchaseId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>The one payable this payment settles. The payable face amount stays unchanged.</summary>
public sealed class SupplierPaymentApplication : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid PaymentId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
