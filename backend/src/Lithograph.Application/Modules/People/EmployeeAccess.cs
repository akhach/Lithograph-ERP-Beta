using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Modules.People;

/// <summary>Which administration permissions a create or edit actually uses. Unchanged fields do not require them.</summary>
public static class EmployeeAccess
{
    public static IReadOnlyList<string> Required(EmployeeState? current, EmployeeState next)
    {
        if (current is null)
        {
            var creating = new List<string> { PermissionCatalog.CreateEmployees.Code };
            if (next.UserId is not null)
            {
                creating.Add(PermissionCatalog.LinkLogin.Code);
            }

            return creating;
        }

        var required = new List<string>();
        if (!string.Equals(current.FullName, next.FullName, StringComparison.Ordinal)
            || !string.Equals(current.Initials, next.Initials, StringComparison.Ordinal)
            || !string.Equals(current.AvatarColor, next.AvatarColor, StringComparison.Ordinal))
        {
            required.Add(PermissionCatalog.EditEmployees.Code);
        }

        if (current.IsActive != next.IsActive)
        {
            required.Add(PermissionCatalog.DeactivateEmployees.Code);
        }

        if (current.UserId != next.UserId)
        {
            required.Add(PermissionCatalog.LinkLogin.Code);
        }

        return required;
    }
}

public sealed record EmployeeState(string FullName, string Initials, string AvatarColor, bool IsActive, Guid? UserId);
