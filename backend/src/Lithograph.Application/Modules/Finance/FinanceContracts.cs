using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface IFinanceAdministration
{
    Task EstablishOrAdjustReceivableAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task MarkCancellationPendingAsync(ICommandContext context, Guid orderId, CancellationToken cancellationToken = default);

    Task<ReceivableResponse?> ReadOrderReceivableAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<bool> IsCancellationPendingAsync(Guid orderId, CancellationToken cancellationToken = default);
}
