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

public sealed class CorrectionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IDirectorMembership directors,
    ICorrectionRecordFault faults) : ICorrectionAdministration
{
    public async Task<CorrectionResponse> CreateAsync(
        Caller actor,
        CorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireAuthorityAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = CorrectionValidation.Normalize(input, today);
        var scope = CorrectionValidation.Scope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<CorrectionResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, CorrectionRules.Command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != CorrectionRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public Task<CorrectionResponse> ReadAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken = default)
    {
        if (!AccountValidation.CanView(actor))
        {
            throw Forbidden();
        }

        return ReadOneAsync(correctionId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        CorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        var discovered = await ReadTargetAsync(draft, cancellationToken);
        if (discovered.Voided)
        {
            throw RequestException.Validation(TargetField(draft), CorrectionRules.VoidTargetMessage);
        }

        var accountIds = AffectedAccounts(discovered, draft);
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(accountIds))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await RequireAuthorityAsync(actor, cancellationToken);
        var target = await ReadTargetAsync(draft, cancellationToken);
        if (target.Voided)
        {
            throw RequestException.Validation(TargetField(draft), CorrectionRules.VoidTargetMessage);
        }

        if (await AlreadyCorrectedAsync(draft, cancellationToken))
        {
            throw RequestException.Validation(TargetField(draft), CorrectionRules.StaleTargetMessage);
        }

        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.Action == CorrectionRules.Replace && draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToListAsync(cancellationToken);
        foreach (var accountId in accountIds)
        {
            if (accounts.All(account => account.Id != accountId))
            {
                throw RequestException.Validation(AccountField(draft, accountId), TransferRules.AccountMessage);
            }
        }

        foreach (var account in accounts)
        {
            if (!string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal))
            {
                throw RequestException.Validation(AccountField(draft, account.Id), AccountRules.CurrencyMessage);
            }
        }

        if (draft.Action == CorrectionRules.Replace)
        {
            var source = accounts.Single(account => account.Id == draft.SourceAccountId);
            var destination = accounts.Single(account => account.Id == draft.DestinationAccountId);
            if (draft.BusinessOn < source.OpeningOn || draft.BusinessOn < destination.OpeningOn)
            {
                throw RequestException.Validation("businessOn", "Enter a business date on or after both accounts' opening dates.");
            }
        }

        var correctionId = Guid.CreateVersion7();
        var recordedAt = context.UtcNow;
        var sequences = await NextSequencesAsync(accountIds, cancellationToken);
        var offsetSourceSequence = Take(sequences, target.SourceAccountId);
        var offsetDestinationSequence = Take(sequences, target.DestinationAccountId);
        int? replacementSourceSequence = null;
        int? replacementDestinationSequence = null;
        if (draft.Action == CorrectionRules.Replace)
        {
            replacementSourceSequence = Take(sequences, draft.SourceAccountId!.Value);
            replacementDestinationSequence = Take(sequences, draft.DestinationAccountId!.Value);
        }

        await RejectEffectiveBreachAsync(
            draft,
            target,
            correctionId,
            accounts,
            offsetSourceSequence,
            offsetDestinationSequence,
            replacementSourceSequence,
            replacementDestinationSequence,
            cancellationToken);

        db.TransferCorrections.Add(new TransferCorrection
        {
            Id = correctionId,
            TargetTransferId = draft.TargetTransferId,
            TargetCorrectionId = draft.TargetCorrectionId,
            Action = draft.Action,
            Reason = draft.Reason,
            Declaration = CorrectionRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
            ReplacementSourceAccountId = draft.SourceAccountId,
            ReplacementDestinationAccountId = draft.DestinationAccountId,
            ReplacementAmount = draft.Amount,
            ReplacementBusinessOn = draft.BusinessOn,
        });
        AccountMovementWriter.AddCorrection(
            db,
            target.SourceAccountId,
            correctionId,
            CorrectionRules.OffsetSource,
            AccountMovementDirection.In,
            target.Amount,
            AccountRules.Amd,
            target.BusinessOn,
            offsetSourceSequence,
            actor.UserId,
            recordedAt);
        AccountMovementWriter.AddCorrection(
            db,
            target.DestinationAccountId,
            correctionId,
            CorrectionRules.OffsetDestination,
            AccountMovementDirection.Out,
            target.Amount,
            AccountRules.Amd,
            target.BusinessOn,
            offsetDestinationSequence,
            actor.UserId,
            recordedAt);
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateTarget(exception))
        {
            throw RequestException.Validation(TargetField(draft), CorrectionRules.StaleTargetMessage);
        }

        faults.AfterOffsetFlush();
        if (draft.Action == CorrectionRules.Replace)
        {
            AccountMovementWriter.AddCorrection(
                db,
                draft.SourceAccountId!.Value,
                correctionId,
                CorrectionRules.ReplacementSource,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementSourceSequence!.Value,
                actor.UserId,
                recordedAt);
            AccountMovementWriter.AddCorrection(
                db,
                draft.DestinationAccountId!.Value,
                correctionId,
                CorrectionRules.ReplacementDestination,
                AccountMovementDirection.In,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementDestinationSequence!.Value,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        await faults.AfterCorrectionHeldAsync(cancellationToken);
        return new IdempotencyOutcome(CorrectionRules.Resource, correctionId);
    }

    private async Task RejectEffectiveBreachAsync(
        CorrectionDraft draft,
        TargetFacts target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSourceSequence,
        int offsetDestinationSequence,
        int? replacementSourceSequence,
        int? replacementDestinationSequence,
        CancellationToken cancellationToken)
    {
        var accountIds = accounts.Select(account => account.Id).ToArray();
        var snapshot = await FinanceLedger.LoadAsync(db, accountIds, cancellationToken);
        var corrections = snapshot.Corrections.Append(new LedgerCorrection(
            correctionId,
            draft.TargetTransferId,
            draft.TargetCorrectionId,
            draft.Action,
            draft.SourceAccountId,
            draft.DestinationAccountId,
            draft.Amount,
            draft.BusinessOn)).ToArray();
        var movements = snapshot.Movements.ToList();
        movements.Add(Synthetic(
            target.SourceAccountId,
            correctionId,
            CorrectionRules.OffsetSource,
            AccountMovementDirection.In,
            target.Amount,
            target.BusinessOn,
            offsetSourceSequence));
        movements.Add(Synthetic(
            target.DestinationAccountId,
            correctionId,
            CorrectionRules.OffsetDestination,
            AccountMovementDirection.Out,
            target.Amount,
            target.BusinessOn,
            offsetDestinationSequence));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(Synthetic(
                draft.SourceAccountId!.Value,
                correctionId,
                CorrectionRules.ReplacementSource,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementSourceSequence!.Value));
            movements.Add(Synthetic(
                draft.DestinationAccountId!.Value,
                correctionId,
                CorrectionRules.ReplacementDestination,
                AccountMovementDirection.In,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementDestinationSequence!.Value));
        }

        foreach (var account in Ordered(accounts))
        {
            var entries = EffectiveHistory.ForAccount(
                account.Id,
                movements,
                snapshot.Transfers,
                corrections,
                snapshot.Receipts,
                snapshot.ReceiptCorrections,
                snapshot.SupplierPayments,
                snapshot.SupplierPaymentCorrections,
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

            var message = breach < 0m ? TransferRules.BelowZeroMessage : TransferRules.AboveCeilingMessage;
            var field = draft.Action == CorrectionRules.Replace ? "amount" : TargetField(draft);
            throw RequestException.Validation(field, $"{account.Name}: {message}");
        }
    }

    private async Task<CorrectionResponse> ReadForActorAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken)
    {
        await RequireAuthorityAsync(actor, cancellationToken);
        return await ReadOneAsync(correctionId, cancellationToken);
    }

    private Task<CorrectionResponse> ReadOneAsync(Guid correctionId, CancellationToken cancellationToken) =>
        runner.ReadSnapshotAsync(
            async token =>
            {
                var correction = await db.TransferCorrections.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.Id == correctionId, token);
                if (correction is null)
                {
                    throw NotMatched();
                }

                var corrections = await db.TransferCorrections.AsNoTracking().ToListAsync(token);
                var rootId = RootTransferId(correction, corrections);
                var affectedIds = new List<Guid>();
                if (correction.TargetTransferId is Guid transferId)
                {
                    var transfer = await db.Transfers.AsNoTracking().SingleAsync(candidate => candidate.Id == transferId, token);
                    affectedIds.Add(transfer.SourceAccountId);
                    affectedIds.Add(transfer.DestinationAccountId);
                }
                else
                {
                    var parent = corrections.Single(candidate => candidate.Id == correction.TargetCorrectionId);
                    affectedIds.Add(parent.ReplacementSourceAccountId!.Value);
                    affectedIds.Add(parent.ReplacementDestinationAccountId!.Value);
                }

                if (correction.ReplacementSourceAccountId is Guid replacementSource)
                {
                    affectedIds.Add(replacementSource);
                }

                if (correction.ReplacementDestinationAccountId is Guid replacementDestination)
                {
                    affectedIds.Add(replacementDestination);
                }

                affectedIds = affectedIds.Distinct().ToList();
                var accountRows = await db.Accounts.AsNoTracking()
                    .Where(account => affectedIds.Contains(account.Id)
                        || account.Id == correction.ReplacementSourceAccountId
                        || account.Id == correction.ReplacementDestinationAccountId)
                    .ToListAsync(token);
                string? Name(Guid? id) => id is Guid accountId ? accountRows.Single(account => account.Id == accountId).Name : null;
                string? Kind(Guid? id) => id is Guid accountId ? accountRows.Single(account => account.Id == accountId).Kind : null;
                var affected = affectedIds
                    .Select(id => accountRows.Single(account => account.Id == id))
                    .Select(account => new CorrectionAccount(account.Id, account.Name, account.Kind))
                    .ToArray();
                return new CorrectionResponse(
                    correction.Id,
                    correction.Action,
                    correction.TargetTransferId,
                    correction.TargetCorrectionId,
                    rootId,
                    correction.Reason,
                    correction.Declaration,
                    correction.RecordedAt,
                    correction.ReplacementSourceAccountId,
                    Name(correction.ReplacementSourceAccountId),
                    Kind(correction.ReplacementSourceAccountId),
                    correction.ReplacementDestinationAccountId,
                    Name(correction.ReplacementDestinationAccountId),
                    Kind(correction.ReplacementDestinationAccountId),
                    correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
                    correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
                    correction.Action == CorrectionRules.Void ? "voided" : "replaced",
                    affected);
            },
            cancellationToken);

    private async Task<TargetFacts> ReadTargetAsync(CorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetTransferId is Guid transferId)
        {
            var transfer = await db.Transfers.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == transferId, cancellationToken);
            if (transfer is null)
            {
                throw NotMatched();
            }

            return new TargetFacts(transfer.SourceAccountId, transfer.DestinationAccountId, transfer.Amount, transfer.BusinessOn, false);
        }

        var correction = await db.TransferCorrections.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == draft.TargetCorrectionId, cancellationToken);
        if (correction is null)
        {
            throw NotMatched();
        }

        if (correction.Action == CorrectionRules.Void)
        {
            return new TargetFacts(Guid.Empty, Guid.Empty, 0m, default, true);
        }

        return new TargetFacts(
            correction.ReplacementSourceAccountId!.Value,
            correction.ReplacementDestinationAccountId!.Value,
            correction.ReplacementAmount!.Value,
            correction.ReplacementBusinessOn!.Value,
            false);
    }

    private async Task<bool> AlreadyCorrectedAsync(CorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetTransferId is Guid transferId)
        {
            return await db.TransferCorrections.AnyAsync(correction => correction.TargetTransferId == transferId, cancellationToken);
        }

        var correctionId = draft.TargetCorrectionId!.Value;
        return await db.TransferCorrections.AnyAsync(correction => correction.TargetCorrectionId == correctionId, cancellationToken);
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

    private static int Take(Dictionary<Guid, int> next, Guid accountId)
    {
        var value = next[accountId];
        next[accountId] = value + 1;
        return value;
    }

    private static List<Guid> AffectedAccounts(TargetFacts target, CorrectionDraft draft)
    {
        var ids = new List<Guid>();
        if (!target.Voided)
        {
            ids.Add(target.SourceAccountId);
            ids.Add(target.DestinationAccountId);
        }

        if (draft.SourceAccountId is Guid source)
        {
            ids.Add(source);
        }

        if (draft.DestinationAccountId is Guid destination)
        {
            ids.Add(destination);
        }

        return ids.Distinct().ToList();
    }

    private static Guid RootTransferId(TransferCorrection correction, IReadOnlyList<TransferCorrection> corrections)
    {
        var guard = 0;
        var current = correction;
        while (true)
        {
            if (++guard > corrections.Count + 1)
            {
                throw new InvalidOperationException("A correction chain cannot cycle.");
            }

            if (current.TargetTransferId is Guid transferId)
            {
                return transferId;
            }

            current = corrections.Single(candidate => candidate.Id == current.TargetCorrectionId);
        }
    }

    private static IEnumerable<MoneyAccount> Ordered(IReadOnlyList<MoneyAccount> accounts) =>
        accounts
            .Select(account => (Account: account, Lock: FinanceAdvisoryLocks.Account(account.Id)))
            .OrderBy(item => item.Lock.Key1)
            .ThenBy(item => item.Lock.Key2)
            .ThenBy(item => item.Account.Id)
            .Select(item => item.Account);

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
            correctionId,
            direction,
            CorrectionRules.Purpose,
            legRole,
            amount,
            businessOn,
            postingSequence);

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

    private static string TargetField(CorrectionDraft draft) =>
        draft.TargetTransferId is not null ? "targetTransferId" : "targetCorrectionId";

    private static string AccountField(CorrectionDraft draft, Guid accountId)
    {
        if (accountId == draft.SourceAccountId)
        {
            return "sourceAccountId";
        }

        if (accountId == draft.DestinationAccountId)
        {
            return "destinationAccountId";
        }

        return TargetField(draft);
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private async Task RequireAuthorityAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!AccountValidation.CanView(actor) || !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, CorrectionRules.NotFoundMessage, 404);

    private sealed record TargetFacts(
        Guid SourceAccountId,
        Guid DestinationAccountId,
        decimal Amount,
        DateOnly BusinessOn,
        bool Voided);
}
