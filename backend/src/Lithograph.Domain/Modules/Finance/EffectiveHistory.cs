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
    int PostingSequence,
    Guid? ReceiptId = null,
    Guid? ReceiptCorrectionId = null,
    Guid? SupplierPaymentId = null,
    Guid? SupplierPaymentCorrectionId = null,
    Guid? SupplierAdvanceId = null,
    Guid? SupplierAdvanceCorrectionId = null,
    Guid? SupplierRefundId = null,
    Guid? SupplierRefundCorrectionId = null,
    Guid? CustomerRefundId = null,
    Guid? CustomerRefundCorrectionId = null,
    Guid? ExpenseAdvanceId = null,
    Guid? ExpenseAdvanceReturnId = null,
    Guid? ReimbursementPayoutCorrectionId = null);

public sealed record LedgerPayment(
    Guid Id,
    Guid AccountId,
    decimal Amount,
    DateOnly BusinessOn);

public sealed record LedgerReceipt(
    Guid Id,
    Guid AccountId,
    decimal Amount,
    DateOnly BusinessOn);

public sealed record LedgerReceiptCorrection(
    Guid Id,
    Guid TargetReceiptId,
    string Action,
    Guid? ReplacementReceiptId);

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
    string Source,
    Guid RootId,
    Guid? CorrectionId,
    string Direction,
    decimal Amount,
    DateOnly BusinessOn,
    int EconomicSequence,
    Guid? CounterpartyAccountId);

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
        IReadOnlyList<LedgerCorrection> corrections,
        IReadOnlyList<LedgerReceipt>? receipts = null,
        IReadOnlyList<LedgerReceiptCorrection>? receiptCorrections = null,
        IReadOnlyList<LedgerPayment>? supplierPayments = null,
        IReadOnlyList<LedgerSupplierPaymentCorrection>? supplierPaymentCorrections = null,
        IReadOnlyList<LedgerPayment>? supplierAdvances = null,
        IReadOnlyList<LedgerSupplierPaymentCorrection>? supplierAdvanceCorrections = null,
        IReadOnlyList<LedgerPayment>? supplierRefunds = null,
        IReadOnlyList<LedgerSupplierPaymentCorrection>? supplierRefundCorrections = null,
        IReadOnlyList<LedgerPayment>? customerRefunds = null,
        IReadOnlyList<LedgerSupplierPaymentCorrection>? customerRefundCorrections = null,
        IReadOnlyList<LedgerPayment>? reimbursementPayouts = null,
        IReadOnlyList<LedgerSupplierPaymentCorrection>? reimbursementPayoutCorrections = null)
    {
        receipts ??= [];
        receiptCorrections ??= [];
        supplierPayments ??= [];
        supplierPaymentCorrections ??= [];
        supplierAdvances ??= [];
        supplierAdvanceCorrections ??= [];
        supplierRefunds ??= [];
        supplierRefundCorrections ??= [];
        customerRefunds ??= [];
        customerRefundCorrections ??= [];
        reimbursementPayouts ??= [];
        reimbursementPayoutCorrections ??= [];
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose is not (TransferRules.Purpose or CorrectionRules.Purpose or ReceiptRules.Purpose or ReceiptCorrectionRules.Purpose or SupplierPaymentRules.Purpose or SupplierPaymentCorrectionRules.Purpose or SupplierAdvanceRules.Purpose or SupplierAdvanceCorrectionRules.Purpose or SupplierRefundRules.Purpose or SupplierRefundCorrectionRules.Purpose or CustomerRefundRules.Purpose or CustomerRefundCorrectionRules.Purpose or ExpenseAdvanceRules.Purpose or ExpenseAdvanceReturnRules.Purpose or ReimbursementPayoutRules.Purpose or ReimbursementPayoutCorrectionRules.Purpose or SalaryPayment.Purpose or SalaryAdvance.Purpose or LoanEvent.Purpose))
            {
                throw new InvalidOperationException("An account movement has an unsupported purpose.");
            }
        }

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

        results.AddRange(ReceiptEntries(accountId, movements, receipts, receiptCorrections));
        results.AddRange(SupplierPaymentEntries(accountId, movements, supplierPayments, supplierPaymentCorrections));
        results.AddRange(SupplierAdvanceEntries(accountId, movements, supplierAdvances, supplierAdvanceCorrections));
        results.AddRange(SupplierRefundEntries(accountId, movements, supplierRefunds, supplierRefundCorrections));
        results.AddRange(CustomerRefundEntries(accountId, movements, customerRefunds, customerRefundCorrections));
        results.AddRange(ExpenseAdvanceEntries(accountId, movements));
        results.AddRange(movements.Where(m => m.AccountId == accountId && m.Purpose is SalaryPayment.Purpose or SalaryAdvance.Purpose or LoanEvent.Purpose)
            .Select(m => new EconomicEntry(m.Id, m.AccountId, m.Purpose, m.Id, null, m.Direction, m.Amount,
                m.BusinessOn, m.PostingSequence, null)));
        results.AddRange(ReimbursementPayoutEntries(accountId, movements, reimbursementPayouts, reimbursementPayoutCorrections));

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

    private static IReadOnlyList<EconomicEntry> SupplierPaymentEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerPayment> payments,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var paymentsById = payments.ToDictionary(payment => payment.Id);
        var correctionsById = corrections.ToDictionary(correction => correction.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == SupplierPaymentRules.Purpose)
            {
                if (movement.SupplierPaymentId is not Guid paymentId || !paymentsById.ContainsKey(paymentId))
                {
                    throw new InvalidOperationException("A supplier payment is missing its record.");
                }

                roots.Add(paymentId);
            }
            else if (movement.Purpose == SupplierPaymentCorrectionRules.Purpose)
            {
                if (movement.SupplierPaymentCorrectionId is not Guid correctionId
                    || !correctionsById.TryGetValue(correctionId, out var correction))
                {
                    throw new InvalidOperationException("A supplier-payment correction is missing its record.");
                }

                roots.Add(SupplierPaymentEffect.RootPaymentId(correction, correctionsById));
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            if (!paymentsById.TryGetValue(root, out var payment))
            {
                throw new InvalidOperationException("A supplier payment is missing its record.");
            }

            var tip = SupplierPaymentEffect.Resolve(payment, corrections);
            if (tip.Voided || tip.AccountId != accountId)
            {
                continue;
            }

            LedgerMovement movement;
            int sequence;
            if (tip.CorrectionId is null)
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierPaymentRules.Purpose
                    && candidate.SupplierPaymentId == root).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != payment.AccountId
                    || matches[0].Amount != payment.Amount
                    || matches[0].BusinessOn != payment.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A supplier payment does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = movement.PostingSequence;
            }
            else
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierPaymentCorrectionRules.Purpose
                    && candidate.SupplierPaymentCorrectionId == tip.CorrectionId
                    && candidate.LegRole == SupplierPaymentCorrectionRules.Replacement).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != tip.AccountId
                    || matches[0].Amount != tip.Amount
                    || matches[0].BusinessOn != tip.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A supplier-payment replacement does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = PaymentEconomicSequence(movement, movements, paymentsById, correctionsById, []);
            }

            results.Add(new EconomicEntry(
                movement.Id,
                accountId,
                SupplierPaymentRules.Source,
                root,
                tip.CorrectionId,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null));
        }

        return results;
    }

    private static int PaymentEconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerPayment> paymentsById,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> correctionsById,
        HashSet<Guid> seen)
    {
        var correction = correctionsById[movement.SupplierPaymentCorrectionId!.Value];
        if (!seen.Add(correction.Id))
        {
            throw new InvalidOperationException("A supplier-payment correction chain cannot cycle.");
        }

        Guid substitutedAccount;
        DateOnly substitutedDate;
        LedgerMovement? substituted;
        if (correction.TargetPaymentId is Guid paymentId)
        {
            if (!paymentsById.TryGetValue(paymentId, out var payment))
            {
                throw new InvalidOperationException("A supplier payment is missing its record.");
            }

            substitutedAccount = payment.AccountId;
            substitutedDate = payment.BusinessOn;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierPaymentRules.Purpose && candidate.SupplierPaymentId == paymentId);
        }
        else if (correction.TargetCorrectionId is Guid parentId && correctionsById.TryGetValue(parentId, out var parent))
        {
            if (parent.ReplacementAccountId is not Guid parentAccount || parent.ReplacementBusinessOn is not DateOnly parentDate)
            {
                throw new InvalidOperationException("A supplier-payment replacement is incomplete.");
            }

            substitutedAccount = parentAccount;
            substitutedDate = parentDate;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierPaymentCorrectionRules.Purpose
                && candidate.LegRole == SupplierPaymentCorrectionRules.Replacement
                && candidate.SupplierPaymentCorrectionId == parentId);
        }
        else
        {
            throw new InvalidOperationException("A supplier-payment correction is missing its record.");
        }

        if (substitutedAccount == movement.AccountId && substitutedDate == movement.BusinessOn)
        {
            if (substituted is null)
            {
                throw new InvalidOperationException("A supplier-payment replacement is missing the movement it replaces.");
            }

            if (substituted.Purpose == SupplierPaymentRules.Purpose)
            {
                return substituted.PostingSequence;
            }

            return PaymentEconomicSequence(substituted, movements, paymentsById, correctionsById, seen);
        }

        return movement.PostingSequence;
    }

    private static IReadOnlyList<EconomicEntry> SupplierAdvanceEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerPayment> advances,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var advancesById = advances.ToDictionary(advance => advance.Id);
        var correctionsById = corrections.ToDictionary(correction => correction.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == SupplierAdvanceRules.Purpose)
            {
                if (movement.SupplierAdvanceId is not Guid advanceId || !advancesById.ContainsKey(advanceId))
                {
                    throw new InvalidOperationException("A supplier advance is missing its record.");
                }

                roots.Add(advanceId);
            }
            else if (movement.Purpose == SupplierAdvanceCorrectionRules.Purpose)
            {
                if (movement.SupplierAdvanceCorrectionId is not Guid correctionId
                    || !correctionsById.TryGetValue(correctionId, out var correction))
                {
                    throw new InvalidOperationException("A supplier-advance correction is missing its record.");
                }

                roots.Add(SupplierPaymentEffect.RootPaymentId(correction, correctionsById));
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            if (!advancesById.TryGetValue(root, out var advance))
            {
                throw new InvalidOperationException("A supplier advance is missing its record.");
            }

            var tip = SupplierPaymentEffect.Resolve(advance, corrections);
            if (tip.Voided || tip.AccountId != accountId)
            {
                continue;
            }

            LedgerMovement movement;
            int sequence;
            if (tip.CorrectionId is null)
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierAdvanceRules.Purpose
                    && candidate.SupplierAdvanceId == root).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != advance.AccountId
                    || matches[0].Amount != advance.Amount
                    || matches[0].BusinessOn != advance.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A supplier advance does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = movement.PostingSequence;
            }
            else
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierAdvanceCorrectionRules.Purpose
                    && candidate.SupplierAdvanceCorrectionId == tip.CorrectionId
                    && candidate.LegRole == SupplierAdvanceCorrectionRules.Replacement).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != tip.AccountId
                    || matches[0].Amount != tip.Amount
                    || matches[0].BusinessOn != tip.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A supplier-advance replacement does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = AdvanceEconomicSequence(movement, movements, advancesById, correctionsById, []);
            }

            results.Add(new EconomicEntry(
                movement.Id,
                accountId,
                SupplierAdvanceRules.Source,
                root,
                tip.CorrectionId,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null));
        }

        return results;
    }

    private static int AdvanceEconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerPayment> advancesById,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> correctionsById,
        HashSet<Guid> seen)
    {
        var correction = correctionsById[movement.SupplierAdvanceCorrectionId!.Value];
        if (!seen.Add(correction.Id))
        {
            throw new InvalidOperationException("A supplier-advance correction chain cannot cycle.");
        }

        Guid substitutedAccount;
        DateOnly substitutedDate;
        LedgerMovement? substituted;
        if (correction.TargetPaymentId is Guid advanceId)
        {
            if (!advancesById.TryGetValue(advanceId, out var advance))
            {
                throw new InvalidOperationException("A supplier advance is missing its record.");
            }

            substitutedAccount = advance.AccountId;
            substitutedDate = advance.BusinessOn;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierAdvanceRules.Purpose && candidate.SupplierAdvanceId == advanceId);
        }
        else if (correction.TargetCorrectionId is Guid parentId && correctionsById.TryGetValue(parentId, out var parent))
        {
            if (parent.ReplacementAccountId is not Guid parentAccount || parent.ReplacementBusinessOn is not DateOnly parentDate)
            {
                throw new InvalidOperationException("A supplier-advance replacement is incomplete.");
            }

            substitutedAccount = parentAccount;
            substitutedDate = parentDate;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierAdvanceCorrectionRules.Purpose
                && candidate.LegRole == SupplierAdvanceCorrectionRules.Replacement
                && candidate.SupplierAdvanceCorrectionId == parentId);
        }
        else
        {
            throw new InvalidOperationException("A supplier-advance correction is missing its record.");
        }

        if (substitutedAccount == movement.AccountId && substitutedDate == movement.BusinessOn)
        {
            if (substituted is null)
            {
                throw new InvalidOperationException("A supplier-advance replacement is missing the movement it replaces.");
            }

            if (substituted.Purpose == SupplierAdvanceRules.Purpose)
            {
                return substituted.PostingSequence;
            }

            return AdvanceEconomicSequence(substituted, movements, advancesById, correctionsById, seen);
        }

        return movement.PostingSequence;
    }

    private static IReadOnlyList<EconomicEntry> ExpenseAdvanceEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements)
    {
        var results = new List<EconomicEntry>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == ExpenseAdvanceRules.Purpose)
            {
                if (movement.Direction != AccountMovementDirection.Out
                    || movement.LegRole is not null
                    || movement.ExpenseAdvanceId is not Guid advanceId)
                {
                    throw new InvalidOperationException("An expense advance does not match its outgoing movement.");
                }

                results.Add(new EconomicEntry(
                    movement.Id,
                    accountId,
                    ExpenseAdvanceRules.Source,
                    advanceId,
                    null,
                    movement.Direction,
                    movement.Amount,
                    movement.BusinessOn,
                    movement.PostingSequence,
                    null));
            }
            else if (movement.Purpose == ExpenseAdvanceReturnRules.Purpose)
            {
                if (movement.Direction != AccountMovementDirection.In
                    || movement.LegRole is not null
                    || movement.ExpenseAdvanceReturnId is not Guid returnId)
                {
                    throw new InvalidOperationException("An expense-advance return does not match its incoming movement.");
                }

                results.Add(new EconomicEntry(
                    movement.Id,
                    accountId,
                    ExpenseAdvanceReturnRules.Source,
                    returnId,
                    null,
                    movement.Direction,
                    movement.Amount,
                    movement.BusinessOn,
                    movement.PostingSequence,
                    null));
            }
        }

        return results;
    }

    private static IReadOnlyList<EconomicEntry> CustomerRefundEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerPayment> refunds,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var refundsById = refunds.ToDictionary(refund => refund.Id);
        var correctionsById = corrections.ToDictionary(correction => correction.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == CustomerRefundRules.Purpose)
            {
                if (movement.CustomerRefundId is not Guid refundId || !refundsById.ContainsKey(refundId))
                {
                    throw new InvalidOperationException("A customer refund is missing its record.");
                }

                roots.Add(refundId);
            }
            else if (movement.Purpose == CustomerRefundCorrectionRules.Purpose)
            {
                if (movement.CustomerRefundCorrectionId is not Guid correctionId
                    || !correctionsById.TryGetValue(correctionId, out var correction))
                {
                    throw new InvalidOperationException("A customer-refund correction is missing its record.");
                }

                roots.Add(SupplierPaymentEffect.RootPaymentId(correction, correctionsById));
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            if (!refundsById.TryGetValue(root, out var refund))
            {
                throw new InvalidOperationException("A customer refund is missing its record.");
            }

            var tip = SupplierPaymentEffect.Resolve(refund, corrections);
            if (tip.Voided || tip.AccountId != accountId)
            {
                continue;
            }

            LedgerMovement movement;
            int sequence;
            if (tip.CorrectionId is null)
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == CustomerRefundRules.Purpose
                    && candidate.CustomerRefundId == root).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != refund.AccountId
                    || matches[0].Amount != refund.Amount
                    || matches[0].BusinessOn != refund.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A customer refund does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = movement.PostingSequence;
            }
            else
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == CustomerRefundCorrectionRules.Purpose
                    && candidate.CustomerRefundCorrectionId == tip.CorrectionId
                    && candidate.LegRole == CustomerRefundCorrectionRules.Replacement).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != tip.AccountId
                    || matches[0].Amount != tip.Amount
                    || matches[0].BusinessOn != tip.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A customer-refund replacement does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = CustomerRefundEconomicSequence(movement, movements, refundsById, correctionsById, []);
            }

            results.Add(new EconomicEntry(
                movement.Id,
                accountId,
                CustomerRefundRules.Source,
                root,
                tip.CorrectionId,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null));
        }

        return results;
    }

    private static int CustomerRefundEconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerPayment> refundsById,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> correctionsById,
        HashSet<Guid> seen)
    {
        var correction = correctionsById[movement.CustomerRefundCorrectionId!.Value];
        if (!seen.Add(correction.Id))
        {
            throw new InvalidOperationException("A customer-refund correction chain cannot cycle.");
        }

        Guid substitutedAccount;
        DateOnly substitutedDate;
        LedgerMovement? substituted;
        if (correction.TargetPaymentId is Guid refundId)
        {
            if (!refundsById.TryGetValue(refundId, out var refund))
            {
                throw new InvalidOperationException("A customer refund is missing its record.");
            }

            substitutedAccount = refund.AccountId;
            substitutedDate = refund.BusinessOn;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == CustomerRefundRules.Purpose && candidate.CustomerRefundId == refundId);
        }
        else if (correction.TargetCorrectionId is Guid parentId && correctionsById.TryGetValue(parentId, out var parent))
        {
            if (parent.ReplacementAccountId is not Guid parentAccount || parent.ReplacementBusinessOn is not DateOnly parentDate)
            {
                throw new InvalidOperationException("A customer-refund replacement is incomplete.");
            }

            substitutedAccount = parentAccount;
            substitutedDate = parentDate;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == CustomerRefundCorrectionRules.Purpose
                && candidate.LegRole == CustomerRefundCorrectionRules.Replacement
                && candidate.CustomerRefundCorrectionId == parentId);
        }
        else
        {
            throw new InvalidOperationException("A customer-refund correction is missing its record.");
        }

        if (substitutedAccount == movement.AccountId && substitutedDate == movement.BusinessOn)
        {
            if (substituted is null)
            {
                throw new InvalidOperationException("A customer-refund replacement is missing the movement it replaces.");
            }

            if (substituted.Purpose == CustomerRefundRules.Purpose)
            {
                return substituted.PostingSequence;
            }

            return CustomerRefundEconomicSequence(substituted, movements, refundsById, correctionsById, seen);
        }

        return movement.PostingSequence;
    }

    private static IReadOnlyList<EconomicEntry> SupplierRefundEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerPayment> refunds,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var refundsById = refunds.ToDictionary(refund => refund.Id);
        var correctionsById = corrections.ToDictionary(correction => correction.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == SupplierRefundRules.Purpose)
            {
                if (movement.SupplierRefundId is not Guid refundId || !refundsById.ContainsKey(refundId))
                {
                    throw new InvalidOperationException("A supplier refund is missing its record.");
                }

                roots.Add(refundId);
            }
            else if (movement.Purpose == SupplierRefundCorrectionRules.Purpose)
            {
                if (movement.SupplierRefundCorrectionId is not Guid correctionId
                    || !correctionsById.TryGetValue(correctionId, out var correction))
                {
                    throw new InvalidOperationException("A supplier-refund correction is missing its record.");
                }

                roots.Add(SupplierPaymentEffect.RootPaymentId(correction, correctionsById));
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            if (!refundsById.TryGetValue(root, out var refund))
            {
                throw new InvalidOperationException("A supplier refund is missing its record.");
            }

            var tip = SupplierPaymentEffect.Resolve(refund, corrections);
            if (tip.Voided || tip.AccountId != accountId)
            {
                continue;
            }

            LedgerMovement movement;
            int sequence;
            if (tip.CorrectionId is null)
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierRefundRules.Purpose
                    && candidate.SupplierRefundId == root).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != refund.AccountId
                    || matches[0].Amount != refund.Amount
                    || matches[0].BusinessOn != refund.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.In)
                {
                    throw new InvalidOperationException("A supplier refund does not match its incoming movement.");
                }

                movement = matches[0];
                sequence = movement.PostingSequence;
            }
            else
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == SupplierRefundCorrectionRules.Purpose
                    && candidate.SupplierRefundCorrectionId == tip.CorrectionId
                    && candidate.LegRole == SupplierRefundCorrectionRules.Replacement).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != tip.AccountId
                    || matches[0].Amount != tip.Amount
                    || matches[0].BusinessOn != tip.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.In)
                {
                    throw new InvalidOperationException("A supplier-refund replacement does not match its incoming movement.");
                }

                movement = matches[0];
                sequence = RefundEconomicSequence(movement, movements, refundsById, correctionsById, []);
            }

            results.Add(new EconomicEntry(
                movement.Id,
                accountId,
                SupplierRefundRules.Source,
                root,
                tip.CorrectionId,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null));
        }

        return results;
    }

    private static int RefundEconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerPayment> refundsById,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> correctionsById,
        HashSet<Guid> seen)
    {
        var correction = correctionsById[movement.SupplierRefundCorrectionId!.Value];
        if (!seen.Add(correction.Id))
        {
            throw new InvalidOperationException("A supplier-refund correction chain cannot cycle.");
        }

        Guid substitutedAccount;
        DateOnly substitutedDate;
        LedgerMovement? substituted;
        if (correction.TargetPaymentId is Guid refundId)
        {
            if (!refundsById.TryGetValue(refundId, out var refund))
            {
                throw new InvalidOperationException("A supplier refund is missing its record.");
            }

            substitutedAccount = refund.AccountId;
            substitutedDate = refund.BusinessOn;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierRefundRules.Purpose && candidate.SupplierRefundId == refundId);
        }
        else if (correction.TargetCorrectionId is Guid parentId && correctionsById.TryGetValue(parentId, out var parent))
        {
            if (parent.ReplacementAccountId is not Guid parentAccount || parent.ReplacementBusinessOn is not DateOnly parentDate)
            {
                throw new InvalidOperationException("A supplier-refund replacement is incomplete.");
            }

            substitutedAccount = parentAccount;
            substitutedDate = parentDate;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == SupplierRefundCorrectionRules.Purpose
                && candidate.LegRole == SupplierRefundCorrectionRules.Replacement
                && candidate.SupplierRefundCorrectionId == parentId);
        }
        else
        {
            throw new InvalidOperationException("A supplier-refund correction is missing its record.");
        }

        if (substitutedAccount == movement.AccountId && substitutedDate == movement.BusinessOn)
        {
            if (substituted is null)
            {
                throw new InvalidOperationException("A supplier-refund replacement is missing the movement it replaces.");
            }

            if (substituted.Purpose == SupplierRefundRules.Purpose)
            {
                return substituted.PostingSequence;
            }

            return RefundEconomicSequence(substituted, movements, refundsById, correctionsById, seen);
        }

        return movement.PostingSequence;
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

    private static IReadOnlyList<EconomicEntry> ReimbursementPayoutEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerPayment> payouts,
        IReadOnlyList<LedgerSupplierPaymentCorrection> corrections)
    {
        var payoutsById = payouts.ToDictionary(p => p.Id);
        var correctionsById = corrections.ToDictionary(c => c.Id);
        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.Purpose == ReimbursementPayoutRules.Purpose)
            {
                roots.Add(movement.Id);
            }
            else if (movement.Purpose == ReimbursementPayoutCorrectionRules.Purpose)
            {
                if (movement.ReimbursementPayoutCorrectionId is not Guid correctionId
                    || !correctionsById.TryGetValue(correctionId, out var correction))
                {
                    throw new InvalidOperationException("A reimbursement-payout correction is missing its record.");
                }

                roots.Add(SupplierPaymentEffect.RootPaymentId(correction, correctionsById));
            }
        }

        var results = new List<EconomicEntry>();
        foreach (var root in roots)
        {
            if (!payoutsById.TryGetValue(root, out var payout))
            {
                throw new InvalidOperationException("A reimbursement payout is missing its record.");
            }

            var tip = SupplierPaymentEffect.Resolve(payout, corrections);
            if (tip.Voided || tip.AccountId != accountId)
            {
                continue;
            }

            LedgerMovement movement;
            int sequence;
            if (tip.CorrectionId is null)
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == ReimbursementPayoutRules.Purpose
                    && candidate.Id == root).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != payout.AccountId
                    || matches[0].Amount != payout.Amount
                    || matches[0].BusinessOn != payout.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A reimbursement payout does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = movement.PostingSequence;
            }
            else
            {
                var matches = movements.Where(candidate =>
                    candidate.Purpose == ReimbursementPayoutCorrectionRules.Purpose
                    && candidate.ReimbursementPayoutCorrectionId == tip.CorrectionId
                    && candidate.LegRole == ReimbursementPayoutCorrectionRules.Replacement).ToArray();
                if (matches.Length != 1
                    || matches[0].AccountId != tip.AccountId
                    || matches[0].Amount != tip.Amount
                    || matches[0].BusinessOn != tip.BusinessOn
                    || matches[0].Direction != AccountMovementDirection.Out)
                {
                    throw new InvalidOperationException("A reimbursement-payout replacement does not match its outgoing movement.");
                }

                movement = matches[0];
                sequence = ReimbursementPayoutEconomicSequence(movement, movements, payoutsById, correctionsById, []);
            }

            results.Add(new EconomicEntry(
                movement.Id,
                accountId,
                ReimbursementPayoutRules.Purpose,
                root,
                tip.CorrectionId,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null));
        }

        return results;
    }

    private static int ReimbursementPayoutEconomicSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerPayment> payoutsById,
        IReadOnlyDictionary<Guid, LedgerSupplierPaymentCorrection> correctionsById,
        HashSet<Guid> seen)
    {
        var correction = correctionsById[movement.ReimbursementPayoutCorrectionId!.Value];
        if (!seen.Add(correction.Id))
        {
            throw new InvalidOperationException("A reimbursement-payout correction chain cannot cycle.");
        }

        Guid substitutedAccount;
        DateOnly substitutedDate;
        LedgerMovement? substituted;
        if (correction.TargetPaymentId is Guid payoutId)
        {
            if (!payoutsById.TryGetValue(payoutId, out var payout))
            {
                throw new InvalidOperationException("A reimbursement payout is missing its record.");
            }

            substitutedAccount = payout.AccountId;
            substitutedDate = payout.BusinessOn;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == ReimbursementPayoutRules.Purpose && candidate.Id == payoutId);
        }
        else if (correction.TargetCorrectionId is Guid parentId && correctionsById.TryGetValue(parentId, out var parent))
        {
            if (parent.ReplacementAccountId is not Guid parentAccount || parent.ReplacementBusinessOn is not DateOnly parentDate)
            {
                throw new InvalidOperationException("A reimbursement-payout replacement is incomplete.");
            }

            substitutedAccount = parentAccount;
            substitutedDate = parentDate;
            substituted = movements.SingleOrDefault(candidate =>
                candidate.Purpose == ReimbursementPayoutCorrectionRules.Purpose
                && candidate.LegRole == ReimbursementPayoutCorrectionRules.Replacement
                && candidate.ReimbursementPayoutCorrectionId == parentId);
        }
        else
        {
            throw new InvalidOperationException("A reimbursement-payout correction is missing its record.");
        }

        if (substitutedAccount == movement.AccountId && substitutedDate == movement.BusinessOn)
        {
            if (substituted is null)
            {
                throw new InvalidOperationException("A reimbursement-payout replacement is missing the movement it replaces.");
            }

            if (substituted.Purpose == ReimbursementPayoutRules.Purpose)
            {
                return substituted.PostingSequence;
            }

            return ReimbursementPayoutEconomicSequence(substituted, movements, payoutsById, correctionsById, seen);
        }

        return movement.PostingSequence;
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
            "transfer",
            rootTransferId,
            correctionId,
            movement.Direction,
            movement.Amount,
            movement.BusinessOn,
            economicSequence,
            counterpartyAccountId);

    private static IEnumerable<EconomicEntry> ReceiptEntries(
        Guid accountId,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerReceipt> receipts,
        IReadOnlyList<LedgerReceiptCorrection> corrections)
    {
        var receiptsById = receipts.ToDictionary(receipt => receipt.Id);
        var createdBy = new Dictionary<Guid, LedgerReceiptCorrection>();
        var byTarget = new Dictionary<Guid, LedgerReceiptCorrection>();
        foreach (var correction in corrections)
        {
            if (!byTarget.TryAdd(correction.TargetReceiptId, correction))
            {
                throw new InvalidOperationException("A receipt correction chain is ambiguous.");
            }

            if (correction.ReplacementReceiptId is Guid replacementId && !createdBy.TryAdd(replacementId, correction))
            {
                throw new InvalidOperationException("A receipt correction chain is ambiguous.");
            }
        }

        var roots = new HashSet<Guid>();
        foreach (var movement in movements)
        {
            if (movement.AccountId != accountId)
            {
                continue;
            }

            if (movement.Purpose == ReceiptRules.Purpose)
            {
                if (movement.ReceiptId is not Guid receiptId || !receiptsById.ContainsKey(receiptId))
                {
                    throw new InvalidOperationException("An effective receipt is missing its record.");
                }

                roots.Add(RootReceipt(receiptId, createdBy));
            }
            else if (movement.Purpose == ReceiptCorrectionRules.Purpose)
            {
                if (movement.ReceiptCorrectionId is not Guid correctionId)
                {
                    throw new InvalidOperationException("A receipt correction is missing its record.");
                }

                var correction = corrections.SingleOrDefault(candidate => candidate.Id == correctionId)
                    ?? throw new InvalidOperationException("A receipt correction is missing its record.");
                roots.Add(RootReceipt(correction.TargetReceiptId, createdBy));
            }
        }

        foreach (var root in roots)
        {
            var tip = ResolveReceiptTip(root, byTarget);
            if (tip.Voided || tip.ReceiptId is not Guid receiptId)
            {
                continue;
            }

            if (!receiptsById.TryGetValue(receiptId, out var receipt))
            {
                throw new InvalidOperationException("An effective receipt is missing its record.");
            }

            if (receipt.AccountId != accountId)
            {
                continue;
            }

            var movement = movements.SingleOrDefault(candidate =>
                candidate.AccountId == accountId
                && candidate.ReceiptId == receiptId
                && candidate.Purpose == ReceiptRules.Purpose);
            if (movement is null)
            {
                throw new InvalidOperationException("An effective receipt is missing its movement.");
            }

            var sequence = ReceiptSequence(movement, movements, createdBy, []);
            yield return new EconomicEntry(
                movement.Id,
                accountId,
                ReceiptRules.Source,
                root,
                null,
                movement.Direction,
                movement.Amount,
                movement.BusinessOn,
                sequence,
                null);
        }
    }

    private readonly record struct ReceiptTip(bool Voided, Guid? ReceiptId);

    private static ReceiptTip ResolveReceiptTip(Guid receiptId, IReadOnlyDictionary<Guid, LedgerReceiptCorrection> byTarget)
    {
        var current = receiptId;
        var guard = 0;
        while (byTarget.TryGetValue(current, out var next))
        {
            if (++guard > byTarget.Count + 1)
            {
                throw new InvalidOperationException("A receipt correction chain cannot cycle.");
            }

            if (next.Action == CorrectionRules.Void)
            {
                return new ReceiptTip(true, null);
            }

            if (next.Action != CorrectionRules.Replace || next.ReplacementReceiptId is not Guid replacementId)
            {
                throw new InvalidOperationException("A receipt correction action must be void or replace.");
            }

            current = replacementId;
        }

        return new ReceiptTip(false, current);
    }

    private static Guid RootReceipt(Guid receiptId, IReadOnlyDictionary<Guid, LedgerReceiptCorrection> createdBy)
    {
        var current = receiptId;
        var guard = 0;
        while (createdBy.TryGetValue(current, out var correction))
        {
            if (++guard > createdBy.Count + 1)
            {
                throw new InvalidOperationException("A receipt correction chain cannot cycle.");
            }

            current = correction.TargetReceiptId;
        }

        return current;
    }

    private static int ReceiptSequence(
        LedgerMovement movement,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyDictionary<Guid, LedgerReceiptCorrection> createdBy,
        HashSet<Guid> visiting)
    {
        if (movement.ReceiptId is not Guid receiptId || !createdBy.TryGetValue(receiptId, out var creator))
        {
            return movement.PostingSequence;
        }

        if (!visiting.Add(movement.Id))
        {
            throw new InvalidOperationException("A receipt correction chain cannot cycle.");
        }

        var substituted = movements.SingleOrDefault(candidate =>
            candidate.ReceiptId == creator.TargetReceiptId && candidate.Purpose == ReceiptRules.Purpose);
        if (substituted is not null
            && substituted.AccountId == movement.AccountId
            && substituted.BusinessOn == movement.BusinessOn)
        {
            return ReceiptSequence(substituted, movements, createdBy, visiting);
        }

        return movement.PostingSequence;
    }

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
