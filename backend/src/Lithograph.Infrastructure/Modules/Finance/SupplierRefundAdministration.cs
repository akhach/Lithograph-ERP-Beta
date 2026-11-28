using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class SupplierRefundAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IDirectorMembership directors,
    TimeProvider clock,
    ISupplierRefundFault faults) : ISupplierRefunds
{
    public async Task<SupplierRefundResponse> CreateAsync(
        Caller actor,
        SupplierRefundInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireRecordedAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierRefundValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierRefundValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (refundId, token) => ReadForActorAsync(actor, refundId, token),
            cancellationToken);
    }

    public async Task<SupplierRefundResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierRefundRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierRefundRules.Resource)
        {
            throw NotFound(SupplierRefundRules.NotFoundMessage);
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public async Task<SupplierRefundCorrectionResponse> CorrectAsync(
        Caller actor,
        SupplierRefundCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireCorrectionAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierRefundValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierRefundValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostCorrectionAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadCorrectionForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<SupplierRefundCorrectionResponse> ResolveCorrectionAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierRefundCorrectionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierRefundCorrectionRules.Resource)
        {
            throw NotFound(SupplierRefundCorrectionRules.NotFoundMessage);
        }

        return await ReadCorrectionForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        SupplierRefundDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Advance(draft.AdvanceId), cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var account = await RequireAccountAsync(draft.AccountId, cancellationToken);
        if (draft.BusinessOn < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var advance = await db.SupplierAdvances.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.AdvanceId, cancellationToken);
        if (advance is null)
        {
            throw NotFound(SupplierRefundRules.AdvanceMessage);
        }

        var figures = await FiguresAsync(advance.Id, cancellationToken);
        if (draft.Amount > figures.Available)
        {
            throw RequestException.Validation("amount", SupplierRefundRules.OverAvailableMessage);
        }

        var refundId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var prospective = new LedgerMovement(
            Guid.CreateVersion7(),
            account.Id,
            null,
            null,
            AccountMovementDirection.In,
            SupplierRefundRules.Purpose,
            null,
            draft.Amount,
            draft.BusinessOn,
            sequence,
            SupplierRefundId: refundId);
        var entries = EffectiveHistory.ForAccount(
            account.Id,
            snapshot.Movements.Append(prospective).ToArray(),
            snapshot.Transfers,
            snapshot.Corrections,
            snapshot.Receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds.Append(new LedgerPayment(refundId, account.Id, draft.Amount, draft.BusinessOn)).ToArray(),
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections);
        RejectBreach(account, entries, "accountId");

        await faults.BeforeRefundWriteAsync(cancellationToken);
        db.SupplierRefunds.Add(new SupplierRefund
        {
            Id = refundId,
            AdvanceId = advance.Id,
            AccountId = account.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        AccountMovementWriter.AddSupplierRefund(
            db,
            account.Id,
            refundId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            context.UtcNow);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        return new IdempotencyOutcome(SupplierRefundRules.Resource, refundId);
    }

    private async Task<IdempotencyOutcome> PostCorrectionAsync(
        Caller actor,
        SupplierRefundCorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        var target = await ReadTargetAsync(draft, cancellationToken);
        var accountIds = draft.Action == CorrectionRules.Replace && draft.AccountId != target.AccountId
            ? new[] { target.AccountId, draft.AccountId!.Value }
            : new[] { target.AccountId };
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(accountIds))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Advance(target.AdvanceId), cancellationToken);
        target = await ReadTargetAsync(draft, cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.Action == CorrectionRules.Replace && draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id) || account.Id == target.AccountId || account.Id == draft.AccountId)
            .ToListAsync(cancellationToken);
        foreach (var account in accounts)
        {
            if (!string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal)
                || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
            {
                throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
            }
        }

        if (draft.Action == CorrectionRules.Replace)
        {
            var replacement = accounts.SingleOrDefault(account => account.Id == draft.AccountId);
            if (replacement is null)
            {
                throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
            }

            if (draft.BusinessOn < replacement.OpeningOn)
            {
                throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
            }
        }

        var figures = await FiguresAsync(target.AdvanceId, cancellationToken);
        var next = draft.Action == CorrectionRules.Void ? 0m : draft.Amount!.Value;
        if (next > figures.Available + target.Amount)
        {
            throw RequestException.Validation("amount", SupplierRefundCorrectionRules.OverAvailableMessage);
        }

        var sequences = new Dictionary<Guid, int>();
        foreach (var accountId in accounts.Select(account => account.Id).Distinct())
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
        await RejectCorrectionBreachAsync(draft, target, correctionId, accounts, offsetSequence, replacementSequence, cancellationToken);

        var recordedAt = context.UtcNow;
        db.SupplierRefundCorrections.Add(new SupplierRefundCorrection
        {
            Id = correctionId,
            TargetRefundId = draft.TargetRefundId,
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
        catch (DbUpdateException exception) when (IsDuplicate(exception, "target"))
        {
            throw RequestException.Validation(draft.TargetRefundId is null ? "targetCorrectionId" : "targetRefundId", CorrectionRules.StaleTargetMessage);
        }

        AccountMovementWriter.AddSupplierRefundCorrection(
            db,
            target.AccountId,
            correctionId,
            SupplierRefundCorrectionRules.Offset,
            AccountMovementDirection.Out,
            target.Amount,
            AccountRules.Amd,
            target.BusinessOn,
            offsetSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        if (draft.Action == CorrectionRules.Replace)
        {
            AccountMovementWriter.AddSupplierRefundCorrection(
                db,
                draft.AccountId!.Value,
                correctionId,
                SupplierRefundCorrectionRules.Replacement,
                AccountMovementDirection.In,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        return new IdempotencyOutcome(SupplierRefundCorrectionRules.Resource, correctionId);
    }

    private async Task RejectCorrectionBreachAsync(
        SupplierRefundCorrectionDraft draft,
        RefundTarget target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSequence,
        int? replacementSequence,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var corrections = snapshot.SupplierRefundCorrections.Append(new LedgerSupplierPaymentCorrection(
            correctionId,
            draft.TargetRefundId,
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
            AccountMovementDirection.Out,
            SupplierRefundCorrectionRules.Purpose,
            SupplierRefundCorrectionRules.Offset,
            target.Amount,
            target.BusinessOn,
            offsetSequence,
            SupplierRefundCorrectionId: correctionId));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(new LedgerMovement(
                Guid.CreateVersion7(),
                draft.AccountId!.Value,
                null,
                null,
                AccountMovementDirection.In,
                SupplierRefundCorrectionRules.Purpose,
                SupplierRefundCorrectionRules.Replacement,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                SupplierRefundCorrectionId: correctionId));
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
                corrections,
                snapshot.CustomerRefunds,
                snapshot.CustomerRefundCorrections);
            RejectBreach(account, entries, "accountId");
        }
    }

    private async Task<SupplierRefundResponse> ReadForActorAsync(Caller actor, Guid refundId, CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadAsync(refundId, token), cancellationToken);
    }

    private async Task<SupplierRefundResponse> ReadAsync(Guid refundId, CancellationToken cancellationToken)
    {
        var refund = await db.SupplierRefunds.AsNoTracking().SingleOrDefaultAsync(row => row.Id == refundId, cancellationToken);
        if (refund is null)
        {
            throw NotFound(SupplierRefundRules.NotFoundMessage);
        }

        var accountName = await db.Accounts.AsNoTracking()
            .Where(row => row.Id == refund.AccountId)
            .Select(row => row.Name)
            .SingleAsync(cancellationToken);
        var figures = await FiguresAsync(refund.AdvanceId, cancellationToken);
        return new SupplierRefundResponse(
            refund.Id,
            refund.AdvanceId,
            AccountValidation.FormatWhole(refund.Amount),
            refund.BusinessOn.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(figures.Available),
            AccountValidation.FormatWhole(figures.Applied),
            refund.AccountId,
            accountName);
    }

    private async Task<SupplierRefundCorrectionResponse> ReadCorrectionForActorAsync(
        Caller actor,
        Guid correctionId,
        CancellationToken cancellationToken)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadCorrectionAsync(correctionId, token), cancellationToken);
    }

    private async Task<SupplierRefundCorrectionResponse> ReadCorrectionAsync(Guid correctionId, CancellationToken cancellationToken)
    {
        var correction = await db.SupplierRefundCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == correctionId, cancellationToken);
        if (correction is null)
        {
            throw NotFound(SupplierRefundCorrectionRules.NotFoundMessage);
        }

        var chain = await CorrectionChains.SupplierRefundsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(SupplierRefundBalance.Map).ToArray();
        var rootRefundId = SupplierPaymentEffect.RootPaymentId(
            mapped.Single(row => row.Id == correction.Id),
            mapped.ToDictionary(row => row.Id));
        var advanceId = await db.SupplierRefunds.AsNoTracking()
            .Where(row => row.Id == rootRefundId)
            .Select(row => row.AdvanceId)
            .SingleAsync(cancellationToken);
        var figures = await FiguresAsync(advanceId, cancellationToken);
        string? accountName = null;
        if (correction.ReplacementAccountId is Guid accountId)
        {
            accountName = await db.Accounts.AsNoTracking()
                .Where(row => row.Id == accountId)
                .Select(row => row.Name)
                .SingleAsync(cancellationToken);
        }

        return new SupplierRefundCorrectionResponse(
            correction.Id,
            correction.Action,
            correction.TargetRefundId,
            correction.TargetCorrectionId,
            advanceId,
            correction.Reason,
            correction.Declaration,
            AccountValidation.FormatWhole(figures.Available),
            AccountValidation.FormatWhole(figures.Applied),
            correction.ReplacementAccountId,
            accountName,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"));
    }

    private async Task<RefundTarget> ReadTargetAsync(SupplierRefundCorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetRefundId is Guid refundId)
        {
            var refund = await db.SupplierRefunds.AsNoTracking().SingleOrDefaultAsync(row => row.Id == refundId, cancellationToken);
            if (refund is null)
            {
                throw NotFound(SupplierRefundRules.NotFoundMessage);
            }

            var corrections = await CorrectionChains.SupplierRefundsTouchingAsync(db, [refund.Id], [], cancellationToken);
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn),
                corrections.Select(SupplierRefundBalance.Map).ToArray());
            if (tip.Voided)
            {
                throw RequestException.Validation("targetRefundId", CorrectionRules.VoidTargetMessage);
            }

            if (tip.CorrectionId is not null)
            {
                throw RequestException.Validation("targetRefundId", CorrectionRules.StaleTargetMessage);
            }

            return new RefundTarget(refund.AdvanceId, refund.AccountId, refund.Amount, refund.BusinessOn);
        }

        var correction = await db.SupplierRefundCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.TargetCorrectionId, cancellationToken);
        if (correction is null || correction.Action == CorrectionRules.Void)
        {
            throw correction is null
                ? NotFound(SupplierRefundCorrectionRules.NotFoundMessage)
                : RequestException.Validation("targetCorrectionId", CorrectionRules.VoidTargetMessage);
        }

        var chain = await CorrectionChains.SupplierRefundsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(SupplierRefundBalance.Map).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var root = await db.SupplierRefunds.AsNoTracking().SingleAsync(row => row.Id == rootId, cancellationToken);
        var current = SupplierPaymentEffect.Resolve(
            new LedgerPayment(root.Id, root.AccountId, root.Amount, root.BusinessOn),
            mapped);
        if (current.Voided || current.CorrectionId != correction.Id)
        {
            throw RequestException.Validation(
                "targetCorrectionId",
                current.Voided ? CorrectionRules.VoidTargetMessage : CorrectionRules.StaleTargetMessage);
        }

        return new RefundTarget(root.AdvanceId, current.AccountId, current.Amount, current.BusinessOn);
    }

    private async Task<(decimal Available, decimal Applied)> FiguresAsync(Guid advanceId, CancellationToken cancellationToken)
    {
        var advance = await db.SupplierAdvances.AsNoTracking().SingleAsync(row => row.Id == advanceId, cancellationToken);
        var corrections = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [advance.Id], [], cancellationToken);
        var tip = SupplierPaymentEffect.Resolve(
            new LedgerPayment(advance.Id, advance.AccountId, advance.Amount, advance.BusinessOn),
            corrections.Select(correction => new LedgerSupplierPaymentCorrection(
                correction.Id,
                correction.TargetAdvanceId,
                correction.TargetCorrectionId,
                correction.Action,
                correction.ReplacementAccountId,
                correction.ReplacementAmount,
                correction.ReplacementBusinessOn,
                correction.Reason)).ToArray());
        var applied = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => application.AdvanceId == advanceId)
            .SumAsync(application => (decimal?)application.Amount, cancellationToken) ?? 0m;
        var released = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => release.AdvanceId == advanceId)
            .SumAsync(release => (decimal?)release.Amount, cancellationToken) ?? 0m;
        var refunded = await SupplierRefundBalance.EffectiveAsync(db, advanceId, cancellationToken);
        var effective = tip.Voided ? 0m : tip.Amount;
        return (effective - (applied - released) - refunded, applied - released);
    }

    private async Task RequireRecordedAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierRefundValidation.CanRecord(current))
        {
            throw Forbidden(SupplierRefundRules.PermissionMessage);
        }
    }

    private async Task RequireCorrectionAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden(SupplierRefundCorrectionRules.PermissionMessage);
        }

        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierRefundValidation.CanCorrect(current))
        {
            throw Forbidden(SupplierRefundCorrectionRules.PermissionMessage);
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

    private async Task<MoneyAccount> RequireAccountAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == accountId, cancellationToken);
        if (account is null
            || !string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal)
            || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        return account;
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private static void RejectBreach(MoneyAccount account, IReadOnlyList<EconomicEntry> entries, string field)
    {
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is null)
        {
            return;
        }

        var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
        throw RequestException.Validation(field, $"{account.Name}: {message}");
    }

    private static void RequireKey(Guid idempotencyKey)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }
    }

    private static bool IsDuplicate(DbUpdateException exception, string fragment)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && postgres.ConstraintName is not null
                && postgres.ConstraintName.Contains(fragment, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static RequestException Forbidden(string message) => new(ErrorCodes.Forbidden, message, 403);

    private static RequestException NotFound(string message) => new(ErrorCodes.NotFound, message, 404);

    private sealed record RefundTarget(Guid AdvanceId, Guid AccountId, decimal Amount, DateOnly BusinessOn);
}
