using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class ReimbursementPayoutCorrectionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IDirectorMembership directors,
    IReimbursementPayoutCorrectionFault faults) : IReimbursementPayoutCorrections
{
    public async Task<ReimbursementPayoutCorrectionResponse> CreateAsync(
        Caller actor,
        ReimbursementPayoutCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireCorrectorAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = ReimbursementPayoutCorrectionValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            ReimbursementPayoutCorrectionValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<ReimbursementPayoutCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireCorrectorAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            ReimbursementPayoutCorrectionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != ReimbursementPayoutCorrectionRules.Resource)
        {
            throw NotFound();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public Task<ReimbursementPayoutCorrectionList> ReadReimbursementAsync(
        Caller actor,
        Guid reimbursementId,
        CancellationToken cancellationToken = default)
    {
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireCorrectorAsync(actor, token);
                var reimbursement = await db.ApprovedReimbursements.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.Id == reimbursementId, token)
                    ?? throw NotFound();
                var paid = await ReimbursementBalances.PaidAsync(db, reimbursement.Id, token);
                var payouts = await db.Movements.AsNoTracking()
                    .Where(movement => movement.ReimbursementId == reimbursement.Id && movement.Purpose == ReimbursementPayoutRules.Purpose)
                    .OrderBy(movement => movement.RecordedAt)
                    .ToListAsync(token);
                var corrections = await CorrectionChains.ReimbursementPayoutsTouchingAsync(
                    db,
                    payouts.Select(p => p.Id).ToArray(),
                    [],
                    token);
                var mapped = corrections.Select(ReimbursementBalances.Map).ToArray();
                var accountIds = payouts.Select(p => p.AccountId)
                    .Concat(mapped.Where(row => row.ReplacementAccountId is not null).Select(row => row.ReplacementAccountId!.Value))
                    .Distinct()
                    .ToArray();
                var names = await db.Accounts.AsNoTracking()
                    .Where(account => accountIds.Contains(account.Id))
                    .ToDictionaryAsync(account => account.Id, account => account.Name, token);
                var entries = payouts.Select(payout =>
                {
                    var payment = new LedgerPayment(payout.Id, payout.AccountId, payout.Amount, payout.BusinessOn);
                    var tip = SupplierPaymentEffect.Resolve(payment, mapped);
                    if (tip.Voided)
                    {
                        return new ReimbursementPayoutCorrectionEntry(payout.Id, null, null, true, null, null, null, null);
                    }

                    var targetPayoutId = tip.CorrectionId is null ? payout.Id : (Guid?)null;
                    return new ReimbursementPayoutCorrectionEntry(
                        payout.Id,
                        targetPayoutId,
                        tip.CorrectionId,
                        false,
                        tip.AccountId,
                        names.GetValueOrDefault(tip.AccountId),
                        AccountValidation.FormatWhole(tip.Amount),
                        tip.BusinessOn.ToString("yyyy-MM-dd"));
                }).ToArray();

                return new ReimbursementPayoutCorrectionList(
                    reimbursement.Id,
                    AccountValidation.FormatWhole(reimbursement.Amount),
                    AccountValidation.FormatWhole(paid),
                    AccountValidation.FormatWhole(reimbursement.Amount - paid),
                    AccountRules.Amd,
                    entries);
            },
            cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        ReimbursementPayoutCorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireCorrectorAsync(actor, cancellationToken);
        var target = await ReadTargetAsync(draft, cancellationToken);
        var accountIds = draft.Action == CorrectionRules.Replace && draft.AccountId != target.AccountId
            ? new[] { target.AccountId, draft.AccountId!.Value }
            : new[] { target.AccountId };
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(accountIds))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Reimbursement(target.ReimbursementId), cancellationToken);
        target = await ReadTargetAsync(draft, cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.Action == CorrectionRules.Replace && draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToListAsync(cancellationToken);
        if (draft.Action == CorrectionRules.Replace)
        {
            var replacement = accounts.SingleOrDefault(account => account.Id == draft.AccountId);
            if (replacement is null
                || !string.Equals(replacement.Currency, AccountRules.Amd, StringComparison.Ordinal)
                || replacement.Kind is not (AccountRules.Cash or AccountRules.Bank))
            {
                throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
            }

            if (draft.BusinessOn < replacement.OpeningOn)
            {
                throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
            }
        }

        var reimbursement = await db.ApprovedReimbursements.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == target.ReimbursementId, cancellationToken);
        var paid = await ReimbursementBalances.PaidAsync(db, reimbursement.Id, cancellationToken);
        var next = draft.Action == CorrectionRules.Void ? 0m : draft.Amount!.Value;
        var remainingAfterExcludingTarget = reimbursement.Amount - (paid - target.Amount);
        if (next > remainingAfterExcludingTarget)
        {
            throw RequestException.Validation("amount", ReimbursementPayoutCorrectionRules.OverRemainingMessage);
        }

        var sequences = new Dictionary<Guid, int>();
        foreach (var accountId in accountIds.Distinct())
        {
            sequences[accountId] = await NextSequenceAsync(accountId, cancellationToken);
        }

        var offsetSequence = sequences[target.AccountId];
        int? replacementSequence = draft.Action == CorrectionRules.Replace
            ? sequences[draft.AccountId!.Value] == offsetSequence && draft.AccountId == target.AccountId
                ? offsetSequence + 1
                : sequences[draft.AccountId!.Value]
            : null;
        var correctionId = Guid.CreateVersion7();
        await RejectBreachAsync(draft, target, correctionId, accounts, offsetSequence, replacementSequence, cancellationToken);

        var recordedAt = context.UtcNow;
        db.ReimbursementPayoutCorrections.Add(new ReimbursementPayoutCorrection
        {
            Id = correctionId,
            TargetPayoutId = draft.TargetPayoutId,
            TargetCorrectionId = draft.TargetCorrectionId,
            Action = draft.Action,
            Reason = draft.Reason,
            Declaration = CorrectionRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
            ReplacementAccountId = draft.AccountId,
            ReplacementAmount = draft.Amount,
            ReplacementCurrency = draft.Action == CorrectionRules.Replace ? AccountRules.Amd : null,
            ReplacementBusinessOn = draft.BusinessOn,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateTarget(exception))
        {
            throw RequestException.Validation(TargetField(draft), ReimbursementPayoutCorrectionRules.StaleTargetMessage);
        }

        AccountMovementWriter.AddReimbursementPayoutCorrection(
            db,
            target.AccountId,
            correctionId,
            ReimbursementPayoutCorrectionRules.Offset,
            AccountMovementDirection.In,
            target.Amount,
            AccountRules.Amd,
            target.BusinessOn,
            offsetSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        if (draft.Action == CorrectionRules.Replace)
        {
            AccountMovementWriter.AddReimbursementPayoutCorrection(
                db,
                draft.AccountId!.Value,
                correctionId,
                ReimbursementPayoutCorrectionRules.Replacement,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        faults.BeforeCorrectionCommit();
        return new IdempotencyOutcome(ReimbursementPayoutCorrectionRules.Resource, correctionId);
    }

    private async Task RejectBreachAsync(
        ReimbursementPayoutCorrectionDraft draft,
        PayoutTarget target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSequence,
        int? replacementSequence,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var corrections = snapshot.ReimbursementPayoutCorrections.Append(new LedgerSupplierPaymentCorrection(
            correctionId,
            draft.TargetPayoutId,
            draft.TargetCorrectionId,
            draft.Action,
            draft.AccountId,
            draft.Amount,
            draft.BusinessOn,
            draft.Reason)).ToArray();
        var movements = snapshot.Movements.ToList();
        movements.Add(new LedgerMovement(
            Guid.CreateVersion7(),
            target.AccountId,
            null,
            null,
            AccountMovementDirection.In,
            ReimbursementPayoutCorrectionRules.Purpose,
            ReimbursementPayoutCorrectionRules.Offset,
            target.Amount,
            target.BusinessOn,
            offsetSequence,
            ReimbursementPayoutCorrectionId: correctionId));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(new LedgerMovement(
                Guid.CreateVersion7(),
                draft.AccountId!.Value,
                null,
                null,
                AccountMovementDirection.Out,
                ReimbursementPayoutCorrectionRules.Purpose,
                ReimbursementPayoutCorrectionRules.Replacement,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                ReimbursementPayoutCorrectionId: correctionId));
        }

        foreach (var account in accounts.OrderBy(account => account.Id))
        {
            var entries = EffectiveHistory.ForAccount(
                account.Id,
                movements,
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
                corrections);
            var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
            if (breach.HasValue)
            {
                var message = breach.Value < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
                throw RequestException.Validation("accountId", $"{account.Name}: {message}");
            }
        }
    }

    private async Task<PayoutTarget> ReadTargetAsync(ReimbursementPayoutCorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetPayoutId is Guid payoutId)
        {
            var payout = await db.Movements.AsNoTracking()
                .SingleOrDefaultAsync(movement => movement.Id == payoutId && movement.Purpose == ReimbursementPayoutRules.Purpose, cancellationToken)
                ?? throw RequestException.Validation("targetPayoutId", ReimbursementPayoutCorrectionRules.NotFoundMessage);
            var alreadyCorrected = await db.ReimbursementPayoutCorrections.AsNoTracking()
                .AnyAsync(correction => correction.TargetPayoutId == payoutId, cancellationToken);
            if (alreadyCorrected)
            {
                throw RequestException.Validation("targetPayoutId", ReimbursementPayoutCorrectionRules.StaleTargetMessage);
            }

            return new PayoutTarget(payout.Id, payout.ReimbursementId!.Value, payout.AccountId, payout.Amount, payout.BusinessOn);
        }

        var parent = await db.ReimbursementPayoutCorrections.AsNoTracking()
            .SingleOrDefaultAsync(correction => correction.Id == draft.TargetCorrectionId, cancellationToken)
            ?? throw RequestException.Validation("targetCorrectionId", ReimbursementPayoutCorrectionRules.NotFoundMessage);
        if (parent.Action == CorrectionRules.Void)
        {
            throw RequestException.Validation("targetCorrectionId", ReimbursementPayoutCorrectionRules.StaleTargetMessage);
        }

        var corrected = await db.ReimbursementPayoutCorrections.AsNoTracking()
            .AnyAsync(correction => correction.TargetCorrectionId == parent.Id, cancellationToken);
        if (corrected)
        {
            throw RequestException.Validation("targetCorrectionId", ReimbursementPayoutCorrectionRules.StaleTargetMessage);
        }

        var rootPayoutId = await RootPayoutIdAsync(parent, cancellationToken);
        var rootMovement = await db.Movements.AsNoTracking()
            .SingleAsync(movement => movement.Id == rootPayoutId, cancellationToken);
        return new PayoutTarget(
            rootPayoutId,
            rootMovement.ReimbursementId!.Value,
            parent.ReplacementAccountId!.Value,
            parent.ReplacementAmount!.Value,
            parent.ReplacementBusinessOn!.Value);
    }

    private async Task<Guid> RootPayoutIdAsync(ReimbursementPayoutCorrection correction, CancellationToken cancellationToken)
    {
        var cursor = correction;
        for (var depth = 0; depth < CorrectionChains.MaximumDepth; depth++)
        {
            if (cursor.TargetPayoutId is Guid payoutId)
            {
                return payoutId;
            }

            if (cursor.TargetCorrectionId is not Guid parentId)
            {
                break;
            }

            cursor = await db.ReimbursementPayoutCorrections.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == parentId, cancellationToken)
                ?? throw RequestException.Validation("targetCorrectionId", ReimbursementPayoutCorrectionRules.NotFoundMessage);
        }

        throw new InvalidOperationException("A reimbursement-payout correction chain cannot cycle.");
    }

    private async Task<ReimbursementPayoutCorrectionResponse> ReadForActorAsync(
        Caller actor,
        Guid correctionId,
        CancellationToken cancellationToken)
    {
        await RequireCorrectorAsync(actor, cancellationToken);
        var correction = await db.ReimbursementPayoutCorrections.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == correctionId, cancellationToken)
            ?? throw NotFound();
        var rootPayoutId = await RootPayoutIdAsync(correction, cancellationToken);
        var rootMovement = await db.Movements.AsNoTracking()
            .SingleAsync(movement => movement.Id == rootPayoutId, cancellationToken);
        var reimbursement = await db.ApprovedReimbursements.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == rootMovement.ReimbursementId, cancellationToken);
        var paid = await ReimbursementBalances.PaidAsync(db, reimbursement.Id, cancellationToken);
        return new ReimbursementPayoutCorrectionResponse(
            correction.Id,
            correction.Action,
            correction.TargetPayoutId,
            correction.TargetCorrectionId,
            rootPayoutId,
            reimbursement.Id,
            correction.Reason,
            correction.Declaration,
            correction.RecordedAt,
            correction.ReplacementAccountId,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(reimbursement.Amount),
            AccountValidation.FormatWhole(paid),
            AccountValidation.FormatWhole(reimbursement.Amount - paid));
    }

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var last = await db.Movements.AsNoTracking()
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (last ?? 0) + 1;
    }

    private async Task RequireCorrectorAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null
            || !ReimbursementPayoutCorrectionValidation.CanCorrect(current)
            || !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw new RequestException(ErrorCodes.Forbidden, ReimbursementPayoutCorrectionRules.PermissionMessage, StatusCodes.Status403Forbidden);
        }
    }

    private async Task<Caller?> ReloadAsync(Caller actor, CancellationToken cancellationToken)
    {
        var active = await db.Users.AsNoTracking().AnyAsync(user => user.Id == actor.UserId && user.IsActive, cancellationToken);
        if (!active)
        {
            return null;
        }

        var codes = await (
            from userRole in db.UserRoles.AsNoTracking()
            join grant in db.RolePermissions.AsNoTracking() on userRole.RoleId equals grant.RoleId
            join permission in db.Permissions.AsNoTracking() on grant.PermissionId equals permission.Id
            where userRole.UserId == actor.UserId
            select permission.Code).ToListAsync(cancellationToken);
        return new Caller(actor.UserId, actor.Username, codes.ToHashSet(StringComparer.Ordinal));
    }

    private async Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        await db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static string TargetField(ReimbursementPayoutCorrectionDraft draft) =>
        draft.TargetPayoutId is not null ? "targetPayoutId" : "targetCorrectionId";

    private static bool IsDuplicateTarget(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
        && (postgres.ConstraintName is "finance_reimbursement_payout_corrections_target_payout_uq"
            or "finance_reimbursement_payout_corrections_target_correction_uq");

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, ReimbursementPayoutCorrectionRules.NotFoundMessage, StatusCodes.Status404NotFound);

    private sealed record PayoutTarget(
        Guid PayoutId,
        Guid ReimbursementId,
        Guid AccountId,
        decimal Amount,
        DateOnly BusinessOn);
}
