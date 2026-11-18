using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Coordination;

/// <summary>A test seam. Production does nothing. A throw leaves the correction transaction uncommitted.</summary>
public interface ICorrectPurchaseFault
{
    void AfterCorrectionFlush();

    void AfterPayableFlush();

    Task AfterCorrectionHeldAsync(CancellationToken cancellationToken);

    Task BeforeCorrectionWriteAsync(CancellationToken cancellationToken);
}

public sealed class NoCorrectPurchaseFault : ICorrectPurchaseFault
{
    public void AfterCorrectionFlush()
    {
    }

    public void AfterPayableFlush()
    {
    }

    public Task AfterCorrectionHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task BeforeCorrectionWriteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Appends one purchase correction and, when the supplier total changes, one linked payable adjustment (A-PUR-25…29).
/// </summary>
public sealed class CorrectPurchaseWorkflow(
    ICommandRunner runner,
    IPurchaseCorrections corrections,
    IFinanceAdministration finance,
    IDirectorMembership directors,
    RecordPurchaseWorkflow records,
    ICorrectPurchaseFault faults)
{
    public async Task<PurchaseDetailResponse> CorrectAsync(
        Caller caller,
        PurchaseCorrectionDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireDirectorAsync(caller, cancellationToken);
        return await runner.RunIdempotentAsync(
            PurchaseValidation.CorrectionScope(caller.UserId, idempotencyKey, draft),
            async (context, token) =>
            {
                await RequireDirectorAsync(caller, token);
                var recorded = await corrections.CorrectAsync(context, caller, draft, idempotencyKey, token);
                faults.AfterCorrectionFlush();
                await faults.AfterCorrectionHeldAsync(token);
                if (recorded.PayableDelta != 0)
                {
                    await finance.AdjustSupplierPayableAsync(
                        context,
                        caller,
                        draft.PurchaseId,
                        recorded.CorrectionId,
                        recorded.PayableDelta,
                        recorded.Reason,
                        idempotencyKey,
                        token);
                    faults.AfterPayableFlush();
                }

                return new IdempotencyOutcome(PurchaseRules.CorrectionResource, recorded.CorrectionId);
            },
            async (correctionId, token) => await ReadCorrectionAsync(caller, correctionId, token),
            cancellationToken);
    }

    public async Task<PurchaseDetailResponse> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, PurchaseRules.CorrectCommand, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != PurchaseRules.CorrectionResource)
        {
            throw NotMatched();
        }

        return await ReadCorrectionAsync(caller, resource.ResourceId, cancellationToken);
    }

    private async Task<PurchaseDetailResponse> ReadCorrectionAsync(Caller caller, Guid correctionId, CancellationToken cancellationToken)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var purchaseId = await corrections.FindPurchaseIdAsync(correctionId, cancellationToken) ?? throw NotMatched();
        try
        {
            return await records.ComposeForCallerAsync(caller, purchaseId, cancellationToken);
        }
        catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
        {
            throw NotMatched();
        }
    }

    private async Task RequireDirectorAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken))
        {
            throw new RequestException(ErrorCodes.Forbidden, "Correcting a purchase requires the Director role.", 403);
        }
    }

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This correction could not be matched.", 404);
}
