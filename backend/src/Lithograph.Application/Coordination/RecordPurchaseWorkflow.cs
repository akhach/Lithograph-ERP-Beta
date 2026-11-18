using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Purchasing;

namespace Lithograph.Application.Coordination;

/// <summary>A test seam. Production does nothing. A throw leaves the purchase transaction uncommitted.</summary>
public interface IRecordPurchaseFault
{
    void AfterPurchaseFlush();

    void AfterPayableFlush();

    Task AfterPurchaseHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoRecordPurchaseFault : IRecordPurchaseFault
{
    public void AfterPurchaseFlush()
    {
    }

    public void AfterPayableFlush()
    {
    }

    public Task AfterPurchaseHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Records one purchase and exactly one supplier payable in one financial command.
/// It does not record a payment or a warehouse movement (A-PUR-24).
/// </summary>
public sealed class RecordPurchaseWorkflow(
    ICommandRunner runner,
    IPurchaseRecords purchases,
    IFinanceAdministration finance,
    ISupplierPayments payments,
    IDirectorMembership directors,
    IRecordPurchaseFault faults)
{
    public async Task<PurchaseDetailResponse> RecordAsync(
        Caller caller,
        PurchaseInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequireRecord(caller);
        var draft = PurchaseValidation.Normalize(input);
        await RequireConfirmationAuthorityAsync(caller, draft.TaxState, cancellationToken);
        var scope = PurchaseValidation.Scope(caller.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                RequireRecord(caller);
                await RequireConfirmationAuthorityAsync(caller, draft.TaxState, token);
                var purchaseId = await purchases.CreateAsync(context, caller, draft, idempotencyKey, token);
                faults.AfterPurchaseFlush();
                await faults.AfterPurchaseHeldAsync(token);
                await finance.EstablishSupplierPayableAsync(context, caller, purchaseId, draft.SupplierTotal, idempotencyKey, token);
                faults.AfterPayableFlush();
                return new IdempotencyOutcome(PurchaseRules.Resource, purchaseId);
            },
            async (purchaseId, token) => await ReadForActorAsync(caller, purchaseId, token),
            cancellationToken);
    }

    public async Task<PurchaseDetailResponse> ReadAsync(Caller caller, Guid purchaseId, CancellationToken cancellationToken = default)
    {
        RequireRead(caller);
        return await ComposeForCallerAsync(caller, purchaseId, cancellationToken);
    }

    public Task<PurchaseDetailResponse> ComposeForCallerAsync(Caller caller, Guid purchaseId, CancellationToken cancellationToken = default) =>
        ComposeAsync(caller, purchaseId, PurchaseValidation.CanViewWork(caller), cancellationToken);

    public async Task<PurchaseDetailResponse> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireRead(caller);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, PurchaseRules.RecordCommand, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != PurchaseRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(caller, resource.ResourceId, cancellationToken);
    }

    private async Task<PurchaseDetailResponse> ReadForActorAsync(Caller caller, Guid purchaseId, CancellationToken cancellationToken)
    {
        RequireRead(caller);
        var detail = await ComposeForCallerAsync(caller, purchaseId, cancellationToken);
        if (detail.TaxState == PurchaseRules.Confirmed)
        {
            await RequireConfirmationAuthorityAsync(caller, detail.TaxState, cancellationToken);
        }

        return detail;
    }

    private Task<PurchaseDetailResponse> ComposeAsync(Caller caller, Guid purchaseId, bool includeWorkLabels, CancellationToken cancellationToken) =>
        runner.ReadSnapshotAsync(
            async token =>
            {
                PurchaseRecord record;
                try
                {
                    record = await purchases.ReadAsync(purchaseId, includeWorkLabels, token);
                }
                catch (RequestException exception) when (exception.Code == ErrorCodes.NotFound)
                {
                    throw NotMatched();
                }

                var payable = await finance.ReadSupplierPayableAsync(purchaseId, token);
                if (payable is null)
                {
                    throw NotMatched();
                }

                var deltas = await finance.ReadCorrectionDeltasAsync(purchaseId, token);
                var settlement = await payments.ReadSettlementAsync(purchaseId, token);
                var showAccount = AccountValidation.CanView(caller);
                var paymentRows = settlement.Payments
                    .Select(payment => new PurchasePaymentResponse(
                        payment.Id,
                        PurchaseValidation.FormatWhole(payment.Amount),
                        payment.BusinessOn.ToString("yyyy-MM-dd"),
                        showAccount ? payment.AccountId : null,
                        showAccount ? payment.AccountName : null))
                    .ToArray();
                var corrections = record.Corrections
                    .Select(correction => correction with
                    {
                        PayableDelta = deltas.TryGetValue(correction.Id, out var delta)
                            ? PurchaseValidation.FormatWhole(delta)
                            : null,
                    })
                    .ToArray();
                return new PurchaseDetailResponse(
                    record.Id,
                    record.SupplierId,
                    record.SupplierName,
                    record.SupplierActive,
                    record.PurchasedOn,
                    record.Currency,
                    record.SupplierTotal,
                    record.TaxState,
                    record.RecoverableAmount,
                    record.ActualCost,
                    record.UnallocatedAmount,
                    record.Lines,
                    record.RecordedAt,
                    new PurchasePayableResponse(payable.ObligationId, PurchaseValidation.FormatWhole(payable.Amount), payable.Currency),
                    record.AllocationSequence,
                    record.AllocatedAmount,
                    record.Allocations,
                    record.CorrectionSequence,
                    record.OriginalSupplierTotal,
                    record.OriginalTaxState,
                    record.OriginalRecoverableAmount,
                    record.OriginalActualCost,
                    corrections,
                    PurchaseValidation.FormatWhole(settlement.Applied),
                    PurchaseValidation.FormatWhole(settlement.Payable - settlement.Applied),
                    paymentRows);
            },
            cancellationToken);

    private async Task RequireConfirmationAuthorityAsync(Caller caller, string taxState, CancellationToken cancellationToken)
    {
        if (taxState != PurchaseRules.Confirmed)
        {
            return;
        }

        if (!await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken))
        {
            throw new RequestException(
                ErrorCodes.Forbidden,
                "Confirming recoverable tax requires the Director role.",
                403);
        }
    }

    private static void RequireRecord(Caller caller)
    {
        if (!PurchaseValidation.CanRecord(caller))
        {
            throw Forbidden();
        }
    }

    private static void RequireRead(Caller caller)
    {
        if (!PurchaseValidation.CanRead(caller))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This purchase could not be matched.", 404);
}
