using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

/// <summary>
/// Walks one correction chain through the existing target and replacement indexes.
/// The query count is the chain depth, capped, and never the whole correction table.
/// </summary>
internal static class CorrectionChains
{
    public const int MaximumDepth = 64;

    public static Task<List<ReceiptCorrection>> ForReceiptAsync(
        LithographDbContext db,
        Guid receiptId,
        CancellationToken cancellationToken) =>
        ReceiptsTouchingAsync(db, [receiptId], [], cancellationToken);

    public static async Task<List<ReceiptCorrection>> ReceiptsTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> receiptIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, ReceiptCorrection>();
        var exploredReceipts = new HashSet<Guid>(receiptIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var receiptFrontier = new HashSet<Guid>(receiptIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (receiptFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var receiptBatch = receiptFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            receiptFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadReceiptRowsAsync(db, receiptBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredReceipts.Add(row.TargetReceiptId))
                {
                    receiptFrontier.Add(row.TargetReceiptId);
                }

                if (row.ReplacementReceiptId is Guid replacementId && exploredReceipts.Add(replacementId))
                {
                    receiptFrontier.Add(replacementId);
                }
            }
        }

        throw new InvalidOperationException("A receipt correction chain cannot cycle.");
    }

    public static async Task<List<TransferCorrection>> ForTransfersAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> transferIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, TransferCorrection>();
        var exploredTransfers = new HashSet<Guid>(transferIds);
        var exploredCorrections = new HashSet<Guid>();
        var transferFrontier = new HashSet<Guid>(transferIds);
        var correctionFrontier = new HashSet<Guid>();
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (transferFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var transferBatch = transferFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            transferFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadTransferRowsAsync(db, transferBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetTransferId is Guid transferId && exploredTransfers.Add(transferId))
                {
                    transferFrontier.Add(transferId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A transfer correction chain cannot cycle.");
    }

    public static async Task<List<TransferCorrection>> TransfersTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> transferIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, TransferCorrection>();
        var exploredTransfers = new HashSet<Guid>(transferIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var transferFrontier = new HashSet<Guid>(transferIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (transferFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var transferBatch = transferFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            transferFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadTransferRowsAsync(db, transferBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetTransferId is Guid transferId && exploredTransfers.Add(transferId))
                {
                    transferFrontier.Add(transferId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A transfer correction chain cannot cycle.");
    }

    public static async Task<List<SupplierPaymentCorrection>> SupplierPaymentsTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> paymentIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, SupplierPaymentCorrection>();
        var exploredPayments = new HashSet<Guid>(paymentIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var paymentFrontier = new HashSet<Guid>(paymentIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (paymentFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var paymentBatch = paymentFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            paymentFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadSupplierPaymentRowsAsync(db, paymentBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetPaymentId is Guid paymentId && exploredPayments.Add(paymentId))
                {
                    paymentFrontier.Add(paymentId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A supplier-payment correction chain cannot cycle.");
    }

    private static async Task<List<SupplierPaymentCorrection>> LoadSupplierPaymentRowsAsync(
        LithographDbContext db,
        Guid[] paymentBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (paymentBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.SupplierPaymentCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetPaymentId != null && paymentBatch.Contains(correction.TargetPaymentId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (paymentBatch.Length > 0)
        {
            return await db.SupplierPaymentCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetPaymentId != null && paymentBatch.Contains(correction.TargetPaymentId.Value))
                .ToListAsync(cancellationToken);
        }

        if (correctionBatch.Length == 0)
        {
            return [];
        }

        return await db.SupplierPaymentCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }

    private static async Task<List<ReceiptCorrection>> LoadReceiptRowsAsync(
        LithographDbContext db,
        Guid[] receiptBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (receiptBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.ReceiptCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || receiptBatch.Contains(correction.TargetReceiptId)
                    || (correction.ReplacementReceiptId != null && receiptBatch.Contains(correction.ReplacementReceiptId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (receiptBatch.Length > 0)
        {
            return await db.ReceiptCorrections.AsNoTracking()
                .Where(correction =>
                    receiptBatch.Contains(correction.TargetReceiptId)
                    || (correction.ReplacementReceiptId != null && receiptBatch.Contains(correction.ReplacementReceiptId.Value)))
                .ToListAsync(cancellationToken);
        }

        return await db.ReceiptCorrections.AsNoTracking()
            .Where(correction => correctionBatch.Contains(correction.Id))
            .ToListAsync(cancellationToken);
    }

    private static async Task<List<TransferCorrection>> LoadTransferRowsAsync(
        LithographDbContext db,
        Guid[] transferBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (transferBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.TransferCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetTransferId != null && transferBatch.Contains(correction.TargetTransferId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (transferBatch.Length > 0)
        {
            return await db.TransferCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetTransferId != null && transferBatch.Contains(correction.TargetTransferId.Value))
                .ToListAsync(cancellationToken);
        }

        return await db.TransferCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }

    public static async Task<List<SupplierAdvanceCorrection>> SupplierAdvancesTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> advanceIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, SupplierAdvanceCorrection>();
        var exploredAdvances = new HashSet<Guid>(advanceIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var advanceFrontier = new HashSet<Guid>(advanceIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (advanceFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var advanceBatch = advanceFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            advanceFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadSupplierAdvanceRowsAsync(db, advanceBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetAdvanceId is Guid advanceId && exploredAdvances.Add(advanceId))
                {
                    advanceFrontier.Add(advanceId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A supplier-advance correction chain cannot cycle.");
    }

    private static async Task<List<SupplierAdvanceCorrection>> LoadSupplierAdvanceRowsAsync(
        LithographDbContext db,
        Guid[] advanceBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (advanceBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.SupplierAdvanceCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetAdvanceId != null && advanceBatch.Contains(correction.TargetAdvanceId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (advanceBatch.Length > 0)
        {
            return await db.SupplierAdvanceCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetAdvanceId != null && advanceBatch.Contains(correction.TargetAdvanceId.Value))
                .ToListAsync(cancellationToken);
        }

        if (correctionBatch.Length == 0)
        {
            return [];
        }

        return await db.SupplierAdvanceCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }

    public static async Task<List<SupplierRefundCorrection>> SupplierRefundsTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> refundIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, SupplierRefundCorrection>();
        var exploredRefunds = new HashSet<Guid>(refundIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var refundFrontier = new HashSet<Guid>(refundIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (refundFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var refundBatch = refundFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            refundFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadSupplierRefundRowsAsync(db, refundBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetRefundId is Guid refundId && exploredRefunds.Add(refundId))
                {
                    refundFrontier.Add(refundId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A supplier-refund correction chain cannot cycle.");
    }

    private static async Task<List<SupplierRefundCorrection>> LoadSupplierRefundRowsAsync(
        LithographDbContext db,
        Guid[] refundBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (refundBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.SupplierRefundCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetRefundId != null && refundBatch.Contains(correction.TargetRefundId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (refundBatch.Length > 0)
        {
            return await db.SupplierRefundCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetRefundId != null && refundBatch.Contains(correction.TargetRefundId.Value))
                .ToListAsync(cancellationToken);
        }

        if (correctionBatch.Length == 0)
        {
            return [];
        }

        return await db.SupplierRefundCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }

    public static async Task<List<CustomerRefundCorrection>> CustomerRefundsTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> refundIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, CustomerRefundCorrection>();
        var exploredRefunds = new HashSet<Guid>(refundIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var refundFrontier = new HashSet<Guid>(refundIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (refundFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var refundBatch = refundFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            refundFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadCustomerRefundRowsAsync(db, refundBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetRefundId is Guid refundId && exploredRefunds.Add(refundId))
                {
                    refundFrontier.Add(refundId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A customer-refund correction chain cannot cycle.");
    }

    private static async Task<List<CustomerRefundCorrection>> LoadCustomerRefundRowsAsync(
        LithographDbContext db,
        Guid[] refundBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (refundBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.CustomerRefundCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetRefundId != null && refundBatch.Contains(correction.TargetRefundId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (refundBatch.Length > 0)
        {
            return await db.CustomerRefundCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetRefundId != null && refundBatch.Contains(correction.TargetRefundId.Value))
                .ToListAsync(cancellationToken);
        }

        if (correctionBatch.Length == 0)
        {
            return [];
        }

        return await db.CustomerRefundCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }

    public static async Task<List<ReimbursementPayoutCorrection>> ReimbursementPayoutsTouchingAsync(
        LithographDbContext db,
        IReadOnlyCollection<Guid> payoutIds,
        IReadOnlyCollection<Guid> correctionIds,
        CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, ReimbursementPayoutCorrection>();
        var exploredPayouts = new HashSet<Guid>(payoutIds);
        var exploredCorrections = new HashSet<Guid>(correctionIds);
        var payoutFrontier = new HashSet<Guid>(payoutIds);
        var correctionFrontier = new HashSet<Guid>(correctionIds);
        for (var depth = 0; depth < MaximumDepth; depth++)
        {
            if (payoutFrontier.Count == 0 && correctionFrontier.Count == 0)
            {
                return found.Values.ToList();
            }

            var payoutBatch = payoutFrontier.ToArray();
            var correctionBatch = correctionFrontier.ToArray();
            payoutFrontier.Clear();
            correctionFrontier.Clear();
            var rows = await LoadReimbursementPayoutRowsAsync(db, payoutBatch, correctionBatch, cancellationToken);
            foreach (var row in rows)
            {
                if (!found.TryAdd(row.Id, row))
                {
                    continue;
                }

                if (exploredCorrections.Add(row.Id))
                {
                    correctionFrontier.Add(row.Id);
                }

                if (row.TargetPayoutId is Guid payoutId && exploredPayouts.Add(payoutId))
                {
                    payoutFrontier.Add(payoutId);
                }

                if (row.TargetCorrectionId is Guid parentId && exploredCorrections.Add(parentId))
                {
                    correctionFrontier.Add(parentId);
                }
            }
        }

        throw new InvalidOperationException("A reimbursement-payout correction chain cannot cycle.");
    }

    private static async Task<List<ReimbursementPayoutCorrection>> LoadReimbursementPayoutRowsAsync(
        LithographDbContext db,
        Guid[] payoutBatch,
        Guid[] correctionBatch,
        CancellationToken cancellationToken)
    {
        if (payoutBatch.Length > 0 && correctionBatch.Length > 0)
        {
            return await db.ReimbursementPayoutCorrections.AsNoTracking()
                .Where(correction =>
                    correctionBatch.Contains(correction.Id)
                    || (correction.TargetPayoutId != null && payoutBatch.Contains(correction.TargetPayoutId.Value))
                    || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
                .ToListAsync(cancellationToken);
        }

        if (payoutBatch.Length > 0)
        {
            return await db.ReimbursementPayoutCorrections.AsNoTracking()
                .Where(correction =>
                    correction.TargetPayoutId != null && payoutBatch.Contains(correction.TargetPayoutId.Value))
                .ToListAsync(cancellationToken);
        }

        if (correctionBatch.Length == 0)
        {
            return [];
        }

        return await db.ReimbursementPayoutCorrections.AsNoTracking()
            .Where(correction =>
                correctionBatch.Contains(correction.Id)
                || (correction.TargetCorrectionId != null && correctionBatch.Contains(correction.TargetCorrectionId.Value)))
            .ToListAsync(cancellationToken);
    }
}
