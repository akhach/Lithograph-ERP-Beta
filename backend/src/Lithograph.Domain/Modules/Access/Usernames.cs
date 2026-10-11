namespace Lithograph.Domain.Modules.Access;

/// <summary>Username comparison is trim plus invariant uppercase. The stored username keeps its original spelling.</summary>
public static class Usernames
{
    public const int MaxLength = 100;

    public const string Director = "director";

    public static string Normalize(string value) => value.Trim().ToUpperInvariant();
}
