using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;

namespace Lithograph.Application.Modules.Access;

/// <summary>
/// Omits a value unless the caller holds every sensitivity class it depends on.
/// Classes are independent: a derived value needs the union of its inputs.
/// </summary>
public static class FieldProjection
{
    public static bool CanSee(IReadOnlySet<string> permissions, params string[] sensitivityClasses)
    {
        foreach (var sensitivityClass in sensitivityClasses)
        {
            var code = PermissionCatalog.ViewPermissionFor(sensitivityClass);
            if (code is null || !permissions.Contains(code))
            {
                return false;
            }
        }

        return true;
    }

    public static T? Value<T>(IReadOnlySet<string> permissions, T value, params string[] sensitivityClasses)
        where T : struct =>
        CanSee(permissions, sensitivityClasses) ? value : null;
}

/// <summary>Rejects a filter, sort, or grouping on a field the caller cannot see.</summary>
public static class FieldQueryGuard
{
    public static void RejectHidden(IReadOnlySet<string> permissions, string field, params string[] sensitivityClasses)
    {
        if (!FieldProjection.CanSee(permissions, sensitivityClasses))
        {
            throw new RequestException(
                ErrorCodes.Forbidden,
                "You do not have permission to use that field.",
                403,
                new Dictionary<string, string[]> { [field] = ["You do not have permission to use that field."] });
        }
    }
}
