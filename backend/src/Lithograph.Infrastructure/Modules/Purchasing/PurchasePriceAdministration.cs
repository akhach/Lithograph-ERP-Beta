using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class PurchasePriceAdministration(LithographDbContext db) : IPurchasePrices
{
    public async Task<Guid> SaveAsync(
        ICommandContext context,
        Caller actor,
        PurchasePriceDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireSave(actor);
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await context.AcquireAsync(PurchasingAdvisoryLocks.PurchasePrice(draft.PurchaseLineId), cancellationToken);
        await context.AcquireAsync(PurchasingAdvisoryLocks.Purchase(draft.PurchaseId), cancellationToken);
        await context.AcquireAsync(PurchasingAdvisoryLocks.PurchaseLine(draft.PurchaseLineId), cancellationToken);
        PurchasePriceValidation.RequireSave(actor);

        var purchase = await db.Purchases.AsNoTracking().SingleOrDefaultAsync(row => row.Id == draft.PurchaseId, cancellationToken)
            ?? throw NotFound();
        var line = await db.PurchaseLines.AsNoTracking().SingleOrDefaultAsync(row => row.Id == draft.PurchaseLineId && row.PurchaseId == purchase.Id, cancellationToken)
            ?? throw NotFound();
        if (!string.Equals(draft.Currency, purchase.Currency, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", PurchasePriceRules.CurrencyMessage);
        }

        var hadCorrection = await db.PurchaseCorrections.AsNoTracking().AnyAsync(row => row.PurchaseId == purchase.Id, cancellationToken);
        var price = await db.PurchaseSupplierPrices.SingleOrDefaultAsync(row => row.PurchaseLineId == line.Id, cancellationToken);
        var now = context.UtcNow;
        if (price is null)
        {
            if (draft.ExpectedVersion != 0)
            {
                throw Changed();
            }

            price = new PurchaseSupplierPrice
            {
                Id = Guid.CreateVersion7(),
                PurchaseId = purchase.Id,
                PurchaseLineId = line.Id,
                SupplierId = purchase.SupplierId,
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.PurchaseSupplierPrices.Add(price);
            db.PurchaseSupplierPriceVersions.Add(NewVersion(price.Id, 1, draft, purchase, line, hadCorrection, actor.UserId, idempotencyKey, now));
        }
        else
        {
            if (price.PurchaseId != purchase.Id || price.Version != draft.ExpectedVersion)
            {
                throw Changed();
            }

            var sequence = price.Version + 1;
            db.PurchaseSupplierPriceVersions.Add(NewVersion(price.Id, sequence, draft, purchase, line, hadCorrection, actor.UserId, idempotencyKey, now));
            price.Version = sequence;
            price.UpdatedAt = now;
        }

        await context.FlushAsync(ModuleNames.Purchasing, cancellationToken);
        return price.Id;
    }

    public Task<PurchasePriceDetailResponse> ReadAsync(Caller actor, Guid priceId, CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireRead(actor);
        return ReadDetailAsync(actor, priceId, cancellationToken);
    }

    public async Task<PurchasePriceDetailResponse?> FindByLineAsync(Caller actor, Guid purchaseLineId, CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireSave(actor);
        var priceId = await db.PurchaseSupplierPrices.AsNoTracking()
            .Where(price => price.PurchaseLineId == purchaseLineId)
            .Select(price => (Guid?)price.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (priceId is not Guid id)
        {
            return null;
        }

        return await ReadDetailAsync(actor, id, cancellationToken);
    }

    public async Task<PurchasingPage<PurchasePriceSummaryResponse>> ListAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireRead(actor);
        var includeSource = PurchaseValidation.CanRead(actor);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var versions = db.PurchaseSupplierPriceVersions.AsNoTracking();
        var current = versions.Where(version => version.Sequence == versions.Where(other => other.PriceId == version.PriceId).Max(other => other.Sequence));
        var filtered =
            from version in current
            join price in db.PurchaseSupplierPrices.AsNoTracking() on version.PriceId equals price.Id
            join supplier in db.PartnerCompanies.AsNoTracking() on price.SupplierId equals supplier.Id
            select new { version, price, supplier };
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = includeSource
                ? filtered.Where(row =>
                    EF.Functions.ILike(row.supplier.Name, pattern, "\\")
                    || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\")
                    || EF.Functions.ILike(row.version.QuantityUnit, pattern, "\\")
                    || (row.version.SourceSpecifications != null && EF.Functions.ILike(row.version.SourceSpecifications, pattern, "\\")))
                : filtered.Where(row =>
                    EF.Functions.ILike(row.supplier.Name, pattern, "\\")
                    || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\")
                    || EF.Functions.ILike(row.version.QuantityUnit, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new PurchasingPage<PurchasePriceSummaryResponse>([], list.Page, list.PageSize, 0);
        }

        var rows = await filtered
            .OrderBy(row => row.supplier.Name)
            .ThenBy(row => row.price.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        return new PurchasingPage<PurchasePriceSummaryResponse>(
            rows.Select(row => ToSummary(row.price, row.version, row.supplier.Name, row.supplier.IsActive, includeSource)).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public async Task<PurchasingPage<PurchasePriceVersionResponse>> ListVersionsAsync(
        Caller actor,
        Guid priceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireRead(actor);
        var includeSource = PurchaseValidation.CanRead(actor);
        var list = PurchasingValidation.CleanPage(null, page, pageSize);
        var versions = db.PurchaseSupplierPriceVersions.AsNoTracking().Where(version => version.PriceId == priceId);
        var total = await versions.CountAsync(cancellationToken);
        if (total == 0)
        {
            throw NotFound();
        }

        var max = await versions.MaxAsync(version => version.Sequence, cancellationToken);
        var rows = await versions
            .OrderByDescending(version => version.Sequence)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        return new PurchasingPage<PurchasePriceVersionResponse>(
            rows.Select(version => ToVersion(version, max, includeSource)).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    private async Task<PurchasePriceDetailResponse> ReadDetailAsync(Caller actor, Guid priceId, CancellationToken cancellationToken)
    {
        var includeSource = PurchaseValidation.CanRead(actor);
        var row = await (
            from price in db.PurchaseSupplierPrices.AsNoTracking()
            join supplier in db.PartnerCompanies.AsNoTracking() on price.SupplierId equals supplier.Id
            where price.Id == priceId
            select new { price, supplier.Name, supplier.IsActive }).SingleOrDefaultAsync(cancellationToken) ?? throw NotFound();
        var versions = db.PurchaseSupplierPriceVersions.AsNoTracking().Where(version => version.PriceId == priceId);
        var max = await versions.MaxAsync(version => (int?)version.Sequence, cancellationToken) ?? throw NotFound();
        var current = await versions.SingleAsync(version => version.Sequence == max, cancellationToken);
        return new PurchasePriceDetailResponse(
            row.price.Id,
            row.price.Version,
            includeSource ? row.price.PurchaseId : null,
            includeSource ? row.price.PurchaseLineId : null,
            row.price.SupplierId,
            row.Name,
            row.IsActive,
            ToVersion(current, max, includeSource));
    }

    private static PurchaseSupplierPriceVersion NewVersion(
        Guid priceId,
        int sequence,
        PurchasePriceDraft draft,
        Purchase purchase,
        PurchaseLine line,
        bool hadCorrection,
        Guid actorUserId,
        Guid idempotencyKey,
        DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        PriceId = priceId,
        Sequence = sequence,
        SourceKind = PurchasePriceRules.Source,
        Amount = draft.Amount,
        Currency = draft.Currency,
        PriceBasis = draft.PriceBasis,
        QuantityUnit = draft.QuantityUnit,
        QuotedBatchQuantity = draft.QuotedBatchQuantity,
        QuantityFrom = draft.QuantityFrom,
        QuantityTo = draft.QuantityTo,
        TaxTreatment = draft.TaxTreatment,
        SourceLineSortOrder = line.SortOrder,
        SourceQuantity = line.Quantity,
        SourceQuantityUnit = line.QuantityUnit,
        SourcePriceBasis = line.PriceBasis,
        SourceUnitPrice = line.UnitPrice,
        SourceLineTotal = line.LineTotal,
        SourceSpecifications = line.Specifications,
        PurchasedOn = purchase.PurchasedOn,
        PurchaseHadCorrection = hadCorrection,
        ActorUserId = actorUserId,
        IdempotencyKey = idempotencyKey,
        RecordedAt = now,
    };

    private static PurchasePriceSummaryResponse ToSummary(
        PurchaseSupplierPrice price,
        PurchaseSupplierPriceVersion version,
        string supplierName,
        bool supplierActive,
        bool includeSource) => new(
        price.Id,
        price.Version,
        version.Sequence,
        includeSource ? price.PurchaseId : null,
        includeSource ? price.PurchaseLineId : null,
        price.SupplierId,
        supplierName,
        supplierActive,
        includeSource ? version.PurchasedOn : null,
        includeSource ? version.SourceLineSortOrder : null,
        includeSource ? version.SourceSpecifications : null,
        PurchasingValidation.FormatAmount(version.Amount),
        version.Currency,
        version.PriceBasis,
        version.QuantityUnit,
        PurchasingValidation.FormatQuantity(version.QuotedBatchQuantity),
        PurchasingValidation.FormatQuantity(version.QuantityFrom),
        PurchasingValidation.FormatQuantity(version.QuantityTo),
        version.TaxTreatment,
        includeSource ? version.PurchaseHadCorrection : null,
        version.SourceKind);

    private static PurchasePriceVersionResponse ToVersion(PurchaseSupplierPriceVersion version, int maxSequence, bool includeSource) => new(
        version.Id,
        version.Sequence,
        version.Sequence == maxSequence,
        version.SourceKind,
        PurchasingValidation.FormatAmount(version.Amount),
        version.Currency,
        version.PriceBasis,
        version.QuantityUnit,
        PurchasingValidation.FormatQuantity(version.QuotedBatchQuantity),
        PurchasingValidation.FormatQuantity(version.QuantityFrom),
        PurchasingValidation.FormatQuantity(version.QuantityTo),
        version.TaxTreatment,
        includeSource ? version.SourceLineSortOrder : null,
        includeSource ? PurchasingValidation.FormatAmount(version.SourceQuantity) : null,
        includeSource ? version.SourceQuantityUnit : null,
        includeSource ? version.SourcePriceBasis : null,
        includeSource ? PurchasingValidation.FormatAmount(version.SourceUnitPrice) : null,
        includeSource ? PurchaseValidation.FormatWhole(version.SourceLineTotal) : null,
        includeSource ? version.SourceSpecifications : null,
        includeSource ? version.PurchasedOn : null,
        includeSource ? version.PurchaseHadCorrection : null,
        version.RecordedAt);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", 404);

    private static RequestException Changed() =>
        new(ErrorCodes.ConcurrencyConflict, "This supplier price changed. Reload it and try again.", 409);
}
