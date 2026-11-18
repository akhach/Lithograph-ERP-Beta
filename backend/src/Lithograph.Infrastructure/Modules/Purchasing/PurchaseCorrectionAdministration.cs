using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Application.Coordination;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Purchasing;

public sealed class PurchaseCorrectionAdministration(LithographDbContext db, ICorrectPurchaseFault faults) : IPurchaseCorrections
{
    public async Task<RecordedPurchaseCorrection> CorrectAsync(
        ICommandContext context,
        Caller actor,
        PurchaseCorrectionDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!await IsDirectorAsync(db, actor.UserId, cancellationToken) || idempotencyKey == Guid.Empty)
        {
            throw Forbidden();
        }

        RequireDraft(draft);
        var purchase = await db.Purchases.AsNoTracking().SingleOrDefaultAsync(row => row.Id == draft.PurchaseId, cancellationToken);
        if (purchase is null)
        {
            throw new RequestException(ErrorCodes.NotFound, "That record was not found.", 404);
        }

        await context.AcquireAsync(PurchasingAdvisoryLocks.Purchase(draft.PurchaseId), cancellationToken);
        await context.AcquireAsync(PurchasingAdvisoryLocks.CostAllocation(draft.PurchaseId), cancellationToken);

        if (!await IsDirectorAsync(db, actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }

        var current = await PurchaseFigures.CurrentAsync(db, draft.PurchaseId, cancellationToken);
        if (current.Sequence != draft.ExpectedSequence)
        {
            throw new RequestException(ErrorCodes.ConcurrencyConflict, "The purchase changed. Reload it and try again.", 409);
        }

        if (current.SupplierTotal == draft.SupplierTotal
            && current.TaxState == draft.TaxState
            && current.RecoverableAmount == draft.RecoverableAmount)
        {
            throw RequestException.Validation("supplierTotal", "The supplier total and recoverable tax are unchanged.");
        }

        var allocations = await AllocationSet.LoadAsync(db, [draft.PurchaseId], cancellationToken);
        var allocated = allocations.Where(row => !row.Removed).Sum(row => row.Amount);
        if (draft.ActualCost < allocated)
        {
            throw RequestException.Validation("supplierTotal", PurchaseRules.BelowAllocatedMessage);
        }

        var delta = draft.SupplierTotal - current.SupplierTotal;
        if (delta != 0)
        {
            await context.AcquireAsync(FinanceAdvisoryLocks.Payable(draft.PurchaseId), cancellationToken);
            var obligationId = await db.Obligations.AsNoTracking()
                .Where(row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == draft.PurchaseId)
                .Select(row => (Guid?)row.Id)
                .SingleOrDefaultAsync(cancellationToken);
            if (obligationId is null)
            {
                throw new InvalidOperationException("This purchase has no supplier payable.");
            }

            var applied = await db.SupplierPaymentApplications.AsNoTracking()
                .Where(row => row.ObligationId == obligationId)
                .SumAsync(row => (decimal?)row.Amount, cancellationToken) ?? 0m;
            if (draft.SupplierTotal < applied)
            {
                throw RequestException.Validation("supplierTotal", SupplierPaymentRules.BelowAppliedMessage);
            }
        }

        await faults.BeforeCorrectionWriteAsync(cancellationToken);

        var correction = new PurchaseCorrection
        {
            Id = Guid.CreateVersion7(),
            PurchaseId = draft.PurchaseId,
            Sequence = current.Sequence + 1,
            SupplierTotal = draft.SupplierTotal,
            TaxState = draft.TaxState,
            RecoverableAmount = draft.RecoverableAmount,
            ActualCost = draft.ActualCost,
            Reason = draft.Reason,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = context.UtcNow,
        };
        db.PurchaseCorrections.Add(correction);
        await context.FlushAsync(ModuleNames.Purchasing, cancellationToken);
        return new RecordedPurchaseCorrection(correction.Id, delta, draft.Reason);
    }

    public async Task<Guid?> FindPurchaseIdAsync(Guid correctionId, CancellationToken cancellationToken = default)
    {
        var purchaseId = await db.PurchaseCorrections.AsNoTracking()
            .Where(correction => correction.Id == correctionId)
            .Select(correction => (Guid?)correction.PurchaseId)
            .SingleOrDefaultAsync(cancellationToken);
        return purchaseId;
    }

    private static async Task<bool> IsDirectorAsync(LithographDbContext db, Guid userId, CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking().AnyAsync(
            assignment => assignment.UserId == userId
                && assignment.User.IsActive
                && assignment.Role.IsSystem
                && assignment.Role.NormalizedName == DirectorRole.NormalizedName,
            cancellationToken);

    private static void RequireDraft(PurchaseCorrectionDraft draft)
    {
        decimal? recoverable = draft.TaxState == PurchaseRules.Confirmed ? draft.RecoverableAmount : null;
        var actualCost = recoverable is decimal confirmed ? draft.SupplierTotal - confirmed : draft.SupplierTotal;
        if (draft.TaxState is not (PurchaseRules.Unconfirmed or PurchaseRules.Confirmed)
            || draft.RecoverableAmount != recoverable
            || draft.ActualCost != actualCost
            || draft.SupplierTotal != decimal.Truncate(draft.SupplierTotal)
            || draft.SupplierTotal < 1
            || draft.SupplierTotal > PurchaseRules.MaximumWhole
            || string.IsNullOrWhiteSpace(draft.Reason)
            || draft.ExpectedSequence < 0)
        {
            throw new InvalidOperationException("The correction figures were not computed by the server.");
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "Correcting a purchase requires the Director role.", 403);
}
