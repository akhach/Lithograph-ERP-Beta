using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class PurchaseAdministration(LithographDbContext db) : IPurchaseRecords
{
    public async Task<Guid> CreateAsync(
        ICommandContext context,
        Caller actor,
        PurchaseDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!PurchaseValidation.CanRecord(actor) || idempotencyKey == Guid.Empty)
        {
            throw new InvalidOperationException("A purchase record requires the recording permission and an idempotency key.");
        }

        RequireConsistent(draft);
        var purchaseId = Guid.CreateVersion7();
        await context.AcquireAsync(PurchasingAdvisoryLocks.Purchase(purchaseId), cancellationToken);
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
        var filtered =
            from purchase in db.Purchases.AsNoTracking()
            join supplier in db.PartnerCompanies.AsNoTracking() on purchase.SupplierId equals supplier.Id
            select new { purchase, supplier };
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(row => EF.Functions.ILike(row.supplier.Name, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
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
            .ToListAsync(cancellationToken);
        return new PurchasingPage<PurchaseSummaryResponse>(
            rows.Select(row => new PurchaseSummaryResponse(
                row.Id,
                row.Name,
                row.IsActive,
                row.PurchasedOn,
                PurchaseValidation.FormatWhole(row.SupplierTotal),
                PurchaseValidation.FormatWhole(row.ActualCost),
                row.TaxState,
                row.RecoverableAmount is decimal recoverable ? PurchaseValidation.FormatWhole(recoverable) : null,
                PurchaseValidation.FormatWhole(row.ActualCost))).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public async Task<PurchaseRecord> ReadAsync(Guid purchaseId, CancellationToken cancellationToken = default)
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
        return new PurchaseRecord(
            row.purchase.Id,
            row.purchase.SupplierId,
            row.supplier.Name,
            row.supplier.IsActive,
            row.purchase.PurchasedOn,
            row.purchase.Currency,
            PurchaseValidation.FormatWhole(row.purchase.SupplierTotal),
            row.purchase.TaxState,
            row.purchase.RecoverableAmount is decimal recoverable ? PurchaseValidation.FormatWhole(recoverable) : null,
            PurchaseValidation.FormatWhole(row.purchase.ActualCost),
            PurchaseValidation.FormatWhole(row.purchase.ActualCost),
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
            row.purchase.RecordedAt);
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
