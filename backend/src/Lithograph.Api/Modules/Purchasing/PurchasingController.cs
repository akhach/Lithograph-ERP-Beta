using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Purchasing;

[ApiController]
[Route("api/purchasing")]
public sealed class PurchasingController(IPurchasingAdministration purchasing, ICallerAccess callers) : ControllerBase
{
    [HttpGet("quotations")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<QuotationSummaryResponse>> ListQuotations(
        [FromQuery] string? search,
        [FromQuery] Guid? supplierId,
        [FromQuery] Guid? itemId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListQuotationsAsync(await RequireCallerAsync(cancellationToken), new QuotationListQuery(search, supplierId, itemId, page, pageSize), cancellationToken);

    [HttpGet("quotations/{quotationId:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<QuotationDetailResponse> GetQuotation(Guid quotationId, CancellationToken cancellationToken) =>
        await purchasing.GetQuotationAsync(await RequireCallerAsync(cancellationToken), quotationId, cancellationToken);

    [HttpGet("quotations/{quotationId:guid}/versions")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<QuotationVersionResponse>> ListQuotationVersions(
        Guid quotationId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListQuotationVersionsAsync(await RequireCallerAsync(cancellationToken), quotationId, page, pageSize, cancellationToken);

    [HttpPost("quotations")]
    [Authorize(Policy = PermissionCatalog.ManageSupplierPricesCode)]
    public async Task<QuotationDetailResponse> CreateQuotation([FromBody] QuotationBody request, CancellationToken cancellationToken) =>
        await purchasing.CreateQuotationAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);

    [HttpPost("quotations/{quotationId:guid}/revisions")]
    [Authorize(Policy = PermissionCatalog.ManageSupplierPricesCode)]
    public async Task<QuotationDetailResponse> ReviseQuotation(Guid quotationId, [FromBody] QuotationRevisionBody request, CancellationToken cancellationToken) =>
        await purchasing.ReviseQuotationAsync(await RequireCallerAsync(cancellationToken), quotationId, request.ToRevision(), cancellationToken);

    [HttpGet("internal-rates")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<InternalRateSummaryResponse>> ListInternalRates(
        [FromQuery] string? search,
        [FromQuery] string? kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListInternalRatesAsync(await RequireCallerAsync(cancellationToken), new InternalRateListQuery(search, kind, page, pageSize), cancellationToken);

    [HttpGet("internal-rates/{rateId:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<InternalRateDetailResponse> GetInternalRate(Guid rateId, CancellationToken cancellationToken) =>
        await purchasing.GetInternalRateAsync(await RequireCallerAsync(cancellationToken), rateId, cancellationToken);

    [HttpGet("internal-rates/{rateId:guid}/versions")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<InternalRateVersionResponse>> ListInternalRateVersions(
        Guid rateId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListInternalRateVersionsAsync(await RequireCallerAsync(cancellationToken), rateId, page, pageSize, cancellationToken);

    [HttpPost("internal-rates")]
    [Authorize(Policy = PermissionCatalog.ManageSupplierPricesCode)]
    public async Task<InternalRateDetailResponse> CreateInternalRate([FromBody] InternalRateBody request, CancellationToken cancellationToken) =>
        await purchasing.CreateInternalRateAsync(await RequireCallerAsync(cancellationToken), request.ToWrite(), cancellationToken);

    [HttpPost("internal-rates/{rateId:guid}/revisions")]
    [Authorize(Policy = PermissionCatalog.ManageSupplierPricesCode)]
    public async Task<InternalRateDetailResponse> ReviseInternalRate(Guid rateId, [FromBody] InternalRateRevisionBody request, CancellationToken cancellationToken) =>
        await purchasing.ReviseInternalRateAsync(await RequireCallerAsync(cancellationToken), rateId, request.ToRevision(), cancellationToken);

    [HttpGet("supplier-options")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<SupplierOptionResponse>> SupplierOptions(
        [FromQuery] string? search,
        [FromQuery] bool includeInactive,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListSupplierOptionsAsync(await RequireCallerAsync(cancellationToken), search, includeInactive, page, pageSize, cancellationToken);

    [HttpGet("item-options")]
    [Authorize(Policy = PurchasingPolicies.ReadPrices)]
    public async Task<PurchasingPage<ItemOptionResponse>> ItemOptions(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await purchasing.ListItemOptionsAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public class QuotationBody
    {
        public Guid SupplierId { get; set; }

        public Guid? ItemId { get; set; }

        public string? Specifications { get; set; }

        public string? Source { get; set; }

        public string? PriceBasis { get; set; }

        public string? QuotedBatchQuantity { get; set; }

        public string? QuantityFrom { get; set; }

        public string? QuantityTo { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public string? TaxTreatment { get; set; }

        public DateOnly? QuotedOn { get; set; }

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public string? Inclusions { get; set; }

        public string? Exclusions { get; set; }

        public string? Notes { get; set; }

        public QuotationWrite ToWrite() => new(
            SupplierId,
            ItemId,
            Specifications,
            Source,
            PriceBasis,
            QuotedBatchQuantity,
            QuantityFrom,
            QuantityTo,
            Amount,
            Currency,
            TaxTreatment,
            QuotedOn,
            ValidFrom,
            ValidTo,
            Inclusions,
            Exclusions,
            Notes);
    }

    public sealed class QuotationRevisionBody : QuotationBody
    {
        public int ExpectedVersion { get; set; }

        public QuotationRevision ToRevision() => new(
            ExpectedVersion,
            Specifications,
            Source,
            PriceBasis,
            QuotedBatchQuantity,
            QuantityFrom,
            QuantityTo,
            Amount,
            Currency,
            TaxTreatment,
            QuotedOn,
            ValidFrom,
            ValidTo,
            Inclusions,
            Exclusions,
            Notes);
    }

    public sealed class InternalRateBody
    {
        public string? Kind { get; set; }

        public string? Name { get; set; }

        public string? PriceBasis { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public DateOnly? RecordedOn { get; set; }

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public string? Notes { get; set; }

        public InternalRateWrite ToWrite() => new(Kind, Name, PriceBasis, Amount, Currency, RecordedOn, ValidFrom, ValidTo, Notes);
    }

    public sealed class InternalRateRevisionBody
    {
        public int ExpectedVersion { get; set; }

        public string? Name { get; set; }

        public string? PriceBasis { get; set; }

        public string? Amount { get; set; }

        public string? Currency { get; set; }

        public DateOnly? RecordedOn { get; set; }

        public DateOnly? ValidFrom { get; set; }

        public DateOnly? ValidTo { get; set; }

        public string? Notes { get; set; }

        public InternalRateRevision ToRevision() => new(ExpectedVersion, Name, PriceBasis, Amount, Currency, RecordedOn, ValidFrom, ValidTo, Notes);
    }
}
