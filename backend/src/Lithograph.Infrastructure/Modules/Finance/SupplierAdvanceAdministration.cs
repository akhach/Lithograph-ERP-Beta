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

public sealed partial class SupplierAdvanceAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IDirectorMembership directors,
    TimeProvider clock,
    ISupplierAdvanceFault faults) : ISupplierAdvances
{
    public async Task<SupplierAdvanceResponse> CreateAsync(
        Caller actor,
        SupplierAdvanceInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        Require(actor, SupplierAdvanceValidation.CanRecord, SupplierAdvanceRules.PermissionMessage);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierAdvanceValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierAdvanceValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAdvanceAsync(actor, draft, idempotencyKey, context, token),
            (advanceId, token) => ReadAdvanceForActorAsync(actor, advanceId, token),
            cancellationToken);
    }

    public async Task<SupplierAdvanceResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        Require(actor, SupplierAdvanceValidation.CanRecord, SupplierAdvanceRules.PermissionMessage);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierAdvanceRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierAdvanceRules.Resource)
        {
            throw NotFound(SupplierAdvanceRules.NotFoundMessage);
        }

        return await ReadAdvanceForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public async Task<SupplierAdvanceApplicationResponse> ApplyAsync(
        Caller actor,
        SupplierAdvanceApplicationInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        Require(actor, SupplierAdvanceValidation.CanApply, SupplierAdvanceApplicationRules.PermissionMessage);
        var draft = SupplierAdvanceValidation.Normalize(input);
        return await runner.RunIdempotentAsync(
            SupplierAdvanceValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostApplicationAsync(actor, draft, idempotencyKey, context, token),
            (applicationId, token) => ReadApplicationForActorAsync(actor, applicationId, token),
            cancellationToken);
    }

    public async Task<SupplierAdvanceApplicationResponse> ResolveApplicationAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        Require(actor, SupplierAdvanceValidation.CanApply, SupplierAdvanceApplicationRules.PermissionMessage);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierAdvanceApplicationRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierAdvanceApplicationRules.Resource)
        {
            throw NotFound(SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        return await ReadApplicationForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public async Task<SupplierAdvanceReleaseResponse> ReleaseAsync(
        Caller actor,
        SupplierAdvanceReleaseInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireReleaseAsync(actor, cancellationToken);
        var draft = SupplierAdvanceValidation.Normalize(input);
        return await runner.RunIdempotentAsync(
            SupplierAdvanceValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostReleaseAsync(actor, draft, idempotencyKey, context, token),
            (releaseId, token) => ReadReleaseForActorAsync(actor, releaseId, token),
            cancellationToken);
    }

    public async Task<SupplierAdvanceReleaseResponse> ResolveReleaseAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireReleaseAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierAdvanceReleaseRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierAdvanceReleaseRules.Resource)
        {
            throw NotFound(SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        return await ReadReleaseForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public async Task<SupplierAdvanceCorrectionResponse> CorrectAsync(
        Caller actor,
        SupplierAdvanceCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireCorrectionAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierAdvanceValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierAdvanceValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostCorrectionAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadCorrectionForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<SupplierAdvanceCorrectionResponse> ResolveCorrectionAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierAdvanceCorrectionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierAdvanceCorrectionRules.Resource)
        {
            throw NotFound(SupplierAdvanceCorrectionRules.NotFoundMessage);
        }

        return await ReadCorrectionForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAdvanceAsync(
        Caller actor,
        SupplierAdvanceDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        await RequireActiveSupplierAsync(draft.SupplierId, cancellationToken);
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

        var advanceId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var prospective = new LedgerMovement(
            Guid.CreateVersion7(),
            account.Id,
            null,
            null,
            AccountMovementDirection.Out,
            SupplierAdvanceRules.Purpose,
            null,
            draft.Amount,
            draft.BusinessOn,
            sequence,
            null,
            null,
            null,
            null,
            advanceId,
            null);
        var entries = EffectiveHistory.ForAccount(
            account.Id,
            snapshot.Movements.Append(prospective).ToArray(),
            snapshot.Transfers,
            snapshot.Corrections,
            snapshot.Receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances.Append(new LedgerPayment(advanceId, account.Id, draft.Amount, draft.BusinessOn)).ToArray(),
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections);
        RejectBreach(account, entries, "accountId");

        await faults.BeforeAdvanceWriteAsync(cancellationToken);
        var recordedAt = context.UtcNow;
        db.SupplierAdvances.Add(new SupplierAdvance
        {
            Id = advanceId,
            SupplierId = draft.SupplierId,
            AccountId = account.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        db.SupplierAdvanceEpochs.Add(new SupplierAdvanceEpoch { AdvanceId = advanceId, Epoch = 0 });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        AccountMovementWriter.AddSupplierAdvance(
            db,
            account.Id,
            advanceId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        return new IdempotencyOutcome(SupplierAdvanceRules.Resource, advanceId);
    }

    private async Task<IdempotencyOutcome> PostApplicationAsync(
        Caller actor,
        SupplierAdvanceApplicationDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireAppliedAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Advance(draft.AdvanceId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(draft.PurchaseId), cancellationToken);

        var advance = await db.SupplierAdvances.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.AdvanceId, cancellationToken);
        if (advance is null)
        {
            throw NotFound(SupplierAdvanceRules.NotFoundMessage);
        }

        await RequireActiveSupplierAsync(advance.SupplierId, cancellationToken);
        var purchase = await db.Purchases.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.PurchaseId, cancellationToken);
        if (purchase is null)
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        if (purchase.SupplierId != advance.SupplierId)
        {
            throw RequestException.Validation("purchaseId", SupplierAdvanceApplicationRules.UnrelatedMessage);
        }

        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == purchase.Id,
            cancellationToken);
        if (obligation is null || !string.Equals(obligation.Currency, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("purchaseId", "Choose a purchase.");
        }

        var available = await AvailableAsync(advance.Id, cancellationToken);
        if (draft.Amount > available)
        {
            throw RequestException.Validation("amount", SupplierAdvanceApplicationRules.OverAdvanceMessage);
        }

        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, obligation.Id, cancellationToken);
        if (draft.Amount > payable - applied)
        {
            throw RequestException.Validation("amount", SupplierAdvanceApplicationRules.OverPayableMessage);
        }

        await faults.BeforeApplicationWriteAsync(cancellationToken);
        var applicationId = Guid.CreateVersion7();
        db.SupplierAdvanceApplications.Add(new SupplierAdvanceApplication
        {
            Id = applicationId,
            AdvanceId = advance.Id,
            PurchaseId = purchase.Id,
            ObligationId = obligation.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        return new IdempotencyOutcome(SupplierAdvanceApplicationRules.Resource, applicationId);
    }

    private async Task<IdempotencyOutcome> PostReleaseAsync(
        Caller actor,
        SupplierAdvanceReleaseDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireReleaseAsync(actor, cancellationToken);
        var preview = await db.SupplierAdvanceApplications.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.ApplicationId, cancellationToken);
        if (preview is null)
        {
            throw NotFound(SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Advance(preview.AdvanceId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(preview.PurchaseId), cancellationToken);
        var application = await db.SupplierAdvanceApplications.AsNoTracking()
            .SingleAsync(row => row.Id == preview.Id, cancellationToken);
        var alreadyReleased = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => release.ApplicationId == application.Id)
            .SumAsync(release => (decimal?)release.Amount, cancellationToken) ?? 0m;
        if (draft.Amount > application.Amount - alreadyReleased)
        {
            throw RequestException.Validation("amount", SupplierAdvanceReleaseRules.OverApplicationMessage);
        }

        var releaseId = Guid.CreateVersion7();
        db.SupplierAdvanceReleases.Add(new SupplierAdvanceRelease
        {
            Id = releaseId,
            ApplicationId = application.Id,
            AdvanceId = application.AdvanceId,
            ObligationId = application.ObligationId,
            Amount = draft.Amount,
            Reason = draft.Reason,
            Declaration = CorrectionRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception, "application"))
        {
            throw RequestException.Validation("applicationId", SupplierAdvanceReleaseRules.AlreadyReleasedMessage);
        }

        return new IdempotencyOutcome(SupplierAdvanceReleaseRules.Resource, releaseId);
    }

    private async Task<IdempotencyOutcome> PostCorrectionAsync(
        Caller actor,
        SupplierAdvanceCorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        var target = await ReadTargetAsync(draft, cancellationToken);
        var accountIds = AffectedAccounts(target, draft);
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(accountIds))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Advance(target.AdvanceId), cancellationToken);
        target = await ReadTargetAsync(draft, cancellationToken);
        var accounts = await db.Accounts.AsNoTracking()
            .Where(account => accountIds.Contains(account.Id) || account.Id == target.AccountId || account.Id == draft.AccountId)
            .ToListAsync(cancellationToken);
        if (draft.Action == CorrectionRules.Replace && accounts.All(account => account.Id != draft.AccountId))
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
        }

        var stillApplied = await AppliedToAdvanceAsync(target.AdvanceId, cancellationToken);
        var refunded = await SupplierRefundBalance.EffectiveAsync(db, target.AdvanceId, cancellationToken);
        var nextAmount = draft.Action == CorrectionRules.Void ? 0m : draft.Amount!.Value;
        if (nextAmount < stillApplied + refunded)
        {
            throw RequestException.Validation(
                "amount",
                refunded > 0m ? SupplierAdvanceRules.BelowClaimsMessage : SupplierAdvanceRules.BelowAppliedMessage);
        }

        var sequences = await NextSequencesAsync(accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var offsetSequence = Take(sequences, target.AccountId);
        int? replacementSequence = draft.Action == CorrectionRules.Replace ? Take(sequences, draft.AccountId!.Value) : null;
        var correctionId = Guid.CreateVersion7();
        await RejectEffectiveBreachAsync(draft, target, correctionId, accounts, offsetSequence, replacementSequence, cancellationToken);

        var recordedAt = context.UtcNow;
        db.SupplierAdvanceCorrections.Add(new SupplierAdvanceCorrection
        {
            Id = correctionId,
            TargetAdvanceId = draft.TargetAdvanceId,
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
            throw RequestException.Validation(TargetField(draft), CorrectionRules.StaleTargetMessage);
        }

        AccountMovementWriter.AddSupplierAdvanceCorrection(
            db,
            target.AccountId,
            correctionId,
            SupplierAdvanceCorrectionRules.Offset,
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
            AccountMovementWriter.AddSupplierAdvanceCorrection(
                db,
                draft.AccountId!.Value,
                correctionId,
                SupplierAdvanceCorrectionRules.Replacement,
                AccountMovementDirection.Out,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        return new IdempotencyOutcome(SupplierAdvanceCorrectionRules.Resource, correctionId);
    }

    private async Task RejectEffectiveBreachAsync(
        SupplierAdvanceCorrectionDraft draft,
        AdvanceTarget target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSequence,
        int? replacementSequence,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var corrections = snapshot.SupplierAdvanceCorrections.Append(new LedgerSupplierPaymentCorrection(
            correctionId,
            draft.TargetAdvanceId,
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
            SupplierAdvanceCorrectionRules.Offset,
            AccountMovementDirection.In,
            target.Amount,
            target.BusinessOn,
            offsetSequence));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(Synthetic(
                draft.AccountId!.Value,
                correctionId,
                SupplierAdvanceCorrectionRules.Replacement,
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
                snapshot.SupplierPaymentCorrections,
                snapshot.SupplierAdvances,
                corrections,
                snapshot.SupplierRefunds,
                snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections);
            RejectBreach(account, entries, AccountField(draft, account.Id));
        }
    }

    private async Task<SupplierAdvanceResponse> ReadAdvanceForActorAsync(
        Caller actor,
        Guid advanceId,
        CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadAdvanceAsync(advanceId, token), cancellationToken);
    }

    private async Task<SupplierAdvanceResponse> ReadAdvanceAsync(Guid advanceId, CancellationToken cancellationToken)
    {
        var advance = await db.SupplierAdvances.AsNoTracking().SingleOrDefaultAsync(row => row.Id == advanceId, cancellationToken);
        if (advance is null)
        {
            throw NotFound(SupplierAdvanceRules.NotFoundMessage);
        }

        var accountName = await db.Accounts.AsNoTracking()
            .Where(row => row.Id == advance.AccountId)
            .Select(row => row.Name)
            .SingleAsync(cancellationToken);
        var available = await AvailableAsync(advance.Id, cancellationToken);
        return new SupplierAdvanceResponse(
            advance.Id,
            advance.SupplierId,
            AccountValidation.FormatWhole(advance.Amount),
            advance.Currency,
            advance.BusinessOn.ToString("yyyy-MM-dd"),
            advance.AccountId,
            accountName,
            AccountValidation.FormatWhole(available));
    }

    private async Task<SupplierAdvanceApplicationResponse> ReadApplicationForActorAsync(
        Caller actor,
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        await RequireAppliedAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadApplicationAsync(applicationId, token), cancellationToken);
    }

    private async Task<SupplierAdvanceApplicationResponse> ReadApplicationAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        var application = await db.SupplierAdvanceApplications.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == applicationId, cancellationToken);
        if (application is null)
        {
            throw NotFound(SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        var figures = await FiguresAsync(application.AdvanceId, application.ObligationId, cancellationToken);
        return new SupplierAdvanceApplicationResponse(
            application.Id,
            application.AdvanceId,
            application.PurchaseId,
            AccountValidation.FormatWhole(application.Amount),
            AccountValidation.FormatWhole(figures.Available),
            AccountValidation.FormatWhole(figures.Applied),
            AccountValidation.FormatWhole(figures.Remaining));
    }

    private async Task<SupplierAdvanceReleaseResponse> ReadReleaseForActorAsync(
        Caller actor,
        Guid releaseId,
        CancellationToken cancellationToken)
    {
        await RequireReleaseAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadReleaseAsync(releaseId, token), cancellationToken);
    }

    private async Task<SupplierAdvanceReleaseResponse> ReadReleaseAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        var release = await db.SupplierAdvanceReleases.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == releaseId, cancellationToken);
        if (release is null)
        {
            throw NotFound(SupplierAdvanceApplicationRules.NotFoundMessage);
        }

        var application = await db.SupplierAdvanceApplications.AsNoTracking()
            .SingleAsync(row => row.Id == release.ApplicationId, cancellationToken);
        var figures = await FiguresAsync(release.AdvanceId, release.ObligationId, cancellationToken);
        return new SupplierAdvanceReleaseResponse(
            release.Id,
            release.ApplicationId,
            release.AdvanceId,
            application.PurchaseId,
            AccountValidation.FormatWhole(release.Amount),
            AccountValidation.FormatWhole(figures.Available),
            AccountValidation.FormatWhole(figures.Applied),
            AccountValidation.FormatWhole(figures.Remaining),
            release.Declaration);
    }

    private async Task<SupplierAdvanceCorrectionResponse> ReadCorrectionForActorAsync(
        Caller actor,
        Guid correctionId,
        CancellationToken cancellationToken)
    {
        await RequireCorrectionAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadCorrectionAsync(correctionId, token), cancellationToken);
    }

    private async Task<SupplierAdvanceCorrectionResponse> ReadCorrectionAsync(Guid correctionId, CancellationToken cancellationToken)
    {
        var correction = await db.SupplierAdvanceCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == correctionId, cancellationToken);
        if (correction is null)
        {
            throw NotFound(SupplierAdvanceCorrectionRules.NotFoundMessage);
        }

        var chain = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(MapCorrection).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var available = await AvailableAsync(rootId, cancellationToken);
        string? accountName = null;
        if (correction.ReplacementAccountId is Guid accountId)
        {
            accountName = await db.Accounts.AsNoTracking()
                .Where(row => row.Id == accountId)
                .Select(row => row.Name)
                .SingleAsync(cancellationToken);
        }

        return new SupplierAdvanceCorrectionResponse(
            correction.Id,
            correction.Action,
            correction.TargetAdvanceId,
            correction.TargetCorrectionId,
            rootId,
            correction.Reason,
            correction.Declaration,
            AccountValidation.FormatWhole(available),
            correction.ReplacementAccountId,
            accountName,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"));
    }

    private async Task<AdvanceTarget> ReadTargetAsync(SupplierAdvanceCorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetAdvanceId is Guid advanceId)
        {
            var advance = await db.SupplierAdvances.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == advanceId, cancellationToken);
            if (advance is null)
            {
                throw NotFound(SupplierAdvanceRules.NotFoundMessage);
            }

            var corrections = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [advance.Id], [], cancellationToken);
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(advance.Id, advance.AccountId, advance.Amount, advance.BusinessOn),
                corrections.Select(MapCorrection).ToArray());
            if (tip.Voided)
            {
                throw RequestException.Validation("targetAdvanceId", CorrectionRules.VoidTargetMessage);
            }

            if (tip.CorrectionId is not null)
            {
                throw RequestException.Validation("targetAdvanceId", CorrectionRules.StaleTargetMessage);
            }

            return new AdvanceTarget(advance.Id, advance.AccountId, advance.Amount, advance.BusinessOn);
        }

        var correction = await db.SupplierAdvanceCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.TargetCorrectionId, cancellationToken);
        if (correction is null)
        {
            throw NotFound(SupplierAdvanceCorrectionRules.NotFoundMessage);
        }

        if (correction.Action == CorrectionRules.Void)
        {
            throw RequestException.Validation("targetCorrectionId", CorrectionRules.VoidTargetMessage);
        }

        var chain = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(MapCorrection).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var root = await db.SupplierAdvances.AsNoTracking().SingleAsync(row => row.Id == rootId, cancellationToken);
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

        return new AdvanceTarget(root.Id, current.AccountId, current.Amount, current.BusinessOn);
    }

    private async Task<(decimal Available, decimal Applied, decimal Remaining)> FiguresAsync(
        Guid advanceId,
        Guid obligationId,
        CancellationToken cancellationToken)
    {
        var available = await AvailableAsync(advanceId, cancellationToken);
        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligationId)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, obligationId, cancellationToken);
        return (available, applied, payable - applied);
    }

    private async Task<decimal> AvailableAsync(Guid advanceId, CancellationToken cancellationToken)
    {
        var advance = await db.SupplierAdvances.AsNoTracking().SingleAsync(row => row.Id == advanceId, cancellationToken);
        var corrections = await CorrectionChains.SupplierAdvancesTouchingAsync(db, [advance.Id], [], cancellationToken);
        var effective = SupplierPaymentEffect.Applied(
            [new LedgerPayment(advance.Id, advance.AccountId, advance.Amount, advance.BusinessOn)],
            corrections.Select(MapCorrection).ToArray());
        var used = await AppliedToAdvanceAsync(advanceId, cancellationToken);
        var refunded = await SupplierRefundBalance.EffectiveAsync(db, advanceId, cancellationToken);
        return effective - used - refunded;
    }

    private async Task<decimal> AppliedToAdvanceAsync(Guid advanceId, CancellationToken cancellationToken)
    {
        var applied = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => application.AdvanceId == advanceId)
            .SumAsync(application => (decimal?)application.Amount, cancellationToken) ?? 0m;
        var released = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => release.AdvanceId == advanceId)
            .SumAsync(release => (decimal?)release.Amount, cancellationToken) ?? 0m;
        return applied - released;
    }

    private async Task RequireActiveSupplierAsync(Guid supplierId, CancellationToken cancellationToken)
    {
        var company = await db.PartnerCompanies.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == supplierId, cancellationToken);
        if (company is null || !company.IsActive || !company.IsSupplier)
        {
            throw RequestException.Validation("supplierId", SupplierAdvanceRules.SupplierMessage);
        }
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

    private async Task RequireRecordedAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierAdvanceValidation.CanRecord(current))
        {
            throw Forbidden(SupplierAdvanceRules.PermissionMessage);
        }
    }

    private async Task RequireAppliedAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierAdvanceValidation.CanApply(current))
        {
            throw Forbidden(SupplierAdvanceApplicationRules.PermissionMessage);
        }
    }

    private async Task RequireReleaseAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden(SupplierAdvanceReleaseRules.PermissionMessage);
        }

        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierAdvanceValidation.CanRelease(current))
        {
            throw Forbidden(SupplierAdvanceReleaseRules.PermissionMessage);
        }
    }

    private async Task RequireCorrectionAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden(SupplierAdvanceCorrectionRules.PermissionMessage);
        }

        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !SupplierAdvanceValidation.CanCorrect(current))
        {
            throw Forbidden(SupplierAdvanceCorrectionRules.PermissionMessage);
        }
    }

    private async Task<Caller?> ReloadAsync(Caller actor, CancellationToken cancellationToken)
    {
        var active = await db.Users.AsNoTracking().AnyAsync(
            user => user.Id == actor.UserId && user.IsActive,
            cancellationToken);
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

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private async Task<Dictionary<Guid, int>> NextSequencesAsync(IReadOnlyList<Guid> accountIds, CancellationToken cancellationToken)
    {
        var next = new Dictionary<Guid, int>();
        foreach (var accountId in accountIds.Distinct())
        {
            next[accountId] = await NextSequenceAsync(accountId, cancellationToken);
        }

        return next;
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static void Require(Caller actor, Func<Caller, bool> allowed, string message)
    {
        if (!allowed(actor))
        {
            throw Forbidden(message);
        }
    }

    private static void RequireKey(Guid idempotencyKey)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }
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

    private static LedgerSupplierPaymentCorrection MapCorrection(SupplierAdvanceCorrection correction) =>
        new(
            correction.Id,
            correction.TargetAdvanceId,
            correction.TargetCorrectionId,
            correction.Action,
            correction.ReplacementAccountId,
            correction.ReplacementAmount,
            correction.ReplacementBusinessOn,
            correction.Reason);

    private static LedgerMovement Synthetic(
        Guid accountId,
        Guid correctionId,
        string legRole,
        string direction,
        decimal amount,
        DateOnly businessOn,
        int sequence) =>
        new(
            Guid.CreateVersion7(),
            accountId,
            null,
            null,
            direction,
            SupplierAdvanceCorrectionRules.Purpose,
            legRole,
            amount,
            businessOn,
            sequence,
            null,
            null,
            null,
            null,
            null,
            correctionId);

    private static List<Guid> AffectedAccounts(AdvanceTarget target, SupplierAdvanceCorrectionDraft draft)
    {
        var ids = new List<Guid> { target.AccountId };
        if (draft.AccountId is Guid replacementId && replacementId != target.AccountId)
        {
            ids.Add(replacementId);
        }

        return ids;
    }

    private static int Take(Dictionary<Guid, int> next, Guid accountId)
    {
        var value = next[accountId];
        next[accountId] = value + 1;
        return value;
    }

    private static string AccountField(SupplierAdvanceCorrectionDraft draft, Guid accountId) =>
        draft.AccountId == accountId ? "accountId" : "targetAdvanceId";

    private static string TargetField(SupplierAdvanceCorrectionDraft draft) =>
        draft.TargetAdvanceId is not null ? "targetAdvanceId" : "targetCorrectionId";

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

    private static RequestException Forbidden(string message) =>
        new(ErrorCodes.Forbidden, message, 403);

    private static RequestException NotFound(string message) =>
        new(ErrorCodes.NotFound, message, 404);

    private sealed record AdvanceTarget(Guid AdvanceId, Guid AccountId, decimal Amount, DateOnly BusinessOn);
}
