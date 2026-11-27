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

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class CustomerRefundAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    ICustomerRefundFault faults) : ICustomerRefunds
{
    public async Task<CustomerRefundResponse> CreateAsync(
        Caller actor,
        CustomerRefundInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireRecordedAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = CustomerRefundValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            CustomerRefundValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (refundId, token) => ReadForActorAsync(actor, refundId, token),
            cancellationToken);
    }

    public async Task<CustomerRefundResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            CustomerRefundRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != CustomerRefundRules.Resource)
        {
            throw NotFound();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public Task<CustomerRefundFacts> ReadOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default) =>
        ReadFactsAsync(actor, CancellationDecisionConfirmation.Order, orderId, cancellationToken);

    public Task<CustomerRefundFacts> ReadProjectAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default) =>
        ReadFactsAsync(actor, CancellationDecisionConfirmation.Project, projectId, cancellationToken);

    private Task<CustomerRefundFacts> ReadFactsAsync(
        Caller actor,
        string ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken)
    {
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireRecordedAsync(actor, token);
                var obligation = await RequireCancelledObligationAsync(ownerKind, ownerId, token);
                var decision = await db.CancellationDecisions.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.ObligationId == obligation.Id, token)
                    ?? throw NotFound();
                var figures = await FiguresAsync(decision, token);
                return ProjectFacts(decision.Id, figures);
            },
            cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        CustomerRefundDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        var decision = await db.CancellationDecisions.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == draft.DecisionId, cancellationToken)
            ?? throw NotFound();
        var obligation = await db.Obligations.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == decision.ObligationId, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(obligation.OwnerId), cancellationToken);
        await faults.AfterLockedAsync(cancellationToken);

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

        decision = await db.CancellationDecisions.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == draft.DecisionId, cancellationToken);
        var figures = await FiguresAsync(decision, cancellationToken);
        if (figures.Reserved != decision.RefundDue)
        {
            throw RequestException.Validation("decisionId", CustomerRefundRules.NotBackedMessage);
        }

        if (figures.Reserved == 0)
        {
            throw RequestException.Validation("decisionId", AllocationRules.NoRefundAuthorizedMessage);
        }

        if (draft.Amount > figures.Remaining)
        {
            throw RequestException.Validation("amount", CustomerRefundRules.OverRemainingMessage);
        }

        var refundId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var prospective = new LedgerMovement(
            Guid.CreateVersion7(),
            account.Id,
            null,
            null,
            AccountMovementDirection.Out,
            CustomerRefundRules.Purpose,
            null,
            draft.Amount,
            draft.BusinessOn,
            sequence,
            CustomerRefundId: refundId);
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
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds.Append(new LedgerPayment(refundId, account.Id, draft.Amount, draft.BusinessOn)).ToArray());
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is not null)
        {
            var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
            throw RequestException.Validation("accountId", $"{account.Name}: {message}");
        }

        db.CustomerRefunds.Add(new CustomerRefund
        {
            Id = refundId,
            DecisionId = decision.Id,
            AccountId = account.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        AccountMovementWriter.AddCustomerRefund(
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
        faults.BeforeCommit();
        return new IdempotencyOutcome(CustomerRefundRules.Resource, refundId);
    }

    private async Task<CustomerRefundResponse> ReadForActorAsync(Caller actor, Guid refundId, CancellationToken cancellationToken)
    {
        await RequireRecordedAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadAsync(refundId, token), cancellationToken);
    }

    private async Task<CustomerRefundResponse> ReadAsync(Guid refundId, CancellationToken cancellationToken)
    {
        var refund = await db.CustomerRefunds.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == refundId, cancellationToken)
            ?? throw NotFound();
        var decision = await db.CancellationDecisions.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == refund.DecisionId, cancellationToken);
        var figures = await FiguresAsync(decision, cancellationToken);
        return new CustomerRefundResponse(
            refund.Id,
            refund.DecisionId,
            refund.AccountId,
            AccountValidation.FormatWhole(refund.Amount),
            refund.Currency,
            refund.BusinessOn.ToString("yyyy-MM-dd"),
            AccountValidation.FormatWhole(figures.Authorized),
            AccountValidation.FormatWhole(figures.Paid),
            AccountValidation.FormatWhole(figures.Remaining),
            CustomerRefundRules.RecordedMessage);
    }

    private async Task<RefundFigures> FiguresAsync(CancellationDecision decision, CancellationToken cancellationToken)
    {
        var reserved = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == decision.ObligationId
                && row.Kind == AllocationRules.RefundCommitment
                && row.ActorUserId == decision.ActorUserId
                && row.IdempotencyKey == decision.IdempotencyKey)
            .SumAsync(row => (decimal?)-row.Delta, cancellationToken) ?? 0m;
        var paid = await db.CustomerRefunds.AsNoTracking()
            .Where(row => row.DecisionId == decision.Id)
            .SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        var remaining = reserved > paid ? reserved - paid : 0m;
        return new RefundFigures(decision.RefundDue, reserved, paid, remaining);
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

    private async Task RequireRecordedAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            throw Missing();
        }

        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !CustomerRefundValidation.CanRecord(current))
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

    private static CustomerRefundFacts ProjectFacts(Guid decisionId, RefundFigures figures) =>
        new(
            decisionId,
            AccountValidation.FormatWhole(figures.Authorized),
            AccountValidation.FormatWhole(figures.Paid),
            AccountValidation.FormatWhole(figures.Remaining),
            AccountRules.Amd);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, CustomerRefundRules.PermissionMessage, StatusCodes.Status403Forbidden);

    private static RequestException Missing() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, CustomerRefundRules.NotFoundMessage, StatusCodes.Status404NotFound);

    private sealed record RefundFigures(decimal Authorized, decimal Reserved, decimal Paid, decimal Remaining);
}
