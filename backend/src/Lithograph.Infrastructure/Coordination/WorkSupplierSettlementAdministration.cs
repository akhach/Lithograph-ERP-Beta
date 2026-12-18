using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Coordination;

/// <summary>
/// One repeatable-read snapshot of the purchases allocated to this work and each purchase's existing settlement.
/// The allocated amount is only this work's effective rows. The payable figures are the whole purchase.
/// </summary>
public sealed class WorkSupplierSettlementAdministration(LithographDbContext db, ICommandRunner runner) : IWorkSupplierSettlements
{
    public Task<WorkSupplierSettlementResponse> ReadOrderAsync(
        Caller actor,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        RequirePurchaseRead(actor);
        return runner.ReadSnapshotAsync(
            async token =>
            {
                if (!await db.WorkOrders.AsNoTracking().AnyAsync(order => order.Id == orderId, token))
                {
                    throw NotFound();
                }

                var rows = await Effective()
                    .Where(row => row.TargetKind == AllocationTargets.Order && row.OrderId == orderId)
                    .ToListAsync(token);
                return await SettleAsync(actor, rows, token);
            },
            cancellationToken);
    }

    public Task<WorkSupplierSettlementResponse> ReadProjectAsync(
        Caller actor,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        RequirePurchaseRead(actor);
        return runner.ReadSnapshotAsync(
            async token =>
            {
                if (!await db.Projects.AsNoTracking().AnyAsync(project => project.Id == projectId, token))
                {
                    throw NotFound();
                }

                var rows = await (
                    from cost in Effective()
                    join order in db.WorkOrders.AsNoTracking() on cost.OrderId equals (Guid?)order.Id into orders
                    from order in orders.DefaultIfEmpty()
                    where cost.ProjectId == projectId || (order != null && order.ProjectId == projectId)
                    select cost).ToListAsync(token);
                return await SettleAsync(actor, rows, token);
            },
            cancellationToken);
    }

    private async Task<WorkSupplierSettlementResponse> SettleAsync(
        Caller actor,
        List<EffectiveCostRow> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Any(row => row.Currency != PurchaseRules.Currency))
        {
            throw RequestException.Validation("currency", "Actual cost stays in AMD. An allocation in another currency is not added to this total.");
        }

        var includeAllocated = actor.Permissions.Contains(PermissionCatalog.ViewActualCostCode);
        var grouped = rows
            .GroupBy(row => row.PurchaseId)
            .Select(group => new GroupedPurchase(
                group.Key,
                group.Sum(row => row.Amount),
                group.Select(row => row.SupplierName).First(),
                group.Select(row => row.PurchasedOn).First(),
                group.Select(row => row.Currency).First()))
            .OrderByDescending(row => row.PurchasedOn)
            .ThenBy(row => row.SupplierName, StringComparer.Ordinal)
            .ThenBy(row => row.PurchaseId)
            .ToArray();
        if (grouped.Length == 0)
        {
            return new WorkSupplierSettlementResponse(PurchaseRules.Currency, []);
        }

        var purchaseIds = grouped.Select(row => row.PurchaseId).ToArray();
        var obligations = await db.Obligations.AsNoTracking()
            .Where(row => row.Kind == FinanceRules.SupplierPayable && purchaseIds.Contains(row.OwnerId))
            .Select(row => new ObligationRef(row.Id, row.OwnerId))
            .ToListAsync(cancellationToken);
        if (obligations.Count != purchaseIds.Length || obligations.Select(row => row.OwnerId).Distinct().Count() != purchaseIds.Length)
        {
            throw NotFound();
        }

        var obligationIds = obligations.Select(row => row.Id).ToArray();
        var payableRows = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => obligationIds.Contains(row.ObligationId))
            .GroupBy(row => row.ObligationId)
            .Select(group => new AmountRow(group.Key, group.Sum(row => row.Delta)))
            .ToListAsync(cancellationToken);
        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(payment => obligationIds.Contains(payment.ObligationId))
            .Select(payment => new PaymentRow(payment.Id, payment.ObligationId, payment.AccountId, payment.Amount, payment.BusinessOn))
            .ToListAsync(cancellationToken);
        var corrections = payments.Count == 0
            ? []
            : (await CorrectionChains.SupplierPaymentsTouchingAsync(
                db,
                payments.Select(payment => payment.Id).ToArray(),
                [],
                cancellationToken)).Select(SupplierPayableBalance.Map).ToArray();
        var applications = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => obligationIds.Contains(application.ObligationId))
            .GroupBy(application => application.ObligationId)
            .Select(group => new AmountRow(group.Key, group.Sum(application => application.Amount)))
            .ToListAsync(cancellationToken);
        var releases = await db.SupplierAdvanceReleases.AsNoTracking()
            .Where(release => obligationIds.Contains(release.ObligationId))
            .GroupBy(release => release.ObligationId)
            .Select(group => new AmountRow(group.Key, group.Sum(release => release.Amount)))
            .ToListAsync(cancellationToken);
        var employeeApplications = await db.ExpenseAdvanceApplications.AsNoTracking()
            .Where(application => obligationIds.Contains(application.ObligationId))
            .GroupBy(application => application.ObligationId)
            .Select(group => new AmountRow(group.Key, group.Sum(application => application.Amount)))
            .ToListAsync(cancellationToken);
        var personalContributions = await db.PersonalContributions.AsNoTracking()
            .Where(contribution => obligationIds.Contains(contribution.ObligationId))
            .GroupBy(contribution => contribution.ObligationId)
            .Select(group => new AmountRow(group.Key, group.Sum(contribution => contribution.Amount)))
            .ToListAsync(cancellationToken);
        var prior = await SupplierPayableBalance.PriorPayments(db)
            .Where(f => obligationIds.Contains(f.ObligationId!.Value))
            .GroupBy(f => f.ObligationId!.Value)
            .Select(g => new AmountRow(g.Key, g.Sum(f => f.Amount)))
            .ToDictionaryAsync(row => row.Id, row => row.Amount, cancellationToken);
        var obligationByPurchase = obligations.ToDictionary(row => row.OwnerId);
        var payableByObligation = payableRows.ToDictionary(row => row.Id, row => row.Amount);
        var appliedApplications = applications.ToDictionary(row => row.Id, row => row.Amount);
        var releasedApplications = releases.ToDictionary(row => row.Id, row => row.Amount);
        var employeeByObligation = employeeApplications.ToDictionary(row => row.Id, row => row.Amount);
        var personalByObligation = personalContributions.ToDictionary(row => row.Id, row => row.Amount);
        var lines = grouped.Select(purchase =>
        {
            var obligationId = obligationByPurchase[purchase.PurchaseId].Id;
            var payable = payableByObligation.GetValueOrDefault(obligationId);
            var paymentRows = payments
                .Where(payment => payment.ObligationId == obligationId)
                .Select(payment => new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn))
                .ToArray();
            var direct = SupplierPaymentEffect.Applied(paymentRows, corrections) + prior.GetValueOrDefault(obligationId);
            var advance = appliedApplications.GetValueOrDefault(obligationId) - releasedApplications.GetValueOrDefault(obligationId);
            var employee = employeeByObligation.GetValueOrDefault(obligationId);
            var personal = personalByObligation.GetValueOrDefault(obligationId);
            return new WorkPurchaseSettlementLine(
                purchase.PurchaseId,
                purchase.SupplierName,
                purchase.PurchasedOn,
                PurchaseValidation.FormatWhole(payable),
                PurchaseValidation.FormatWhole(direct),
                PurchaseValidation.FormatWhole(advance),
                PurchaseValidation.FormatWhole(payable - direct - advance - employee - personal),
                includeAllocated ? PurchaseValidation.FormatWhole(purchase.Allocated) : null);
        }).ToArray();
        return new WorkSupplierSettlementResponse(PurchaseRules.Currency, lines);
    }

    private IQueryable<EffectiveCostRow> Effective() =>
        from version in db.CostAllocationVersions.AsNoTracking()
        join revision in db.CostAllocationRevisions.AsNoTracking() on version.RevisionId equals revision.Id
        join allocation in db.CostAllocations.AsNoTracking() on version.AllocationId equals allocation.Id
        join purchase in db.Purchases.AsNoTracking() on allocation.PurchaseId equals purchase.Id
        join supplier in db.PartnerCompanies.AsNoTracking() on purchase.SupplierId equals supplier.Id
        where !version.Removed
            && revision.Sequence == db.CostAllocationVersions.AsNoTracking()
                .Where(candidate => candidate.AllocationId == allocation.Id)
                .Join(
                    db.CostAllocationRevisions.AsNoTracking(),
                    candidate => candidate.RevisionId,
                    later => later.Id,
                    (candidate, later) => later.Sequence)
                .Max()
        select new EffectiveCostRow
        {
            PurchaseId = purchase.Id,
            TargetKind = allocation.TargetKind,
            OrderId = allocation.OrderId,
            ProjectId = allocation.ProjectId,
            Amount = version.Amount,
            Currency = purchase.Currency,
            PurchasedOn = purchase.PurchasedOn,
            SupplierName = supplier.Name,
        };

    private static void RequirePurchaseRead(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewWorkCode) || !PurchaseValidation.CanRead(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);
        }
    }

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private sealed class EffectiveCostRow
    {
        public Guid PurchaseId { get; set; }

        public string TargetKind { get; set; } = string.Empty;

        public Guid? OrderId { get; set; }

        public Guid? ProjectId { get; set; }

        public decimal Amount { get; set; }

        public string Currency { get; set; } = string.Empty;

        public DateOnly PurchasedOn { get; set; }

        public string SupplierName { get; set; } = string.Empty;
    }

    private sealed record GroupedPurchase(Guid PurchaseId, decimal Allocated, string SupplierName, DateOnly PurchasedOn, string Currency);

    private sealed record ObligationRef(Guid Id, Guid OwnerId);

    private sealed record AmountRow(Guid Id, decimal Amount);

    private sealed record PaymentRow(Guid Id, Guid ObligationId, Guid AccountId, decimal Amount, DateOnly BusinessOn);
}
