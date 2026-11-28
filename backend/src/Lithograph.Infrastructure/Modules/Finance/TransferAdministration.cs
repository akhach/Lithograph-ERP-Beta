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
        var transferId = Guid.CreateVersion7();
        var sourceSequence = await NextSequenceAsync(source.Id, cancellationToken);
        var destinationSequence = await NextSequenceAsync(destination.Id, cancellationToken);
        await RejectBreachAsync(source, transferId, destination.Id, draft.BusinessOn, AccountMovementDirection.Out, draft.Amount, sourceSequence, "sourceAccountId", cancellationToken);
        await RejectBreachAsync(destination, transferId, source.Id, draft.BusinessOn, AccountMovementDirection.In, draft.Amount, destinationSequence, "destinationAccountId", cancellationToken);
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
        Guid transferId,
        Guid counterpartyAccountId,
        DateOnly businessOn,
        string direction,
        decimal amount,
        int postingSequence,
        string field,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var movements = snapshot.Movements.Append(new LedgerMovement(
            Guid.CreateVersion7(),
            account.Id,
            transferId,
            null,
            direction,
            TransferRules.Purpose,
            null,
            amount,
            businessOn,
            postingSequence)).ToArray();
        var transfers = snapshot.Transfers.Append(new LedgerTransfer(
            transferId,
            direction == AccountMovementDirection.Out ? account.Id : counterpartyAccountId,
            direction == AccountMovementDirection.In ? account.Id : counterpartyAccountId)).ToArray();
        var entries = EffectiveHistory.ForAccount(
            account.Id,
            movements,
            transfers,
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
            snapshot.CustomerRefundCorrections);
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is null)
        {
            return;
        }

        var message = breach < 0m ? TransferRules.BelowZeroMessage : TransferRules.AboveCeilingMessage;
        throw RequestException.Validation(field, $"{account.Name}: {message}");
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

                var chain = await LoadChainAsync([transfer.Id], token);
                return await ProjectAsync(transfer, chain, token);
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
        var chain = await LoadChainAsync(rows.Select(row => row.Id).ToArray(), cancellationToken);
        var transfers = new List<TransferResponse>(rows.Count);
        foreach (var row in rows)
        {
            transfers.Add(await ProjectAsync(row, chain, cancellationToken));
        }

        return new TransferListResponse(transfers, list.Page, list.PageSize, totalCount);
    }

    private async Task<TransferResponse> ProjectAsync(
        AccountTransfer transfer,
        ChainContext chain,
        CancellationToken cancellationToken)
    {
        var accountIds = new List<Guid> { transfer.SourceAccountId, transfer.DestinationAccountId };
        var links = new List<TransferCorrection>();
        var currentId = transfer.Id;
        while (chain.ByTarget.TryGetValue(currentId, out var next))
        {
            links.Add(next);
            if (next.ReplacementSourceAccountId is Guid sourceId)
            {
                accountIds.Add(sourceId);
            }

            if (next.ReplacementDestinationAccountId is Guid destinationId)
            {
                accountIds.Add(destinationId);
            }

            currentId = next.Id;
            if (next.Action == CorrectionRules.Void)
            {
                break;
            }
        }

        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToListAsync(cancellationToken);
        var source = accounts.Single(account => account.Id == transfer.SourceAccountId);
        var destination = accounts.Single(account => account.Id == transfer.DestinationAccountId);
        var sequences = await db.Movements.AsNoTracking()
            .Where(movement => movement.TransferId == transfer.Id)
            .Select(movement => new { movement.Direction, movement.PostingSequence })
            .ToListAsync(cancellationToken);
        var tip = links.Count == 0 ? null : links[^1];
        var effect = tip is null ? "recorded" : tip.Action == CorrectionRules.Void ? "voided" : "replaced";
        Guid? targetId = effect == "voided" ? null : tip?.Id ?? transfer.Id;
        var targetKind = effect switch
        {
            "voided" => null,
            "replaced" => "correction",
            _ => "transfer",
        };
        var entries = links.Select(link => new TransferChainEntry(
            link.Id,
            link.Action,
            link.Reason,
            link.Declaration,
            link.RecordedAt,
            link.ReplacementSourceAccountId,
            link.ReplacementSourceAccountId is Guid replacementSource ? accounts.Single(account => account.Id == replacementSource).Name : null,
            link.ReplacementDestinationAccountId,
            link.ReplacementDestinationAccountId is Guid replacementDestination ? accounts.Single(account => account.Id == replacementDestination).Name : null,
            link.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            link.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            tip is not null && link.Id == tip.Id && tip.Action == CorrectionRules.Replace)).ToArray();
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
            transfer.RecordedAt,
            effect,
            targetId,
            targetKind,
            entries);
    }

    private async Task<ChainContext> LoadChainAsync(IReadOnlyCollection<Guid> transferIds, CancellationToken cancellationToken)
    {
        var corrections = await CorrectionChains.ForTransfersAsync(db, transferIds, cancellationToken);
        var byTarget = new Dictionary<Guid, TransferCorrection>();
        foreach (var correction in corrections)
        {
            var targetId = correction.TargetTransferId ?? correction.TargetCorrectionId!.Value;
            byTarget[targetId] = correction;
        }

        return new ChainContext(byTarget);
    }

    private sealed record ChainContext(IReadOnlyDictionary<Guid, TransferCorrection> ByTarget);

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
