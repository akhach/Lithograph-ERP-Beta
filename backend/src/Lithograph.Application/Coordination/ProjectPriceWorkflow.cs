using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;

namespace Lithograph.Application.Coordination;

/// <summary>
/// Approves a manual project total and, in the same transaction, creates or adjusts its one receivable (A-PRC-19).
/// Cancelling a project marks cancellation treatment pending without changing the amount (A-PRC-14).
/// </summary>
public sealed class ProjectPriceWorkflow(
    ICommandRunner runner,
    IWorkAdministration work,
    IFinanceAdministration finance,
    IDirectorMembership directors,
    ProjectView views,
    IAgreedPriceFault faults)
{
    public async Task<ProjectResponse> AgreeAsync(
        Caller caller,
        Guid projectId,
        int expectedSequence,
        int expectedProjectVersion,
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
        var command = AgreedPriceValidation.NormalizeProject(expectedSequence, expectedProjectVersion, amount, currency, taxTreatment, reason);
        var scope = AgreedPriceValidation.ProjectScope(caller.UserId, projectId, idempotencyKey, command, confirmation);
        return await runner.RunIdempotentAsync(
            scope,
            async (context, token) =>
            {
                var recorded = await work.RecordProjectAgreedPriceAsync(context, caller, projectId, command, idempotencyKey, token);
                faults.AfterPriceVersion();
                await finance.EstablishOrAdjustReceivableAsync(
                    context,
                    caller,
                    recorded,
                    idempotencyKey,
                    new CreditReleaseBinding(
                        CreditConfirmation.Project,
                        command.ExpectedOrderVersion,
                        command.TaxTreatment,
                        command.RawReason,
                        null,
                        null,
                        confirmation),
                    token);
                faults.AfterReceivableWrite();
                return new IdempotencyOutcome(WorkResources.AgreedPriceVersion, recorded.VersionId);
            },
            async (versionId, token) =>
            {
                faults.AfterCommittedRead();
                await RequireDirectorAsync(caller, token);
                var located = await work.ReadPriceVersionAsync(versionId, token);
                if (located.ProjectId is not Guid ownerId)
                {
                    throw NotMatched();
                }

                return await views.ReadAsync(caller, ownerId, token);
            },
            cancellationToken);
    }

    public async Task<AgreedPriceCommit> ResolveAsync(Caller caller, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(caller.UserId, WorkCommands.AgreeProjectPrice, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != WorkResources.AgreedPriceVersion)
        {
            throw NotMatched();
        }

        var located = await work.ReadPriceVersionAsync(resource.ResourceId, cancellationToken);
        if (located.ProjectId is not Guid projectId)
        {
            throw NotMatched();
        }

        return new AgreedPriceCommit(resource.ResourceId, null, projectId, located.Sequence);
    }

    public async Task<CreditReleasePreview> PreviewAsync(
        Caller caller,
        Guid projectId,
        int expectedSequence,
        int expectedProjectVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await RequireDirectorAsync(caller, cancellationToken);
        var command = AgreedPriceValidation.NormalizeProject(expectedSequence, expectedProjectVersion, amount, currency, taxTreatment, reason);
        return await runner.ReadSnapshotAsync(
            token => finance.ReadCreditPreviewAsync(
                caller,
                projectId,
                true,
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

    public async Task<ProjectResponse> CancelAsync(Caller caller, Guid projectId, ReasonWrite request, CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.CancelWork.Code))
        {
            throw Forbidden();
        }

        await runner.RunAsync(async (context, token) =>
        {
            await work.ApplyProjectCancellationAsync(context, caller, projectId, request, token);
            await finance.MarkCancellationPendingAsync(context, projectId, token);
        }, cancellationToken);
        return await views.ReadAsync(caller, projectId, cancellationToken);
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
}
