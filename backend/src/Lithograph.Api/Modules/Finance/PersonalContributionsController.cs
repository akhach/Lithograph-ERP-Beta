using Lithograph.Api.Authentication;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/personal-contributions")]
public sealed class PersonalContributionsController(IPersonalContributions contributions, ICallerAccess callers) : ControllerBase
{
    [HttpGet("employees")]
    [Authorize(Policy = PermissionCatalog.ConfirmPersonalContributionsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PersonalContributionEmployeePage> Employees(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await contributions.ListEmployeesAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpPost]
    [Authorize(Policy = PermissionCatalog.ConfirmPersonalContributionsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PersonalContributionResponse> Confirm([FromBody] ConfirmBody request, CancellationToken cancellationToken)
    {
        var key = RequireKey(request.IdempotencyKey);
        return await contributions.ConfirmAsync(
            await RequireCallerAsync(cancellationToken),
            new PersonalContributionInput(request.EmployeeId, request.PurchaseId, request.Amount),
            key,
            cancellationToken);
    }

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ConfirmPersonalContributionsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<PersonalContributionResponse> Resolve(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await contributions.ResolveAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet("{contributionId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<PersonalContributionResponse> Read(Guid contributionId, CancellationToken cancellationToken) =>
        await contributions.ReadAsync(await RequireCallerAsync(cancellationToken), contributionId, cancellationToken);

    private async Task<Caller> RequireCallerAsync(CancellationToken cancellationToken) =>
        await callers.GetAsync(cancellationToken)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", StatusCodes.Status401Unauthorized);

    private static Guid RequireKey(Guid? key)
    {
        if (key is not Guid idempotencyKey || idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        return idempotencyKey;
    }

    public sealed class ConfirmBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? EmployeeId { get; set; }

        public Guid? PurchaseId { get; set; }

        public string? Amount { get; set; }
    }
}
