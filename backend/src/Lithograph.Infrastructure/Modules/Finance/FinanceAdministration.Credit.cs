using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class FinanceAdministration
{
    public async Task<CreditReleasePreview> ReadCreditPreviewAsync(
        Caller actor,
        Guid ownerId,
        bool project,
        int expectedSequence,
        int expectedVersion,
        decimal proposedAmount,
        string taxTreatment,
        string? rawReason,
        Guid? calculationResultId,
        string? outputFieldId,
        CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoney.Code))
        {
            throw Forbidden();
        }

        var target = await LoadTargetAsync(ownerId, project, expectedVersion, cancellationToken);
        var current = await CurrentPriceAsync(ownerId, project, cancellationToken);
        if ((current?.Sequence ?? 0) != expectedSequence)
        {
            throw Conflict();
        }

        var currentAmount = current?.Amount ?? 0m;
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == ownerId,
            cancellationToken);
        var allocations = obligation is null
            ? []
            : await EffectiveAllocationsAsync(obligation.Id, cancellationToken);
        var allocated = allocations.Sum(item => item.Net);
        var receivableTotal = obligation is null
            ? 0m
            : await AdjustmentTotalAsync(obligation.Id, cancellationToken);
        var computed = Compute(currentAmount, receivableTotal, proposedAmount, allocated, allocations);
        var companyId = obligation?.CustomerCompanyId ?? target.CompanyId;
        var contactId = obligation?.CustomerContactId ?? target.ContactId;
        string? confirmation = null;
        if (computed.Excess > 0)
        {
            confirmation = CreditConfirmation.Token(
                project ? CreditConfirmation.Project : CreditConfirmation.Order,
                ownerId,
                expectedSequence,
                expectedVersion,
                proposedAmount,
                taxTreatment,
                rawReason,
                calculationResultId,
                outputFieldId,
                companyId,
                contactId,
                currentAmount,
                receivableTotal,
                allocated,
                computed.Excess,
                computed.Releases);
        }

        return new CreditReleasePreview(
            currentAmount,
            proposedAmount,
            AgreedPriceRules.Amd,
            allocated,
            computed.Excess,
            await CustomerNameAsync(companyId, contactId, cancellationToken),
            AllocationRules.CreditStatement,
            AllocationRules.CreditNoMovement,
            await ReleaseLinesAsync(actor, computed.Releases, cancellationToken),
            confirmation);
    }

    private async Task AdjustAboveAllocationsAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        decimal previous,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(price.OwnerId), cancellationToken);
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == price.OwnerId,
            cancellationToken) ?? throw new InvalidOperationException("This work has no receivable to adjust.");
        var currentTotal = await AdjustmentTotalAsync(obligation.Id, cancellationToken);
        var allocated = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var nextTotal = currentTotal + (price.Amount - previous);
        if (nextTotal < 0)
        {
            throw RequestException.Validation("amount", "Enter a whole AMD amount from 1 to 999,999,999,999.");
        }

        if (nextTotal < allocated)
        {
            throw ConflictRetry();
        }

        await WriteAdjustmentAsync(context, actor, price, obligation.Id, price.Amount - previous, idempotencyKey, cancellationToken);
    }

    private async Task ReleaseCreditAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        decimal previous,
        Guid idempotencyKey,
        CreditReleaseBinding credit,
        IReadOnlyList<EffectiveAllocation> candidates,
        CancellationToken cancellationToken)
    {
        var lockedIds = candidates.Select(item => item.ReceiptId).ToArray();
        foreach (var receiptLock in FinanceAdvisoryLocks.Receipts(lockedIds))
        {
            await context.AcquireAsync(receiptLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(price.OwnerId), cancellationToken);
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == price.OwnerId,
            cancellationToken) ?? throw new InvalidOperationException("This work has no receivable to adjust.");
        var fresh = await EffectiveAllocationsAsync(obligation.Id, cancellationToken);
        if (fresh.Any(item => !lockedIds.Contains(item.ReceiptId)))
        {
            throw ConflictRetry();
        }

        var currentTotal = await AdjustmentTotalAsync(obligation.Id, cancellationToken);
        var allocated = fresh.Sum(item => item.Net);
        var computed = Compute(previous, currentTotal, price.Amount, allocated, fresh);
        if (computed.Excess > 0 && !actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoney.Code))
        {
            throw Forbidden();
        }

        var supplied = CreditConfirmation.Clean(credit.Confirmation);
        string? required = computed.Excess > 0
            ? CreditConfirmation.Token(
                credit.OwnerKind,
                price.OwnerId,
                price.Sequence - 1,
                credit.ExpectedVersion,
                price.Amount,
                credit.TaxTreatment,
                credit.RawReason,
                credit.CalculationResultId,
                credit.OutputFieldId,
                obligation.CustomerCompanyId,
                obligation.CustomerContactId,
                previous,
                currentTotal,
                allocated,
                computed.Excess,
                computed.Releases)
            : null;
        if (required is null)
        {
            if (supplied is not null)
            {
                throw RequestException.Validation("creditConfirmed", AllocationRules.CreditStaleMessage);
            }
        }
        else if (!string.Equals(required, supplied, StringComparison.Ordinal))
        {
            throw RequestException.Validation(
                "creditConfirmed",
                supplied is null ? AllocationRules.CreditRequiredMessage : AllocationRules.CreditStaleMessage);
        }

        if (computed.Releases.Count > 0)
        {
            foreach (var release in computed.Releases)
            {
                db.ReceiptAllocations.Add(new ReceiptAllocation
                {
                    Id = Guid.CreateVersion7(),
                    ReceiptId = release.ReceiptId,
                    ObligationId = obligation.Id,
                    Kind = AllocationRules.PriceChange,
                    Delta = -release.Amount,
                    ActorUserId = actor.UserId,
                    IdempotencyKey = idempotencyKey,
                    RecordedAt = context.UtcNow,
                });
            }

            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
            await faults.AfterReceivableAdjustmentAsync(cancellationToken);
        }

        await WriteAdjustmentAsync(context, actor, price, obligation.Id, price.Amount - previous, idempotencyKey, cancellationToken);
    }

    private async Task WriteAdjustmentAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        Guid obligationId,
        decimal delta,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        db.ObligationAdjustments.Add(Adjustment(
            obligationId,
            delta,
            price.Reason ?? "Agreed price change",
            price,
            actor.UserId,
            idempotencyKey,
            context.UtcNow));
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
    }

    private static CreditComputation Compute(
        decimal currentPrice,
        decimal receivableTotal,
        decimal proposed,
        decimal allocated,
        IReadOnlyList<EffectiveAllocation> allocations)
    {
        if (proposed == currentPrice)
        {
            return new CreditComputation(receivableTotal, 0m, []);
        }

        var nextTotal = receivableTotal + (proposed - currentPrice);
        if (nextTotal < 0)
        {
            throw RequestException.Validation("amount", "Enter a whole AMD amount from 1 to 999,999,999,999.");
        }

        if (nextTotal >= allocated)
        {
            return new CreditComputation(nextTotal, 0m, []);
        }

        var excess = allocated - nextTotal;
        return new CreditComputation(nextTotal, excess, CreditReleasePlan.Releases(excess, allocations));
    }

    private async Task<List<EffectiveAllocation>> EffectiveAllocationsAsync(Guid obligationId, CancellationToken cancellationToken)
    {
        var rows = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligationId)
            .Select(row => new { row.ReceiptId, row.Delta, row.PostingSequence })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.ReceiptId)
            .Select(group => new EffectiveAllocation(
                group.Key,
                group.Sum(row => row.Delta),
                group.Where(row => row.Delta > 0).Select(row => (long?)row.PostingSequence).Max() ?? 0L))
            .Where(item => item.Net > 0)
            .ToList();
    }

    private async Task<decimal> AdjustmentTotalAsync(Guid obligationId, CancellationToken cancellationToken) =>
        await db.ObligationAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.ObligationId == obligationId)
            .SumAsync(adjustment => (decimal?)adjustment.Delta, cancellationToken) ?? 0m;

    private async Task<PriceTarget> LoadTargetAsync(Guid ownerId, bool project, int expectedVersion, CancellationToken cancellationToken)
    {
        if (!project)
        {
            var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
                ?? throw NotFound("order");
            if (order.Kind != WorkKinds.Standalone)
            {
                throw RequestException.Validation("orderId", "A project order does not have its own agreed price.");
            }

            if (order.Version != expectedVersion)
            {
                throw Conflict();
            }

            if (order.CancelledAt is not null)
            {
                throw RequestException.Validation("orderId", "A cancelled order cannot be priced.");
            }

            return new PriceTarget(order.CustomerCompanyId, order.CustomerContactId);
        }

        var owned = await db.Projects.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
            ?? throw NotFound("project");
        if (owned.Version != expectedVersion)
        {
            throw Conflict();
        }

        if (owned.CancelledAt is not null)
        {
            throw RequestException.Validation("projectId", "A cancelled project cannot be priced.");
        }

        return new PriceTarget(owned.CustomerCompanyId, owned.CustomerContactId);
    }

    private async Task<CurrentPrice?> CurrentPriceAsync(Guid ownerId, bool project, CancellationToken cancellationToken)
    {
        var query = db.AgreedPriceVersions.AsNoTracking().Where(version => project ? version.ProjectId == ownerId : version.OrderId == ownerId);
        return await query
            .OrderByDescending(version => version.Sequence)
            .Select(version => new CurrentPrice(version.Sequence, version.Amount))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<string> CustomerNameAsync(Guid? companyId, Guid? contactId, CancellationToken cancellationToken)
    {
        if (companyId is Guid company)
        {
            return await db.PartnerCompanies.AsNoTracking()
                .Where(candidate => candidate.Id == company)
                .Select(candidate => candidate.Name)
                .SingleAsync(cancellationToken);
        }

        if (contactId is Guid contact)
        {
            return await db.Contacts.AsNoTracking()
                .Where(candidate => candidate.Id == contact)
                .Select(candidate => candidate.Name)
                .SingleAsync(cancellationToken);
        }

        throw RequestException.Validation("amount", AllocationRules.NoCustomerMessage);
    }

    private async Task<CreditReleasePreviewLine[]> ReleaseLinesAsync(
        Caller actor,
        IReadOnlyList<PlannedRelease> releases,
        CancellationToken cancellationToken)
    {
        if (releases.Count == 0)
        {
            return [];
        }

        var names = new Dictionary<Guid, string>();
        if (actor.Permissions.Contains(PermissionCatalog.ViewAccounts.Code))
        {
            var receiptIds = releases.Select(release => release.ReceiptId).ToArray();
            var receipts = await db.Receipts.AsNoTracking()
                .Where(receipt => receiptIds.Contains(receipt.Id))
                .Select(receipt => new { receipt.Id, receipt.AccountId })
                .ToListAsync(cancellationToken);
            var accountIds = receipts.Select(receipt => receipt.AccountId).Distinct().ToArray();
            var accounts = await db.Accounts.AsNoTracking()
                .Where(account => accountIds.Contains(account.Id))
                .Select(account => new { account.Id, account.Name })
                .ToDictionaryAsync(account => account.Id, account => account.Name, cancellationToken);
            names = receipts.Where(r => r.AccountId.HasValue).ToDictionary(r => r.Id, r => accounts[r.AccountId!.Value]);
        }

        return releases
            .Select(release => new CreditReleasePreviewLine(
                release.ReceiptId,
                names.TryGetValue(release.ReceiptId, out var name) ? name : null,
                release.Amount,
                release.NewestPostingSequence))
            .ToArray();
    }

    private static RequestException ConflictRetry() =>
        new(ErrorCodes.ConflictRetry, "The request conflicted with another change. Try again.", StatusCodes.Status409Conflict);

    private static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException NotFound(string record) =>
        new(ErrorCodes.NotFound, $"The {record} was not found.", StatusCodes.Status404NotFound);

    private sealed record PriceTarget(Guid? CompanyId, Guid? ContactId);

    private sealed record CurrentPrice(int Sequence, decimal Amount);

    private sealed record CreditComputation(decimal NextTotal, decimal Excess, IReadOnlyList<PlannedRelease> Releases);
}
