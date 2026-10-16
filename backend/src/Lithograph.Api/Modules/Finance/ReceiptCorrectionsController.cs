using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/receipt-corrections")]
public sealed class ReceiptCorrectionsController(IReceiptAdministration receipts, ICallerAccess callers) : ControllerBase
{
    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<ReceiptCorrectionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await receipts.ResolveCorrectionAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("{correctionId:guid}")]
    [Authorize(Policy = FinancePolicies.ReadReceipts)]
    public async Task<ReceiptCorrectionResponse> Get(Guid correctionId, CancellationToken cancellationToken) =>
        await receipts.ReadCorrectionAsync(await RequireCallerAsync(cancellationToken), correctionId, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewCustomerMoneyCode)]
    public async Task<ReceiptCorrectionResponse> Create([FromBody] ReceiptCorrectionBody request, CancellationToken cancellationToken)
    {
        if (request.IdempotencyKey is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return await receipts.CorrectAsync(
            await RequireCallerAsync(cancellationToken),
            new ReceiptCorrectionInput(
                request.TargetReceiptId,
                request.Action,
                request.AccountId,
                request.CustomerKind,
                request.CustomerId,
                request.Amount,
                request.BusinessOn,
                request.Note,
                request.Reason,
                request.CorrectionDeclared,
                request.KeptAllocations?.Select(line => new AllocationInput(line.ObligationId, line.Amount)).ToArray(),
                request.OutstandingConfirmed),
            idempotencyKey,
            cancellationToken);
    }

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    public sealed class ReceiptCorrectionBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? TargetReceiptId { get; set; }

        public string? Action { get; set; }

        public Guid? AccountId { get; set; }

        public string? CustomerKind { get; set; }

        public Guid? CustomerId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }

        public string? Note { get; set; }

        public string? Reason { get; set; }

        public bool? CorrectionDeclared { get; set; }

        public List<ReceiptsController.AllocationBody>? KeptAllocations { get; set; }

        public bool? OutstandingConfirmed { get; set; }
    }
}
