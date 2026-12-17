using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Coordination;

/// <summary>Builds an order response with Work's price and, separately, Finance's receivable.</summary>
public sealed class OrderView(IWorkAdministration work, IFinanceAdministration finance, IDirectorMembership directors,
    ICommandRunner runner, WorkTrackingPilot pilot)
{
    public Task<OrderResponse> ReadAsync(Caller caller, Guid orderId, CancellationToken cancellationToken = default) =>
        runner.ReadSnapshotAsync(token => ReadInsideAsync(caller, orderId, token), cancellationToken);

    private async Task<OrderResponse> ReadInsideAsync(Caller caller, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await work.GetOrderAsync(caller, orderId, cancellationToken);
        if (pilot.Enabled)
        {
            // Work already projected work-only status. Never consult Finance or
            // turn Director membership into price authority on this path.
            return order;
        }

        var canApprove = order.Kind == WorkKinds.Standalone
            && order.CancelledAt is null
            && await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken);
        var pending = order.AgreedPrice is not null && await finance.IsCancellationPendingAsync(orderId, cancellationToken);
        var price = order.AgreedPrice is null
            ? null
            : order.AgreedPrice with { CancellationTreatmentPending = pending };
        ReceivableResponse? receivable = null;
        if (FieldProjection.CanSee(caller.Permissions, PermissionCatalog.ViewCustomerMoney.SensitivityClass!))
        {
            receivable = await finance.ReadOrderReceivableAsync(orderId, cancellationToken);
        }

        return order with
        {
            CanApprovePrice = canApprove,
            AgreedPrice = price,
            Receivable = receivable,
        };
    }
}
