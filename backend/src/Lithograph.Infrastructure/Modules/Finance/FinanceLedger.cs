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
    IReadOnlyList<LedgerPayment> SupplierPayments);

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
        var paymentIds = movements
            .Where(movement => movement.SupplierPaymentId is not null)
            .Select(movement => movement.SupplierPaymentId!.Value)
            .Distinct()
            .ToArray();
        var supplierPayments = paymentIds.Length == 0
            ? []
            : await db.SupplierPayments.AsNoTracking()
                .Where(payment => paymentIds.Contains(payment.Id))
                .ToListAsync(cancellationToken);
        return new FinanceSnapshot(
            movements.Select(MapMovement).ToArray(),
            transfers.Select(MapTransfer).ToArray(),
            corrections.Select(MapCorrection).ToArray(),
            receipts.Select(MapReceipt).ToArray(),
            receiptCorrections.Select(MapReceiptCorrection).ToArray(),
            supplierPayments.Select(MapSupplierPayment).ToArray());
    }

    public static decimal Signed(FinanceSnapshot snapshot, Guid accountId) =>
        EffectiveHistory.SignedTotal(EffectiveHistory.ForAccount(
            accountId,
            snapshot.Movements,
            snapshot.Transfers,
            snapshot.Corrections,
            snapshot.Receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments));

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
            movement.SupplierPaymentId);

    private static LedgerPayment MapSupplierPayment(SupplierPayment payment) =>
        new(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn);

    private static LedgerReceipt MapReceipt(CustomerReceipt receipt) =>
        new(receipt.Id, receipt.AccountId, receipt.Amount, receipt.BusinessOn);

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
