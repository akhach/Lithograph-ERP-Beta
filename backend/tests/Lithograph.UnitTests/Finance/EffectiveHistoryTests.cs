using Lithograph.Domain.Modules.Finance;

namespace Lithograph.UnitTests.Finance;

public sealed class EffectiveHistoryTests
{
    private static readonly Guid Account = Guid.CreateVersion7();
    private static readonly Guid Other = Guid.CreateVersion7();
    private static readonly DateOnly October2 = new(2026, 10, 2);
    private static readonly DateOnly October3 = new(2026, 10, 3);
    private static readonly DateOnly October10 = new(2026, 10, 10);

    [Fact]
    public void Replacement_Of5000With4000_LeavesTheLaterOutgoingValid()
    {
        var transfer = Guid.CreateVersion7();
        var onward = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            Leg(transfer, Account, "in", 5000m, October2, 1),
            Leg(onward, Account, "out", 4000m, October10, 2),
        };
        var proposed = Replacement(correction, transfer, Account, Other, 4000m, October2, 3);
        movements.Add(proposed.Movement);
        var entries = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer, onward), [proposed.Correction]);

        Assert.Equal([1, 2], entries.Select(entry => entry.EconomicSequence).ToArray());
        Assert.Equal(4000m, entries[0].Amount);
        Assert.Null(EffectiveHistory.FirstBreach(0m, entries));
        Assert.Equal(0m, EffectiveHistory.WithBalances(0m, entries)[^1].BalanceAfter);
    }

    [Fact]
    public void SameDateReplacement_KeepsTheOriginalSlot()
    {
        var transfer = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            Leg(transfer, Account, "in", 5000m, October2, 1),
            Leg(later, Account, "out", 4000m, October2, 2),
        };
        var proposed = Replacement(correction, transfer, Account, Other, 4000m, October2, 3);
        movements.Add(proposed.Movement);
        var entries = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer, later), [proposed.Correction]);

        Assert.Equal([1, 2], entries.Select(entry => entry.EconomicSequence).ToArray());
        Assert.Equal(4000m, entries[0].Amount);
        Assert.Null(EffectiveHistory.FirstBreach(0m, entries));
    }

    [Fact]
    public void ChangedDate_SortsAfterPostingsAlreadyOnThatDate()
    {
        var transfer = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            Leg(transfer, Account, "in", 5000m, October2, 1),
            Leg(later, Account, "out", 1000m, October10, 2),
        };
        var proposed = Replacement(correction, transfer, Account, Other, 5000m, October10, 3);
        movements.Add(proposed.Movement);
        var entries = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer, later), [proposed.Correction]);

        Assert.Equal([October10, October10], entries.Select(entry => entry.BusinessOn).ToArray());
        Assert.Equal([2, 3], entries.Select(entry => entry.EconomicSequence).ToArray());
        Assert.Equal(-1000m, EffectiveHistory.FirstBreach(0m, entries));
    }

    [Fact]
    public void ChangedAccount_RemovesTheOldEffectAndAppendsOnTheNewAccount()
    {
        var transfer = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var arrived = Guid.CreateVersion7();
        var original = Leg(transfer, Account, "in", 900m, October2, 1);
        var proposed = Replacement(correction, transfer, arrived, Other, 900m, October2, 4);
        var entries = EffectiveHistory.ForAccount(
            arrived,
            [original, proposed.Movement],
            Transfers(transfer),
            [proposed.Correction]);

        Assert.Equal(4, entries.Single().EconomicSequence);
        Assert.Equal(900m, EffectiveHistory.SignedTotal(entries));
        Assert.Empty(EffectiveHistory.ForAccount(Account, [original, proposed.Movement], Transfers(transfer), [proposed.Correction]));
    }

    [Fact]
    public void Chain_UsesOnlyTheLatestReplacement_AndAVoidDoesNotReviveTheAncestor()
    {
        var transfer = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var original = Leg(transfer, Account, "in", 5000m, October2, 1);
        var firstReplacement = Replacement(first, transfer, Account, Other, 4500m, October2, 5);
        var secondReplacement = Replacement(second, null, Account, Other, 4000m, October2, 6, first);
        var movements = new List<LedgerMovement> { original, firstReplacement.Movement, secondReplacement.Movement };
        var corrections = new List<LedgerCorrection> { firstReplacement.Correction, secondReplacement.Correction };
        var current = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer), corrections);

        Assert.Equal(4000m, current.Single().Amount);
        Assert.Equal(1, current.Single().EconomicSequence);

        corrections.Add(new LedgerCorrection(Guid.CreateVersion7(), null, second, CorrectionRules.Void, null, null, null, null));
        Assert.Empty(EffectiveHistory.ForAccount(Account, movements, Transfers(transfer), corrections));
    }

    [Fact]
    public void NearTheCeiling_AnOffsetIncoming_DoesNotRejectAValidReplacement()
    {
        var transfer = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var opening = AccountRules.MaximumBalance - 100m;
        var original = Leg(transfer, Account, "out", 1000m, October2, 1);
        var offset = Offset(correction, Account, "in", 1000m, October2, 2);
        var proposed = Replacement(correction, transfer, Account, Other, 800m, October2, 3, outgoing: true);
        var entries = EffectiveHistory.ForAccount(
            Account,
            [original, offset, proposed.Movement],
            Transfers(transfer),
            [proposed.Correction]);

        Assert.Equal(800m, entries.Single().Amount);
        Assert.Null(EffectiveHistory.FirstBreach(opening, entries));
    }

    [Fact]
    public void Replacement_CannotHideAnEarlierInvalidBalance()
    {
        var transfer = Guid.CreateVersion7();
        var laterOut = Guid.CreateVersion7();
        var laterIn = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            Leg(transfer, Account, "in", 5000m, October2, 1),
            Leg(laterOut, Account, "out", 4000m, October3, 2),
            Leg(laterIn, Account, "in", 10000m, October10, 3),
        };
        var proposed = Replacement(correction, transfer, Account, Other, 1000m, October2, 4);
        movements.Add(proposed.Movement);
        var entries = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer, laterOut, laterIn), [proposed.Correction]);

        Assert.Equal(-3000m, EffectiveHistory.FirstBreach(0m, entries));
        Assert.Equal(7000m, EffectiveHistory.WithBalances(0m, entries)[^1].BalanceAfter);
    }

    [Fact]
    public void UpperBound_IsCheckedAtTheIntermediateEffectivePoint()
    {
        var transfer = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var opening = AccountRules.MaximumBalance - 1000m;
        var movements = new[]
        {
            Leg(transfer, Account, "in", 2000m, October2, 1),
            Leg(later, Account, "out", 500m, October10, 2),
        };
        var entries = EffectiveHistory.ForAccount(Account, movements, Transfers(transfer, later), []);

        Assert.True(EffectiveHistory.FirstBreach(opening, entries) > AccountRules.MaximumBalance);
    }

    [Fact]
    public void TwoCorrectionsOfOneTarget_AreAmbiguous()
    {
        var transfer = Guid.CreateVersion7();
        var corrections = new[]
        {
            new LedgerCorrection(Guid.CreateVersion7(), transfer, null, CorrectionRules.Void, null, null, null, null),
            new LedgerCorrection(Guid.CreateVersion7(), transfer, null, CorrectionRules.Void, null, null, null, null),
        };

        Assert.Throws<InvalidOperationException>(() =>
            EffectiveHistory.ForAccount(Account, [Leg(transfer, Account, "in", 1m, October2, 1)], Transfers(transfer), corrections));
    }

    private static LedgerMovement Leg(Guid transferId, Guid accountId, string direction, decimal amount, DateOnly date, int sequence) =>
        new(Guid.CreateVersion7(), accountId, transferId, null, direction, TransferRules.Purpose, null, amount, date, sequence);

    private static LedgerMovement Offset(Guid correctionId, Guid accountId, string direction, decimal amount, DateOnly date, int sequence) =>
        new(Guid.CreateVersion7(), accountId, null, correctionId, direction, CorrectionRules.Purpose, CorrectionRules.OffsetSource, amount, date, sequence);

    private static (LedgerCorrection Correction, LedgerMovement Movement) Replacement(
        Guid correctionId,
        Guid? transferId,
        Guid accountId,
        Guid counterpartyId,
        decimal amount,
        DateOnly date,
        int sequence,
        Guid? parentCorrectionId = null,
        bool outgoing = false)
    {
        var source = outgoing ? accountId : counterpartyId;
        var destination = outgoing ? counterpartyId : accountId;
        var correction = new LedgerCorrection(
            correctionId,
            parentCorrectionId is null ? transferId : null,
            parentCorrectionId,
            CorrectionRules.Replace,
            source,
            destination,
            amount,
            date);
        var movement = new LedgerMovement(
            Guid.CreateVersion7(),
            accountId,
            null,
            correctionId,
            outgoing ? "out" : "in",
            CorrectionRules.Purpose,
            outgoing ? CorrectionRules.ReplacementSource : CorrectionRules.ReplacementDestination,
            amount,
            date,
            sequence);
        return (correction, movement);
    }

    private static LedgerTransfer[] Transfers(params Guid[] ids) =>
        ids.Select(id => new LedgerTransfer(id, Other, Account)).ToArray();
}
