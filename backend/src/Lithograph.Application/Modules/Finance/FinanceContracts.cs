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
        CreditReleaseBinding credit,
        CancellationToken cancellationToken = default);

    Task<CreditReleasePreview> ReadCreditPreviewAsync(
        Caller actor,
        Guid ownerId,
        bool project,
        int expectedSequence,
        int expectedVersion,
        decimal proposedAmount,
        string taxTreatment,
        string? rawReason,
        Guid? calculationResultId,
        string? outputFieldId,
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

/// <summary>The price request the confirmation is bound to. Release amounts are not part of it.</summary>
public sealed record CreditReleaseBinding(
    string OwnerKind,
    int ExpectedVersion,
    string TaxTreatment,
    string? RawReason,
    Guid? CalculationResultId,
    string? OutputFieldId,
    string? Confirmation);

public sealed record CreditReleasePreviewLine(Guid ReceiptId, string? AccountName, decimal Amount, long PostingSequence);

public sealed record CreditReleasePreview(
    decimal CurrentAmount,
    decimal ProposedAmount,
    string Currency,
    decimal AllocatedAmount,
    decimal ExcessAmount,
    string CustomerName,
    string Statement,
    string NoMovement,
    CreditReleasePreviewLine[] Releases,
    string? Confirmation);
