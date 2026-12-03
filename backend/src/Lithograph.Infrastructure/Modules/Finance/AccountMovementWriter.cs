using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Infrastructure.Modules.Finance;

/// <summary>The only construction path for a posted movement. Callers must already hold the account lock.</summary>
public static class AccountMovementWriter
{
    public static AccountMovement AddSalaryOutflow(LithographDbContext db, string purpose, Guid accountId, decimal amount,
        DateOnly businessOn, int sequence, Guid actorId, DateTimeOffset recordedAt) =>
        AddStandalone(db, purpose, AccountMovementDirection.Out, accountId, amount, businessOn, sequence, actorId, recordedAt);

    public static AccountMovement AddLoan(LithographDbContext db, string direction, Guid accountId, decimal amount,
        DateOnly businessOn, int sequence, Guid actorId, DateTimeOffset recordedAt) =>
        AddStandalone(db, LoanEvent.Purpose, direction, accountId, amount, businessOn, sequence, actorId, recordedAt);

    private static AccountMovement AddStandalone(LithographDbContext db, string purpose, string direction, Guid accountId,
        decimal amount, DateOnly businessOn, int sequence, Guid actorId, DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(), AccountId = accountId, Amount = amount, Currency = AccountRules.Amd,
            Purpose = purpose, Direction = direction, BusinessOn = businessOn,
            PostingSequence = sequence, ActorUserId = actorId, RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddReimbursementPayout(
        LithographDbContext db, Guid reimbursementId, Guid accountId, decimal amount, DateOnly businessOn,
        int sequence, Guid actorId, DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            ReimbursementId = reimbursementId,
            Purpose = ReimbursementPayoutRules.Purpose,
            Direction = AccountMovementDirection.Out,
            Currency = AccountRules.Amd,
            Amount = amount,
            BusinessOn = businessOn,
            PostingSequence = sequence,
            ActorUserId = actorId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement Add(
        LithographDbContext db,
        Guid accountId,
        Guid transferId,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = transferId,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            SupplierPaymentCorrectionId = null,
            LegRole = null,
            Direction = direction,
            Purpose = TransferRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = correctionId,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            SupplierPaymentCorrectionId = null,
            LegRole = legRole,
            Direction = direction,
            Purpose = CorrectionRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddReceipt(
        LithographDbContext db,
        Guid accountId,
        Guid receiptId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = receiptId,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            LegRole = null,
            Direction = AccountMovementDirection.In,
            Purpose = ReceiptRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddReceiptOffset(
        LithographDbContext db,
        Guid accountId,
        Guid receiptCorrectionId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = receiptCorrectionId,
            SupplierPaymentId = null,
            LegRole = ReceiptCorrectionRules.Offset,
            Direction = AccountMovementDirection.Out,
            Purpose = ReceiptCorrectionRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierPayment(
        LithographDbContext db,
        Guid accountId,
        Guid paymentId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = paymentId,
            SupplierPaymentCorrectionId = null,
            LegRole = null,
            Direction = AccountMovementDirection.Out,
            Purpose = SupplierPaymentRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierPaymentCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            SupplierPaymentCorrectionId = correctionId,
            LegRole = legRole,
            Direction = direction,
            Purpose = SupplierPaymentCorrectionRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierAdvance(
        LithographDbContext db,
        Guid accountId,
        Guid advanceId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            SupplierPaymentCorrectionId = null,
            SupplierAdvanceId = advanceId,
            SupplierAdvanceCorrectionId = null,
            LegRole = null,
            Direction = AccountMovementDirection.Out,
            Purpose = SupplierAdvanceRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierAdvanceCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            TransferId = null,
            CorrectionId = null,
            ReceiptId = null,
            ReceiptCorrectionId = null,
            SupplierPaymentId = null,
            SupplierPaymentCorrectionId = null,
            SupplierAdvanceId = null,
            SupplierAdvanceCorrectionId = correctionId,
            LegRole = legRole,
            Direction = direction,
            Purpose = SupplierAdvanceCorrectionRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierRefund(
        LithographDbContext db,
        Guid accountId,
        Guid refundId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = AccountMovementDirection.In,
            Purpose = SupplierRefundRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            SupplierRefundId = refundId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddExpenseAdvance(
        LithographDbContext db,
        Guid accountId,
        Guid advanceId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = AccountMovementDirection.Out,
            Purpose = ExpenseAdvanceRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            ExpenseAdvanceId = advanceId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddExpenseAdvanceReturn(
        LithographDbContext db,
        Guid accountId,
        Guid returnId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = AccountMovementDirection.In,
            Purpose = ExpenseAdvanceReturnRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            ExpenseAdvanceReturnId = returnId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddCustomerRefund(
        LithographDbContext db,
        Guid accountId,
        Guid refundId,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = AccountMovementDirection.Out,
            Purpose = CustomerRefundRules.Purpose,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            CustomerRefundId = refundId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddSupplierRefundCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = direction,
            Purpose = SupplierRefundCorrectionRules.Purpose,
            LegRole = legRole,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            SupplierRefundCorrectionId = correctionId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddCustomerRefundCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = direction,
            Purpose = CustomerRefundCorrectionRules.Purpose,
            LegRole = legRole,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            CustomerRefundCorrectionId = correctionId,
        };
        db.Movements.Add(movement);
        return movement;
    }

    public static AccountMovement AddReimbursementPayoutCorrection(
        LithographDbContext db,
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        string currency,
        DateOnly businessOn,
        int postingSequence,
        Guid actorUserId,
        DateTimeOffset recordedAt)
    {
        var movement = new AccountMovement
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            Direction = direction,
            Purpose = ReimbursementPayoutCorrectionRules.Purpose,
            LegRole = legRole,
            Amount = amount,
            Currency = currency,
            BusinessOn = businessOn,
            PostingSequence = postingSequence,
            ActorUserId = actorUserId,
            RecordedAt = recordedAt,
            ReimbursementPayoutCorrectionId = correctionId,
        };
        db.Movements.Add(movement);
        return movement;
    }
}
