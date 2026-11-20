using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/supplier-advances")]
public sealed class SupplierAdvancesController(ISupplierAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordSupplierAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordSupplierAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceResponse> Create([FromBody] AdvanceBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await advances.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierAdvanceInput(request.SupplierId, request.AccountId, request.Amount, request.BusinessOn),
            idempotencyKey,
            cancellationToken);
    }

    [HttpGet("suppliers")]
    [Authorize]
    public async Task<SupplierAdvanceSupplierPage> Suppliers(
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await advances.ListSuppliersAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet]
    [Authorize]
    public async Task<SupplierAdvanceSelectionPage> List(
        [FromQuery] Guid? supplierId,
        [FromQuery] Guid? purchaseId,
        [FromQuery] bool availableOnly = false,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await advances.ListAsync(
            await RequireCallerAsync(cancellationToken),
            supplierId,
            purchaseId,
            availableOnly,
            search,
            page,
            pageSize,
            cancellationToken);

    [HttpGet("{advanceId:guid}")]
    [Authorize]
    public async Task<SupplierAdvanceDetail> Read(
        Guid advanceId,
        [FromQuery] int applicationPage = 1,
        [FromQuery] int applicationPageSize = 50,
        CancellationToken cancellationToken = default) =>
        await advances.ReadAsync(
            await RequireCallerAsync(cancellationToken),
            advanceId,
            applicationPage,
            applicationPageSize,
            cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class AdvanceBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? SupplierId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }
    }
}

[ApiController]
[Route("api/finance/supplier-advance-applications")]
public sealed class SupplierAdvanceApplicationsController(ISupplierAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ApplySupplierAdvancesCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceApplicationResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveApplicationAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ApplySupplierAdvancesCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceApplicationResponse> Create([FromBody] ApplicationBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await advances.ApplyAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierAdvanceApplicationInput(request.AdvanceId, request.PurchaseId, request.Amount),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class ApplicationBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? AdvanceId { get; set; }

        public Guid? PurchaseId { get; set; }

        public string? Amount { get; set; }
    }
}

[ApiController]
[Route("api/finance/supplier-advance-releases")]
public sealed class SupplierAdvanceReleasesController(ISupplierAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceReleaseResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveReleaseAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceReleaseResponse> Create([FromBody] ReleaseBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await advances.ReleaseAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierAdvanceReleaseInput(request.ApplicationId, request.Amount, request.Reason, request.CorrectionDeclared),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class ReleaseBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? ApplicationId { get; set; }

        public string? Amount { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }
    }
}

[ApiController]
[Route("api/finance/supplier-advance-corrections")]
public sealed class SupplierAdvanceCorrectionsController(ISupplierAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceCorrectionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveCorrectionAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<SupplierAdvanceCorrectionResponse> Create([FromBody] CorrectionBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await advances.CorrectAsync(
            await RequireCallerAsync(cancellationToken),
            new SupplierAdvanceCorrectionInput(
                request.TargetAdvanceId,
                request.TargetCorrectionId,
                request.Action,
                request.AccountId,
                request.Amount,
                request.BusinessOn,
                request.Reason,
                request.CorrectionDeclared,
                request.PurchaseId,
                request.SupplierId),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class CorrectionBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? TargetAdvanceId { get; set; }

        public Guid? TargetCorrectionId { get; set; }

        public string? Action { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }

        public Guid? PurchaseId { get; set; }

        public Guid? SupplierId { get; set; }
    }
}
