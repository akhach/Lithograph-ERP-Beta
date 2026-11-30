using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Modules.Finance;

[ApiController]
[Route("api/finance/salary-payments")]
[Authorize(Policy = SalaryAccess.View)]
public sealed class SalaryPaymentsController(ISalaryPayments payments, ICallerAccess callers) : ControllerBase
{
    [HttpGet("employees/{employeeId:guid}/settlement")]
    public async Task<SalarySettlement> Settlement(Guid employeeId, CancellationToken ct) =>
        await payments.SettlementAsync(await Actor(ct), employeeId, ct);

    [HttpPost]
    [Authorize(Policy = SalaryAccess.RecordPayment)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<SalaryPaymentReceipt> Record(RecordSalaryPayment input, CancellationToken ct) =>
        await payments.RecordAsync(await Actor(ct), input, ct);

    [HttpGet("recoveries/{key:guid}")]
    [Authorize(Policy = SalaryAccess.RecordPayment)]
    [Authorize(Policy = PermissionCatalog.ViewAccountsCode)]
    public async Task<SalaryPaymentReceipt> Recover(Guid key, CancellationToken ct) =>
        await payments.RecoverPaymentAsync(await Actor(ct), key, ct);

    private async Task<Caller> Actor(CancellationToken ct) => await callers.GetAsync(ct)
        ?? throw new RequestException(ErrorCodes.Unauthenticated, "Authentication is required.", 401);
}
