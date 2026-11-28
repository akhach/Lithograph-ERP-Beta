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

public sealed class SupplierPaymentCorrectionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IDirectorMembership directors,
    ISupplierPaymentCorrectionFault faults) : ISupplierPaymentCorrections
{
    public async Task<SupplierPaymentCorrectionResponse> CreateAsync(
        Caller actor,
        SupplierPaymentCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireAuthorityAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierPaymentCorrectionValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierPaymentCorrectionValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<SupplierPaymentCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierPaymentCorrectionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierPaymentCorrectionRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        SupplierPaymentCorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        var discovered = await ReadTargetAsync(draft, cancellationToken);
        var accountIds = AffectedAccounts(discovered, draft);
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(accountIds))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(discovered.PurchaseId), cancellationToken);
        await RequireAuthorityAsync(actor, cancellationToken);
        var target = await ReadTargetAsync(draft, cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn is DateOnly replacementDate && replacementDate > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToListAsync(cancellationToken);
        if (accounts.Count != accountIds.Distinct().Count())
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        foreach (var account in accounts)
        {
            if (!string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal)
                || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
            {
                throw RequestException.Validation(AccountField(draft, account.Id), SupplierPaymentRules.AccountMessage);
            }
        }

        if (draft.Action == CorrectionRules.Replace)
        {
            var replacement = accounts.Single(account => account.Id == draft.AccountId);
            if (draft.BusinessOn < replacement.OpeningOn)
            {
                throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
            }

            await RejectAbovePayableAsync(target, draft.Amount!.Value, cancellationToken);
        }

        var sequences = await NextSequencesAsync(accountIds, cancellationToken);
        var offsetSequence = Take(sequences, target.AccountId);
        int? replacementSequence = draft.Action == CorrectionRules.Replace ? Take(sequences, draft.AccountId!.Value) : null;
        var correctionId = Guid.CreateVersion7();
        await RejectEffectiveBreachAsync(
            draft,
            target,
            correctionId,
            accounts,
            offsetSequence,
            replacementSequence,
            cancellationToken);

        var recordedAt = context.UtcNow;
        db.SupplierPaymentCorrections.Add(new SupplierPaymentCorrection
        {
            Id = correctionId,
            TargetPaymentId = draft.TargetPaymentId,
            TargetCorrectionId = draft.TargetCorrectionId,
            Action = draft.Action,
            Reason = draft.Reason,
            Declaration = CorrectionRules.Declaration,
            PurchaseId = target.PurchaseId,
            ObligationId = target.ObligationId,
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
            throw RequestException.Validation(TargetField(draft), CorrectionRules.StaleTargetMessage);
        }

        AccountMovementWriter.AddSupplierPaymentCorrection(
            db,
            target.AccountId,
            correctionId,
            SupplierPaymentCorrectionRules.Offset,
            AccountMovementDirection.In,
            target.Amount,
            AccountRules.Amd,
            target.BusinessOn,
            offsetSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterOffsetFlush();
        if (draft.Action == CorrectionRules.Replace)
        {
            AccountMovementWriter.AddSupplierPaymentCorrection(
                db,
                draft.AccountId!.Value,
                correctionId,
                SupplierPaymentCorrectionRules.Replacement,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        return new IdempotencyOutcome(SupplierPaymentCorrectionRules.Resource, correctionId);
    }

    private async Task RejectAbovePayableAsync(TargetFacts target, decimal replacementAmount, CancellationToken cancellationToken)
    {
        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == target.ObligationId)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, target.ObligationId, cancellationToken);
        if (applied < target.Amount)
        {
            throw new InvalidOperationException("The effective supplier payment is below the record being corrected.");
        }

        if (replacementAmount > payable - (applied - target.Amount))
        {
            throw RequestException.Validation("amount", SupplierPaymentRules.OverPaymentMessage);
        }
    }

    private async Task RejectEffectiveBreachAsync(
        SupplierPaymentCorrectionDraft draft,
        TargetFacts target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSequence,
        int? replacementSequence,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var corrections = snapshot.SupplierPaymentCorrections.Append(new LedgerSupplierPaymentCorrection(
            correctionId,
            draft.TargetPaymentId,
            draft.TargetCorrectionId,
            draft.Action,
            draft.AccountId,
            draft.Amount,
            draft.BusinessOn,
            draft.Reason)).ToArray();
        var movements = snapshot.Movements.ToList();
        movements.Add(Synthetic(
            target.AccountId,
            correctionId,
            SupplierPaymentCorrectionRules.Offset,
            AccountMovementDirection.In,
            target.Amount,
            target.BusinessOn,
            offsetSequence));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(Synthetic(
                draft.AccountId!.Value,
                correctionId,
                SupplierPaymentCorrectionRules.Replacement,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementSequence!.Value));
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
                corrections,
                snapshot.SupplierAdvances,
                snapshot.SupplierAdvanceCorrections,
                snapshot.SupplierRefunds,
                snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections);
            var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
            if (breach is null)
            {
                continue;
            }

            var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
            throw RequestException.Validation(AccountField(draft, account.Id), $"{account.Name}: {message}");
        }
    }

    private async Task<SupplierPaymentCorrectionResponse> ReadForActorAsync(
        Caller actor,
        Guid correctionId,
        CancellationToken cancellationToken)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        faults.AfterCommittedRead();
        return await runner.ReadSnapshotAsync(token => ReadOneAsync(correctionId, token), cancellationToken);
    }

    private async Task<SupplierPaymentCorrectionResponse> ReadOneAsync(Guid correctionId, CancellationToken cancellationToken)
    {
        var correction = await db.SupplierPaymentCorrections.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == correctionId, cancellationToken);
        if (correction is null)
        {
            throw NotMatched();
        }

        var chain = await CorrectionChains.SupplierPaymentsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(SupplierPayableBalance.Map).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var paymentId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        string? accountName = null;
        if (correction.ReplacementAccountId is Guid accountId)
        {
            accountName = await db.Accounts.AsNoTracking()
                .Where(account => account.Id == accountId)
                .Select(account => account.Name)
                .SingleAsync(cancellationToken);
        }

        return new SupplierPaymentCorrectionResponse(
            correction.Id,
            correction.Action,
            correction.TargetPaymentId,
            correction.TargetCorrectionId,
            paymentId,
            correction.PurchaseId,
            correction.Reason,
            correction.Declaration,
            correction.RecordedAt,
            correction.ReplacementAccountId,
            accountName,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            correction.Action == CorrectionRules.Void ? "voided" : "replaced");
    }

    private async Task<TargetFacts> ReadTargetAsync(SupplierPaymentCorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetPaymentId is Guid paymentId)
        {
            var payment = await db.SupplierPayments.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == paymentId, cancellationToken);
            if (payment is null)
            {
                throw PaymentNotMatched();
            }

            var corrections = await CorrectionChains.SupplierPaymentsTouchingAsync(db, [payment.Id], [], cancellationToken);
            var ledger = corrections.Select(SupplierPayableBalance.Map).ToArray();
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn),
                ledger);
            if (tip.Voided)
            {
                throw RequestException.Validation("targetPaymentId", CorrectionRules.VoidTargetMessage);
            }

            if (tip.CorrectionId is not null)
            {
                throw RequestException.Validation("targetPaymentId", CorrectionRules.StaleTargetMessage);
            }

            return new TargetFacts(payment.PurchaseId, payment.ObligationId, payment.AccountId, payment.Amount, payment.BusinessOn, payment.Id);
        }

        var correction = await db.SupplierPaymentCorrections.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == draft.TargetCorrectionId, cancellationToken);
        if (correction is null)
        {
            throw NotMatched();
        }

        if (correction.Action == CorrectionRules.Void)
        {
            throw RequestException.Validation("targetCorrectionId", CorrectionRules.VoidTargetMessage);
        }

        var chain = await CorrectionChains.SupplierPaymentsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(SupplierPayableBalance.Map).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var root = await db.SupplierPayments.AsNoTracking().SingleAsync(candidate => candidate.Id == rootId, cancellationToken);
        var current = SupplierPaymentEffect.Resolve(
            new LedgerPayment(root.Id, root.AccountId, root.Amount, root.BusinessOn),
            mapped);
        if (current.Voided)
        {
            throw RequestException.Validation("targetCorrectionId", CorrectionRules.VoidTargetMessage);
        }

        if (current.CorrectionId != correction.Id)
        {
            throw RequestException.Validation("targetCorrectionId", CorrectionRules.StaleTargetMessage);
        }

        return new TargetFacts(
            root.PurchaseId,
            root.ObligationId,
            correction.ReplacementAccountId!.Value,
            correction.ReplacementAmount!.Value,
            correction.ReplacementBusinessOn!.Value,
            root.Id);
    }

    private async Task<Dictionary<Guid, int>> NextSequencesAsync(IReadOnlyList<Guid> accountIds, CancellationToken cancellationToken)
    {
        var next = new Dictionary<Guid, int>();
        foreach (var accountId in accountIds.Distinct())
        {
            var max = await db.Movements
                .Where(movement => movement.AccountId == accountId)
                .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
            next[accountId] = (max ?? 0) + 1;
        }

        return next;
    }

    private async Task RequireAuthorityAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }

        var active = await db.Users.AsNoTracking().AnyAsync(user => user.Id == actor.UserId && user.IsActive, cancellationToken);
        if (!active)
        {
            throw Forbidden();
        }

        var codes = await (
            from userRole in db.UserRoles.AsNoTracking()
            join grant in db.RolePermissions.AsNoTracking() on userRole.RoleId equals grant.RoleId
            join permission in db.Permissions.AsNoTracking() on grant.PermissionId equals permission.Id
            where userRole.UserId == actor.UserId
            select permission.Code).ToListAsync(cancellationToken);
        if (!SupplierPaymentCorrectionValidation.CanCorrect(new Caller(actor.UserId, actor.Username, codes.ToHashSet(StringComparer.Ordinal))))
        {
            throw Forbidden();
        }
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static int Take(Dictionary<Guid, int> next, Guid accountId)
    {
        var value = next[accountId];
        next[accountId] = value + 1;
        return value;
    }

    private static List<Guid> AffectedAccounts(TargetFacts target, SupplierPaymentCorrectionDraft draft)
    {
        var ids = new List<Guid> { target.AccountId };
        if (draft.AccountId is Guid replacementId)
        {
            ids.Add(replacementId);
        }

        return ids;
    }

    private static LedgerMovement Synthetic(
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        DateOnly businessOn,
        int postingSequence) =>
        new(
            Guid.CreateVersion7(),
            accountId,
            null,
            null,
            direction,
            SupplierPaymentCorrectionRules.Purpose,
            legRole,
            amount,
            businessOn,
            postingSequence,
            null,
            null,
            null,
            correctionId);

    private static bool IsDuplicateTarget(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && postgres.ConstraintName is not null
                && postgres.ConstraintName.Contains("target", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string TargetField(SupplierPaymentCorrectionDraft draft) =>
        draft.TargetPaymentId is not null ? "targetPaymentId" : "targetCorrectionId";

    private static string AccountField(SupplierPaymentCorrectionDraft draft, Guid accountId) =>
        accountId == draft.AccountId ? "accountId" : TargetField(draft);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, SupplierPaymentCorrectionRules.PermissionMessage, 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, SupplierPaymentCorrectionRules.NotFoundMessage, 404);

    private static RequestException PaymentNotMatched() =>
        new(ErrorCodes.NotFound, SupplierPaymentRules.NotFoundMessage, 404);

    private sealed record TargetFacts(
        Guid PurchaseId,
        Guid ObligationId,
        Guid AccountId,
        decimal Amount,
        DateOnly BusinessOn,
        Guid PaymentId);
}
