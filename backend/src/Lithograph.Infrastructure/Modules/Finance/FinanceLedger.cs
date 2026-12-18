using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed record FinanceSnapshot(
    IReadOnlyList<LedgerMovement> Movements,
    IReadOnlyList<LedgerTransfer> Transfers,
    IReadOnlyList<LedgerCorrection> Corrections,
    IReadOnlyList<LedgerReceipt> Receipts,
    IReadOnlyList<LedgerReceiptCorrection> ReceiptCorrections,
    IReadOnlyList<LedgerPayment> SupplierPayments,
    IReadOnlyList<LedgerSupplierPaymentCorrection> SupplierPaymentCorrections,
    IReadOnlyList<LedgerPayment> SupplierAdvances,
    IReadOnlyList<LedgerSupplierPaymentCorrection> SupplierAdvanceCorrections,
    IReadOnlyList<LedgerPayment> SupplierRefunds,
    IReadOnlyList<LedgerSupplierPaymentCorrection> SupplierRefundCorrections,
    IReadOnlyList<LedgerPayment> CustomerRefunds,
    IReadOnlyList<LedgerSupplierPaymentCorrection> CustomerRefundCorrections,
    IReadOnlyList<LedgerPayment> ReimbursementPayouts,
    IReadOnlyList<LedgerSupplierPaymentCorrection> ReimbursementPayoutCorrections);

public static class FinanceLedger
{
    public static async Task<FinanceSnapshot> LoadAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> accountIds,
        CancellationToken cancellationToken)
    {
        var movements = accountIds.Count == 0
            ? []
            : await db.Movements.AsNoTracking()
                .Where(movement => accountIds.Contains(movement.AccountId))
                .ToListAsync(cancellationToken);
        var transferSeeds = movements
            .Where(movement => movement.TransferId is not null)
            .Select(movement => movement.TransferId!.Value)
            .ToArray();
        var transferCorrectionSeeds = movements
            .Where(movement => movement.CorrectionId is not null)
            .Select(movement => movement.CorrectionId!.Value)
            .ToArray();
        var corrections = await CorrectionChains.TransfersTouchingAsync(db, transferSeeds, transferCorrectionSeeds, cancellationToken);
        var transferIds = transferSeeds
            .Concat(corrections.Where(correction => correction.TargetTransferId is not null).Select(correction => correction.TargetTransferId!.Value))
            .Distinct()
            .ToArray();
        var transfers = transferIds.Length == 0
            ? []
            : await db.Transfers.AsNoTracking()
                .Where(transfer => transferIds.Contains(transfer.Id))
                .ToListAsync(cancellationToken);
        var receiptSeeds = movements
            .Where(movement => movement.ReceiptId is not null)
            .Select(movement => movement.ReceiptId!.Value)
            .ToArray();
        var receiptCorrectionSeeds = movements
            .Where(movement => movement.ReceiptCorrectionId is not null)
            .Select(movement => movement.ReceiptCorrectionId!.Value)
            .ToArray();
        var receiptCorrections = await CorrectionChains.ReceiptsTouchingAsync(db, receiptSeeds, receiptCorrectionSeeds, cancellationToken);
        var receiptIds = receiptSeeds
            .Concat(receiptCorrections.Select(correction => correction.TargetReceiptId))
            .Concat(receiptCorrections.Where(correction => correction.ReplacementReceiptId is not null).Select(correction => correction.ReplacementReceiptId!.Value))
            .Distinct()
            .ToArray();
        var receipts = receiptIds.Length == 0
            ? []
            : await db.Receipts.AsNoTracking()
                .Where(receipt => receiptIds.Contains(receipt.Id))
                .ToListAsync(cancellationToken);
        var paymentSeeds = movements
            .Where(movement => movement.SupplierPaymentId is not null)
            .Select(movement => movement.SupplierPaymentId!.Value)
            .Distinct()
            .ToArray();
        var paymentCorrectionSeeds = movements
            .Where(movement => movement.SupplierPaymentCorrectionId is not null)
            .Select(movement => movement.SupplierPaymentCorrectionId!.Value)
            .Distinct()
            .ToArray();
        var supplierPaymentCorrections = await CorrectionChains.SupplierPaymentsTouchingAsync(
            db,
            paymentSeeds,
            paymentCorrectionSeeds,
            cancellationToken);
        var paymentIds = paymentSeeds
            .Concat(supplierPaymentCorrections.Where(correction => correction.TargetPaymentId is not null).Select(correction => correction.TargetPaymentId!.Value))
            .Distinct()
            .ToArray();
        var supplierPayments = paymentIds.Length == 0
            ? []
            : await db.SupplierPayments.AsNoTracking()
                .Where(payment => paymentIds.Contains(payment.Id))
                .ToListAsync(cancellationToken);
        var advanceSeeds = movements
            .Where(movement => movement.SupplierAdvanceId is not null)
            .Select(movement => movement.SupplierAdvanceId!.Value)
            .Distinct()
            .ToArray();
        var advanceCorrectionSeeds = movements
            .Where(movement => movement.SupplierAdvanceCorrectionId is not null)
            .Select(movement => movement.SupplierAdvanceCorrectionId!.Value)
            .Distinct()
            .ToArray();
        var supplierAdvanceCorrections = await CorrectionChains.SupplierAdvancesTouchingAsync(
            db,
            advanceSeeds,
            advanceCorrectionSeeds,
            cancellationToken);
        var advanceIds = advanceSeeds
            .Concat(supplierAdvanceCorrections.Where(correction => correction.TargetAdvanceId is not null).Select(correction => correction.TargetAdvanceId!.Value))
            .Distinct()
            .ToArray();
        var supplierAdvances = advanceIds.Length == 0
            ? []
            : await db.SupplierAdvances.AsNoTracking()
                .Where(advance => advanceIds.Contains(advance.Id))
                .ToListAsync(cancellationToken);
        var refundSeeds = movements
            .Where(movement => movement.SupplierRefundId is not null)
            .Select(movement => movement.SupplierRefundId!.Value)
            .Distinct()
            .ToArray();
        var refundCorrectionSeeds = movements
            .Where(movement => movement.SupplierRefundCorrectionId is not null)
            .Select(movement => movement.SupplierRefundCorrectionId!.Value)
            .Distinct()
            .ToArray();
        var supplierRefundCorrections = await CorrectionChains.SupplierRefundsTouchingAsync(
            db,
            refundSeeds,
            refundCorrectionSeeds,
            cancellationToken);
        var refundIds = refundSeeds
            .Concat(supplierRefundCorrections.Where(correction => correction.TargetRefundId is not null).Select(correction => correction.TargetRefundId!.Value))
            .Distinct()
            .ToArray();
        var supplierRefunds = refundIds.Length == 0
            ? []
            : await db.SupplierRefunds.AsNoTracking()
                .Where(refund => refundIds.Contains(refund.Id))
                .ToListAsync(cancellationToken);
        var customerRefundSeeds = movements
            .Where(movement => movement.CustomerRefundId is not null)
            .Select(movement => movement.CustomerRefundId!.Value)
            .Distinct()
            .ToArray();
        var customerRefundCorrectionSeeds = movements
            .Where(movement => movement.CustomerRefundCorrectionId is not null)
            .Select(movement => movement.CustomerRefundCorrectionId!.Value)
            .Distinct()
            .ToArray();
        var customerRefundCorrections = await CorrectionChains.CustomerRefundsTouchingAsync(
            db,
            customerRefundSeeds,
            customerRefundCorrectionSeeds,
            cancellationToken);
        var customerRefundIds = customerRefundSeeds
            .Concat(customerRefundCorrections.Where(correction => correction.TargetRefundId is not null).Select(correction => correction.TargetRefundId!.Value))
            .Distinct()
            .ToArray();
        var reimbursementPayoutCorrectionSeeds = movements
            .Where(movement => movement.ReimbursementPayoutCorrectionId is not null)
            .Select(movement => movement.ReimbursementPayoutCorrectionId!.Value)
            .Distinct()
            .ToArray();
        var reimbursementPayoutSeeds = movements
            .Where(movement => movement.Purpose == ReimbursementPayoutRules.Purpose)
            .Select(movement => movement.Id)
            .Distinct()
            .ToArray();
        var reimbursementPayoutCorrections = await CorrectionChains.ReimbursementPayoutsTouchingAsync(
            db,
            reimbursementPayoutSeeds,
            reimbursementPayoutCorrectionSeeds,
            cancellationToken);
        var reimbursementPayoutIds = reimbursementPayoutSeeds
            .Concat(reimbursementPayoutCorrections.Where(correction => correction.TargetPayoutId is not null).Select(correction => correction.TargetPayoutId!.Value))
            .Distinct()
            .ToArray();
        return new FinanceSnapshot(
            movements.Select(MapMovement).ToArray(),
            transfers.Select(MapTransfer).ToArray(),
            corrections.Select(MapCorrection).ToArray(),
            receipts.Select(MapReceipt).ToArray(),
            receiptCorrections.Select(MapReceiptCorrection).ToArray(),
            supplierPayments.Select(MapSupplierPayment).ToArray(),
            supplierPaymentCorrections.Select(MapSupplierPaymentCorrection).ToArray(),
            supplierAdvances.Select(MapSupplierAdvance).ToArray(),
            supplierAdvanceCorrections.Select(MapSupplierAdvanceCorrection).ToArray(),
            supplierRefunds.Select(MapSupplierRefund).ToArray(),
            supplierRefundCorrections.Select(MapSupplierRefundCorrection).ToArray(),
            await CustomerRefundsAsync(db, customerRefundIds, cancellationToken),
            customerRefundCorrections.Select(MapCustomerRefundCorrection).ToArray(),
            await ReimbursementPayoutsAsync(db, reimbursementPayoutIds, cancellationToken),
            reimbursementPayoutCorrections.Select(MapReimbursementPayoutCorrection).ToArray());
    }

    public static decimal Signed(FinanceSnapshot snapshot, Guid accountId) =>
        EffectiveHistory.SignedTotal(Entries(snapshot, accountId));

    internal static IReadOnlyList<EconomicEntry> Entries(FinanceSnapshot snapshot, Guid accountId) =>
        EffectiveHistory.ForAccount(
            accountId,
            snapshot.Movements,
            snapshot.Transfers,
            snapshot.Corrections,
            snapshot.Receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections,
            snapshot.ReimbursementPayouts,
            snapshot.ReimbursementPayoutCorrections);

    private static async Task<LedgerPayment[]> CustomerRefundsAsync(
        LithographDbContext db,
        Guid[] ids,
        CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return [];
        }

        var refunds = await db.CustomerRefunds.AsNoTracking()
            .Where(refund => ids.Contains(refund.Id))
            .ToListAsync(cancellationToken);
        return refunds.Select(refund => new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn)).ToArray();
    }

    private static async Task<LedgerPayment[]> ReimbursementPayoutsAsync(
        LithographDbContext db,
        Guid[] ids,
        CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return [];
        }

        var payouts = await db.Movements.AsNoTracking()
            .Where(movement => ids.Contains(movement.Id) && movement.Purpose == ReimbursementPayoutRules.Purpose)
            .ToListAsync(cancellationToken);
        return payouts.Select(movement => new LedgerPayment(movement.Id, movement.AccountId, movement.Amount, movement.BusinessOn)).ToArray();
    }

    private static LedgerMovement MapMovement(AccountMovement movement) =>
        new(
            movement.Id,
            movement.AccountId,
            movement.TransferId,
            movement.CorrectionId,
            movement.Direction,
            movement.Purpose,
            movement.LegRole,
            movement.Amount,
            movement.BusinessOn,
            movement.PostingSequence,
            movement.ReceiptId,
            movement.ReceiptCorrectionId,
            movement.SupplierPaymentId,
            movement.SupplierPaymentCorrectionId,
            movement.SupplierAdvanceId,
            movement.SupplierAdvanceCorrectionId,
            movement.SupplierRefundId,
            movement.SupplierRefundCorrectionId,
            movement.CustomerRefundId,
            movement.CustomerRefundCorrectionId,
            movement.ExpenseAdvanceId,
            movement.ExpenseAdvanceReturnId,
            movement.ReimbursementPayoutCorrectionId);

    private static LedgerSupplierPaymentCorrection MapCustomerRefundCorrection(CustomerRefundCorrection correction) =>
        new(
            correction.Id,
            correction.TargetRefundId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerSupplierPaymentCorrection MapReimbursementPayoutCorrection(ReimbursementPayoutCorrection correction) =>
        new(
            correction.Id,
            correction.TargetPayoutId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerPayment MapSupplierPayment(SupplierPayment payment) =>
        new(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn);

    private static LedgerPayment MapSupplierAdvance(SupplierAdvance advance) =>
        new(advance.Id, advance.AccountId!.Value, advance.Amount, advance.BusinessOn);

    private static LedgerPayment MapSupplierRefund(SupplierRefund refund) =>
        new(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn);

    private static LedgerSupplierPaymentCorrection MapSupplierRefundCorrection(SupplierRefundCorrection correction) =>
        new(
            correction.Id,
            correction.TargetRefundId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerSupplierPaymentCorrection MapSupplierAdvanceCorrection(SupplierAdvanceCorrection correction) =>
        new(
            correction.Id,
            correction.TargetAdvanceId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerSupplierPaymentCorrection MapSupplierPaymentCorrection(SupplierPaymentCorrection correction) =>
        new(
            correction.Id,
            correction.TargetPaymentId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerReceipt MapReceipt(CustomerReceipt receipt) =>
        new(receipt.Id, receipt.AccountId!.Value, receipt.Amount, receipt.BusinessOn);

    private static LedgerReceiptCorrection MapReceiptCorrection(ReceiptCorrection correction) =>
        new(correction.Id, correction.TargetReceiptId, correction.Action, correction.ReplacementReceiptId);

    private static LedgerTransfer MapTransfer(AccountTransfer transfer) =>
        new(transfer.Id, transfer.SourceAccountId, transfer.DestinationAccountId);

    private static LedgerCorrection MapCorrection(TransferCorrection correction) =>
        new(
            correction.Id,
            correction.TargetTransferId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementSourceAccountId,
            correction.ReplacementDestinationAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn);
}
