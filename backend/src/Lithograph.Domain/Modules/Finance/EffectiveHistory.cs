namespace Lithograph.Domain.Modules.Finance;

public sealed record LedgerMovement(
    Guid Id,
    Guid AccountId,
    Guid? TransferId,
    Guid? CorrectionId,
    string Direction,
    string Purpose,
    string? LegRole,
    decimal Amount,
    DateOnly BusinessOn,
    int PostingSequence);

public sealed record LedgerTransfer(
    Guid Id,
    Guid SourceAccountId,
    Guid DestinationAccountId);

public sealed record LedgerCorrection(
    Guid Id,
    Guid? TargetTransferId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? ReplacementSourceAccountId,
    Guid? ReplacementDestinationAccountId,
    decimal? ReplacementAmount,
    DateOnly? ReplacementBusinessOn);

public sealed record EconomicEntry(
    Guid MovementId,
    Guid AccountId,
    Guid RootTransferId,
    Guid? CorrectionId,
    string Direction,
    decimal Amount,
    DateOnly BusinessOn,
    int EconomicSequence,
    Guid CounterpartyAccountId);

public readonly record struct ValuedEntry(EconomicEntry Entry, decimal BalanceAfter);

/// <summary>
/// Effective history is the business date, then the economic sequence.
/// A same-account, same-date replacement occupies the substituted leg's sequence.
/// Any other replacement uses its own append-only posting sequence. Offsets and superseded rows are omitted.
/// </summary>
public static class EffectiveHistory
{
    public static IReadOnlyList<EconomicEntry> ForAccount(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerTransfer> transfers,
        IReadOnlyList<LedgerCorrection> corrections)
    {
        var correctionById = corrections.ToDictionary(correction => correction.Id);
        var byTarget = new Dictionary<Guid, LedgerCorrection>();
        foreach (var correction in corrections)
        {
            var targetId = correction.TargetTransferId ?? correction.TargetCorrectionId
                ?? throw new InvalidOperationException("A correction must target one record.");
            if (!byTarget.TryAdd(targetId, correction))
            {
                throw new InvalidOperationException("A correction chain is ambiguous.");
            }
        }

        var transfersById = transfers.ToDictionary(transfer => transfer.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            var root = RootTransferId(movement, correctionById);
            if (root is Guid transferId)
            {
                roots.Add(transferId);
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            var tip = ResolveTip(root, byTarget);
            if (tip.Kind == CorrectionRules.Void)
            {
                continue;
            }

            if (tip.Kind == "transfer")
            {
                if (!transfersById.TryGetValue(root, out var transfer))
                {
                    throw new InvalidOperationException("An effective transfer is missing its record.");
                }

                foreach (var movement in movements)
                {
                    if (movement.AccountId != accountId
                        || movement.TransferId != root
                        || movement.Purpose != TransferRules.Purpose)
                    {
                        continue;
                    }

                    var counterparty = movement.Direction == AccountMovementDirection.In
                        ? transfer.SourceAccountId
                        : transfer.DestinationAccountId;
                    results.Add(Entry(movement, root, null, movement.PostingSequence, counterparty));
                }

                continue;
            }

            var correction = correctionById[tip.CorrectionId!.Value];
            foreach (var movement in movements)
            {
                if (movement.AccountId != accountId
                    || movement.CorrectionId != correction.Id
                    || !CorrectionRules.IsReplacementRole(movement.LegRole))
                {
                    continue;
                }

                var sequence = EconomicSequence(movement, movements, correctionById, []);
                var counterparty = movement.LegRole == CorrectionRules.ReplacementSource
                    ? correction.ReplacementDestinationAccountId!.Value
                    : correction.ReplacementSourceAccountId!.Value;
                results.Add(Entry(movement, root, correction.Id, sequence, counterparty));
            }
        }

        var ordered = results
            .OrderBy(entry => entry.BusinessOn)
            .ThenBy(entry => entry.EconomicSequence)
            .ToArray();
        for (var index = 1; index < ordered.Length; index++)
        {
            if (ordered[index].BusinessOn == ordered[index - 1].BusinessOn
                && ordered[index].EconomicSequence == ordered[index - 1].EconomicSequence)
            {
                throw new InvalidOperationException("Effective history has two entries in one slot.");
            }
        }

        return ordered;
    }

    public static IReadOnlyList<ValuedEntry> WithBalances(decimal opening, IReadOnlyList<EconomicEntry> ordered)
    {
        var balance = opening;
        var rows = new List<ValuedEntry>(ordered.Count);
        foreach (var entry in ordered)
        {
            balance += AccountBalances.Signed(entry.Direction, entry.Amount);
            rows.Add(new ValuedEntry(entry, balance));
        }

        return rows;
    }

    public static decimal? FirstBreach(decimal opening, IReadOnlyList<EconomicEntry> ordered)
    {
        foreach (var row in WithBalances(opening, ordered))
        {
            if (row.BalanceAfter < 0m || row.BalanceAfter > AccountRules.MaximumBalance)
            {
                return row.BalanceAfter;
            }
        }

        return null;
    }

    public static decimal SignedTotal(IReadOnlyList<EconomicEntry> ordered)
    {
        var sum = 0m;
        foreach (var entry in ordered)
        {
            sum += AccountBalances.Signed(entry.Direction, entry.Amount);
        }

        return sum;
    }

    private static EconomicEntry Entry(
        LedgerMovement movement,
        Guid rootTransferId,
        Guid? correctionId,
        int economicSequence,
        Guid counterpartyAccountId) =>
        new(
            movement.Id,
            movement.AccountId,
            rootTransferId,
            correctionId,
            movement.Direction,
            movement.Amount,
            movement.BusinessOn,
            economicSequence,
            counterpartyAccountId);

    private readonly record struct Tip(string Kind, Guid? CorrectionId);

    private static Tip ResolveTip(Guid transferId, IReadOnlyDictionary<Guid, LedgerCorrection> byTarget)
    {
        var current = transferId;
        var guard = 0;
        LedgerCorrection? last = null;
        while (byTarget.TryGetValue(current, out var next))
        {
            if (++guard > byTarget.Count + 1)
            {
                throw new InvalidOperationException("A correction chain cannot cycle.");
            }

            last = next;
            if (next.Action == CorrectionRules.Void)
            {
                return new Tip(CorrectionRules.Void, next.Id);
            }

            current = next.Id;
        }

        if (last is null)
        {
            return new Tip("transfer", null);
        }

        if (last.Action != CorrectionRules.Replace)
        {
            throw new InvalidOperationException("A correction action must be void or replace.");
        }

        return new Tip(CorrectionRules.Replace, last.Id);
    }

    private static Guid? RootTransferId(LedgerMovement movement, IReadOnlyDictionary<Guid, LedgerCorrection> correctionById)
    {
        if (movement.TransferId is Guid transferId)
        {
            return transferId;
        }

        if (movement.CorrectionId is not Guid correctionId || !correctionById.TryGetValue(correctionId, out var correction))
        {
            return null;
        }

        var guard = 0;
        while (true)
        {
            if (++guard > correctionById.Count + 1)
            {
                throw new InvalidOperationException("A correction chain cannot cycle.");
            }

            if (correction.TargetTransferId is Guid root)
            {
                return root;
            }

            if (correction.TargetCorrectionId is not Guid parent || !correctionById.TryGetValue(parent, out correction))
            {
                return null;
            }
        }
    }

    private static int EconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerCorrection> correctionById,
        HashSet<Guid> visiting)
    {
        if (movement.Purpose == TransferRules.Purpose || !CorrectionRules.IsReplacementRole(movement.LegRole))
        {
            return movement.PostingSequence;
        }

        if (!visiting.Add(movement.Id))
        {
            throw new InvalidOperationException("A correction chain cannot cycle.");
        }

        var correction = correctionById[movement.CorrectionId!.Value];
        var substituted = SubstitutedLeg(correction, movement.LegRole!, movements);
        if (substituted is not null
            && substituted.AccountId == movement.AccountId
            && substituted.BusinessOn == movement.BusinessOn)
        {
            return EconomicSequence(substituted, movements, correctionById, visiting);
        }

        return movement.PostingSequence;
    }

    private static LedgerMovement? SubstitutedLeg(
        LedgerCorrection correction,
        string legRole,
        IReadOnlyList<LedgerMovement> movements)
    {
        var sourceSide = legRole == CorrectionRules.ReplacementSource;
        if (correction.TargetTransferId is Guid transferId)
        {
            var direction = sourceSide ? AccountMovementDirection.Out : AccountMovementDirection.In;
            return movements.SingleOrDefault(movement =>
                movement.TransferId == transferId
                && movement.Purpose == TransferRules.Purpose
                && movement.Direction == direction);
        }

        if (correction.TargetCorrectionId is Guid parentId)
        {
            var parentRole = sourceSide ? CorrectionRules.ReplacementSource : CorrectionRules.ReplacementDestination;
            return movements.SingleOrDefault(movement => movement.CorrectionId == parentId && movement.LegRole == parentRole);
        }

        return null;
    }
}
