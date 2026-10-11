namespace Lithograph.Domain.Modules.Access;

/// <summary>Role names compare as trim plus invariant uppercase. The stored name keeps its spelling.</summary>
public static class RoleNames
{
    public const int MaxLength = 100;

    public const int DescriptionMaxLength = 500;

    public static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
