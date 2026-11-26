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

    [Fact]
    public void UnknownPurpose_FailsClosed()
    {
        var movement = new LedgerMovement(
            Guid.CreateVersion7(),
            Account,
            null,
            null,
            "in",
            "fee",
            null,
            10m,
            October2,
            1);

        Assert.Throws<InvalidOperationException>(() => EffectiveHistory.ForAccount(Account, [movement], [], []));
    }

    [Fact]
    public void Receipt_IncreasesTheBalanceOnce_AndAVoidRemovesIt()
    {
        var receipt = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var movement = ReceiptMovement(receipt, Account, 250m, October2, 1);
        var open = EffectiveHistory.ForAccount(Account, [movement], [], [], [new LedgerReceipt(receipt, Account, 250m, October2)], []);
        Assert.Equal(250m, EffectiveHistory.SignedTotal(open));
        Assert.Equal(350m, EffectiveHistory.WithBalances(100m, open).Single().BalanceAfter);

        var voided = EffectiveHistory.ForAccount(
            Account,
            [movement, ReceiptOffset(correction, Account, 250m, October2, 2)],
            [],
            [],
            [new LedgerReceipt(receipt, Account, 250m, October2)],
            [new LedgerReceiptCorrection(correction, receipt, CorrectionRules.Void, null)]);
        Assert.Empty(voided);
        Assert.Equal(100m, EffectiveHistory.WithBalances(100m, voided).Count == 0 ? 100m : -1m);
    }

    [Fact]
    public void ReceiptReplacement_KeepsTheSameDateSequence_AndDoesNotReviveAnAncestor()
    {
        var original = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var replacement = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            ReceiptMovement(original, Account, 500m, October2, 1),
            ReceiptOffset(first, Account, 500m, October2, 2),
            ReceiptMovement(replacement, Account, 200m, October2, 3),
            ReceiptOffset(second, Account, 200m, October2, 4),
            ReceiptMovement(later, Account, 80m, October10, 5),
        };
        var receipts = new[]
        {
            new LedgerReceipt(original, Account, 500m, October2),
            new LedgerReceipt(replacement, Account, 200m, October2),
            new LedgerReceipt(later, Account, 80m, October10),
        };
        var corrections = new[]
        {
            new LedgerReceiptCorrection(first, original, CorrectionRules.Replace, replacement),
            new LedgerReceiptCorrection(second, replacement, CorrectionRules.Replace, later),
        };

        var sameDate = EffectiveHistory.ForAccount(
            Account,
            movements.Take(3).ToArray(),
            [],
            [],
            receipts.Take(2).ToArray(),
            corrections.Take(1).ToArray());
        Assert.Equal(200m, sameDate.Single().Amount);
        Assert.Equal(1, sameDate.Single().EconomicSequence);

        var entries = EffectiveHistory.ForAccount(Account, movements, [], [], receipts, corrections);
        Assert.Equal(original, entries.Single().RootId);
        Assert.Equal(80m, entries.Single().Amount);
        Assert.Equal(5, entries.Single().EconomicSequence);
        Assert.Equal(80m, EffectiveHistory.SignedTotal(entries));

        var voided = corrections.Append(new LedgerReceiptCorrection(Guid.CreateVersion7(), later, CorrectionRules.Void, null)).ToArray();
        Assert.Empty(EffectiveHistory.ForAccount(
            Account,
            movements.Append(ReceiptOffset(voided[^1].Id, Account, 80m, October10, 6)).ToArray(),
            [],
            [],
            receipts,
            voided));
        Assert.Throws<InvalidOperationException>(() => EffectiveHistory.ForAccount(
            Account,
            movements,
            [],
            [],
            receipts,
            corrections.Append(new LedgerReceiptCorrection(Guid.CreateVersion7(), original, CorrectionRules.Replace, Guid.CreateVersion7())).ToArray()));
    }

    [Fact]
    public void ReceiptOnAnotherAccountOrDate_UsesItsOwnPostingSequence()
    {
        var original = Guid.CreateVersion7();
        var correction = Guid.CreateVersion7();
        var replacement = Guid.CreateVersion7();
        var movements = new[]
        {
            ReceiptMovement(original, Account, 40m, October2, 1),
            ReceiptOffset(correction, Account, 40m, October2, 2),
            ReceiptMovement(replacement, Other, 40m, October3, 1),
        };
        var entries = EffectiveHistory.ForAccount(
            Other,
            movements,
            [],
            [],
            [
                new LedgerReceipt(original, Account, 40m, October2),
                new LedgerReceipt(replacement, Other, 40m, October3),
            ],
            [new LedgerReceiptCorrection(correction, original, CorrectionRules.Replace, replacement)]);

        Assert.Equal(1, entries.Single().EconomicSequence);
        Assert.Equal(October3, entries.Single().BusinessOn);
        Assert.Null(entries.Single().CounterpartyAccountId);
        Assert.Empty(EffectiveHistory.ForAccount(
            Account,
            movements,
            [],
            [],
            [
                new LedgerReceipt(original, Account, 40m, October2),
                new LedgerReceipt(replacement, Other, 40m, October3),
            ],
            [new LedgerReceiptCorrection(correction, original, CorrectionRules.Replace, replacement)]));
    }

    [Fact]
    public void ReceiptUpperBound_IsCheckedAtTheIntermediateEffectivePoint()
    {
        var receipt = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var opening = AccountRules.MaximumBalance - 100m;
        var entries = EffectiveHistory.ForAccount(
            Account,
            [
                ReceiptMovement(receipt, Account, 200m, October2, 1),
                Leg(later, Account, "out", 50m, October10, 2),
            ],
            Transfers(later),
            [],
            [new LedgerReceipt(receipt, Account, 200m, October2)],
            []);

        Assert.True(EffectiveHistory.FirstBreach(opening, entries) > AccountRules.MaximumBalance);
    }

    [Fact]
    public void AllocatedReceipt_IsRejectedByTheUnallocatedCorrectionBoundary()
    {
        ReceiptCorrectionRules.RejectAllocated(ReceiptCorrectionRules.M4aNetAllocation);
        var error = Assert.Throws<InvalidOperationException>(() => ReceiptCorrectionRules.RejectAllocated(1));
        Assert.Equal(ReceiptCorrectionRules.AllocatedMessage, error.Message);
    }

    private static LedgerMovement ReceiptMovement(Guid receiptId, Guid accountId, decimal amount, DateOnly date, int sequence) =>
        new(Guid.CreateVersion7(), accountId, null, null, "in", ReceiptRules.Purpose, null, amount, date, sequence, receiptId, null);

    private static LedgerMovement ReceiptOffset(Guid correctionId, Guid accountId, decimal amount, DateOnly date, int sequence) =>
        new(Guid.CreateVersion7(), accountId, null, null, "out", ReceiptCorrectionRules.Purpose, ReceiptCorrectionRules.Offset, amount, date, sequence, null, correctionId);

    [Fact]
    public void BackdatedSupplierRefund_BreachesTheLaterCeiling()
    {
        var opening = AccountRules.MaximumBalance - 40_000m;
        var receipt = Guid.CreateVersion7();
        var refund = Guid.CreateVersion7();
        var november18 = new DateOnly(2026, 11, 18);
        var november19 = new DateOnly(2026, 11, 19);
        var movements = new List<LedgerMovement>
        {
            new(Guid.CreateVersion7(), Account, null, null, "in", ReceiptRules.Purpose, null, 30_000m, november19, 1, receipt),
            new(
                Guid.CreateVersion7(),
                Account,
                null,
                null,
                "in",
                SupplierRefundRules.Purpose,
                null,
                15_000m,
                november18,
                2,
                SupplierRefundId: refund),
        };
        var entries = EffectiveHistory.ForAccount(
            Account,
            movements,
            [],
            [],
            [new LedgerReceipt(receipt, Account, 30_000m, november19)],
            [],
            [],
            [],
            [],
            [],
            [new LedgerPayment(refund, Account, 15_000m, november18)]);

        Assert.Equal([november18, november19], entries.Select(entry => entry.BusinessOn).ToArray());
        Assert.Equal(SupplierRefundRules.Source, entries[0].Source);
        Assert.Null(entries[0].CounterpartyAccountId);
        var balances = EffectiveHistory.WithBalances(opening, entries);
        Assert.Equal(9_999_999_999_974_999m, balances[0].BalanceAfter);
        Assert.Equal(10_000_000_000_004_999m, balances[1].BalanceAfter);
        Assert.Equal(10_000_000_000_004_999m, EffectiveHistory.FirstBreach(opening, entries));
        Assert.Null(EffectiveHistory.FirstBreach(opening, [entries[1]]));
    }

    [Fact]
    public void SupplierPayment_CountsAsOutgoing_AndABackdatedOneCanCrossALaterFloor()
    {
        var payment = Guid.CreateVersion7();
        var transfer = Guid.CreateVersion7();
        var movements = new List<LedgerMovement>
        {
            new(Guid.CreateVersion7(), Account, transfer, null, "out", TransferRules.Purpose, null, 80000m, October10, 1),
            new(Guid.CreateVersion7(), Account, null, null, "out", SupplierPaymentRules.Purpose, null, 30000m, October2, 2, null, null, payment),
        };
        var entries = EffectiveHistory.ForAccount(
            Account,
            movements,
            [new LedgerTransfer(transfer, Account, Other)],
            [],
            [],
            [],
            [new LedgerPayment(payment, Account, 30000m, October2)]);

        Assert.Equal([October2, October10], entries.Select(entry => entry.BusinessOn).ToArray());
        Assert.Equal(SupplierPaymentRules.Source, entries[0].Source);
        Assert.Null(entries[0].CounterpartyAccountId);
        Assert.Equal(-10000m, EffectiveHistory.FirstBreach(100000m, entries));
    }

    [Fact]
    public void SupplierPaymentCorrection_VoidsTheEntry_AndASameDateReplacementKeepsItsSequence()
    {
        var payment = Guid.CreateVersion7();
        var later = Guid.CreateVersion7();
        var voided = Guid.CreateVersion7();
        var replaced = Guid.CreateVersion7();
        var kept = new LedgerPayment(payment, Account, 30000m, October2);
        var original = new LedgerMovement(
            Guid.CreateVersion7(), Account, null, null, "out", SupplierPaymentRules.Purpose, null, 30000m, October2, 2, null, null, payment);
        var laterMovement = new LedgerMovement(
            Guid.CreateVersion7(), Account, later, null, "out", TransferRules.Purpose, null, 10000m, October2, 3);
        var voidCorrection = new LedgerSupplierPaymentCorrection(voided, payment, null, CorrectionRules.Void, null, null, null, "wrong");
        var voidOffset = new LedgerMovement(
            Guid.CreateVersion7(), Account, null, null, "in", SupplierPaymentCorrectionRules.Purpose, SupplierPaymentCorrectionRules.Offset, 30000m, October2, 4, null, null, null, voided);
        var voidedEntries = EffectiveHistory.ForAccount(
            Account,
            [original, laterMovement, voidOffset],
            [new LedgerTransfer(later, Account, Other)],
            [],
            [],
            [],
            [kept],
            [voidCorrection]);
        Assert.Equal([laterMovement.Id], voidedEntries.Select(entry => entry.MovementId).ToArray());

        var replacement = new LedgerSupplierPaymentCorrection(
            replaced, payment, null, CorrectionRules.Replace, Account, 20000m, October2, "amount");
        var replacementOffset = new LedgerMovement(
            Guid.CreateVersion7(), Account, null, null, "in", SupplierPaymentCorrectionRules.Purpose, SupplierPaymentCorrectionRules.Offset, 30000m, October2, 4, null, null, null, replaced);
        var replacementLeg = new LedgerMovement(
            Guid.CreateVersion7(), Account, null, null, "out", SupplierPaymentCorrectionRules.Purpose, SupplierPaymentCorrectionRules.Replacement, 20000m, October2, 5, null, null, null, replaced);
        var replacedEntries = EffectiveHistory.ForAccount(
            Account,
            [original, laterMovement, replacementOffset, replacementLeg],
            [new LedgerTransfer(later, Account, Other)],
            [],
            [],
            [],
            [kept],
            [replacement]);
        Assert.Equal([replacementLeg.Id, laterMovement.Id], replacedEntries.Select(entry => entry.MovementId).ToArray());
        Assert.Equal([2, 3], replacedEntries.Select(entry => entry.EconomicSequence).ToArray());
        Assert.Equal(SupplierPaymentRules.Source, replacedEntries[0].Source);
        Assert.Equal(0m, SupplierPaymentEffect.Applied(
            [kept],
            [
                new LedgerSupplierPaymentCorrection(replaced, payment, null, CorrectionRules.Replace, Other, 50000m, October10, "bank"),
                new LedgerSupplierPaymentCorrection(voided, null, replaced, CorrectionRules.Void, null, null, null, "undo"),
            ]));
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
