namespace Lithograph.Domain.Modules.Finance;

/// <summary>One receipt's remaining allocation to a receivable, ordered by its newest positive posting.</summary>
public sealed record EffectiveAllocation(Guid ReceiptId, decimal Net, long NewestPostingSequence);

/// <summary>The part of one effective allocation a confirmed price reduction will release.</summary>
public sealed record PlannedRelease(Guid ReceiptId, decimal Amount, long NewestPostingSequence);

/// <summary>
/// Newest effective allocation first (A-FIN-19). The sequence is the newest positive posting on that receipt,
/// not a later release and not the receipt's business date. The last selected allocation may be partial.
/// </summary>
public static class CreditReleasePlan
{
    public static IReadOnlyList<PlannedRelease> Releases(decimal excess, IReadOnlyList<EffectiveAllocation> allocations)
    {
        if (excess <= 0 || excess != decimal.Truncate(excess))
        {
            throw new InvalidOperationException("A credit release requires a whole AMD excess.");
        }

        var remaining = excess;
        var releases = new List<PlannedRelease>();
        foreach (var allocation in allocations
            .Where(item => item.Net > 0)
            .OrderByDescending(item => item.NewestPostingSequence)
            .ThenByDescending(item => item.ReceiptId))
        {
            if (remaining == 0)
            {
                break;
            }

            var amount = allocation.Net <= remaining ? allocation.Net : remaining;
            releases.Add(new PlannedRelease(allocation.ReceiptId, amount, allocation.NewestPostingSequence));
            remaining -= amount;
        }

        if (remaining != 0)
        {
            throw new InvalidOperationException("The allocations do not cover this price reduction.");
        }

        return releases;
    }
}
