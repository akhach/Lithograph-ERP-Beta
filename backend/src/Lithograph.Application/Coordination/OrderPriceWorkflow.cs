using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Coordination;

/// <summary>A test seam. Production does nothing. A throw leaves the price transaction uncommitted.</summary>
public interface IAgreedPriceFault
{
    void AfterPriceVersion();

    Task AfterReceivableAdjustmentAsync(CancellationToken cancellationToken);

    void AfterReceivableWrite();

    /// <summary>
    /// Runs when a committed price is read back, including the read after the transaction commits.
    /// A throw here drops that response and leaves the stored approval in place.
    /// </summary>
    void AfterCommittedRead();

    Task AfterOrderLockedAsync(CancellationToken cancellationToken);
}

public sealed class NoAgreedPriceFault : IAgreedPriceFault
{
    public void AfterPriceVersion()
    {
    }

    public Task AfterReceivableAdjustmentAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void AfterReceivableWrite()
    {
    }

    public void AfterCommittedRead()
    {
    }

    public Task AfterOrderLockedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// Approves a manual order price and, in the same transaction, creates or adjusts the receivable.
/// Cancelling an order marks cancellation treatment pending without changing the amount.
/// </summary>
public sealed class OrderPriceWorkflow(
    ICommandRunner runner,
    IWorkAdministration work,
    IFinanceAdministration finance,
    IOrderCalculation calculations,
    IDirectorMembership directors,
    OrderView views,
    IAgreedPriceFault faults)
{
    public async Task<OrderResponse> AgreeAsync(
        Caller caller,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        Guid idempotencyKey,
        string? creditConfirmation = null,
        CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var confirmation = CreditConfirmation.Clean(creditConfirmation);
        var command = AgreedPriceValidation.Normalize(expectedSequence, expectedOrderVersion, amount, currency, taxTreatment, reason);
        var scope = AgreedPriceValidation.Scope(caller.UserId, orderId, idempotencyKey, command, confirmation);
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                var recorded = await work.RecordAgreedPriceAsync(context, caller, orderId, command, idempotencyKey, token);
                faults.AfterPriceVersion();
                await finance.EstablishOrAdjustReceivableAsync(
                    context,
                    caller,
                    recorded,
                    idempotencyKey,
                    Binding(CreditConfirmation.Order, command, null, null, confirmation),
                    token);
                faults.AfterReceivableWrite();
                return new IdempotencyOutcome(WorkResources.AgreedPriceVersion, recorded.VersionId);
            },
            async (versionId, token) =>
            {
                faults.AfterCommittedRead();
                await RequireDirectorAsync(caller, token);
                var located = await work.ReadPriceVersionAsync(versionId, token);
                if (located.OrderId is not Guid orderId)
                {
                    throw NotMatched();
                }

                return await views.ReadAsync(caller, orderId, token);
            },
            cancellationToken);
    }

    public async Task<OrderResponse> AcceptCalculationAsync(
        Caller caller,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        Guid calculationResultId,
        string? outputFieldId,
        string? taxTreatment,
        string? reason,
        Guid idempotencyKey,
        string? creditConfirmation = null,
        CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var confirmation = CreditConfirmation.Clean(creditConfirmation);
        var command = AgreedPriceValidation.NormalizeCalculation(
            expectedSequence,
            expectedOrderVersion,
            calculationResultId,
            outputFieldId,
            taxTreatment,
            reason);
        var scope = AgreedPriceValidation.CalculationScope(
            caller.UserId,
            orderId,
            idempotencyKey,
            calculationResultId,
            outputFieldId!,
            command,
            confirmation);
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                var recorded = await work.RecordCalculatedAgreedPriceAsync(
                    context,
                    caller,
                    orderId,
                    command,
                    idempotencyKey,
                    async priceToken =>
                    {
                        var price = await calculations.ReadReleasedSellingPriceAsync(
                            caller,
                            orderId,
                            calculationResultId,
                            outputFieldId!,
                            priceToken);
                        return new CalculatedPriceAmount(price.ResultId, price.FieldId, price.Amount);
                    },
                    token);
                faults.AfterPriceVersion();
                await finance.EstablishOrAdjustReceivableAsync(
                    context,
                    caller,
                    recorded,
                    idempotencyKey,
                    Binding(CreditConfirmation.Order, command, calculationResultId, outputFieldId, confirmation),
                    token);
                faults.AfterReceivableWrite();
                return new IdempotencyOutcome(WorkResources.AgreedPriceVersion, recorded.VersionId);
            },
            async (versionId, token) =>
            {
                faults.AfterCommittedRead();
                await RequireDirectorAsync(caller, token);
                var located = await work.ReadPriceVersionAsync(versionId, token);
                if (located.OrderId != orderId)
                {
                    throw NotMatched();
                }

                return await views.ReadAsync(caller, orderId, token);
            },
            cancellationToken);
    }

    public async Task<AgreedPriceCommit> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, WorkCommands.AgreeOrderPrice, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != WorkResources.AgreedPriceVersion)
        {
            throw NotMatched();
        }

        var located = await work.ReadPriceVersionAsync(resource.ResourceId, cancellationToken);
        if (located.OrderId is not Guid orderId)
        {
            throw NotMatched();
        }

        return new AgreedPriceCommit(resource.ResourceId, orderId, null, located.Sequence);
    }

    public async Task<CreditReleasePreview> PreviewAsync(
        Caller caller,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var command = AgreedPriceValidation.Normalize(expectedSequence, expectedOrderVersion, amount, currency, taxTreatment, reason);
        return await runner.ReadSnapshotAsync(
            token => finance.ReadCreditPreviewAsync(
                caller,
                orderId,
                false,
                command.ExpectedSequence,
                command.ExpectedOrderVersion,
                command.Amount,
                command.TaxTreatment,
                command.RawReason,
                null,
                null,
                token),
            cancellationToken);
    }

    public async Task<CreditReleasePreview> PreviewCalculationAsync(
        Caller caller,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        Guid calculationResultId,
        string? outputFieldId,
        string? taxTreatment,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var command = AgreedPriceValidation.NormalizeCalculation(
            expectedSequence,
            expectedOrderVersion,
            calculationResultId,
            outputFieldId,
            taxTreatment,
            reason);
        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var price = await calculations.ReadReleasedSellingPriceAsync(
                    caller,
                    orderId,
                    calculationResultId,
                    outputFieldId!,
                    token);
                return await finance.ReadCreditPreviewAsync(
                    caller,
                    orderId,
                    false,
                    command.ExpectedSequence,
                    command.ExpectedOrderVersion,
                    price.Amount,
                    command.TaxTreatment,
                    command.RawReason,
                    price.ResultId,
                    price.FieldId,
                    token);
            },
            cancellationToken);
    }

    public async Task<OrderResponse> CancelAsync(Caller caller, Guid orderId, ReasonWrite request, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.CancelWork.Code))
        {
            throw Forbidden();
        }

        await runner.RunAsync(async (context, token) =>
        {
            var kind = await work.ApplyOrderCancellationAsync(context, caller, orderId, request, token);
            if (kind == WorkKinds.Standalone)
            {
                await finance.MarkCancellationPendingAsync(context, orderId, token);
            }
        }, cancellationToken);
        return await views.ReadAsync(caller, orderId, cancellationToken);
    }

    private async Task RequireDirectorAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (!await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, "This approval could not be matched.", 404);

    private static CreditReleaseBinding Binding(
        string ownerKind,
        AgreedPriceCommand command,
        Guid? calculationResultId,
        string? outputFieldId,
        string? confirmation) =>
        new(
            ownerKind,
            command.ExpectedOrderVersion,
            command.TaxTreatment,
            command.RawReason,
            calculationResultId,
            outputFieldId,
            confirmation);
}
