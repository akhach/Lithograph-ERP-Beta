using System.Text.Json.Serialization;
using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PreviewBalanceCheck([property: JsonRequired] DateOnly Cutoff, string Observed);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveBalanceCheck([property: JsonRequired] DateOnly Cutoff, string Observed, string ReviewedLedger, string ReviewToken, Guid IdempotencyKey);

public sealed record BalanceReview(Guid AccountId, DateOnly Cutoff, string Currency, string Observed, string ReviewedLedger,
    string Difference, string ReviewToken);
public sealed record SavedObservation(Guid Id, Guid AccountId, DateOnly Cutoff, string Currency, string Observed,
    string ReviewedLedger, string Difference, Guid ActorUserId, DateTimeOffset RecordedAt);
public sealed record LaterComparison(string Ledger, string DifferenceFromOriginalObservation, DateTimeOffset ComparedAt);
public sealed record BalanceCheckDetail(SavedObservation Original, LaterComparison LaterComparison);

public interface IBalanceChecks
{
    Task<BalanceReview> PreviewAsync(Caller actor, Guid accountId, PreviewBalanceCheck request, CancellationToken ct);
    Task<SavedObservation> SaveAsync(Caller actor, Guid accountId, SaveBalanceCheck request, CancellationToken ct);
    Task<IReadOnlyList<SavedObservation>> ListAsync(Caller actor, Guid accountId, int page, CancellationToken ct);
    Task<BalanceCheckDetail> DetailAsync(Caller actor, Guid accountId, Guid id, CancellationToken ct);
    Task<SavedObservation> RecoverAsync(Caller actor, Guid accountId, Guid key, CancellationToken ct);
}
