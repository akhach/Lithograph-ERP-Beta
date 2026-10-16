using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class TransferAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    ITransferRecordFault faults) : ITransferAdministration
{
    public Task<TransferListResponse> ListAsync(Caller actor, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        RequireView(actor);
        var list = CleanPage(page, pageSize);
        return runner.ReadSnapshotAsync(token => ReadListAsync(list, token), cancellationToken);
    }

    public Task<TransferResponse> ReadAsync(Caller actor, Guid transferId, CancellationToken cancellationToken = default)
    {
        RequireView(actor);
        return ReadOneAsync(transferId, cancellationToken);
    }

    public async Task<TransferResponse> CreateAsync(
        Caller actor,
        TransferInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequireTransfer(actor);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = TransferValidation.Normalize(input, today);
        var scope = TransferValidation.Scope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (transferId, token) => ReadForActorAsync(actor, transferId, token),
            cancellationToken);
    }

    public async Task<TransferResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireTransfer(actor);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, TransferRules.Command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != TransferRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        TransferDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        RequireTransfer(actor);
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(draft.SourceAccountId, draft.DestinationAccountId))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var source = await db.Accounts.SingleOrDefaultAsync(account => account.Id == draft.SourceAccountId, cancellationToken);
        var destination = await db.Accounts.SingleOrDefaultAsync(account => account.Id == draft.DestinationAccountId, cancellationToken);
        if (source is null)
        {
            throw RequestException.Validation("sourceAccountId", TransferRules.AccountMessage);
        }

        if (destination is null)
        {
            throw RequestException.Validation("destinationAccountId", TransferRules.AccountMessage);
        }

        if (!string.Equals(source.Currency, AccountRules.Amd, StringComparison.Ordinal)
            || !string.Equals(destination.Currency, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", AccountRules.CurrencyMessage);
        }

        if (draft.BusinessOn < source.OpeningOn)
        {
            throw RequestException.Validation("businessOn", "Enter a business date on or after the source account's opening date.");
        }

        if (draft.BusinessOn < destination.OpeningOn)
        {
            throw RequestException.Validation("businessOn", "Enter a business date on or after the destination account's opening date.");
        }

        var recordedAt = context.UtcNow;
        var sourceSequence = await NextSequenceAsync(source.Id, cancellationToken);
        var destinationSequence = await NextSequenceAsync(destination.Id, cancellationToken);
        await RejectBreachAsync(source, draft.BusinessOn, AccountMovementDirection.Out, draft.Amount, "sourceAccountId", cancellationToken);
        await RejectBreachAsync(destination, draft.BusinessOn, AccountMovementDirection.In, draft.Amount, "destinationAccountId", cancellationToken);

        var transferId = Guid.CreateVersion7();
        db.Transfers.Add(new AccountTransfer
        {
            Id = transferId,
            SourceAccountId = source.Id,
            DestinationAccountId = destination.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            Note = draft.Note,
            Declaration = TransferRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        AccountMovementWriter.Add(
            db,
            source.Id,
            transferId,
            AccountMovementDirection.Out,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sourceSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterOutgoingFlush();
        AccountMovementWriter.Add(
            db,
            destination.Id,
            transferId,
            AccountMovementDirection.In,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            destinationSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        await faults.AfterTransferHeldAsync(cancellationToken);
        return new IdempotencyOutcome(TransferRules.Resource, transferId);
    }

    private async Task RejectBreachAsync(
        MoneyAccount account,
        DateOnly businessOn,
        string direction,
        decimal amount,
        string field,
        CancellationToken cancellationToken)
    {
        var prior = await SignedSumAsync(account.Id, movement => movement.BusinessOn <= businessOn, cancellationToken);
        var later = await db.Movements.AsNoTracking()
            .Where(movement => movement.AccountId == account.Id && movement.BusinessOn > businessOn)
            .OrderBy(movement => movement.BusinessOn)
            .ThenBy(movement => movement.PostingSequence)
            .Select(movement => movement.Direction == AccountMovementDirection.In ? movement.Amount : -movement.Amount)
            .ToListAsync(cancellationToken);
        var breach = AccountBalances.FirstAffectedBreach(account.OpeningAmount, prior, AccountBalances.Signed(direction, amount), later);
        if (breach is null)
        {
            return;
        }

        var message = breach < 0m ? TransferRules.BelowZeroMessage : TransferRules.AboveCeilingMessage;
        throw RequestException.Validation(field, $"{account.Name}: {message}");
    }

    private async Task<decimal> SignedSumAsync(
        Guid accountId,
        System.Linq.Expressions.Expression<Func<AccountMovement, bool>> predicate,
        CancellationToken cancellationToken)
    {
        var sum = await db.Movements.AsNoTracking()
            .Where(movement => movement.AccountId == accountId)
            .Where(predicate)
            .SumAsync(movement => (decimal?)(movement.Direction == AccountMovementDirection.In ? movement.Amount : -movement.Amount), cancellationToken);
        return sum ?? 0m;
    }

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private async Task<TransferResponse> ReadForActorAsync(Caller actor, Guid transferId, CancellationToken cancellationToken)
    {
        RequireTransfer(actor);
        return await ReadOneAsync(transferId, cancellationToken);
    }

    private Task<TransferResponse> ReadOneAsync(Guid transferId, CancellationToken cancellationToken) =>
        runner.ReadSnapshotAsync(
            async token =>
            {
                var transfer = await db.Transfers.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == transferId, token);
                if (transfer is null)
                {
                    throw NotMatched();
                }

                return await ProjectAsync(transfer, token);
            },
            cancellationToken);

    private async Task<TransferListResponse> ReadListAsync(TransferPage list, CancellationToken cancellationToken)
    {
        var query = db.Transfers.AsNoTracking();
        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(transfer => transfer.BusinessOn)
            .ThenByDescending(transfer => transfer.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        var transfers = new List<TransferResponse>(rows.Count);
        foreach (var row in rows)
        {
            transfers.Add(await ProjectAsync(row, cancellationToken));
        }

        return new TransferListResponse(transfers, list.Page, list.PageSize, totalCount);
    }

    private async Task<TransferResponse> ProjectAsync(AccountTransfer transfer, CancellationToken cancellationToken)
    {
        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => account.Id == transfer.SourceAccountId || account.Id == transfer.DestinationAccountId)
            .ToListAsync(cancellationToken);
        var source = accounts.Single(account => account.Id == transfer.SourceAccountId);
        var destination = accounts.Single(account => account.Id == transfer.DestinationAccountId);
        var sequences = await db.Movements.AsNoTracking()
            .Where(movement => movement.TransferId == transfer.Id)
            .Select(movement => new { movement.Direction, movement.PostingSequence })
            .ToListAsync(cancellationToken);
        return new TransferResponse(
            transfer.Id,
            source.Id,
            source.Name,
            source.Kind,
            destination.Id,
            destination.Name,
            destination.Kind,
            AccountValidation.FormatWhole(transfer.Amount),
            transfer.Currency,
            transfer.BusinessOn.ToString("yyyy-MM-dd"),
            transfer.Note,
            transfer.Declaration,
            sequences.Single(movement => movement.Direction == AccountMovementDirection.Out).PostingSequence,
            sequences.Single(movement => movement.Direction == AccountMovementDirection.In).PostingSequence,
            transfer.RecordedAt);
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static TransferPage CleanPage(int page, int pageSize)
    {
        if (page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (pageSize is not (50 or 100))
        {
            throw RequestException.Validation("pageSize", "Choose a page size of 50 or 100.");
        }

        return new TransferPage(page, pageSize);
    }

    private static void RequireView(Caller actor)
    {
        if (!AccountValidation.CanView(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireTransfer(Caller actor)
    {
        if (!TransferValidation.CanTransfer(actor))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This transfer could not be matched.", 404);

    private sealed record TransferPage(int Page, int PageSize);
}
