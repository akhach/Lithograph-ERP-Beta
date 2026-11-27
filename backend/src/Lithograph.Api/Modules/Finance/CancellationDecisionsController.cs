using System.Globalization;
using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/cancellation-decisions")]
public sealed class CancellationDecisionsController(ICancellationDecisions decisions, ICallerAccess callers) : ControllerBase
{
    [HttpPost("preview")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<CancellationDecisionPreview> Preview([FromBody] DecisionBody request, CancellationToken cancellationToken) =>
        await decisions.PreviewAsync(
            await RequireCallerAsync(cancellationToken),
            request.OwnerKind,
            request.OwnerId,
            ParseRetained(request.RetainedAmount),
            cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<CancellationDecisionResponse> Create([FromBody] DecisionBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await decisions.DecideAsync(
            await RequireCallerAsync(cancellationToken),
            request.OwnerKind,
            request.OwnerId,
            ParseRetained(request.RetainedAmount),
            request.Confirmation,
            idempotencyKey,
            cancellationToken);
    }

    [HttpGet("orders/{orderId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<CancellationDecisionRecord> ReadOrder(Guid orderId, CancellationToken cancellationToken) =>
        await decisions.ReadOwnerAsync(await RequireCallerAsync(cancellationToken), CancellationDecisionConfirmation.Order, orderId, cancellationToken);

    [HttpGet("projects/{projectId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<CancellationDecisionRecord> ReadProject(Guid projectId, CancellationToken cancellationToken) =>
        await decisions.ReadOwnerAsync(await RequireCallerAsync(cancellationToken), CancellationDecisionConfirmation.Project, projectId, cancellationToken);

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewWorkCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<CancellationDecisionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await decisions.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private static decimal? ParseRetained(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return decimal.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            ? amount
            : null;
    }

    public sealed class DecisionBody
    {
        public string? OwnerKind { get; set; }

        public Guid OwnerId { get; set; }

        public string? RetainedAmount { get; set; }

        public string? Confirmation { get; set; }

        public Guid? IdempotencyKey { get; set; }
    }
}
