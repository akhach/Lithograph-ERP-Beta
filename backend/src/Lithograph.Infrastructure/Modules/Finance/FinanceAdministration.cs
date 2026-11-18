using Lithograph.Application.Coordination;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class FinanceAdministration(LithographDbContext db, IAgreedPriceFault faults) : IFinanceAdministration
{
    public async Task EstablishOrAdjustReceivableAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        Guid idempotencyKey,
        CreditReleaseBinding credit,
        CancellationToken cancellationToken = default)
    {
        if (price.Sequence == 1)
        {
            await OpenReceivableAsync(context, actor, price, idempotencyKey, cancellationToken);
            return;
        }

        if (price.PreviousAmount is not decimal previous)
        {
            throw new InvalidOperationException("This work has no receivable to adjust.");
        }

        if (previous == price.Amount)
        {
            await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(price.OwnerId), cancellationToken);
            return;
        }

        var obligationId = await db.Obligations.AsNoTracking()
            .Where(candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == price.OwnerId)
            .Select(candidate => (Guid?)candidate.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("This work has no receivable to adjust.");
        var candidates = await EffectiveAllocationsAsync(obligationId, cancellationToken);
        var allocated = candidates.Sum(item => item.Net);
        if (price.Amount < previous || price.Amount < allocated)
        {
            await ReleaseCreditAsync(context, actor, price, previous, idempotencyKey, credit, candidates, cancellationToken);
            return;
        }

        await AdjustAboveAllocationsAsync(context, actor, price, previous, idempotencyKey, cancellationToken);
    }

    private async Task OpenReceivableAsync(
        ICommandContext context,
        Caller actor,
        RecordedAgreedPrice price,
        Guid idempotencyKey,
        CancellationToken cancellationToken)
    {
        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(price.OwnerId), cancellationToken);
        var obligation = await db.Obligations.SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == price.OwnerId,
            cancellationToken);
        if (obligation is not null)
        {
            throw new InvalidOperationException("This work already has a receivable.");
        }

        if ((price.CustomerCompanyId is null) == (price.CustomerContactId is null))
        {
            throw RequestException.Validation("amount", AllocationRules.NoCustomerMessage);
        }

        obligation = new Obligation
        {
            Id = Guid.CreateVersion7(),
            Kind = FinanceRules.CustomerReceivable,
            OwnerId = price.OwnerId,
            CustomerCompanyId = price.CustomerCompanyId,
            CustomerContactId = price.CustomerContactId,
            Currency = AgreedPriceRules.Amd,
            CancellationTreatment = FinanceRules.CancellationNone,
            CreatedAt = context.UtcNow,
        };
        db.Obligations.Add(obligation);
        db.ObligationAdjustments.Add(Adjustment(obligation.Id, price.Amount, FinanceRules.OpeningReason, price, actor.UserId, idempotencyKey, context.UtcNow));
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
    }

    public async Task MarkCancellationPendingAsync(ICommandContext context, Guid orderId, CancellationToken cancellationToken = default)
    {
        await context.AcquireAsync(FinanceAdvisoryLocks.Receivable(orderId), cancellationToken);
        var obligation = await db.Obligations.SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == orderId,
            cancellationToken);
        if (obligation is null || obligation.CancellationTreatment == FinanceRules.CancellationPending)
        {
            return;
        }

        obligation.CancellationTreatment = FinanceRules.CancellationPending;
        obligation.CancellationMarkedAt = context.UtcNow;
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
    }

    public async Task<ReceivableResponse?> ReadOrderReceivableAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == orderId,
            cancellationToken);
        if (obligation is null)
        {
            return null;
        }

        var adjustments = await db.ObligationAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.ObligationId == obligation.Id)
            .OrderBy(adjustment => adjustment.AdjustedAt)
            .ThenBy(adjustment => adjustment.Id)
            .Select(adjustment => new ReceivableAdjustmentResponse(adjustment.Id, adjustment.Delta, adjustment.Reason, adjustment.PriceVersionId))
            .ToArrayAsync(cancellationToken);
        return new ReceivableResponse(
            obligation.Id,
            adjustments.Sum(adjustment => adjustment.Delta),
            obligation.Currency,
            obligation.CancellationTreatment,
            adjustments);
    }

    public async Task EstablishSupplierPayableAsync(
        ICommandContext context,
        Caller actor,
        Guid purchaseId,
        decimal supplierTotal,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (purchaseId == Guid.Empty
            || idempotencyKey == Guid.Empty
            || supplierTotal != decimal.Truncate(supplierTotal)
            || supplierTotal < 1
            || supplierTotal > 999_999_999_999m)
        {
            throw new InvalidOperationException("A supplier payable requires the purchase supplier total.");
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(purchaseId), cancellationToken);
        var existing = await db.Obligations.SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.SupplierPayable && candidate.OwnerId == purchaseId,
            cancellationToken);
        if (existing is not null)
        {
            throw new InvalidOperationException("This purchase already has a payable.");
        }

        var obligation = new Obligation
        {
            Id = Guid.CreateVersion7(),
            Kind = FinanceRules.SupplierPayable,
            OwnerId = purchaseId,
            Currency = "AMD",
            CancellationTreatment = FinanceRules.CancellationNone,
            CreatedAt = context.UtcNow,
        };
        db.Obligations.Add(obligation);
        db.ObligationAdjustments.Add(new ObligationAdjustment
        {
            Id = Guid.CreateVersion7(),
            ObligationId = obligation.Id,
            Delta = supplierTotal,
            Reason = FinanceRules.OpeningPayableReason,
            PriceVersionId = null,
            ActorUserId = actor.UserId,
            AdjustedAt = context.UtcNow,
            IdempotencyKey = idempotencyKey,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
    }

    public async Task<SupplierPayableRead?> ReadSupplierPayableAsync(Guid purchaseId, CancellationToken cancellationToken = default)
    {
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.SupplierPayable && candidate.OwnerId == purchaseId,
            cancellationToken);
        if (obligation is null)
        {
            return null;
        }

        var amount = await db.ObligationAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.ObligationId == obligation.Id)
            .SumAsync(adjustment => (decimal?)adjustment.Delta, cancellationToken);
        return new SupplierPayableRead(obligation.Id, amount ?? 0, obligation.Currency);
    }

    public async Task AdjustSupplierPayableAsync(
        ICommandContext context,
        Caller actor,
        Guid purchaseId,
        Guid correctionId,
        decimal delta,
        string reason,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (purchaseId == Guid.Empty
            || correctionId == Guid.Empty
            || idempotencyKey == Guid.Empty
            || delta == 0
            || delta != decimal.Truncate(delta)
            || delta < -999_999_999_999m
            || delta > 999_999_999_999m
            || string.IsNullOrWhiteSpace(reason)
            || reason.Length > 500)
        {
            throw new InvalidOperationException("A supplier payable adjustment requires the supplier-total change.");
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(purchaseId), cancellationToken);
        var obligation = await db.Obligations.SingleOrDefaultAsync(
            candidate => candidate.Kind == FinanceRules.SupplierPayable && candidate.OwnerId == purchaseId,
            cancellationToken);
        if (obligation is null)
        {
            throw new InvalidOperationException("This purchase has no supplier payable.");
        }

        var current = await db.ObligationAdjustments
            .Where(adjustment => adjustment.ObligationId == obligation.Id)
            .SumAsync(adjustment => adjustment.Delta, cancellationToken);
        var next = current + delta;
        if (next < 1 || next > 999_999_999_999m || next != decimal.Truncate(next))
        {
            throw new InvalidOperationException("The supplier payable would leave the whole-AMD supplier total.");
        }

        var applied = await db.SupplierPaymentApplications
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
        if (next < applied)
        {
            throw new InvalidOperationException(SupplierPaymentRules.ExceedsPayableMessage);
        }

        db.ObligationAdjustments.Add(new ObligationAdjustment
        {
            Id = Guid.CreateVersion7(),
            ObligationId = obligation.Id,
            Delta = delta,
            Reason = reason.Trim(),
            PriceVersionId = null,
            CorrectionId = correctionId,
            ActorUserId = actor.UserId,
            AdjustedAt = context.UtcNow,
            IdempotencyKey = idempotencyKey,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> ReadCorrectionDeltasAsync(Guid purchaseId, CancellationToken cancellationToken = default)
    {
        var obligationId = await db.Obligations.AsNoTracking()
            .Where(candidate => candidate.Kind == FinanceRules.SupplierPayable && candidate.OwnerId == purchaseId)
            .Select(candidate => (Guid?)candidate.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (obligationId is null)
        {
            return new Dictionary<Guid, decimal>();
        }

        var rows = await db.ObligationAdjustments.AsNoTracking()
            .Where(adjustment => adjustment.ObligationId == obligationId && adjustment.CorrectionId != null)
            .Select(adjustment => new { CorrectionId = adjustment.CorrectionId!.Value, adjustment.Delta })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.CorrectionId, row => row.Delta);
    }

    public Task<bool> IsCancellationPendingAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        db.Obligations.AsNoTracking().AnyAsync(
            candidate => candidate.Kind == FinanceRules.CustomerReceivable
                && candidate.OwnerId == orderId
                && candidate.CancellationTreatment == FinanceRules.CancellationPending,
            cancellationToken);

    private static ObligationAdjustment Adjustment(
        Guid obligationId,
        decimal delta,
        string reason,
        RecordedAgreedPrice price,
        Guid actorUserId,
        Guid idempotencyKey,
        DateTimeOffset at) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            ObligationId = obligationId,
            Delta = delta,
            Reason = reason,
            PriceVersionId = price.VersionId,
            ActorUserId = actorUserId,
            AdjustedAt = at,
            IdempotencyKey = idempotencyKey,
        };
}
