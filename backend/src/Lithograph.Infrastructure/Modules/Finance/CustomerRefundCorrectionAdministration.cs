using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class CustomerRefundCorrectionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IDirectorMembership directors,
    ICustomerRefundFault faults) : ICustomerRefundCorrections
{
    public async Task<CustomerRefundCorrectionResponse> CreateAsync(
        Caller actor,
        CustomerRefundCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireCorrectorAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = CustomerRefundCorrectionValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            CustomerRefundCorrectionValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public async Task<CustomerRefundCorrectionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireCorrectorAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            CustomerRefundCorrectionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != CustomerRefundCorrectionRules.Resource)
        {
            throw NotFound();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public Task<CustomerRefundCorrectionList> ReadOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default) =>
        ReadListAsync(actor, CancellationDecisionConfirmation.Order, orderId, cancellationToken);

    public Task<CustomerRefundCorrectionList> ReadProjectAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default) =>
        ReadListAsync(actor, CancellationDecisionConfirmation.Project, projectId, cancellationToken);

    private Task<CustomerRefundCorrectionList> ReadListAsync(
        Caller actor,
        string ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken)
    {
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireCorrectorAsync(actor, token);
                var obligation = await RequireCancelledObligationAsync(ownerKind, ownerId, token);
                var decision = await db.CancellationDecisions.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.ObligationId == obligation.Id, token)
                    ?? throw NotFound();
                var figures = await FiguresAsync(decision, token);
                var refunds = await db.CustomerRefunds.AsNoTracking()
                    .Where(refund => refund.DecisionId == decision.Id)
                    .OrderBy(refund => refund.RecordedAt)
                    .ToListAsync(token);
                var corrections = await CorrectionChains.CustomerRefundsTouchingAsync(
                    db,
                    refunds.Select(refund => refund.Id).ToArray(),
                    [],
                    token);
                var mapped = corrections.Select(CustomerRefundBalances.Map).ToArray();
                var accountIds = refunds.Select(refund => refund.AccountId)
                    .Concat(mapped.Where(row => row.ReplacementAccountId is not null).Select(row => row.ReplacementAccountId!.Value))
                    .Distinct()
                    .ToArray();
                var names = await db.Accounts.AsNoTracking()
                    .Where(account => accountIds.Contains(account.Id))
                    .ToDictionaryAsync(account => account.Id, account => account.Name, token);
                var entries = refunds.Select(refund =>
                {
                    var payment = new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn);
                    var tip = SupplierPaymentEffect.Resolve(payment, mapped);
                    if (tip.Voided)
                    {
                        return new CustomerRefundCorrectionEntry(refund.Id, null, null, true, null, null, null, null);
                    }

                    var targetRefundId = tip.CorrectionId is null ? refund.Id : (Guid?)null;
                    return new CustomerRefundCorrectionEntry(
                        refund.Id,
                        targetRefundId,
                        tip.CorrectionId,
                        false,
                        tip.AccountId,
                        names.GetValueOrDefault(tip.AccountId),
                        AccountValidation.FormatWhole(tip.Amount),
                        tip.BusinessOn.ToString("yyyy-MM-dd"));
                }).ToArray();
                return new CustomerRefundCorrectionList(
                    decision.Id,
                    AccountValidation.FormatWhole(figures.Authorized),
                    AccountValidation.FormatWhole(figures.Paid),
                    AccountValidation.FormatWhole(figures.Remaining),
                    AccountRules.Amd,
                    entries);
            },
            cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        CustomerRefundCorrectionDraft draft,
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

        var decision = await db.CancellationDecisions.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == target.DecisionId, cancellationToken);
        var obligation = await db.Obligations.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == decision.ObligationId, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(obligation.OwnerId), cancellationToken);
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

        decision = await db.CancellationDecisions.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == target.DecisionId, cancellationToken);
        var figures = await FiguresAsync(decision, cancellationToken);
        if (figures.Reserved != decision.RefundDue)
        {
            throw RequestException.Validation("targetRefundId", CustomerRefundRules.NotBackedMessage);
        }

        var next = draft.Action == CorrectionRules.Void ? 0m : draft.Amount!.Value;
        if (next > figures.Remaining + target.Amount)
        {
            throw RequestException.Validation("amount", CustomerRefundCorrectionRules.OverRemainingMessage);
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
        db.CustomerRefundCorrections.Add(new CustomerRefundCorrection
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
        catch (DbUpdateException exception) when (IsDuplicateTarget(exception))
        {
            throw RequestException.Validation(TargetField(draft), CorrectionRules.StaleTargetMessage);
        }

        AccountMovementWriter.AddCustomerRefundCorrection(
            db,
            target.AccountId,
            correctionId,
            CustomerRefundCorrectionRules.Offset,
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
            AccountMovementWriter.AddCustomerRefundCorrection(
                db,
                draft.AccountId!.Value,
                correctionId,
                CustomerRefundCorrectionRules.Replacement,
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
        return new IdempotencyOutcome(CustomerRefundCorrectionRules.Resource, correctionId);
    }

    private async Task RejectBreachAsync(
        CustomerRefundCorrectionDraft draft,
        RefundTarget target,
        Guid correctionId,
        IReadOnlyList<MoneyAccount> accounts,
        int offsetSequence,
        int? replacementSequence,
        CancellationToken cancellationToken)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, accounts.Select(account => account.Id).ToArray(), cancellationToken);
        var corrections = snapshot.CustomerRefundCorrections.Append(new LedgerSupplierPaymentCorrection(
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
            AccountMovementDirection.In,
            CustomerRefundCorrectionRules.Purpose,
            CustomerRefundCorrectionRules.Offset,
            target.Amount,
            target.BusinessOn,
            offsetSequence,
            CustomerRefundCorrectionId: correctionId));
        if (draft.Action == CorrectionRules.Replace)
        {
            movements.Add(new LedgerMovement(
                Guid.CreateVersion7(),
                draft.AccountId!.Value,
                null,
                null,
                AccountMovementDirection.Out,
                CustomerRefundCorrectionRules.Purpose,
                CustomerRefundCorrectionRules.Replacement,
                draft.Amount!.Value,
                draft.BusinessOn!.Value,
                replacementSequence!.Value,
                CustomerRefundCorrectionId: correctionId));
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
                corrections);
            var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
            if (breach is not null)
            {
                var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
                throw RequestException.Validation("accountId", $"{account.Name}: {message}");
            }
        }
    }

    private async Task<CustomerRefundCorrectionResponse> ReadForActorAsync(
        Caller actor,
        Guid correctionId,
        CancellationToken cancellationToken)
    {
        await RequireCorrectorAsync(actor, cancellationToken);
        faults.AfterCorrectionRead();
        return await runner.ReadSnapshotAsync(token => ReadAsync(correctionId, token), cancellationToken);
    }

    private async Task<CustomerRefundCorrectionResponse> ReadAsync(Guid correctionId, CancellationToken cancellationToken)
    {
        var correction = await db.CustomerRefundCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == correctionId, cancellationToken)
            ?? throw NotFound();
        var chain = await CorrectionChains.CustomerRefundsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(CustomerRefundBalances.Map).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var root = await db.CustomerRefunds.AsNoTracking().SingleAsync(row => row.Id == rootId, cancellationToken);
        var decision = await db.CancellationDecisions.AsNoTracking().SingleAsync(row => row.Id == root.DecisionId, cancellationToken);
        var figures = await FiguresAsync(decision, cancellationToken);
        return new CustomerRefundCorrectionResponse(
            correction.Id,
            correction.Action,
            correction.TargetRefundId,
            correction.TargetCorrectionId,
            root.Id,
            root.DecisionId,
            correction.Reason,
            correction.Declaration,
            correction.RecordedAt,
            correction.ReplacementAccountId,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(figures.Authorized),
            AccountValidation.FormatWhole(figures.Paid),
            AccountValidation.FormatWhole(figures.Remaining));
    }

    private async Task<RefundTarget> ReadTargetAsync(CustomerRefundCorrectionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.TargetRefundId is Guid refundId)
        {
            var refund = await db.CustomerRefunds.AsNoTracking().SingleOrDefaultAsync(row => row.Id == refundId, cancellationToken)
                ?? throw NotFound();
            var corrections = await CorrectionChains.CustomerRefundsTouchingAsync(db, [refund.Id], [], cancellationToken);
            var tip = SupplierPaymentEffect.Resolve(
                new LedgerPayment(refund.Id, refund.AccountId, refund.Amount, refund.BusinessOn),
                corrections.Select(CustomerRefundBalances.Map).ToArray());
            if (tip.Voided)
            {
                throw RequestException.Validation("targetRefundId", CorrectionRules.VoidTargetMessage);
            }

            if (tip.CorrectionId is not null)
            {
                throw RequestException.Validation("targetRefundId", CorrectionRules.StaleTargetMessage);
            }

            return new RefundTarget(refund.DecisionId, refund.AccountId, refund.Amount, refund.BusinessOn);
        }

        var correction = await db.CustomerRefundCorrections.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.TargetCorrectionId, cancellationToken);
        if (correction is null || correction.Action == CorrectionRules.Void)
        {
            throw correction is null
                ? NotFound()
                : RequestException.Validation("targetCorrectionId", CorrectionRules.VoidTargetMessage);
        }

        var chain = await CorrectionChains.CustomerRefundsTouchingAsync(db, [], [correction.Id], cancellationToken);
        var mapped = chain.Select(CustomerRefundBalances.Map).ToArray();
        var byId = mapped.ToDictionary(row => row.Id);
        var rootId = SupplierPaymentEffect.RootPaymentId(byId[correction.Id], byId);
        var root = await db.CustomerRefunds.AsNoTracking().SingleAsync(row => row.Id == rootId, cancellationToken);
        var current = SupplierPaymentEffect.Resolve(
            new LedgerPayment(root.Id, root.AccountId, root.Amount, root.BusinessOn),
            mapped);
        if (current.Voided || current.CorrectionId != correction.Id)
        {
            throw RequestException.Validation(
                "targetCorrectionId",
                current.Voided ? CorrectionRules.VoidTargetMessage : CorrectionRules.StaleTargetMessage);
        }

        return new RefundTarget(root.DecisionId, current.AccountId, current.Amount, current.BusinessOn);
    }

    private async Task<RefundFigures> FiguresAsync(CancellationDecision decision, CancellationToken cancellationToken)
    {
        var reserved = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == decision.ObligationId
                && row.Kind == AllocationRules.RefundCommitment
                && row.ActorUserId == decision.ActorUserId
                && row.IdempotencyKey == decision.IdempotencyKey)
            .SumAsync(row => (decimal?)-row.Delta, cancellationToken) ?? 0m;
        var paid = await CustomerRefundBalances.PaidAsync(db, decision.Id, cancellationToken);
        var remaining = reserved > paid ? reserved - paid : 0m;
        return new RefundFigures(decision.RefundDue, reserved, paid, remaining);
    }

    private async Task RequireCorrectorAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            throw Missing();
        }

        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null
            || !CustomerRefundCorrectionValidation.CanCorrect(current)
            || !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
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

    private async Task<Obligation> RequireCancelledObligationAsync(string ownerKind, Guid ownerId, CancellationToken cancellationToken)
    {
        if (ownerKind == CancellationDecisionConfirmation.Order)
        {
            var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
                ?? throw Missing();
            if (order.Kind != WorkKinds.Standalone)
            {
                throw RequestException.Validation("ownerId", AllocationRules.ChildMessage);
            }

            if (order.CancelledAt is null)
            {
                throw RequestException.Validation("ownerId", AllocationRules.NotCancelledMessage);
            }
        }
        else
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
                ?? throw Missing();
            if (project.CancelledAt is null)
            {
                throw RequestException.Validation("ownerId", AllocationRules.NotCancelledMessage);
            }
        }

        return await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == ownerId,
            cancellationToken) ?? throw RequestException.Validation("ownerId", AllocationRules.NoReceivableMessage);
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

    private static string TargetField(CustomerRefundCorrectionDraft draft) =>
        draft.TargetRefundId is not null ? "targetRefundId" : "targetCorrectionId";

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, CustomerRefundCorrectionRules.PermissionMessage, StatusCodes.Status403Forbidden);

    private static RequestException Missing() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, CustomerRefundCorrectionRules.NotFoundMessage, StatusCodes.Status404NotFound);

    private sealed record RefundTarget(Guid DecisionId, Guid AccountId, decimal Amount, DateOnly BusinessOn);

    private sealed record RefundFigures(decimal Authorized, decimal Reserved, decimal Paid, decimal Remaining);
}
