using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed record FinanceSnapshot(
    IReadOnlyList<LedgerMovement> Movements,
    IReadOnlyList<LedgerTransfer> Transfers,
    IReadOnlyList<LedgerCorrection> Corrections);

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
        var corrections = await db.TransferCorrections.AsNoTracking().ToListAsync(cancellationToken);
        var transferIds = movements
            .Where(movement => movement.TransferId is not null)
            .Select(movement => movement.TransferId!.Value)
            .Concat(corrections.Where(correction => correction.TargetTransferId is not null).Select(correction => correction.TargetTransferId!.Value))
            .Distinct()
            .ToArray();
        var transfers = transferIds.Length == 0
            ? []
            : await db.Transfers.AsNoTracking()
                .Where(transfer => transferIds.Contains(transfer.Id))
                .ToListAsync(cancellationToken);
        return new FinanceSnapshot(
            movements.Select(MapMovement).ToArray(),
            transfers.Select(MapTransfer).ToArray(),
            corrections.Select(MapCorrection).ToArray());
    }

    public static decimal Signed(FinanceSnapshot snapshot, Guid accountId) =>
        EffectiveHistory.SignedTotal(EffectiveHistory.ForAccount(
            accountId,
            snapshot.Movements,
            snapshot.Transfers,
            snapshot.Corrections));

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
            movement.PostingSequence);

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
