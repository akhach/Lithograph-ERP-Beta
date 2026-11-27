using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class CancellationDecisionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IDirectorMembership directors,
    ICancellationDecisionFault faults) : ICancellationDecisions
{
    public Task<CancellationDecisionPreview> PreviewAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        decimal? retainedAmount,
        CancellationToken cancellationToken = default)
    {
        RequireVisibility(caller);
        var kind = NormalizeKind(ownerKind);
        var retained = NormalizeRetained(retainedAmount);
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireDirectorAsync(caller, token);
                var loaded = await LoadAsync(kind, ownerId, token);
                var plan = Plan(retained, loaded);
                return ProjectPreview(kind, ownerId, retained, loaded, plan);
            },
            cancellationToken);
    }

    public async Task<CancellationDecisionResponse> DecideAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        decimal? retainedAmount,
        string? confirmation,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireVisibility(caller);
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        var kind = NormalizeKind(ownerKind);
        var retained = NormalizeRetained(retainedAmount);
        var supplied = CancellationDecisionConfirmation.Clean(confirmation);
        var scope = new IdempotencyScope(
            caller.UserId,
            AllocationRules.DecisionCommand,
            idempotencyKey,
            RequestFingerprint.Of(new Dictionary<string, string?>
            {
                ["ownerKind"] = kind,
                ["ownerId"] = ownerId.ToString("D"),
                ["retained"] = AccountValidation.FormatWhole(retained),
                ["confirmation"] = supplied,
            }),
            IdempotencyRecord.Financial);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostAsync(caller, kind, ownerId, retained, supplied, idempotencyKey, context, token),
            (decisionId, token) => ReadAsync(caller, decisionId, token),
            cancellationToken);
    }

    public async Task<CancellationDecisionResponse> ResolveAsync(
        Caller caller,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireVisibility(caller);
        await RequireDirectorAsync(caller, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            caller.UserId,
            AllocationRules.DecisionCommand,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != AllocationRules.DecisionResource)
        {
            throw NotMatched();
        }

        return await ReadAsync(caller, resource.ResourceId, cancellationToken);
    }

    public Task<CancellationDecisionRecord> ReadOwnerAsync(
        Caller caller,
        string? ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken = default)
    {
        RequireVisibility(caller);
        var kind = NormalizeKind(ownerKind);
        return runner.ReadSnapshotAsync(
            async token =>
            {
                await RequireDirectorAsync(caller, token);
                var obligation = await RequireCancelledObligationAsync(kind, ownerId, token);
                var decision = await db.CancellationDecisions.AsNoTracking()
                    .SingleOrDefaultAsync(candidate => candidate.ObligationId == obligation.Id, token)
                    ?? throw NotMatched();
                var receivable = await AdjustmentTotalAsync(obligation.Id, token);
                var allocatedNow = await db.ReceiptAllocations.AsNoTracking()
                    .Where(row => row.ObligationId == obligation.Id)
                    .SumAsync(row => (decimal?)row.Delta, token) ?? 0m;
                var remaining = receivable > allocatedNow ? receivable - allocatedNow : 0m;
                var paid = await db.CustomerRefunds.AsNoTracking()
                    .Where(row => row.DecisionId == decision.Id)
                    .SumAsync(row => (decimal?)row.Amount, token) ?? 0m;
                var stillToRefund = decision.RefundDue > paid ? decision.RefundDue - paid : 0m;
                var notice = decision.RefundDue == 0
                    ? AllocationRules.NoRefundAuthorizedMessage
                    : paid == 0
                        ? AllocationRules.RefundNotPaidMessage
                        : string.Empty;
                return new CancellationDecisionRecord(
                    decision.Id,
                    kind,
                    ownerId,
                    AccountValidation.FormatWhole(decision.RetainedAmount),
                    AccountValidation.FormatWhole(decision.ReceivableBefore),
                    AccountValidation.FormatWhole(decision.AllocatedBefore),
                    AccountValidation.FormatWhole(decision.RefundDue),
                    AccountValidation.FormatWhole(paid),
                    AccountValidation.FormatWhole(stillToRefund),
                    AccountValidation.FormatWhole(remaining),
                    notice);
            },
            cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller caller,
        string kind,
        Guid ownerId,
        decimal retained,
        string? supplied,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        RequireVisibility(caller);
        await RequireDirectorAsync(caller, cancellationToken);
        var prepared = await LoadAsync(kind, ownerId, cancellationToken);
        var lockedIds = prepared.Allocations.Select(item => item.ReceiptId).ToArray();
        foreach (var receiptLock in FinanceAdvisoryLocks.Receipts(lockedIds))
        {
            await context.AcquireAsync(receiptLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(ownerId), cancellationToken);
        await faults.AfterLockedAsync(cancellationToken);
        var obligation = await db.Obligations.SingleOrDefaultAsync(
            candidate => candidate.Id == prepared.ObligationId,
            cancellationToken) ?? throw RequestException.Validation("ownerId", AllocationRules.NoReceivableMessage);
        if (obligation.CancellationTreatment == FinanceRules.CancellationResolved)
        {
            throw RequestException.Validation("ownerId", AllocationRules.AlreadyDecidedMessage);
        }

        if (obligation.CancellationTreatment != FinanceRules.CancellationPending)
        {
            throw RequestException.Validation("ownerId", AllocationRules.NotPendingMessage);
        }

        var fresh = await EffectiveAllocationsAsync(obligation.Id, cancellationToken);
        if (fresh.Any(item => !lockedIds.Contains(item.ReceiptId)))
        {
            throw ConflictRetry();
        }

        var loaded = prepared with
        {
            ReceivableBefore = await AdjustmentTotalAsync(obligation.Id, cancellationToken),
            Allocations = fresh,
        };
        var plan = Plan(retained, loaded);
        var required = CancellationDecisionConfirmation.Token(
            kind,
            ownerId,
            retained,
            loaded.ReceivableBefore,
            loaded.Allocated,
            plan.Releases);
        if (!string.Equals(required, supplied, StringComparison.Ordinal))
        {
            throw RequestException.Validation(
                "confirmation",
                supplied is null ? AllocationRules.ConfirmMessage : AllocationRules.StaleMessage);
        }

        var recordedAt = context.UtcNow;
        if (plan.Releases.Count > 0)
        {
            foreach (var release in plan.Releases)
            {
                db.ReceiptAllocations.Add(new ReceiptAllocation
                {
                    Id = Guid.CreateVersion7(),
                    ReceiptId = release.ReceiptId,
                    ObligationId = obligation.Id,
                    Kind = AllocationRules.RefundCommitment,
                    Delta = -release.Amount,
                    ActorUserId = caller.UserId,
                    IdempotencyKey = idempotencyKey,
                    RecordedAt = recordedAt,
                });
            }

            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        if (plan.Adjustment != 0)
        {
            db.ObligationAdjustments.Add(new ObligationAdjustment
            {
                Id = Guid.CreateVersion7(),
                ObligationId = obligation.Id,
                Delta = plan.Adjustment,
                Reason = FinanceRules.CancellationDecisionReason,
                PriceVersionId = null,
                ActorUserId = caller.UserId,
                AdjustedAt = recordedAt,
                IdempotencyKey = idempotencyKey,
            });
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        obligation.CancellationTreatment = FinanceRules.CancellationResolved;
        var decision = new CancellationDecision
        {
            Id = Guid.CreateVersion7(),
            ObligationId = obligation.Id,
            RetainedAmount = retained,
            ReceivableBefore = loaded.ReceivableBefore,
            AllocatedBefore = loaded.Allocated,
            RefundDue = plan.RefundDue,
            ActorUserId = caller.UserId,
            IdempotencyKey = idempotencyKey,
            DecidedAt = recordedAt,
        };
        db.CancellationDecisions.Add(decision);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.BeforeCommit();
        return new IdempotencyOutcome(AllocationRules.DecisionResource, decision.Id);
    }

    private async Task<CancellationDecisionResponse> ReadAsync(
        Caller caller,
        Guid decisionId,
        CancellationToken cancellationToken)
    {
        RequireVisibility(caller);
        await RequireDirectorAsync(caller, cancellationToken);
        var decision = await db.CancellationDecisions.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == decisionId, cancellationToken) ?? throw NotMatched();
        var lines = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == decision.ObligationId
                && row.Kind == AllocationRules.RefundCommitment
                && row.IdempotencyKey == decision.IdempotencyKey)
            .OrderBy(row => row.PostingSequence)
            .Select(row => new CancellationDecisionLine(row.ReceiptId, AccountValidation.FormatWhole(-row.Delta)))
            .ToArrayAsync(cancellationToken);
        var obligation = await db.Obligations.AsNoTracking()
            .SingleAsync(candidate => candidate.Id == decision.ObligationId, cancellationToken);
        var kind = await OwnerKindAsync(obligation.OwnerId, cancellationToken);
        return Project(decision, kind, obligation.OwnerId, lines);
    }

    private async Task<LoadedDecision> LoadAsync(string kind, Guid ownerId, CancellationToken cancellationToken)
    {
        var obligation = await RequireCancelledObligationAsync(kind, ownerId, cancellationToken);
        if (obligation.CancellationTreatment == FinanceRules.CancellationResolved)
        {
            throw RequestException.Validation("ownerId", AllocationRules.AlreadyDecidedMessage);
        }

        if (obligation.CancellationTreatment != FinanceRules.CancellationPending)
        {
            throw RequestException.Validation("ownerId", AllocationRules.NotPendingMessage);
        }

        var allocations = await EffectiveAllocationsAsync(obligation.Id, cancellationToken);
        return new LoadedDecision(
            obligation.Id,
            await AdjustmentTotalAsync(obligation.Id, cancellationToken),
            allocations);
    }

    private async Task<Obligation> RequireCancelledObligationAsync(string kind, Guid ownerId, CancellationToken cancellationToken)
    {
        if (kind == CancellationDecisionConfirmation.Order)
        {
            var order = await db.WorkOrders.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
                ?? throw NotFound();
            if (order.Kind != WorkKinds.Standalone)
            {
                throw RequestException.Validation("ownerId", AllocationRules.ChildMessage);
            }

            if (order.CancelledAt is null)
            {
                throw RequestException.Validation("ownerId", AllocationRules.NotCancelledMessage);
            }
        }
        else
        {
            var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == ownerId, cancellationToken)
                ?? throw NotFound();
            if (project.CancelledAt is null)
            {
                throw RequestException.Validation("ownerId", AllocationRules.NotCancelledMessage);
            }
        }

        return await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == ownerId,
            cancellationToken) ?? throw RequestException.Validation("ownerId", AllocationRules.NoReceivableMessage);
    }

    private async Task<List<EffectiveAllocation>> EffectiveAllocationsAsync(Guid obligationId, CancellationToken cancellationToken)
    {
        var rows = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligationId)
            .Select(row => new { row.ReceiptId, row.Delta, row.PostingSequence })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.ReceiptId)
            .Select(group => new EffectiveAllocation(
                group.Key,
                group.Sum(row => row.Delta),
                group.Where(row => row.Delta > 0).Select(row => (long?)row.PostingSequence).Max() ?? 0L))
            .Where(item => item.Net > 0)
            .ToList();
    }

    private async Task<decimal> AdjustmentTotalAsync(Guid obligationId, CancellationToken cancellationToken) =>
        await db.ObligationAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.ObligationId == obligationId)
            .SumAsync(adjustment => (decimal?)adjustment.Delta, cancellationToken) ?? 0m;

    private async Task<string> OwnerKindAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        if (await db.Projects.AsNoTracking().AnyAsync(project => project.Id == ownerId, cancellationToken))
        {
            return CancellationDecisionConfirmation.Project;
        }

        return CancellationDecisionConfirmation.Order;
    }

    private static DecisionPlan Plan(decimal retained, LoadedDecision loaded)
    {
        if (retained > loaded.ReceivableBefore)
        {
            throw RequestException.Validation("retainedAmount", AllocationRules.RetainedMessage);
        }

        var allocated = loaded.Allocations.Sum(item => item.Net);
        var refundDue = allocated > retained ? allocated - retained : 0m;
        var releases = refundDue == 0
            ? Array.Empty<PlannedRelease>()
            : CreditReleasePlan.Releases(refundDue, loaded.Allocations);
        return new DecisionPlan(retained - loaded.ReceivableBefore, refundDue, releases);
    }

    private static CancellationDecisionPreview ProjectPreview(
        string kind,
        Guid ownerId,
        decimal retained,
        LoadedDecision loaded,
        DecisionPlan plan) =>
        new(
            kind,
            ownerId,
            AccountValidation.FormatWhole(retained),
            AccountValidation.FormatWhole(loaded.ReceivableBefore),
            AccountValidation.FormatWhole(loaded.Allocated),
            AccountValidation.FormatWhole(plan.Adjustment),
            AccountValidation.FormatWhole(plan.RefundDue),
            AllocationRules.NoMovementMessage,
            AllocationRules.NotCreditMessage,
            plan.Releases
                .Select(release => new CancellationDecisionLine(release.ReceiptId, AccountValidation.FormatWhole(release.Amount)))
                .ToArray(),
            CancellationDecisionConfirmation.Token(kind, ownerId, retained, loaded.ReceivableBefore, loaded.Allocated, plan.Releases));

    private static CancellationDecisionResponse Project(
        CancellationDecision decision,
        string kind,
        Guid ownerId,
        IReadOnlyList<CancellationDecisionLine> lines) =>
        new(
            decision.Id,
            kind,
            ownerId,
            AccountValidation.FormatWhole(decision.RetainedAmount),
            AccountValidation.FormatWhole(decision.ReceivableBefore),
            AccountValidation.FormatWhole(decision.AllocatedBefore),
            AccountValidation.FormatWhole(decision.RetainedAmount - decision.ReceivableBefore),
            AccountValidation.FormatWhole(decision.RefundDue),
            lines);

    private async Task RequireDirectorAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private static void RequireVisibility(Caller caller)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.ViewWork.Code))
        {
            throw NotFound();
        }

        if (!caller.Permissions.Contains(PermissionCatalog.ViewCustomerMoney.Code))
        {
            throw Forbidden();
        }
    }

    private static string NormalizeKind(string? ownerKind)
    {
        var kind = ownerKind?.Trim() ?? string.Empty;
        if (kind is not (CancellationDecisionConfirmation.Order or CancellationDecisionConfirmation.Project))
        {
            throw RequestException.Validation("ownerKind", "Choose an order or a project.");
        }

        return kind;
    }

    private static decimal NormalizeRetained(decimal? retainedAmount)
    {
        if (retainedAmount is not decimal retained
            || retained != decimal.Truncate(retained)
            || retained < 0
            || retained > 999_999_999_999m)
        {
            throw RequestException.Validation("retainedAmount", AllocationRules.RetainedMessage);
        }

        return retained;
    }

    private static RequestException ConflictRetry() =>
        new(ErrorCodes.ConflictRetry, "The request conflicted with another change. Try again.", StatusCodes.Status409Conflict);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", StatusCodes.Status403Forbidden);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, "That record was not found.", StatusCodes.Status404NotFound);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This decision could not be matched.", StatusCodes.Status404NotFound);

    private sealed record LoadedDecision(Guid ObligationId, decimal ReceivableBefore, IReadOnlyList<EffectiveAllocation> Allocations)
    {
        public decimal Allocated => Allocations.Sum(item => item.Net);
    }

    private sealed record DecisionPlan(decimal Adjustment, decimal RefundDue, IReadOnlyList<PlannedRelease> Releases);
}
