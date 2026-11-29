using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class AccountMovementDirection
{
    public const string In = "in";

    public const string Out = "out";
}

public static class TransferRules
{
    public const string Command = "finance.transfer_between_accounts";

    public const string Resource = "transfer";

    public const string Purpose = "internal_transfer";

    public const string Declaration =
        "The money left the source account and arrived in the destination account on this date, with no fee.";

    public const int NoteMax = 500;

    public const string AmountMessage =
        "Enter a whole AMD amount from 1 through 999,999,999,999. Fractions are not rounded.";

    public const string DateMessage = "Enter the business date.";

    public const string FutureDateMessage = "Enter a business date on or before today.";

    public const string AccountMessage = "Choose an existing account.";

    public const string SameAccountMessage = "Choose two different accounts.";

    public const string ConfirmationMessage =
        "Confirm that the money left the source account and arrived in the destination account on this date, with no fee.";

    public const string NoteMessage = "Enter a note up to 500 characters.";

    public const string BelowZeroMessage = "This transfer would take the account below zero.";

    public const string AboveCeilingMessage = "This transfer would take the account above 9,999,999,999,999,999 AMD.";

    public static bool IsMovementAmount(decimal amount) =>
        amount == decimal.Truncate(amount) && amount >= AccountRules.MinimumMovement && amount <= AccountRules.MaximumMovement;
}

/// <summary>One immediate fee-free transfer. The row is the user's declaration, not a bank confirmation.</summary>
public sealed class AccountTransfer : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid SourceAccountId { get; set; }

    public Guid DestinationAccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public string? Note { get; set; }

    public string Declaration { get; set; } = TransferRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>One posted leg. Only <see cref="AccountMovementWriter"/> in Infrastructure constructs it.</summary>
public sealed class AccountMovement : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AccountId { get; set; }

    public Guid? TransferId { get; set; }

    public Guid? CorrectionId { get; set; }

    public Guid? ReceiptId { get; set; }

    public Guid? ReceiptCorrectionId { get; set; }

    public Guid? SupplierPaymentId { get; set; }

    public Guid? SupplierPaymentCorrectionId { get; set; }

    public Guid? SupplierAdvanceId { get; set; }

    public Guid? SupplierAdvanceCorrectionId { get; set; }

    public Guid? SupplierRefundId { get; set; }

    public Guid? SupplierRefundCorrectionId { get; set; }

    public Guid? CustomerRefundId { get; set; }

    public Guid? CustomerRefundCorrectionId { get; set; }

    public Guid? ExpenseAdvanceId { get; set; }

    public Guid? ExpenseAdvanceReturnId { get; set; }

    // For this purpose the sealed outgoing movement is itself the payout receipt.
    public Guid? ReimbursementId { get; set; }

    public Guid? ReimbursementPayoutCorrectionId { get; set; }

    public string? LegRole { get; set; }

    public string Direction { get; set; } = string.Empty;

    public string Purpose { get; set; } = TransferRules.Purpose;

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public int PostingSequence { get; set; }

    public Guid ActorUserId { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
