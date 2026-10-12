using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Coordination;

/// <summary>Builds a project response with Work's price and, separately, Finance's receivable (A-PRC-19).</summary>
public sealed class ProjectView(IWorkAdministration work, IFinanceAdministration finance, IDirectorMembership directors)
{
    public async Task<ProjectResponse> ReadAsync(Caller caller, Guid projectId, CancellationToken cancellationToken = default)
    {
        var project = await work.GetProjectAsync(projectId, cancellationToken);
        var price = await work.ReadProjectPriceAsync(caller, projectId, cancellationToken);
        var canApprove = project.CancelledAt is null && await directors.IsActiveDirectorAsync(caller.UserId, cancellationToken);
        var pending = price is not null && await finance.IsCancellationPendingAsync(projectId, cancellationToken);
        var agreed = price is null ? null : price with { CancellationTreatmentPending = pending };
        ReceivableResponse? receivable = null;
        if (FieldProjection.CanSee(caller.Permissions, PermissionCatalog.ViewCustomerMoney.SensitivityClass!))
        {
            receivable = await finance.ReadOrderReceivableAsync(projectId, cancellationToken);
        }

        return project with
        {
            CanApprovePrice = canApprove,
            AgreedPrice = agreed,
            Receivable = receivable,
        };
    }
}
