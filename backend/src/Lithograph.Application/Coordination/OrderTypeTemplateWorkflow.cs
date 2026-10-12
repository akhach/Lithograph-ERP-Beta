using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Coordination;

/// <summary>
/// Stores a calculator template on an order type. Work owns the column. Calculation confirms the template exists.
/// The write does not change saved orders or prices (A-DET-08, Q-12).
/// </summary>
public sealed class OrderTypeTemplateWorkflow(ICommandRunner runner, IWorkAdministration work, ICalculationAdministration calculation)
{
    public Task<OrderTypeResponse> AssignAsync(
        Caller caller,
        Guid orderTypeId,
        int expectedVersion,
        Guid? templateId,
        CancellationToken cancellationToken = default)
    {
        if (!caller.Permissions.Contains(PermissionCatalog.DesignTemplatesCode))
        {
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
        }

        return runner.RunAsync(async (context, token) =>
        {
            if (templateId is Guid id && !await calculation.TemplateExistsAsync(id, token))
            {
                throw RequestException.Validation("templateId", "Choose a calculator template.");
            }

            return await work.AssignCalculatorTemplateAsync(context, caller, orderTypeId, expectedVersion, templateId, token);
        }, cancellationToken);
    }
}
