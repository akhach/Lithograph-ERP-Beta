using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Coordination;

public interface IWorkSupplierSettlements
{
    Task<WorkSupplierSettlementResponse> ReadOrderAsync(Caller actor, Guid orderId, CancellationToken cancellationToken = default);

    Task<WorkSupplierSettlementResponse> ReadProjectAsync(Caller actor, Guid projectId, CancellationToken cancellationToken = default);
}

public sealed record WorkSupplierSettlementResponse(
    string Currency,
    IReadOnlyList<WorkPurchaseSettlementLine> Purchases);

public sealed record WorkPurchaseSettlementLine(
    Guid PurchaseId,
    string SupplierName,
    DateOnly PurchasedOn,
    string Payable,
    string DirectPayments,
    string AdvanceApplied,
    string Remaining,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AllocatedToThisWork);
