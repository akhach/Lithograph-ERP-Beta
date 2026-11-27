using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface ICancellationDecisions
{
    Task<CancellationDecisionPreview> PreviewAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        decimal? retainedAmount,
        CancellationToken cancellationToken = default);

    Task<CancellationDecisionResponse> DecideAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        decimal? retainedAmount,
        string? confirmation,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CancellationDecisionResponse> ResolveAsync(
        Caller caller,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CancellationDecisionRecord> ReadOwnerAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken = default);
}

public interface ICancellationDecisionFault
{
    Task AfterLockedAsync(CancellationToken cancellationToken);

    void BeforeCommit();
}

public sealed class NoCancellationDecisionFault : ICancellationDecisionFault
{
    public Task AfterLockedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void BeforeCommit()
    {
    }
}

public sealed record CancellationDecisionLine(Guid ReceiptId, string Amount);

public sealed record CancellationDecisionPreview(
    string OwnerKind,
    Guid OwnerId,
    string RetainedAmount,
    string ReceivableBefore,
    string AllocatedAmount,
    string Adjustment,
    string RefundDue,
    string NoMovement,
    string NotCredit,
    IReadOnlyList<CancellationDecisionLine> Lines,
    string Confirmation);

public sealed record CancellationDecisionRecord(
    Guid DecisionId,
    string OwnerKind,
    Guid OwnerId,
    string RetainedAmount,
    string ReceivableBefore,
    string AllocatedBefore,
    string RefundDue,
    string PaidAmount,
    string RemainingAmount,
    string CurrentRemaining,
    string NotPaid);

public sealed record CancellationDecisionResponse(
    Guid DecisionId,
    string OwnerKind,
    Guid OwnerId,
    string RetainedAmount,
    string ReceivableBefore,
    string AllocatedAmount,
    string Adjustment,
    string RefundDue,
    IReadOnlyList<CancellationDecisionLine> Lines);
