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
[Route("api/finance/expense-advances")]
public sealed class ExpenseAdvancesController(IExpenseAdvances advances, ICallerAccess callers) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = PermissionCatalog.RecordExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceResponse> Create([FromBody] IssueBody request, CancellationToken cancellationToken)
    {
        var key = RequireKey(request.IdempotencyKey);
        return await advances.CreateAsync(
            await RequireCallerAsync(cancellationToken),
            new ExpenseAdvanceInput(request.EmployeeId, request.AccountId, request.Amount, request.BusinessOn),
            key,
            cancellationToken);
    }

    [HttpGet("recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceResponse> ResolveIssue(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveIssueAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpGet]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceListPage> List(
        [FromQuery] bool outstandingOnly = false,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await advances.ListAsync(await RequireCallerAsync(cancellationToken), outstandingOnly, search, page, pageSize, cancellationToken);

    [HttpGet("employees")]
    [Authorize(Policy = PermissionCatalog.RecordExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceEmployeePage> Employees(
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        await advances.ListEmployeesAsync(await RequireCallerAsync(cancellationToken), search, page, pageSize, cancellationToken);

    [HttpGet("{advanceId:guid}")]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceBalanceResponse> Read(Guid advanceId, CancellationToken cancellationToken) =>
        await advances.ReadAsync(await RequireCallerAsync(cancellationToken), advanceId, cancellationToken);

    [HttpPost("applications")]
    [Authorize(Policy = PermissionCatalog.ApplyExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<ExpenseAdvanceApplicationResponse> Apply([FromBody] ApplyBody request, CancellationToken cancellationToken)
    {
        var key = RequireKey(request.IdempotencyKey);
        return await advances.ApplyAsync(
            await RequireCallerAsync(cancellationToken),
            new ExpenseAdvanceApplicationInput(request.AdvanceId, request.PurchaseId, request.Amount),
            key,
            cancellationToken);
    }

    [HttpGet("applications/recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.ApplyExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    [Authorize(Policy = PurchasingPolicies.ReadPurchases)]
    public async Task<ExpenseAdvanceApplicationResponse> ResolveApplication(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveApplicationAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

    [HttpPost("returns")]
    [Authorize(Policy = PermissionCatalog.RecordExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceReturnResponse> ReturnCash([FromBody] ReturnBody request, CancellationToken cancellationToken)
    {
        var key = RequireKey(request.IdempotencyKey);
        return await advances.ReturnAsync(
            await RequireCallerAsync(cancellationToken),
            new ExpenseAdvanceReturnInput(request.AdvanceId, request.AccountId, request.Amount, request.BusinessOn),
            key,
            cancellationToken);
    }

    [HttpGet("returns/recoveries/{idempotencyKey:guid}")]
    [Authorize(Policy = PermissionCatalog.RecordExpenseAdvancesCode)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    [Authorize(Policy = PermissionCatalog.ViewEmployeeMoneyCode)]
    public async Task<ExpenseAdvanceReturnResponse> ResolveReturn(Guid idempotencyKey, CancellationToken cancellationToken) =>
        await advances.ResolveReturnAsync(await RequireCallerAsync(cancellationToken), idempotencyKey, cancellationToken);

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

    public sealed class IssueBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? EmployeeId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }
    }

    public sealed class ApplyBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? AdvanceId { get; set; }

        public Guid? PurchaseId { get; set; }

        public string? Amount { get; set; }
    }

    public sealed class ReturnBody
    {
        public Guid? IdempotencyKey { get; set; }

        public Guid? AdvanceId { get; set; }

        public Guid? AccountId { get; set; }

        public string? Amount { get; set; }

        public string? BusinessOn { get; set; }
    }
}
