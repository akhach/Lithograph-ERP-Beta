using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Coordination;

/// <summary>A test seam. Production does nothing. A throw leaves the supplier-price transaction uncommitted.</summary>
public interface ISavePurchasePriceFault
{
    void AfterPriceFlush();

    Task AfterPriceHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoSavePurchasePriceFault : ISavePurchasePriceFault
{
    public void AfterPriceFlush()
    {
    }

    public Task AfterPriceHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Records one purchase-sourced supplier-price version. It does not change the purchase, a quotation, or a calculation.
/// </summary>
public sealed class SavePurchasePriceWorkflow(ICommandRunner runner, IPurchasePrices prices, ISavePurchasePriceFault faults)
{
    public async Task<PurchasePriceDetailResponse> SaveAsync(
        Caller caller,
        PurchasePriceInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        PurchasePriceValidation.RequireSave(caller);
        var draft = PurchasePriceValidation.Normalize(input);
        return await runner.RunIdempotentAsync(
            PurchasePriceValidation.Scope(caller.UserId, idempotencyKey, draft),
            async (context, token) =>
            {
                PurchasePriceValidation.RequireSave(caller);
                var priceId = await prices.SaveAsync(context, caller, draft, idempotencyKey, token);
                faults.AfterPriceFlush();
                await faults.AfterPriceHeldAsync(token);
                return new IdempotencyOutcome(PurchasePriceRules.Resource, priceId);
            },
            async (priceId, token) => await ReadSavedAsync(caller, priceId, token),
            cancellationToken);
    }

    public async Task<PurchasePriceDetailResponse> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireSave(caller);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, PurchasePriceRules.SaveCommand, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != PurchasePriceRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadSavedAsync(caller, resource.ResourceId, cancellationToken);
    }

    public Task<PurchasePriceDetailResponse?> FindByLineAsync(Caller caller, Guid purchaseLineId, CancellationToken cancellationToken = default)
    {
        PurchasePriceValidation.RequireSave(caller);
        return prices.FindByLineAsync(caller, purchaseLineId, cancellationToken);
    }

    private async Task<PurchasePriceDetailResponse> ReadSavedAsync(Caller caller, Guid priceId, CancellationToken cancellationToken)
    {
        PurchasePriceValidation.RequireSave(caller);
        try
        {
            return await prices.ReadAsync(caller, priceId, cancellationToken);
        }
        catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
        {
            throw NotMatched();
        }
    }

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This supplier price could not be matched.", 404);
}
