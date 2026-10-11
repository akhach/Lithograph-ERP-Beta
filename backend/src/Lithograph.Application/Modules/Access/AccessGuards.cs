namespace Lithograph.Application.Modules.Access;

/// <summary>The last active user who holds the Director role must remain.</summary>
public static class DirectorProtection
{
    public static bool KeepsAUsableDirector(int otherUsableDirectors, bool editedWillBeActive, bool editedWillHaveDirectorRole) =>
        otherUsableDirectors > 0 || (editedWillBeActive && editedWillHaveDirectorRole);
}

/// <summary>An administrator cannot grant a permission they do not already hold.</summary>
public static class AssignmentGuard
{
    public static IReadOnlyList<string> NotHeld(IReadOnlySet<string> actorPermissions, IEnumerable<string> permissionCodes) =>
        permissionCodes
            .Where(code => !actorPermissions.Contains(code))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();
}
