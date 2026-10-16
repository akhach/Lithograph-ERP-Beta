using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Calculation.Engine;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Calculation;
using Lithograph.Domain.Modules.Catalog;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Calculation;

/// <summary>
/// Order-calculator load, draft evaluation, and manual rate browsing (C7a).
/// Evaluation does not save a result, an order, a price, or a receivable.
/// No authorized default rate version is stored, and C7b has no saved selection, so a hidden rate stays unselected.
/// </summary>
public sealed partial class OrderCalculation(
    LithographDbContext db,
    IDirectorMembership directors,
    ICommandRunner runner,
    ICalculationSaveFault faults,
    IOrderEstimateReadFault estimateReads) : IOrderCalculation
{
    public Task<RuntimeCalculatorResponse> LoadForOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default) =>
        LoadAsync(actor, orderId, null, cancellationToken);

    public Task<RuntimeCalculatorResponse> LoadForOrderTypeAsync(Caller actor, Guid orderTypeId, CancellationToken cancellationToken = default) =>
        LoadAsync(actor, null, orderTypeId, cancellationToken);

    public Task<RuntimeEvaluationResponse> EvaluateOrderAsync(Caller actor, Guid orderId, RuntimeEvaluationWrite request, CancellationToken cancellationToken = default) =>
        EvaluateAsync(actor, orderId, null, request, cancellationToken);

    public Task<RuntimeEvaluationResponse> EvaluateOrderTypeAsync(Caller actor, Guid orderTypeId, RuntimeEvaluationWrite request, CancellationToken cancellationToken = default) =>
        EvaluateAsync(actor, null, orderTypeId, request, cancellationToken);

    public async Task<RateOptionPage<QuotationRateOptionResponse>> ListQuotationVersionsAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireCalculator(actor);
        RequireSupplierPrices(actor);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var versions = db.SupplierQuotationVersions.AsNoTracking();
        var filtered =
            from version in versions
            join quotation in db.SupplierQuotations.AsNoTracking() on version.QuotationId equals quotation.Id
            join supplier in db.PartnerCompanies.AsNoTracking() on quotation.SupplierId equals supplier.Id
            join item in db.CatalogItems.AsNoTracking() on quotation.CatalogItemId equals item.Id into items
            from item in items.DefaultIfEmpty()
            select new { version, quotation, supplier, item };
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(row =>
                EF.Functions.ILike(row.supplier.Name, pattern, "\\")
                || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\")
                || (row.item != null && EF.Functions.ILike(row.item.Name, pattern, "\\")));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(row => row.quotation.Id)
            .ThenBy(row => row.version.Sequence)
            .ThenBy(row => row.version.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(row => new QuotationOptionSource
            {
                QuotationId = row.quotation.Id,
                VersionId = row.version.Id,
                Sequence = row.version.Sequence,
                IsCurrent = row.version.Sequence == versions.Where(other => other.QuotationId == row.version.QuotationId).Max(other => other.Sequence),
                SupplierId = row.supplier.Id,
                SupplierName = row.supplier.Name,
                SupplierActive = row.supplier.IsActive,
                ItemId = row.item == null ? null : row.item.Id,
                ItemName = row.item == null ? null : row.item.Name,
                Currency = row.version.Currency,
                PriceBasis = row.version.PriceBasis,
                QuotedBatchQuantity = row.version.QuotedBatchQuantity,
                QuantityFrom = row.version.QuantityFrom,
                QuantityTo = row.version.QuantityTo,
                TaxTreatment = row.version.TaxTreatment,
                ValidFrom = row.version.ValidFrom,
                ValidTo = row.version.ValidTo,
                Amount = row.version.Amount,
            })
            .ToListAsync(cancellationToken);
        return new RateOptionPage<QuotationRateOptionResponse>(
            rows.Select(row => new QuotationRateOptionResponse(
                row.QuotationId,
                row.VersionId,
                row.Sequence,
                row.IsCurrent,
                row.SupplierId,
                row.SupplierName,
                row.SupplierActive,
                row.ItemId,
                row.ItemName,
                row.Currency,
                row.PriceBasis,
                PurchasingValidation.FormatQuantity(row.QuotedBatchQuantity),
                PurchasingValidation.FormatQuantity(row.QuantityFrom),
                PurchasingValidation.FormatQuantity(row.QuantityTo),
                row.TaxTreatment,
                FormatDate(row.ValidFrom),
                FormatDate(row.ValidTo),
                PurchasingValidation.FormatAmount(row.Amount))).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public async Task<RateOptionPage<InternalRateOptionResponse>> ListInternalRateVersionsAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireCalculator(actor);
        RequireSupplierPrices(actor);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var versions = db.InternalRateVersions.AsNoTracking();
        var filtered =
            from version in versions
            join rate in db.InternalRates.AsNoTracking() on version.RateId equals rate.Id
            select new { version, rate };
        if (list.Pattern is not null)
        {
            var pattern = list.Pattern;
            filtered = filtered.Where(row =>
                EF.Functions.ILike(row.version.Name, pattern, "\\")
                || EF.Functions.ILike(row.version.PriceBasis, pattern, "\\"));
        }

        var total = await filtered.CountAsync(cancellationToken);
        var rows = await filtered
            .OrderBy(row => row.rate.Id)
            .ThenBy(row => row.version.Sequence)
            .ThenBy(row => row.version.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(row => new InternalOptionSource
            {
                RateId = row.rate.Id,
                VersionId = row.version.Id,
                Sequence = row.version.Sequence,
                IsCurrent = row.version.Sequence == versions.Where(other => other.RateId == row.version.RateId).Max(other => other.Sequence),
                Kind = row.rate.Kind,
                Name = row.version.Name,
                Currency = row.version.Currency,
                PriceBasis = row.version.PriceBasis,
                ValidFrom = row.version.ValidFrom,
                ValidTo = row.version.ValidTo,
                Amount = row.version.Amount,
            })
            .ToListAsync(cancellationToken);
        return new RateOptionPage<InternalRateOptionResponse>(
            rows.Select(row => new InternalRateOptionResponse(
                row.RateId,
                row.VersionId,
                row.Sequence,
                row.IsCurrent,
                row.Kind,
                row.Name,
                row.Currency,
                row.PriceBasis,
                FormatDate(row.ValidFrom),
                FormatDate(row.ValidTo),
                PurchasingValidation.FormatAmount(row.Amount))).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    public async Task<RateOptionPage<PurchaseRateOptionResponse>> ListPurchasePriceVersionsAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireCalculator(actor);
        RequireSupplierPrices(actor);
        var includeSource = PurchaseValidation.CanRead(actor);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var versions = db.PurchaseSupplierPriceVersions.AsNoTracking();
        var filtered =
            from version in versions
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
        var rows = await filtered
            .OrderBy(row => row.price.Id)
            .ThenBy(row => row.version.Sequence)
            .ThenBy(row => row.version.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(row => new PurchaseOptionSource
            {
                PriceId = row.price.Id,
                VersionId = row.version.Id,
                Sequence = row.version.Sequence,
                IsCurrent = row.version.Sequence == versions.Where(other => other.PriceId == row.version.PriceId).Max(other => other.Sequence),
                SupplierId = row.supplier.Id,
                SupplierName = row.supplier.Name,
                SupplierActive = row.supplier.IsActive,
                Amount = row.version.Amount,
                Currency = row.version.Currency,
                PriceBasis = row.version.PriceBasis,
                QuantityUnit = row.version.QuantityUnit,
                QuotedBatchQuantity = row.version.QuotedBatchQuantity,
                QuantityFrom = row.version.QuantityFrom,
                QuantityTo = row.version.QuantityTo,
                TaxTreatment = row.version.TaxTreatment,
                PurchaseId = includeSource ? row.price.PurchaseId : null,
                PurchaseLineId = includeSource ? row.price.PurchaseLineId : null,
                PurchasedOn = includeSource ? row.version.PurchasedOn : null,
                SourceSpecifications = includeSource ? row.version.SourceSpecifications : null,
            })
            .ToListAsync(cancellationToken);
        return new RateOptionPage<PurchaseRateOptionResponse>(
            rows.Select(row => new PurchaseRateOptionResponse(
                row.PriceId,
                row.VersionId,
                row.Sequence,
                row.IsCurrent,
                row.SupplierId,
                row.SupplierName,
                row.SupplierActive,
                PurchasingValidation.FormatAmount(row.Amount),
                row.Currency,
                row.PriceBasis,
                row.QuantityUnit,
                PurchasingValidation.FormatQuantity(row.QuotedBatchQuantity),
                PurchasingValidation.FormatQuantity(row.QuantityFrom),
                PurchasingValidation.FormatQuantity(row.QuantityTo),
                row.TaxTreatment,
                row.PurchaseId,
                row.PurchaseLineId,
                row.PurchasedOn,
                row.SourceSpecifications)).ToArray(),
            list.Page,
            list.PageSize,
            total);
    }

    private async Task<RuntimeCalculatorResponse> LoadAsync(Caller actor, Guid? orderId, Guid? orderTypeId, CancellationToken cancellationToken)
    {
        var context = await OpenAsync(actor, orderId, orderTypeId, cancellationToken);
        var visible = await VisibleIdsAsync(actor, context.Version.Id, context.Elements, cancellationToken);
        var fields = context.Elements
            .Where(element => CalculationRules.IsValueRole(element.Role) && visible.Contains(element.FieldId))
            .OrderBy(element => element.SortOrder)
            .ThenBy(element => element.FieldId, StringComparer.Ordinal)
            .Select(element => new RuntimeFieldResponse(
                element.FieldId,
                element.Key,
                element.Label,
                element.Role,
                element.Kind,
                element.Unit,
                element.InputDecimalPlaces,
                element.Role == CalculationRules.RateValue ? element.RateSourceKind : null,
                element.Role == CalculationRules.RateValue ? element.RateBasis : null))
            .ToArray();
        return new RuntimeCalculatorResponse(
            context.OrderId,
            context.OrderTypeId,
            context.Version.TemplateId,
            context.Version.Id,
            context.Version.EngineMajor,
            context.Version.EngineMinor,
            EngineText(context.Version),
            fields);
    }

    private async Task<RuntimeEvaluationResponse> EvaluateAsync(
        Caller actor,
        Guid? orderId,
        Guid? orderTypeId,
        RuntimeEvaluationWrite request,
        CancellationToken cancellationToken)
    {
        var built = await BuildEvaluationAsync(actor, orderId, orderTypeId, request, cancellationToken);
        return built.Response;
    }

    private async Task<BuiltEvaluation> BuildEvaluationAsync(
        Caller actor,
        Guid? orderId,
        Guid? orderTypeId,
        RuntimeEvaluationWrite request,
        CancellationToken cancellationToken)
    {
        var context = await OpenAsync(actor, orderId, orderTypeId, cancellationToken);
        if (request.TemplateVersionId != context.Version.Id)
        {
            throw new RequestException(
                ErrorCodes.ConcurrencyConflict,
                "This calculator version is no longer the published version for the order type.",
                StatusCodes.Status409Conflict);
        }

        var refusal = RateSelectionRules.EngineRefusal(context.Version.EngineMajor, context.Version.EngineMinor);
        if (refusal is not null)
        {
            throw RequestException.Validation("templateVersionId", refusal);
        }

        var elements = context.Elements;
        var visible = await VisibleIdsAsync(actor, context.Version.Id, elements, cancellationToken);
        var knownRates = elements.Where(element => element.Role == CalculationRules.RateValue).Select(element => element.FieldId).ToHashSet(StringComparer.Ordinal);
        var supplied = ReadInputs(request.Inputs, elements, visible);
        var rates = await ResolveRatesAsync(actor, request.Selections, elements, visible, context.OrderId, context.OrderTypeId, cancellationToken);
        var programFields = elements.Where(element => CalculationRules.IsValueRole(element.Role)).Select(ToEngine).ToList();
        var compiled = CalculationEngine.Compile(programFields);
        if (compiled.Program is null)
        {
            throw new RequestException(
                ErrorCodes.ValidationFailed,
                "One or more fields are invalid.",
                StatusCodes.Status400BadRequest,
                ProjectCompileErrors(elements, visible, compiled.Errors));
        }

        if (TemplateCurrency.HasExchangeRate(compiled.Program))
        {
            throw RequestException.Validation("template", "A calculation cannot convert one currency into another.");
        }

        var inputs = new Dictionary<string, EngineInput>(StringComparer.Ordinal);
        var provenance = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in elements.Where(item => CalculationRules.IsValueRole(item.Role)))
        {
            if (element.Role == CalculationRules.Input)
            {
                if (supplied.TryGetValue(element.FieldId, out var sample) && HasText(sample))
                {
                    inputs[element.FieldId] = ParseSample(element, sample!);
                    provenance[element.FieldId] = "entered";
                }
                else if (element.DefaultNumber is decimal defaultNumber)
                {
                    inputs[element.FieldId] = EngineInput.FromNumber(defaultNumber);
                    provenance[element.FieldId] = "default";
                }
                else if (element.DefaultBoolean is bool defaultBoolean)
                {
                    inputs[element.FieldId] = EngineInput.FromBoolean(defaultBoolean);
                    provenance[element.FieldId] = "default";
                }
            }
            else if (element.Role == CalculationRules.Constant)
            {
                if (element.ConstantNumber is decimal constantNumber)
                {
                    inputs[element.FieldId] = EngineInput.FromNumber(constantNumber);
                    provenance[element.FieldId] = "constant";
                }
                else if (element.ConstantBoolean is bool constantBoolean)
                {
                    inputs[element.FieldId] = EngineInput.FromBoolean(constantBoolean);
                    provenance[element.FieldId] = "constant";
                }
            }
            else if (element.Role == CalculationRules.RateValue && rates.TryGetValue(element.FieldId, out var rate))
            {
                inputs[element.FieldId] = EngineInput.FromNumber(rate.Amount);
                provenance[element.FieldId] = "rate";
            }
        }

        var evaluation = CalculationEngine.Evaluate(compiled.Program, inputs);
        var fields = new List<RuntimeStateResponse>();
        foreach (var element in elements.Where(item => CalculationRules.IsValueRole(item.Role) && visible.Contains(item.FieldId)).OrderBy(item => item.SortOrder).ThenBy(item => item.FieldId, StringComparer.Ordinal))
        {
            if (!evaluation.States.TryGetValue(element.FieldId, out var state))
            {
                continue;
            }

            rates.TryGetValue(element.FieldId, out var rate);
            provenance.TryGetValue(element.FieldId, out var source);
            var exposed = actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode) ? rate : null;
            fields.Add(ProjectField(element, state, visible, knownRates, source, exposed));
        }

        var response = new RuntimeEvaluationResponse(
            true,
            context.OrderId,
            context.OrderTypeId,
            context.Version.TemplateId,
            context.Version.Id,
            context.Version.EngineMajor,
            context.Version.EngineMinor,
            EngineVersion.Text,
            fields.ToArray());
        return new BuiltEvaluation(response, context, elements, inputs, provenance, rates, evaluation);
    }

    private async Task<CalculatorContext> OpenAsync(Caller actor, Guid? orderId, Guid? orderTypeId, CancellationToken cancellationToken)
    {
        RequireCalculator(actor);
        Guid typeId;
        if (orderId is Guid existing)
        {
            RequireWork(actor);
            var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(item => item.Id == existing, cancellationToken)
                ?? throw NotFound("order");
            typeId = order.OrderTypeId;
        }
        else
        {
            typeId = orderTypeId ?? throw NotFound("order type");
        }

        var type = await db.OrderTypes.AsNoTracking().SingleOrDefaultAsync(item => item.Id == typeId, cancellationToken)
            ?? throw NotFound("order type");
        if (type.CalculatorTemplateId is not Guid templateId)
        {
            throw NotFound("published calculator");
        }

        var published = await db.CalculatorTemplateVersions.AsNoTracking().SingleOrDefaultAsync(
            version => version.TemplateId == templateId && version.Status == CalculationRules.Published,
            cancellationToken) ?? throw NotFound("published calculator");
        var elements = await db.TemplateElements.AsNoTracking()
            .Where(element => element.VersionId == published.Id)
            .OrderBy(element => element.SortOrder)
            .ThenBy(element => element.FieldId)
            .ToListAsync(cancellationToken);
        return new CalculatorContext(orderId, type.Id, published, elements);
    }

    private async Task<Dictionary<string, ResolvedRate>> ResolveRatesAsync(
        Caller actor,
        IReadOnlyList<RuntimeRateSelectionWrite>? selections,
        List<TemplateElement> elements,
        HashSet<string> visible,
        Guid? orderId,
        Guid orderTypeId,
        CancellationToken cancellationToken)
    {
        var resolved = new Dictionary<string, ResolvedRate>(StringComparer.Ordinal);
        var canChoose = actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode);
        if (!canChoose)
        {
            if (selections is { Count: > 0 })
            {
                throw Forbidden();
            }

            if (orderId is Guid existing)
            {
                await ApplyAuthorizedRatesAsync(existing, orderTypeId, elements, resolved, cancellationToken);
            }

            return resolved;
        }

        if (selections is null || selections.Count == 0)
        {
            return resolved;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var selection in selections)
        {
            var fieldId = Blank(selection.FieldId) ?? throw RequestException.Validation("fieldId", "Choose a field.");
            if (!seen.Add(fieldId))
            {
                throw RequestException.Validation("fieldId", "A field is listed more than once.");
            }

            var element = elements.SingleOrDefault(item => item.FieldId == fieldId);
            if (element is null || element.Role != CalculationRules.RateValue || !visible.Contains(fieldId))
            {
                throw Forbidden();
            }

            var source = Blank(selection.SourceKind);
            if (!string.Equals(source, element.RateSourceKind, StringComparison.Ordinal))
            {
                throw RequestException.Validation(ErrorKey(element, visible), "Choose a rate from the source named on this field.");
            }

            var rate = await LoadSelectedRateAsync(source, selection, element, visible, cancellationToken);
            var confirmation = RateSelectionRules.ConfirmationIssue(selection.QuantityUnitConfirmed, selection.CostBasisConfirmed);
            if (confirmation is not null)
            {
                throw RequestException.Validation(ErrorKey(element, visible), confirmation);
            }

            resolved[fieldId] = rate;
        }

        return resolved;
    }

    private async Task<ResolvedRate> LoadSelectedRateAsync(
        string? source,
        RuntimeRateSelectionWrite selection,
        TemplateElement element,
        HashSet<string> visible,
        CancellationToken cancellationToken)
    {
        if (source == CalculationRules.SupplierQuotation)
        {
            return await LoadQuotationAsync(selection.VersionId, element, visible, selection, cancellationToken);
        }

        if (source == CalculationRules.InternalRate)
        {
            return await LoadInternalRateAsync(selection.VersionId, element, visible, selection, cancellationToken);
        }

        if (source == CalculationRules.PurchasePrice)
        {
            return await LoadPurchasePriceAsync(selection.VersionId, element, visible, selection, cancellationToken);
        }

        throw RequestException.Validation(ErrorKey(element, visible), "Choose a rate from the source named on this field.");
    }

    private async Task<ResolvedRate> LoadPurchasePriceAsync(
        Guid versionId,
        TemplateElement element,
        HashSet<string> visible,
        RuntimeRateSelectionWrite selection,
        CancellationToken cancellationToken)
    {
        var version = await (
            from candidate in db.PurchaseSupplierPriceVersions.AsNoTracking()
            join price in db.PurchaseSupplierPrices.AsNoTracking() on candidate.PriceId equals price.Id
            join supplier in db.PartnerCompanies.AsNoTracking() on price.SupplierId equals supplier.Id
            where candidate.Id == versionId
            select new { candidate, supplier }).SingleOrDefaultAsync(cancellationToken)
            ?? throw RequestException.Validation(ErrorKey(element, visible), "Choose a rate version that matches this field.");
        RejectRate(element, visible, version.candidate.Currency, version.candidate.QuotedBatchQuantity is not null);
        return new ResolvedRate(
            element.FieldId,
            CalculationRules.PurchasePrice,
            version.candidate.Id,
            version.candidate.Sequence,
            version.candidate.Amount,
            version.candidate.Currency,
            version.candidate.PriceBasis,
            version.candidate.QuotedBatchQuantity,
            version.candidate.QuantityFrom,
            version.candidate.QuantityTo,
            version.candidate.TaxTreatment,
            null,
            null,
            selection.QuantityUnitConfirmed,
            selection.CostBasisConfirmed,
            version.supplier.Id,
            version.supplier.Name,
            version.supplier.IsActive,
            null,
            null,
            null,
            null,
            null,
            null,
            version.candidate.QuantityUnit);
    }

    private async Task<ResolvedRate> LoadQuotationAsync(
        Guid versionId,
        TemplateElement element,
        HashSet<string> visible,
        RuntimeRateSelectionWrite selection,
        CancellationToken cancellationToken)
    {
        var version = await (
            from candidate in db.SupplierQuotationVersions.AsNoTracking()
            join quotation in db.SupplierQuotations.AsNoTracking() on candidate.QuotationId equals quotation.Id
            join supplier in db.PartnerCompanies.AsNoTracking() on quotation.SupplierId equals supplier.Id
            join item in db.CatalogItems.AsNoTracking() on quotation.CatalogItemId equals item.Id into items
            from item in items.DefaultIfEmpty()
            where candidate.Id == versionId
            select new { candidate, supplier, item }).SingleOrDefaultAsync(cancellationToken)
            ?? throw RequestException.Validation(ErrorKey(element, visible), "Choose a rate version that matches this field.");
        RejectRate(element, visible, version.candidate.Currency, version.candidate.QuotedBatchQuantity is not null);
        return new ResolvedRate(
            element.FieldId,
            CalculationRules.SupplierQuotation,
            version.candidate.Id,
            version.candidate.Sequence,
            version.candidate.Amount,
            version.candidate.Currency,
            version.candidate.PriceBasis,
            version.candidate.QuotedBatchQuantity,
            version.candidate.QuantityFrom,
            version.candidate.QuantityTo,
            version.candidate.TaxTreatment,
            version.candidate.ValidFrom,
            version.candidate.ValidTo,
            selection.QuantityUnitConfirmed,
            selection.CostBasisConfirmed,
            version.supplier.Id,
            version.supplier.Name,
            version.supplier.IsActive,
            version.item == null ? null : version.item.Id,
            version.item == null ? null : version.item.Name,
            null,
            null,
            null,
            null);
    }

    private async Task<ResolvedRate> LoadInternalRateAsync(
        Guid versionId,
        TemplateElement element,
        HashSet<string> visible,
        RuntimeRateSelectionWrite selection,
        CancellationToken cancellationToken)
    {
        var version = await db.InternalRateVersions.AsNoTracking().SingleOrDefaultAsync(item => item.Id == versionId, cancellationToken)
            ?? throw RequestException.Validation(ErrorKey(element, visible), "Choose a rate version that matches this field.");
        RejectRate(element, visible, version.Currency, hasBatchQuantity: false);
        return new ResolvedRate(
            element.FieldId,
            CalculationRules.InternalRate,
            version.Id,
            version.Sequence,
            version.Amount,
            version.Currency,
            version.PriceBasis,
            null,
            null,
            null,
            null,
            version.ValidFrom,
            version.ValidTo,
            selection.QuantityUnitConfirmed,
            selection.CostBasisConfirmed,
            null,
            null,
            null,
            null,
            null,
            version.Name,
            null,
            null,
            null);
    }

    private static void RejectRate(TemplateElement element, HashSet<string> visible, string currency, bool hasBatchQuantity)
    {
        var currencyIssue = RateSelectionRules.CurrencyIssue(element.Unit, currency);
        if (currencyIssue is not null)
        {
            throw RequestException.Validation(ErrorKey(element, visible), currencyIssue);
        }

        var basisIssue = RateSelectionRules.BasisIssue(element.RateBasis, hasBatchQuantity);
        if (basisIssue is not null)
        {
            throw RequestException.Validation(ErrorKey(element, visible), basisIssue);
        }
    }

    private async Task<HashSet<string>> VisibleIdsAsync(Caller actor, Guid versionId, List<TemplateElement> elements, CancellationToken cancellationToken)
    {
        var checks = elements.ToDictionary(element => element.FieldId, element => element.ToCheck(), StringComparer.Ordinal);
        var pinIds = elements.Select(element => element.CatalogVersionId).Where(id => id is not null).Select(id => id!.Value).ToArray();
        var pins = await LoadPinsAsync(pinIds, cancellationToken);
        var releases = await db.ReleaseAuthorizations.AsNoTracking()
            .Where(item => item.VersionId == versionId)
            .ToListAsync(cancellationToken);
        var authors = new Dictionary<Guid, bool>();
        var visible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            if (await ReleaseVisibleAsync(actor, element, checks, pins, releases, authors, cancellationToken))
            {
                visible.Add(element.FieldId);
            }
        }

        return visible;
    }

    private async Task<bool> ReleaseVisibleAsync(
        Caller actor,
        TemplateElement element,
        IReadOnlyDictionary<string, TemplateCheckField> checks,
        IReadOnlyDictionary<Guid, CatalogPinView> pins,
        IReadOnlyList<ReleaseAuthorization> releases,
        Dictionary<Guid, bool> authors,
        CancellationToken cancellationToken)
    {
        if (!CalculationRules.IsValueRole(element.Role))
        {
            return false;
        }

        var requirements = TemplateIntegrity.Requirements(element.FieldId, checks);
        var release = releases.SingleOrDefault(item => item.FieldId == element.FieldId);
        var current = false;
        if (release is not null
            && string.Equals(release.ConfigurationHash, TemplateIntegrity.Fingerprint(element.FieldId, checks, pins, EngineVersion.Major), StringComparison.Ordinal))
        {
            if (!authors.TryGetValue(release.AuthorizedByUserId, out current))
            {
                current = await directors.IsActiveDirectorAsync(release.AuthorizedByUserId, cancellationToken);
                authors[release.AuthorizedByUserId] = current;
            }
        }

        var required = current && element.Role == CalculationRules.Calculated
            ? new SortedSet<string>(StringComparer.Ordinal) { CalculationRules.SellingPrice }
            : requirements;
        foreach (var requirement in required)
        {
            var code = PermissionCatalog.ViewPermissionFor(requirement);
            if (code is null || !actor.Permissions.Contains(code))
            {
                return false;
            }
        }

        return true;
    }

    private static Dictionary<string, string?> ReadInputs(
        IReadOnlyList<RuntimeInputWrite>? inputs,
        List<TemplateElement> elements,
        HashSet<string> visible)
    {
        var supplied = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var input in inputs ?? [])
        {
            var fieldId = Blank(input.FieldId) ?? throw RequestException.Validation("fieldId", "Choose a field.");
            if (!supplied.TryAdd(fieldId, input.Value))
            {
                throw RequestException.Validation("fieldId", "A field is listed more than once.");
            }

            var element = elements.SingleOrDefault(item => item.FieldId == fieldId);
            if (element is null || element.Role != CalculationRules.Input || !visible.Contains(fieldId))
            {
                throw Forbidden();
            }
        }

        return supplied;
    }

    private static RuntimeStateResponse ProjectField(
        TemplateElement element,
        FieldState state,
        IReadOnlySet<string> visible,
        IReadOnlySet<string> knownRates,
        string? provenance,
        ResolvedRate? rate)
    {
        var projected = CalculationEngine.Project(state, visible, knownRates);
        var fact = rate is null ? null : ToFact(rate);
        return projected switch
        {
            ProjectedState.Unavailable => State(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable, null, null),
            ProjectedState.AwaitingPriceSelection => State(element, "awaiting_price", null, EngineCodes.AwaitingPriceSelection, EngineMessages.AwaitingPriceSelection, null, null),
            ProjectedState.Shown shown => shown.State switch
            {
                FieldState.Value value => State(element, "value", ShownValue(value.Content), null, null, provenance, fact),
                FieldState.Missing => State(element, "missing", null, null, EngineMessages.Missing, null, null),
                FieldState.Error error => State(element, "error", null, error.Code, error.Message, null, null),
                _ => State(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable, null, null),
            },
            _ => State(element, "unavailable", null, EngineCodes.CalculationUnavailable, EngineMessages.Unavailable, null, null),
        };
    }

    private static RuntimeRateFactResponse ToFact(ResolvedRate rate) =>
        new(
            rate.SourceKind,
            rate.VersionId,
            rate.Sequence,
            PurchasingValidation.FormatAmount(rate.Amount),
            rate.Currency,
            rate.PriceBasis,
            PurchasingValidation.FormatQuantity(rate.QuotedBatchQuantity),
            PurchasingValidation.FormatQuantity(rate.QuantityFrom),
            PurchasingValidation.FormatQuantity(rate.QuantityTo),
            rate.TaxTreatment,
            FormatDate(rate.ValidFrom),
            FormatDate(rate.ValidTo),
            rate.QuantityUnitConfirmed,
            rate.CostBasisConfirmed,
            rate.SupplierId,
            rate.SupplierName,
            rate.SupplierActive,
            rate.ItemId,
            rate.ItemName,
            rate.RateName,
            rate.AuthorizedAt,
            rate.ReusedFromResultId is not null,
            rate.QuantityUnit);

    private async Task<Dictionary<Guid, CatalogPinView>> LoadPinsAsync(IEnumerable<Guid> versionIds, CancellationToken cancellationToken)
    {
        var ids = versionIds.Distinct().ToArray();
        var result = new Dictionary<Guid, CatalogPinView>();
        if (ids.Length == 0)
        {
            return result;
        }

        var versions = await db.FieldDefinitionVersions.AsNoTracking().Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken);
        var fieldIds = versions.Select(item => item.FieldId).Distinct().ToArray();
        var fields = await db.FieldDefinitions.AsNoTracking().Where(item => fieldIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var currents = await db.FieldDefinitionVersions.AsNoTracking()
            .Where(item => fieldIds.Contains(item.FieldId) && item.IsCurrent)
            .ToDictionaryAsync(item => item.FieldId, cancellationToken);
        foreach (var version in versions)
        {
            if (!fields.TryGetValue(version.FieldId, out var field) || !currents.TryGetValue(version.FieldId, out var current))
            {
                continue;
            }

            result[version.Id] = new CatalogPinView(
                field.Id,
                version.Id,
                version.FieldType,
                version.Unit,
                field.ArchivedAt is not null,
                current.Id,
                current.FieldType,
                current.Unit);
        }

        return result;
    }

    private static IReadOnlyDictionary<string, string[]> ProjectCompileErrors(
        List<TemplateElement> elements,
        HashSet<string> visible,
        IReadOnlyList<CompileError> errors)
    {
        var problems = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var error in errors)
        {
            var element = elements.SingleOrDefault(item => item.FieldId == error.FieldId);
            var key = element is not null && visible.Contains(element.FieldId) ? element.Key ?? "template" : "template";
            var message = element is not null && visible.Contains(element.FieldId) ? error.Message : EngineMessages.Unavailable;
            if (!problems.TryGetValue(key, out var list))
            {
                list = [];
                problems[key] = list;
            }

            if (!list.Contains(message, StringComparer.Ordinal))
            {
                list.Add(message);
            }
        }

        return problems.ToDictionary(item => item.Key, item => item.Value.ToArray(), StringComparer.Ordinal);
    }

    private static CalculationField ToEngine(TemplateElement element)
    {
        var places = element.Role switch
        {
            CalculationRules.Input => element.InputDecimalPlaces,
            CalculationRules.Calculated => null,
            _ => element.Kind == CalculationRules.Number ? 8 : null,
        };
        FinalRounding? rounding = null;
        if (element.Role == CalculationRules.Calculated && element.RoundingMode is not null && element.RoundingDigits is int digits)
        {
            rounding = new FinalRounding(ToMode(element.RoundingMode), digits);
        }

        return new CalculationField
        {
            Id = element.FieldId,
            Key = element.Key,
            Role = element.Role == CalculationRules.Calculated ? FieldRole.Calculated : FieldRole.Input,
            Kind = element.Kind == CalculationRules.Boolean ? ValueKind.Boolean : ValueKind.Number,
            Unit = element.Kind == CalculationRules.Boolean ? null : EngineUnit(element.Unit),
            Formula = element.Role == CalculationRules.Calculated ? element.Formula : null,
            InputDecimalPlaces = places,
            FinalRounding = rounding,
            IsRateInput = element.Role == CalculationRules.RateValue,
        };
    }

    private static EngineInput ParseSample(TemplateElement element, string text)
    {
        var value = text.Trim();
        if (element.Kind == CalculationRules.Boolean)
        {
            if (value is not "true" and not "false")
            {
                throw RequestException.Validation(element.Key ?? "template", "Enter yes or no.");
            }

            return EngineInput.FromBoolean(value == "true");
        }

        if (!TryDecimal(value, out var parsed))
        {
            throw RequestException.Validation(element.Key ?? "template", "Enter a number with at most 8 decimal places.");
        }

        return EngineInput.FromNumber(parsed);
    }

    private static bool TryDecimal(string text, out decimal value)
    {
        value = 0;
        if (text.Contains('e') || text.Contains('E') || text.Contains(','))
        {
            return false;
        }

        var digits = text.TrimStart('-', '+').Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        if (digits.Length > 28)
        {
            return false;
        }

        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    private static RoundingMode ToMode(string mode) => mode switch
    {
        CalculationRules.MidpointAwayFromZero => RoundingMode.MidpointAwayFromZero,
        CalculationRules.AwayFromZero => RoundingMode.AwayFromZero,
        _ => RoundingMode.TowardZero,
    };

    private static UnitTag EngineUnit(string? unit) =>
        string.IsNullOrEmpty(unit) ? UnitTag.Dimensionless : UnitTag.Parse(unit);

    private static string? ShownValue(EngineValue value) => value switch
    {
        EngineValue.Number number => PurchasingValidation.FormatAmount(number.Amount),
        EngineValue.Boolean boolean => boolean.Value ? "true" : "false",
        _ => null,
    };

    private static RuntimeStateResponse State(
        TemplateElement element,
        string state,
        string? value,
        string? code,
        string? message,
        string? provenance,
        RuntimeRateFactResponse? rate) =>
        new(element.FieldId, element.Key, element.Label, element.Role, state, value, element.Unit, code, message, provenance, rate);

    private static string ErrorKey(TemplateElement element, HashSet<string> visible) =>
        visible.Contains(element.FieldId) ? element.Key ?? "template" : "template";

    private static string EngineText(CalculatorTemplateVersion version) =>
        version.EngineMajor.ToString(CultureInfo.InvariantCulture) + "." + version.EngineMinor.ToString(CultureInfo.InvariantCulture);

    private static string? FormatDate(DateOnly? date) =>
        date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// The supplier is the partner company stored on the quotation. Only its id, name, and active flag are read.
    /// </summary>
    private sealed class QuotationOptionSource
    {
        public Guid QuotationId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierName { get; set; } = "";

        public bool SupplierActive { get; set; }

        public Guid? ItemId { get; set; }

        public string? ItemName { get; set; }

        public string Currency { get; set; } = "";

        public string PriceBasis { get; set; } = "";

        public decimal? QuotedBatchQuantity { get; set; }

        public decimal? QuantityFrom { get; set; }

        public decimal? QuantityTo { get; set; }

        public string TaxTreatment { get; set; } = "";

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public decimal Amount { get; set; }
    }

    private sealed class PurchaseOptionSource
    {
        public Guid PriceId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierName { get; set; } = "";

        public bool SupplierActive { get; set; }

        public decimal Amount { get; set; }

        public string Currency { get; set; } = "";

        public string PriceBasis { get; set; } = "";

        public string QuantityUnit { get; set; } = "";

        public decimal? QuotedBatchQuantity { get; set; }

        public decimal? QuantityFrom { get; set; }

        public decimal? QuantityTo { get; set; }

        public string TaxTreatment { get; set; } = "";

        public Guid? PurchaseId { get; set; }

        public Guid? PurchaseLineId { get; set; }

        public DateOnly? PurchasedOn { get; set; }

        public string? SourceSpecifications { get; set; }
    }

    private sealed class InternalOptionSource
    {
        public Guid RateId { get; set; }

        public Guid VersionId { get; set; }

        public int Sequence { get; set; }

        public bool IsCurrent { get; set; }

        public string Kind { get; set; } = "";

        public string Name { get; set; } = "";

        public string Currency { get; set; } = "";

        public string PriceBasis { get; set; } = "";

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public decimal Amount { get; set; }
    }

    private static void RequireCalculator(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.UseCalculator.Code))
        {
            throw Forbidden();
        }
    }

    private static void RequireWork(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewWorkCode))
        {
            throw Forbidden();
        }
    }

    private static void RequireSupplierPrices(Caller actor)
    {
        if (!actor.Permissions.Contains(PermissionCatalog.ViewSupplierPricesCode))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException NotFound(string record) =>
        new(ErrorCodes.NotFound, "The " + record + " was not found.", StatusCodes.Status404NotFound);

    private static string? Blank(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    private sealed record CalculatorContext(Guid? OrderId, Guid OrderTypeId, CalculatorTemplateVersion Version, List<TemplateElement> Elements);

    private sealed record ResolvedRate(
        string FieldId,
        string SourceKind,
        Guid VersionId,
        int Sequence,
        decimal Amount,
        string Currency,
        string PriceBasis,
        decimal? QuotedBatchQuantity,
        decimal? QuantityFrom,
        decimal? QuantityTo,
        string? TaxTreatment,
        DateOnly? ValidFrom,
        DateOnly? ValidTo,
        bool QuantityUnitConfirmed,
        bool CostBasisConfirmed,
        Guid? SupplierId,
        string? SupplierName,
        bool? SupplierActive,
        Guid? ItemId,
        string? ItemName,
        string? RateName,
        Guid? AuthorizedByUserId,
        DateTimeOffset? AuthorizedAt,
        Guid? ReusedFromResultId,
        string? QuantityUnit = null);

    private sealed record BuiltEvaluation(
        RuntimeEvaluationResponse Response,
        CalculatorContext Context,
        List<TemplateElement> Elements,
        Dictionary<string, EngineInput> Inputs,
        Dictionary<string, string> Provenance,
        Dictionary<string, ResolvedRate> Rates,
        EvaluationResult Evaluation);
}
