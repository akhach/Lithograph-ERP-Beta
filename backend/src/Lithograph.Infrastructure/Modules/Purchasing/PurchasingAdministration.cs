using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class PurchasingAdministration(LithographDbContext db, ICommandRunner runner) : IPurchasingAdministration
{
    public async Task<PurchasingPage<QuotationSummaryResponse>> ListQuotationsAsync(Caller actor, QuotationListQuery query, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = PurchasingValidation.CleanPage(query.Search, query.Page, query.PageSize);
        var versions = db.SupplierQuotationVersions.AsNoTracking();
        var current = versions.Where(version => version.Sequence == versions.Where(other => other.QuotationId == version.QuotationId).Max(other => other.Sequence));
        var filtered =
            from version in current
            join quotation in db.SupplierQuotations.AsNoTracking() on version.QuotationId equals quotation.Id
            join supplier in db.PartnerCompanies.AsNoTracking() on quotation.SupplierId equals supplier.Id
            join item in db.CatalogItems.AsNoTracking() on quotation.CatalogItemId equals item.Id into items
            from item in items.DefaultIfEmpty()
            select new { version, quotation, supplier, item };

        if (query.SupplierId is Guid selectedSupplier)
        {
            filtered = filtered.Where(row => row.quotation.SupplierId == selectedSupplier);
        }

        if (query.ItemId is Guid selectedItem)
        {
            filtered = filtered.Where(row => row.quotation.CatalogItemId == selectedItem);
        }

        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(row =>
                EF.Functions.ILike(row.supplier.Name, pattern, "\\")
                || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\")
                || (row.version.Specifications != null && EF.Functions.ILike(row.version.Specifications, pattern, "\\"))
                || (row.item != null && EF.Functions.ILike(row.item.Name, pattern, "\\")));
        }

        var total = await filtered.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new PurchasingPage<QuotationSummaryResponse>([], list.Page, list.PageSize, 0);
        }

        var page = await filtered
            .OrderBy(row => row.supplier.Name)
            .ThenBy(row => row.quotation.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        return new PurchasingPage<QuotationSummaryResponse>(
            page.Select(row => ToSummary(new QuotationRow(row.version, row.quotation, row.supplier, row.item))).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public Task<QuotationDetailResponse> GetQuotationAsync(Caller actor, Guid quotationId, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        return ReadQuotationAsync(quotationId, cancellationToken);
    }

    public async Task<PurchasingPage<QuotationVersionResponse>> ListQuotationVersionsAsync(Caller actor, Guid quotationId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = PurchasingValidation.CleanPage(null, page, pageSize);
        var versions = db.SupplierQuotationVersions.AsNoTracking().Where(version => version.QuotationId == quotationId);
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
        return new PurchasingPage<QuotationVersionResponse>(rows.Select(version => ToVersion(version, max)).ToArray(), list.Page, list.PageSize, total);
    }

    public async Task<QuotationDetailResponse> CreateQuotationAsync(Caller actor, QuotationWrite request, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var terms = CleanQuotation(request.Specifications, request.Source, request.PriceBasis, request.QuotedBatchQuantity, request.QuantityFrom, request.QuantityTo, request.Amount, request.Currency, request.TaxTreatment, request.QuotedOn, request.ValidFrom, request.ValidTo, request.Inclusions, request.Exclusions, request.Notes);
        Guid quotationId = Guid.Empty;
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.Quotations, token);
            await RequireActiveSupplierAsync(request.SupplierId, token);
            await RequireItemAsync(request.ItemId, terms.Specifications, token);
            var now = context.UtcNow;
            var quotation = new SupplierQuotation
            {
                Id = Guid.CreateVersion7(),
                SupplierId = request.SupplierId,
                CatalogItemId = request.ItemId,
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.SupplierQuotations.Add(quotation);
            db.SupplierQuotationVersions.Add(NewQuotationVersion(quotation.Id, 1, terms, now));
            await context.FlushAsync(ModuleNames.Purchasing, token);
            quotationId = quotation.Id;
        }, cancellationToken);
        return await ReadQuotationAsync(quotationId, cancellationToken);
    }

    public async Task<QuotationDetailResponse> ReviseQuotationAsync(Caller actor, Guid quotationId, QuotationRevision request, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var terms = CleanQuotation(request.Specifications, request.Source, request.PriceBasis, request.QuotedBatchQuantity, request.QuantityFrom, request.QuantityTo, request.Amount, request.Currency, request.TaxTreatment, request.QuotedOn, request.ValidFrom, request.ValidTo, request.Inclusions, request.Exclusions, request.Notes);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.Quotations, token);
            var quotation = await db.SupplierQuotations.SingleOrDefaultAsync(candidate => candidate.Id == quotationId, token) ?? throw NotFound();
            if (quotation.Version != request.ExpectedVersion)
            {
                throw Conflict();
            }

            await RequireItemAsync(quotation.CatalogItemId, terms.Specifications, token);
            var sequence = await db.SupplierQuotationVersions.Where(version => version.QuotationId == quotation.Id).MaxAsync(version => version.Sequence, token);
            var now = context.UtcNow;
            db.SupplierQuotationVersions.Add(NewQuotationVersion(quotation.Id, sequence + 1, terms, now));
            quotation.Version += 1;
            quotation.UpdatedAt = now;
            await context.FlushAsync(ModuleNames.Purchasing, token);
        }, cancellationToken);
        return await ReadQuotationAsync(quotationId, cancellationToken);
    }

    public async Task<PurchasingPage<InternalRateSummaryResponse>> ListInternalRatesAsync(Caller actor, InternalRateListQuery query, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = PurchasingValidation.CleanPage(query.Search, query.Page, query.PageSize);
        var kind = string.IsNullOrWhiteSpace(query.Kind) || query.Kind.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)
            ? null
            : PurchasingValidation.CleanKind(query.Kind);
        var versions = db.InternalRateVersions.AsNoTracking();
        var current = versions.Where(version => version.Sequence == versions.Where(other => other.RateId == version.RateId).Max(other => other.Sequence));
        var filtered =
            from version in current
            join rate in db.InternalRates.AsNoTracking() on version.RateId equals rate.Id
            select new { version, rate };
        if (kind is not null)
        {
            filtered = filtered.Where(row => row.rate.Kind == kind);
        }

        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(row =>
                EF.Functions.ILike(row.version.Name, pattern, "\\")
                || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        if (total == 0)
        {
            return new PurchasingPage<InternalRateSummaryResponse>([], list.Page, list.PageSize, 0);
        }

        var page = await filtered
            .OrderBy(row => row.version.Name)
            .ThenBy(row => row.rate.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        return new PurchasingPage<InternalRateSummaryResponse>(
            page.Select(row => ToRateSummary(new RateRow(row.version, row.rate))).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public Task<InternalRateDetailResponse> GetInternalRateAsync(Caller actor, Guid rateId, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        return ReadRateAsync(rateId, cancellationToken);
    }

    public async Task<PurchasingPage<InternalRateVersionResponse>> ListInternalRateVersionsAsync(Caller actor, Guid rateId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = PurchasingValidation.CleanPage(null, page, pageSize);
        var versions = db.InternalRateVersions.AsNoTracking().Where(version => version.RateId == rateId);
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
        return new PurchasingPage<InternalRateVersionResponse>(rows.Select(version => ToRateVersion(version, max)).ToArray(), list.Page, list.PageSize, total);
    }

    public async Task<InternalRateDetailResponse> CreateInternalRateAsync(Caller actor, InternalRateWrite request, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var kind = PurchasingValidation.CleanKind(request.Kind);
        var terms = CleanRate(request.Name, request.PriceBasis, request.Amount, request.Currency, request.RecordedOn, request.ValidFrom, request.ValidTo, request.Notes);
        Guid rateId = Guid.Empty;
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.InternalRates, token);
            var now = context.UtcNow;
            var rate = new InternalRate
            {
                Id = Guid.CreateVersion7(),
                Kind = kind,
                Version = 1,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.InternalRates.Add(rate);
            db.InternalRateVersions.Add(NewRateVersion(rate.Id, 1, terms, now));
            await context.FlushAsync(ModuleNames.Purchasing, token);
            rateId = rate.Id;
        }, cancellationToken);
        return await ReadRateAsync(rateId, cancellationToken);
    }

    public async Task<InternalRateDetailResponse> ReviseInternalRateAsync(Caller actor, Guid rateId, InternalRateRevision request, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var terms = CleanRate(request.Name, request.PriceBasis, request.Amount, request.Currency, request.RecordedOn, request.ValidFrom, request.ValidTo, request.Notes);
        await runner.RunAsync(async (context, token) =>
        {
            await context.AcquireAsync(PurchasingAdvisoryLocks.InternalRates, token);
            var rate = await db.InternalRates.SingleOrDefaultAsync(candidate => candidate.Id == rateId, token) ?? throw NotFound();
            if (rate.Version != request.ExpectedVersion)
            {
                throw Conflict();
            }

            var sequence = await db.InternalRateVersions.Where(version => version.RateId == rate.Id).MaxAsync(version => version.Sequence, token);
            var now = context.UtcNow;
            db.InternalRateVersions.Add(NewRateVersion(rate.Id, sequence + 1, terms, now));
            rate.Version += 1;
            rate.UpdatedAt = now;
            await context.FlushAsync(ModuleNames.Purchasing, token);
        }, cancellationToken);
        return await ReadRateAsync(rateId, cancellationToken);
    }

    public async Task<PurchasingPage<SupplierOptionResponse>> ListSupplierOptionsAsync(Caller actor, string? search, bool includeInactive, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        RequirePermission(actor, PermissionCatalog.ViewPartnersCode);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var filtered = db.PartnerCompanies.AsNoTracking().Where(company => company.IsSupplier && (includeInactive || company.IsActive));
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

    public async Task<PurchasingPage<ItemOptionResponse>> ListItemOptionsAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        if (!actor.Permissions.Contains(PermissionCatalog.ViewParametersCode)
            && !actor.Permissions.Contains(PermissionCatalog.ManageParametersCode))
        {
            throw Forbidden();
        }

        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var filtered = db.CatalogItems.AsNoTracking().AsQueryable();
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(item => item.Name)
            .ThenBy(item => item.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(item => new ItemOptionResponse(item.Id, item.Name))
            .ToListAsync(cancellationToken);
        return new PurchasingPage<ItemOptionResponse>(rows, list.Page, list.PageSize, total);
    }

    private async Task<QuotationDetailResponse> ReadQuotationAsync(Guid quotationId, CancellationToken cancellationToken)
    {
        var quotation = await db.SupplierQuotations.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == quotationId, cancellationToken) ?? throw NotFound();
        var current = await db.SupplierQuotationVersions.AsNoTracking()
            .Where(version => version.QuotationId == quotation.Id)
            .OrderByDescending(version => version.Sequence)
            .FirstAsync(cancellationToken);
        var supplier = await db.PartnerCompanies.AsNoTracking().SingleAsync(company => company.Id == quotation.SupplierId, cancellationToken);
        var itemName = quotation.CatalogItemId is Guid itemId
            ? (await db.CatalogItems.AsNoTracking().SingleAsync(item => item.Id == itemId, cancellationToken)).Name
            : null;
        return new QuotationDetailResponse(
            quotation.Id,
            quotation.Version,
            supplier.Id,
            supplier.Name,
            supplier.IsActive,
            quotation.CatalogItemId,
            itemName,
            ToVersion(current, current.Sequence));
    }

    private async Task<InternalRateDetailResponse> ReadRateAsync(Guid rateId, CancellationToken cancellationToken)
    {
        var rate = await db.InternalRates.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == rateId, cancellationToken) ?? throw NotFound();
        var current = await db.InternalRateVersions.AsNoTracking()
            .Where(version => version.RateId == rate.Id)
            .OrderByDescending(version => version.Sequence)
            .FirstAsync(cancellationToken);
        return new InternalRateDetailResponse(rate.Id, rate.Version, rate.Kind, ToRateVersion(current, current.Sequence));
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

    private async Task RequireItemAsync(Guid? itemId, string? specifications, CancellationToken cancellationToken)
    {
        if (itemId is Guid id)
        {
            if (!await db.CatalogItems.AnyAsync(item => item.Id == id, cancellationToken))
            {
                throw RequestException.Validation("itemId", "Choose an item that exists.");
            }

            return;
        }

        if (specifications is null)
        {
            throw RequestException.Validation("specifications", PurchasingValidation.SpecificationMessage);
        }
    }

    private static QuotationTerms CleanQuotation(
        string? specifications,
        string? source,
        string? priceBasis,
        string? quotedBatchQuantity,
        string? quantityFrom,
        string? quantityTo,
        string? amount,
        string? currency,
        string? taxTreatment,
        DateOnly? quotedOn,
        DateOnly? validFrom,
        DateOnly? validTo,
        string? inclusions,
        string? exclusions,
        string? notes)
    {
        var from = PurchasingValidation.ParseQuantity(quantityFrom, "quantityFrom");
        var to = PurchasingValidation.ParseQuantity(quantityTo, "quantityTo");
        PurchasingValidation.RequireRange(from, to);
        PurchasingValidation.RequireValidity(validFrom, validTo);
        return new QuotationTerms(
            PurchasingValidation.CleanOptional(specifications, "specifications"),
            PurchasingValidation.CleanSource(source),
            PurchasingValidation.CleanBasis(priceBasis),
            PurchasingValidation.ParseQuantity(quotedBatchQuantity, "quotedBatchQuantity"),
            from,
            to,
            PurchasingValidation.ParseAmount(amount),
            PurchasingValidation.CleanCurrency(currency),
            PurchasingValidation.CleanTax(taxTreatment),
            PurchasingValidation.RequireDate(quotedOn, "quotedOn", "Enter the quotation date."),
            validFrom,
            validTo,
            PurchasingValidation.CleanOptional(inclusions, "inclusions"),
            PurchasingValidation.CleanOptional(exclusions, "exclusions"),
            PurchasingValidation.CleanOptional(notes, "notes"));
    }

    private static RateTerms CleanRate(
        string? name,
        string? priceBasis,
        string? amount,
        string? currency,
        DateOnly? recordedOn,
        DateOnly? validFrom,
        DateOnly? validTo,
        string? notes)
    {
        PurchasingValidation.RequireValidity(validFrom, validTo);
        return new RateTerms(
            PurchasingValidation.CleanName(name),
            PurchasingValidation.CleanBasis(priceBasis),
            PurchasingValidation.ParseAmount(amount),
            PurchasingValidation.CleanCurrency(currency),
            PurchasingValidation.RequireDate(recordedOn, "recordedOn", "Enter the rate date."),
            validFrom,
            validTo,
            PurchasingValidation.CleanOptional(notes, "notes"));
    }

    private static SupplierQuotationVersion NewQuotationVersion(Guid quotationId, int sequence, QuotationTerms terms, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        QuotationId = quotationId,
        Sequence = sequence,
        Specifications = terms.Specifications,
        SourceKind = terms.Source,
        PriceBasis = terms.PriceBasis,
        QuotedBatchQuantity = terms.QuotedBatchQuantity,
        QuantityFrom = terms.QuantityFrom,
        QuantityTo = terms.QuantityTo,
        Amount = terms.Amount,
        Currency = terms.Currency,
        TaxTreatment = terms.TaxTreatment,
        QuotedOn = terms.QuotedOn,
        ValidFrom = terms.ValidFrom,
        ValidTo = terms.ValidTo,
        Inclusions = terms.Inclusions,
        Exclusions = terms.Exclusions,
        Notes = terms.Notes,
        RecordedAt = now,
    };

    private static InternalRateVersion NewRateVersion(Guid rateId, int sequence, RateTerms terms, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        RateId = rateId,
        Sequence = sequence,
        Name = terms.Name,
        PriceBasis = terms.PriceBasis,
        Amount = terms.Amount,
        Currency = terms.Currency,
        RecordedOn = terms.RecordedOn,
        ValidFrom = terms.ValidFrom,
        ValidTo = terms.ValidTo,
        Notes = terms.Notes,
        RecordedAt = now,
    };

    private static QuotationSummaryResponse ToSummary(QuotationRow row) => new(
        row.Quotation.Id,
        row.Quotation.Version,
        row.Version.Sequence,
        row.Supplier.Id,
        row.Supplier.Name,
        row.Supplier.IsActive,
        row.Item?.Id,
        row.Item?.Name,
        row.Version.Specifications,
        row.Version.SourceKind,
        row.Version.PriceBasis,
        PurchasingValidation.FormatQuantity(row.Version.QuotedBatchQuantity),
        PurchasingValidation.FormatQuantity(row.Version.QuantityFrom),
        PurchasingValidation.FormatQuantity(row.Version.QuantityTo),
        PurchasingValidation.FormatAmount(row.Version.Amount),
        row.Version.Currency,
        row.Version.TaxTreatment,
        row.Version.QuotedOn,
        row.Version.ValidFrom,
        row.Version.ValidTo);

    private static QuotationVersionResponse ToVersion(SupplierQuotationVersion version, int maxSequence) => new(
        version.Id,
        version.Sequence,
        version.Sequence == maxSequence,
        version.Specifications,
        version.SourceKind,
        version.PriceBasis,
        PurchasingValidation.FormatQuantity(version.QuotedBatchQuantity),
        PurchasingValidation.FormatQuantity(version.QuantityFrom),
        PurchasingValidation.FormatQuantity(version.QuantityTo),
        PurchasingValidation.FormatAmount(version.Amount),
        version.Currency,
        version.TaxTreatment,
        version.QuotedOn,
        version.ValidFrom,
        version.ValidTo,
        version.Inclusions,
        version.Exclusions,
        version.Notes,
        version.RecordedAt);

    private static InternalRateSummaryResponse ToRateSummary(RateRow row) => new(
        row.Rate.Id,
        row.Rate.Version,
        row.Version.Sequence,
        row.Rate.Kind,
        row.Version.Name,
        row.Version.PriceBasis,
        PurchasingValidation.FormatAmount(row.Version.Amount),
        row.Version.Currency,
        row.Version.RecordedOn,
        row.Version.ValidFrom,
        row.Version.ValidTo);

    private static InternalRateVersionResponse ToRateVersion(InternalRateVersion version, int maxSequence) => new(
        version.Id,
        version.Sequence,
        version.Sequence == maxSequence,
        version.Name,
        version.PriceBasis,
        PurchasingValidation.FormatAmount(version.Amount),
        version.Currency,
        version.RecordedOn,
        version.ValidFrom,
        version.ValidTo,
        version.Notes,
        version.RecordedAt);

    private static void RequireRead(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode)
            && !actor.Permissions.Contains(PermissionCatalog.ManageSupplierPricesCode))
        {
            throw Forbidden();
        }
    }

    private static void RequireManage(Caller actor) =>
        RequirePermission(actor, PermissionCatalog.ManageSupplierPricesCode);

    private static void RequirePermission(Caller actor, string permission)
    {
        if (!actor.Permissions.Contains(permission))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission to do that.", StatusCodes.Status403Forbidden);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private static RequestException Conflict() =>
        new(ErrorCodes.ConcurrencyConflict, "This record was changed by someone else. Reload and try again.", StatusCodes.Status409Conflict);

    private sealed record QuotationRow(SupplierQuotationVersion Version, SupplierQuotation Quotation, PartnerCompany Supplier, CatalogItem? Item);

    private sealed record RateRow(InternalRateVersion Version, InternalRate Rate);

    private sealed record QuotationTerms(
        string? Specifications,
        string Source,
        string PriceBasis,
        decimal? QuotedBatchQuantity,
        decimal? QuantityFrom,
        decimal? QuantityTo,
        decimal Amount,
        string Currency,
        string TaxTreatment,
        DateOnly QuotedOn,
        DateOnly? ValidFrom,
        DateOnly? ValidTo,
        string? Inclusions,
        string? Exclusions,
        string? Notes);

    private sealed record RateTerms(
        string Name,
        string PriceBasis,
        decimal Amount,
        string Currency,
        DateOnly RecordedOn,
        DateOnly? ValidFrom,
        DateOnly? ValidTo,
        string? Notes);
}
