using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class PurchaseAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IPurchaseAllocationReadFault allocationReads) : IPurchaseRecords
{
    public Task<Guid> CreateAsync(
        ICommandContext context,
        Caller actor,
        PurchaseDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default) =>
        InsertAsync(context, actor, draft, idempotencyKey, null, false, cancellationToken);

    public Task<Guid> CreateHeldAsync(
        ICommandContext context,
        Caller actor,
        PurchaseDraft draft,
        Guid idempotencyKey,
        Guid purchaseId,
        CancellationToken cancellationToken = default) =>
        InsertAsync(context, actor, draft, idempotencyKey, purchaseId, true, cancellationToken);

    private async Task<Guid> InsertAsync(
        ICommandContext context,
        Caller actor,
        PurchaseDraft draft,
        Guid idempotencyKey,
        Guid? assignedId,
        bool purchaseLockHeld,
        CancellationToken cancellationToken)
    {
        if (!PurchaseValidation.CanRecord(actor) || idempotencyKey == Guid.Empty)
        {
            throw new InvalidOperationException("A purchase record requires the recording permission and an idempotency key.");
        }

        RequireConsistent(draft);
        var purchaseId = assignedId ?? Guid.CreateVersion7();
        if (purchaseId == Guid.Empty)
        {
            throw new InvalidOperationException("A purchase record requires an id.");
        }

        if (!purchaseLockHeld)
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.Purchase(purchaseId), cancellationToken);
        }
        await RequireActiveSupplierAsync(draft.SupplierId, cancellationToken);
        var now = context.UtcNow;
        db.Purchases.Add(new Purchase
        {
            Id = purchaseId,
            SupplierId = draft.SupplierId,
            PurchasedOn = draft.PurchasedOn,
            Currency = PurchaseRules.Currency,
            SupplierTotal = draft.SupplierTotal,
            TaxState = draft.TaxState,
            RecoverableAmount = draft.RecoverableAmount,
            ActualCost = draft.ActualCost,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = now,
        });
        for (var index = 0; index < draft.Lines.Count; index++)
        {
            var line = draft.Lines[index];
            db.PurchaseLines.Add(new PurchaseLine
            {
                Id = Guid.CreateVersion7(),
                PurchaseId = purchaseId,
                SortOrder = index + 1,
                Specifications = line.Specifications,
                QuantityUnit = line.QuantityUnit,
                PriceBasis = line.PriceBasis,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                ReferenceAmount = line.ReferenceAmount,
                LineTotal = line.LineTotal,
                DiscrepancyReason = line.DiscrepancyReason,
            });
        }

        await context.FlushAsync(ModuleNames.Purchasing, cancellationToken);
        return purchaseId;
    }

    public async Task<PurchasingPage<PurchaseSummaryResponse>> ListAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var filtered =
                    from purchase in db.Purchases.AsNoTracking()
                    join supplier in db.PartnerCompanies.AsNoTracking() on purchase.SupplierId equals supplier.Id
                    select new { purchase, supplier };
                if (list.Pattern is not null)
                {
                    var pattern = list.Pattern;
                    filtered = filtered.Where(row => EF.Functions.ILike(row.supplier.Name, pattern, "\\"));
                }

                var total = await filtered.CountAsync(token);
                var rows = await filtered
                    .OrderByDescending(row => row.purchase.PurchasedOn)
                    .ThenByDescending(row => row.purchase.RecordedAt)
                    .ThenBy(row => row.purchase.Id)
                    .Skip((list.Page - 1) * list.PageSize)
                    .Take(list.PageSize)
                    .Select(row => new
                    {
                        row.purchase.Id,
                        row.supplier.Name,
                        row.supplier.IsActive,
                        row.purchase.PurchasedOn,
                        row.purchase.SupplierTotal,
                        row.purchase.ActualCost,
                        row.purchase.TaxState,
                        row.purchase.RecoverableAmount,
                    })
                    .ToListAsync(token);
                var latest = await PurchaseFigures.LatestAsync(db, rows.Select(row => row.Id).ToArray(), token);
                var allocated = await AllocatedTotalsAsync(rows.Select(row => row.Id).ToArray(), token);
                return new PurchasingPage<PurchaseSummaryResponse>(
                    rows.Select(row =>
                    {
                        var figures = latest.TryGetValue(row.Id, out var current)
                            ? current
                            : new PurchaseFigures.Snapshot(row.SupplierTotal, row.TaxState, row.RecoverableAmount, row.ActualCost, 0);
                        return new PurchaseSummaryResponse(
                            row.Id,
                            row.Name,
                            row.IsActive,
                            row.PurchasedOn,
                            PurchaseValidation.FormatWhole(figures.SupplierTotal),
                            PurchaseValidation.FormatWhole(figures.ActualCost),
                            figures.TaxState,
                            figures.RecoverableAmount is decimal recoverable ? PurchaseValidation.FormatWhole(recoverable) : null,
                            PurchaseValidation.FormatWhole(figures.ActualCost - allocated.GetValueOrDefault(row.Id)));
                    }).ToArray(),
                    list.Page,
                    list.PageSize,
                    total);
            },
            cancellationToken);
    }

    public async Task<PurchaseRecord> ReadAsync(Guid purchaseId, bool includeWorkLabels, CancellationToken cancellationToken = default)
    {
        var row = await (
            from purchase in db.Purchases.AsNoTracking()
            join supplier in db.PartnerCompanies.AsNoTracking() on purchase.SupplierId equals supplier.Id
            where purchase.Id == purchaseId
            select new { purchase, supplier }).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            throw NotFound();
        }

        var lines = await db.PurchaseLines.AsNoTracking()
            .Where(line => line.PurchaseId == purchaseId)
            .OrderBy(line => line.SortOrder)
            .ToListAsync(cancellationToken);
        var corrections = await db.PurchaseCorrections.AsNoTracking()
            .Where(correction => correction.PurchaseId == purchaseId)
            .OrderBy(correction => correction.Sequence)
            .ToListAsync(cancellationToken);
        var (effective, sequence) = await ReadAllocationsAsync(purchaseId, cancellationToken);
        var active = effective.Where(allocation => !allocation.Removed).ToArray();
        var allocated = active.Sum(allocation => allocation.Amount);
        var labels = includeWorkLabels ? await WorkLabelsAsync(active, cancellationToken) : WorkLabels.Empty;
        var sortOrders = lines.ToDictionary(line => line.Id, line => line.SortOrder);
        var original = PurchaseFigures.FromPurchase(row.purchase);
        var current = corrections.Count == 0 ? original : PurchaseFigures.FromCorrection(corrections[^1]);
        return new PurchaseRecord(
            row.purchase.Id,
            row.purchase.SupplierId,
            row.supplier.Name,
            row.supplier.IsActive,
            row.purchase.PurchasedOn,
            row.purchase.Currency,
            PurchaseValidation.FormatWhole(current.SupplierTotal),
            current.TaxState,
            FormatOptional(current.RecoverableAmount),
            PurchaseValidation.FormatWhole(current.ActualCost),
            PurchaseValidation.FormatWhole(current.ActualCost - allocated),
            lines.Select(line => new PurchaseLineResponse(
                line.Id,
                line.SortOrder,
                line.Specifications,
                line.QuantityUnit,
                line.PriceBasis,
                PurchasingValidation.FormatAmount(line.Quantity),
                PurchasingValidation.FormatAmount(line.UnitPrice),
                line.ReferenceAmount,
                PurchaseValidation.FormatWhole(line.LineTotal),
                line.DiscrepancyReason)).ToArray(),
            row.purchase.RecordedAt,
            sequence,
            PurchaseValidation.FormatWhole(allocated),
            active
                .OrderBy(allocation => allocation.TargetKind, StringComparer.Ordinal)
                .ThenBy(allocation => allocation.AllocationId)
                .Select(allocation => ToAllocation(allocation, labels, sortOrders, includeWorkLabels))
                .ToArray(),
            current.Sequence,
            PurchaseValidation.FormatWhole(original.SupplierTotal),
            original.TaxState,
            FormatOptional(original.RecoverableAmount),
            PurchaseValidation.FormatWhole(original.ActualCost),
            History(original, corrections));
    }

    public async Task<PurchasingPage<SupplierOptionResponse>> ListSuppliersAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!PurchaseValidation.CanRecord(actor))
        {
            throw Forbidden();
        }

        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var filtered = db.PartnerCompanies.AsNoTracking().Where(company => company.IsSupplier && company.IsActive);
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(company => EF.Functions.ILike(company.Name, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(company => company.Name)
            .ThenBy(company => company.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(company => new SupplierOptionResponse(company.Id, company.Name, company.IsActive))
            .ToListAsync(cancellationToken);
        return new PurchasingPage<SupplierOptionResponse>(rows, list.Page, list.PageSize, total);
    }

    private static void RequireConsistent(PurchaseDraft draft)
    {
        if (draft.Lines.Count is 0 or > PurchaseRules.MaximumLines
            || draft.TaxState is not (PurchaseRules.Unconfirmed or PurchaseRules.Confirmed))
        {
            throw new InvalidOperationException("The purchase totals were not computed by the server.");
        }

        decimal supplierTotal = 0;
        foreach (var line in draft.Lines)
        {
            var product = PurchaseValidation.ReferenceProduct(line.Quantity, line.UnitPrice);
            if (product.ToCanonicalString() != line.ReferenceAmount
                || string.IsNullOrWhiteSpace(line.QuantityUnit)
                || string.IsNullOrWhiteSpace(line.PriceBasis))
            {
                throw new InvalidOperationException("The purchase reference amount was not computed by the server.");
            }

            var differs = !product.Equals(ExactDecimal.FromDecimal(line.LineTotal));
            if (differs != line.DiscrepancyConfirmed || differs != (line.DiscrepancyReason is not null))
            {
                throw new InvalidOperationException("The purchase line difference was not confirmed.");
            }

            supplierTotal += line.LineTotal;
        }

        decimal? recoverable = draft.TaxState == PurchaseRules.Confirmed ? draft.RecoverableAmount : null;
        if (draft.TaxState == PurchaseRules.Confirmed && recoverable is null)
        {
            throw new InvalidOperationException("The purchase totals were not computed by the server.");
        }

        var actualCost = recoverable is decimal confirmed ? supplierTotal - confirmed : supplierTotal;
        if (draft.SupplierTotal != supplierTotal
            || draft.RecoverableAmount != recoverable
            || draft.ActualCost != actualCost
            || (recoverable is decimal tax && (tax < 0 || tax > supplierTotal)))
        {
            throw new InvalidOperationException("The purchase totals were not computed by the server.");
        }
    }

    private async Task RequireActiveSupplierAsync(Guid supplierId, CancellationToken cancellationToken)
    {
        var supplier = await db.PartnerCompanies.AsNoTracking().SingleOrDefaultAsync(company => company.Id == supplierId, cancellationToken);
        if (supplier is null || !supplier.IsSupplier)
        {
            throw RequestException.Validation("supplierId", "Choose a supplier.");
        }

        if (!supplier.IsActive)
        {
            throw RequestException.Validation("supplierId", "This supplier is not active.");
        }
    }

    private async Task<(IReadOnlyList<AllocationSet.Row> Rows, int Sequence)> ReadAllocationsAsync(
        Guid purchaseId,
        CancellationToken cancellationToken)
    {
        var rows = await AllocationSet.LoadAsync(db, [purchaseId], cancellationToken);
        await allocationReads.AfterAllocationsLoadedAsync(cancellationToken);
        var sequence = await AllocationSet.SequenceAsync(db, purchaseId, cancellationToken);
        return (rows, sequence);
    }

    private static string? FormatOptional(decimal? amount) =>
        amount is decimal value ? PurchaseValidation.FormatWhole(value) : null;

    private static PurchaseCorrectionResponse[] History(PurchaseFigures.Snapshot original, IReadOnlyList<PurchaseCorrection> corrections)
    {
        var previous = original;
        var history = new PurchaseCorrectionResponse[corrections.Count];
        for (var index = 0; index < corrections.Count; index++)
        {
            var correction = corrections[index];
            var current = PurchaseFigures.FromCorrection(correction);
            history[index] = new PurchaseCorrectionResponse(
                correction.Id,
                correction.Sequence,
                PurchaseValidation.FormatWhole(current.SupplierTotal),
                PurchaseValidation.FormatWhole(previous.SupplierTotal),
                current.TaxState,
                previous.TaxState,
                FormatOptional(current.RecoverableAmount),
                FormatOptional(previous.RecoverableAmount),
                PurchaseValidation.FormatWhole(current.ActualCost),
                PurchaseValidation.FormatWhole(previous.ActualCost),
                null,
                correction.Reason,
                correction.RecordedAt);
            previous = current;
        }

        return history;
    }

    private async Task<Dictionary<Guid, decimal>> AllocatedTotalsAsync(IReadOnlyCollection<Guid> purchaseIds, CancellationToken cancellationToken)
    {
        var rows = await AllocationSet.LoadAsync(db, purchaseIds, cancellationToken);
        return rows
            .Where(row => !row.Removed)
            .GroupBy(row => row.PurchaseId)
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Amount));
    }

    private async Task<WorkLabels> WorkLabelsAsync(IReadOnlyList<AllocationSet.Row> active, CancellationToken cancellationToken)
    {
        var orderIds = active.Where(row => row.OrderId is Guid).Select(row => row.OrderId!.Value).Distinct().ToArray();
        var projectIds = active.Where(row => row.ProjectId is Guid).Select(row => row.ProjectId!.Value).Distinct().ToArray();
        var orders = orderIds.Length == 0
            ? []
            : await db.WorkOrders.AsNoTracking()
                .Where(order => orderIds.Contains(order.Id))
                .Select(order => new WorkLabel(order.Id, order.ReferenceNumber, order.Title))
                .ToListAsync(cancellationToken);
        var projects = projectIds.Length == 0
            ? []
            : await db.Projects.AsNoTracking()
                .Where(project => projectIds.Contains(project.Id))
                .Select(project => new WorkLabel(project.Id, project.ReferenceNumber, project.Title))
                .ToListAsync(cancellationToken);
        return new WorkLabels(
            orders.ToDictionary(label => label.Id),
            projects.ToDictionary(label => label.Id));
    }

    private static PurchaseAllocationResponse ToAllocation(
        AllocationSet.Row allocation,
        WorkLabels labels,
        IReadOnlyDictionary<Guid, int> sortOrders,
        bool includeWorkLabels)
    {
        WorkLabel? order = null;
        WorkLabel? project = null;
        if (includeWorkLabels && allocation.OrderId is Guid orderId)
        {
            labels.Orders.TryGetValue(orderId, out order);
        }

        if (includeWorkLabels && allocation.ProjectId is Guid projectId)
        {
            labels.Projects.TryGetValue(projectId, out project);
        }

        int? sortOrder = allocation.PurchaseLineId is Guid lineId && sortOrders.TryGetValue(lineId, out var found) ? found : null;
        return new PurchaseAllocationResponse(
            allocation.AllocationId,
            allocation.TargetKind,
            includeWorkLabels ? allocation.OrderId : null,
            includeWorkLabels ? allocation.ProjectId : null,
            order?.ReferenceNumber,
            order?.Title,
            project?.ReferenceNumber,
            project?.Title,
            allocation.PurchaseLineId,
            sortOrder,
            PurchaseValidation.FormatWhole(allocation.Amount));
    }

    private sealed record WorkLabel(Guid Id, string ReferenceNumber, string Title);

    private sealed record WorkLabels(Dictionary<Guid, WorkLabel> Orders, Dictionary<Guid, WorkLabel> Projects)
    {
        public static WorkLabels Empty { get; } = new([], []);
    }

    private static void RequireRead(Caller actor)
    {
        if (!PurchaseValidation.CanRead(actor))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", 404);
}
