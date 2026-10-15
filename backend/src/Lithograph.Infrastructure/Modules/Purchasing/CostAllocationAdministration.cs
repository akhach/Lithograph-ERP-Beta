using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class CostAllocationAdministration(LithographDbContext db) : ICostAllocations
{
    public async Task<Guid> ReplaceAsync(
        ICommandContext context,
        Caller actor,
        AllocationDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!PurchaseValidation.CanAllocate(actor) || idempotencyKey == Guid.Empty)
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to allocate purchase costs.", 403);
        }

        var purchaseExists = await db.Purchases.AsNoTracking().AnyAsync(purchase => purchase.Id == draft.PurchaseId, cancellationToken);
        if (!purchaseExists)
        {
            throw new RequestException(ErrorCodes.NotFound, "That record was not found.", 404);
        }

        var planned = await PlanLocksAsync(draft, cancellationToken);
        foreach (var projectId in planned.ProjectIds)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Project(projectId), cancellationToken);
        }

        foreach (var orderId in planned.OrderIds)
        {
            await context.AcquireAsync(WorkAdvisoryLocks.Order(orderId), cancellationToken);
        }

        await context.AcquireAsync(PurchasingAdvisoryLocks.Purchase(draft.PurchaseId), cancellationToken);
        foreach (var lineId in planned.LineIds)
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.PurchaseLine(lineId), cancellationToken);
        }

        await context.AcquireAsync(PurchasingAdvisoryLocks.CostAllocation(draft.PurchaseId), cancellationToken);

        var purchase = await db.Purchases.AsNoTracking().SingleAsync(row => row.Id == draft.PurchaseId, cancellationToken);
        var sequence = await AllocationSet.SequenceAsync(db, draft.PurchaseId, cancellationToken);
        if (sequence != draft.ExpectedSequence)
        {
            throw new RequestException(ErrorCodes.ConcurrencyConflict, "The allocations changed. Reload them and try again.", 409);
        }

        var current = await AllocationSet.LoadAsync(db, [draft.PurchaseId], cancellationToken);
        var active = current.Where(row => !row.Removed).ToArray();
        var identities = await db.CostAllocations.AsNoTracking()
            .Where(allocation => allocation.PurchaseId == draft.PurchaseId)
            .ToListAsync(cancellationToken);
        await RequireTargetsStillLockedAsync(draft, active, planned, cancellationToken);
        RequireIdentities(draft, identities);
        await RequireLinesAsync(draft, cancellationToken);

        var activeById = active.ToDictionary(row => row.AllocationId);
        var requestedIds = draft.Lines.Where(line => line.AllocationId is Guid).Select(line => line.AllocationId!.Value).ToHashSet();
        if (!HasChange(draft, active, activeById, requestedIds))
        {
            throw RequestException.Validation("lines", "The allocations are unchanged.");
        }

        decimal sum = 0;
        foreach (var line in draft.Lines)
        {
            sum += line.Amount;
        }

        if (sum > purchase.ActualCost)
        {
            throw RequestException.Validation("lines", "Allocations cannot exceed the actual cost.");
        }

        var revisionId = Guid.CreateVersion7();
        db.CostAllocationRevisions.Add(new CostAllocationRevision
        {
            Id = revisionId,
            PurchaseId = draft.PurchaseId,
            Sequence = sequence + 1,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        });
        foreach (var line in draft.Lines)
        {
            if (line.AllocationId is Guid existing)
            {
                if (activeById.TryGetValue(existing, out var currentRow)
                    && !currentRow.Removed
                    && currentRow.Amount == line.Amount
                    && currentRow.PurchaseLineId == line.PurchaseLineId)
                {
                    continue;
                }

                AddVersion(existing, revisionId, line.PurchaseLineId, line.Amount, removed: false);
                continue;
            }

            var allocationId = Guid.CreateVersion7();
            db.CostAllocations.Add(new CostAllocation
            {
                Id = allocationId,
                PurchaseId = draft.PurchaseId,
                TargetKind = line.TargetKind,
                OrderId = line.OrderId,
                ProjectId = line.ProjectId,
            });
            AddVersion(allocationId, revisionId, line.PurchaseLineId, line.Amount, removed: false);
        }

        foreach (var row in active.Where(row => !requestedIds.Contains(row.AllocationId)))
        {
            AddVersion(row.AllocationId, revisionId, row.PurchaseLineId, row.Amount, removed: true);
        }

        await context.FlushAsync(ModuleNames.Purchasing, cancellationToken);
        return revisionId;
    }

    public async Task<PurchasingPage<AllocationTargetOption>> SearchTargetsAsync(
        Caller actor,
        string? kind,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!PurchaseValidation.CanAllocate(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to allocate purchase costs.", 403);
        }

        if (!PurchaseValidation.CanViewWork(actor))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission to view work.", 403);
        }

        var targetKind = kind?.Trim() ?? string.Empty;
        if (targetKind is not (AllocationTargets.Order or AllocationTargets.Project))
        {
            throw RequestException.Validation("kind", "Choose an order or a project.");
        }

        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        if (targetKind == AllocationTargets.Order)
        {
            var filtered = db.WorkOrders.AsNoTracking();
            if (list.Pattern is not null)
            {
                var pattern = list.Pattern;
                filtered = filtered.Where(order =>
                    EF.Functions.ILike(order.Title, pattern, "\\")
                    || EF.Functions.ILike(order.ReferenceNumber, pattern, "\\"));
            }

            var total = await filtered.CountAsync(cancellationToken);
            var rows = await filtered
                .OrderBy(order => order.ReferenceNumber)
                .ThenBy(order => order.Id)
                .Skip((list.Page - 1) * list.PageSize)
                .Take(list.PageSize)
                .Select(order => new AllocationTargetOption(
                    order.Id,
                    AllocationTargets.Order,
                    order.ReferenceNumber,
                    order.Title,
                    order.CancelledAt != null ? "cancelled" : order.WorkFinishedAt != null ? "finished" : "open"))
                .ToListAsync(cancellationToken);
            return new PurchasingPage<AllocationTargetOption>(rows, list.Page, list.PageSize, total);
        }

        var projects = db.Projects.AsNoTracking();
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            projects = projects.Where(project =>
                EF.Functions.ILike(project.Title, pattern, "\\")
                || EF.Functions.ILike(project.ReferenceNumber, pattern, "\\"));
        }

        var projectTotal = await projects.CountAsync(cancellationToken);
        var projectRows = await projects
            .OrderBy(project => project.ReferenceNumber)
            .ThenBy(project => project.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(project => new AllocationTargetOption(
                project.Id,
                AllocationTargets.Project,
                project.ReferenceNumber,
                project.Title,
                project.CancelledAt != null ? "cancelled" : project.WorkFinishedAt != null ? "finished" : "open"))
            .ToListAsync(cancellationToken);
        return new PurchasingPage<AllocationTargetOption>(projectRows, list.Page, list.PageSize, projectTotal);
    }

    public async Task<Guid?> FindPurchaseIdAsync(Guid revisionId, CancellationToken cancellationToken = default) =>
        await db.CostAllocationRevisions.AsNoTracking()
            .Where(revision => revision.Id == revisionId)
            .Select(revision => (Guid?)revision.PurchaseId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<decimal> OrderAllocatedCostAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var purchaseIds = await db.CostAllocations.AsNoTracking()
            .Where(allocation => allocation.OrderId == orderId)
            .Select(allocation => allocation.PurchaseId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var rows = await AllocationSet.LoadAsync(db, purchaseIds, cancellationToken);
        return rows.Where(row => !row.Removed && row.OrderId == orderId).Sum(row => row.Amount);
    }

    public async Task<decimal> ProjectAllocatedCostAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var childOrderIds = await db.WorkOrders.AsNoTracking()
            .Where(order => order.ProjectId == projectId)
            .Select(order => order.Id)
            .ToListAsync(cancellationToken);
        var purchaseIds = await db.CostAllocations.AsNoTracking()
            .Where(allocation => allocation.ProjectId == projectId || (allocation.OrderId != null && childOrderIds.Contains(allocation.OrderId.Value)))
            .Select(allocation => allocation.PurchaseId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var rows = await AllocationSet.LoadAsync(db, purchaseIds, cancellationToken);
        return rows
            .Where(row => !row.Removed && (row.ProjectId == projectId || (row.OrderId is Guid orderId && childOrderIds.Contains(orderId))))
            .Sum(row => row.Amount);
    }

    private async Task<LockPlanIds> PlanLocksAsync(AllocationDraft draft, CancellationToken cancellationToken)
    {
        var current = await AllocationSet.LoadAsync(db, [draft.PurchaseId], cancellationToken);
        var active = current.Where(row => !row.Removed).ToArray();
        var orderIds = draft.Lines.Where(line => line.OrderId is Guid).Select(line => line.OrderId!.Value)
            .Concat(active.Where(row => row.OrderId is Guid).Select(row => row.OrderId!.Value))
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
        var orders = orderIds.Length == 0
            ? []
            : await db.WorkOrders.AsNoTracking()
                .Where(order => orderIds.Contains(order.Id))
                .Select(order => new { order.Id, order.ProjectId })
                .ToListAsync(cancellationToken);
        var projectIds = draft.Lines.Where(line => line.ProjectId is Guid).Select(line => line.ProjectId!.Value)
            .Concat(active.Where(row => row.ProjectId is Guid).Select(row => row.ProjectId!.Value))
            .Concat(orders.Where(order => order.ProjectId is Guid).Select(order => order.ProjectId!.Value))
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
        var ownedLineIds = await db.PurchaseLines.AsNoTracking()
            .Where(line => line.PurchaseId == draft.PurchaseId)
            .Select(line => line.Id)
            .ToListAsync(cancellationToken);
        var lineIds = ownedLineIds
            .Concat(draft.Lines.Where(line => line.PurchaseLineId is Guid).Select(line => line.PurchaseLineId!.Value))
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
        return new LockPlanIds(projectIds, orderIds, lineIds);
    }

    private async Task RequireTargetsStillLockedAsync(
        AllocationDraft draft,
        IReadOnlyList<AllocationSet.Row> active,
        LockPlanIds planned,
        CancellationToken cancellationToken)
    {
        var orderIds = draft.Lines.Where(line => line.OrderId is Guid).Select(line => line.OrderId!.Value)
            .Concat(active.Where(row => row.OrderId is Guid).Select(row => row.OrderId!.Value))
            .Distinct()
            .ToArray();
        if (orderIds.Any(id => !planned.OrderIds.Contains(id)))
        {
            throw Retry();
        }

        var orders = orderIds.Length == 0
            ? []
            : await db.WorkOrders.AsNoTracking()
                .Where(order => orderIds.Contains(order.Id))
                .Select(order => new { order.Id, order.ProjectId })
                .ToListAsync(cancellationToken);
        var requestedOrders = draft.Lines.Where(line => line.OrderId is Guid).Select(line => line.OrderId!.Value).Distinct().ToArray();
        if (requestedOrders.Any(id => !orders.Any(order => order.Id == id)))
        {
            throw RequestException.Validation("lines", "Choose an order.");
        }

        var requestedProjects = draft.Lines.Where(line => line.ProjectId is Guid).Select(line => line.ProjectId!.Value).Distinct().ToArray();
        var projectCount = requestedProjects.Length == 0
            ? 0
            : await db.Projects.AsNoTracking().CountAsync(project => requestedProjects.Contains(project.Id), cancellationToken);
        if (projectCount != requestedProjects.Length)
        {
            throw RequestException.Validation("lines", "Choose a project.");
        }

        var projectIds = requestedProjects
            .Concat(active.Where(row => row.ProjectId is Guid).Select(row => row.ProjectId!.Value))
            .Concat(orders.Where(order => order.ProjectId is Guid).Select(order => order.ProjectId!.Value))
            .Distinct();
        if (projectIds.Any(id => !planned.ProjectIds.Contains(id)))
        {
            throw Retry();
        }
    }

    private static void RequireIdentities(AllocationDraft draft, IReadOnlyList<CostAllocation> identities)
    {
        foreach (var line in draft.Lines)
        {
            if (line.AllocationId is not Guid allocationId)
            {
                continue;
            }

            var identity = identities.SingleOrDefault(allocation => allocation.Id == allocationId);
            if (identity is null)
            {
                throw RequestException.Validation($"lines[{line.Index}].allocationId", "Choose an allocation from this purchase.");
            }

            if (identity.TargetKind != line.TargetKind || identity.OrderId != line.OrderId || identity.ProjectId != line.ProjectId)
            {
                throw RequestException.Validation($"lines[{line.Index}].targetKind", "An allocation keeps its target. Remove it and add another.");
            }
        }
    }

    private async Task RequireLinesAsync(AllocationDraft draft, CancellationToken cancellationToken)
    {
        var lineIds = draft.Lines.Where(line => line.PurchaseLineId is Guid).Select(line => line.PurchaseLineId!.Value).Distinct().ToArray();
        if (lineIds.Length == 0)
        {
            return;
        }

        var owned = await db.PurchaseLines.AsNoTracking()
            .CountAsync(line => line.PurchaseId == draft.PurchaseId && lineIds.Contains(line.Id), cancellationToken);
        if (owned != lineIds.Length)
        {
            throw RequestException.Validation("lines", "Choose a line from this purchase.");
        }
    }

    private static bool HasChange(
        AllocationDraft draft,
        IReadOnlyList<AllocationSet.Row> active,
        IReadOnlyDictionary<Guid, AllocationSet.Row> activeById,
        IReadOnlySet<Guid> requestedIds)
    {
        if (active.Any(row => !requestedIds.Contains(row.AllocationId)))
        {
            return true;
        }

        foreach (var line in draft.Lines)
        {
            if (line.AllocationId is not Guid allocationId
                || !activeById.TryGetValue(allocationId, out var current)
                || current.Amount != line.Amount
                || current.PurchaseLineId != line.PurchaseLineId)
            {
                return true;
            }
        }

        return false;
    }

    private void AddVersion(Guid allocationId, Guid revisionId, Guid? purchaseLineId, decimal amount, bool removed)
    {
        db.CostAllocationVersions.Add(new CostAllocationVersion
        {
            Id = Guid.CreateVersion7(),
            AllocationId = allocationId,
            RevisionId = revisionId,
            PurchaseLineId = purchaseLineId,
            Amount = amount,
            Removed = removed,
        });
    }

    private static RequestException Retry() =>
        new(ErrorCodes.ConflictRetry, "The allocations changed. Try again.", 409);

    private sealed record LockPlanIds(Guid[] ProjectIds, Guid[] OrderIds, Guid[] LineIds);
}
