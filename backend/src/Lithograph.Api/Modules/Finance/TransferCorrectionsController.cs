using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/transfer-corrections")]
public sealed class TransferCorrectionsController(ICorrectionAdministration corrections, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CorrectionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await corrections.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("{correctionId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CorrectionResponse> Get(Guid correctionId, CancellationToken cancellationToken) =>
        await corrections.ReadAsync(await RequireCallerAsync(cancellationToken), correctionId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<CorrectionResponse> Create([FromBody] CorrectionBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await corrections.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new CorrectionInput(
                request.TargetTransferId,
                request.TargetCorrectionId,
                request.Action,
                request.SourceAccountId,
                request.DestinationAccountId,
                request.Amount,
                request.BusinessOn,
                request.Reason,
                request.CorrectionDeclared),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class CorrectionBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? TargetTransferId { get; set; }

        public Guid? TargetCorrectionId { get; set; }

        public string? Action { get; set; }

        public Guid? SourceAccountId { get; set; }

        public Guid? DestinationAccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }
    }
}
