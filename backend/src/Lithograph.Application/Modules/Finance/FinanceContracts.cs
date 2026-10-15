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

    Task EstablishSupplierPayableAsync(
        ICommandContext context,
        Caller actor,
        Guid purchaseId,
        decimal supplierTotal,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<SupplierPayableRead?> ReadSupplierPayableAsync(Guid purchaseId, CancellationToken cancellationToken = default);

    Task AdjustSupplierPayableAsync(
        ICommandContext context,
        Caller actor,
        Guid purchaseId,
        Guid correctionId,
        decimal delta,
        string reason,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, decimal>> ReadCorrectionDeltasAsync(Guid purchaseId, CancellationToken cancellationToken = default);
}

public sealed record SupplierPayableRead(Guid ObligationId, decimal Amount, string Currency);
