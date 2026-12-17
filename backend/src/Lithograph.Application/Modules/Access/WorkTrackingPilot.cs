using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Modules.Access;

/// <summary>A-DEP-64. Installation ceiling, never a grant or a change to stored roles.</summary>
public sealed class WorkTrackingPilot(bool enabled)
{
    public bool Enabled { get; } = enabled;

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        PermissionCatalog.AdministerUsers.Code, PermissionCatalog.AdministerRoles.Code,
        PermissionCatalog.ViewEmployees.Code, PermissionCatalog.CreateEmployees.Code,
        PermissionCatalog.EditEmployees.Code, PermissionCatalog.DeactivateEmployees.Code, PermissionCatalog.LinkLogin.Code,
        PermissionCatalog.ViewPartnersCode, PermissionCatalog.CreatePartnersCode,
        PermissionCatalog.ViewWorkCode, PermissionCatalog.CreateWorkCode, PermissionCatalog.EditWorkCode,
        PermissionCatalog.FinishWorkCode, PermissionCatalog.ManageOrderTypesCode, PermissionCatalog.UploadFilesCode,
    };

    public bool Allows(string code) => !Enabled || Allowed.Contains(code);

    public void RejectIf(bool excluded)
    {
        if (Enabled && excluded)
        {
            throw new RequestException(ErrorCodes.Forbidden, "This action is unavailable during the work-tracking pilot.", 403);
        }
    }
}
