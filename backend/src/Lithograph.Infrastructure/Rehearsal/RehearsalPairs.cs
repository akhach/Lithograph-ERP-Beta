namespace Lithograph.Infrastructure.Rehearsal;

/// <summary>
/// The only database and file pairs the Rehearsal environment accepts.
/// Source and restore are not interchangeable, and neither is a development or test target.
/// </summary>
public static class RehearsalPairs
{
    public const string EnvironmentName = "Rehearsal";

    public const string SecretsId = "lithograph-beta-rehearsal";

    public const string PairKey = "Rehearsal:Pair";

    public const int Port = 5443;

    public static readonly RehearsalPair Source = new(
        "Source",
        "lithograph_beta_rehearsal",
        @"D:\LithographBetaFiles\rehearsal",
        "lithograph_beta_rehearsal_owner",
        "ConnectionStrings:RehearsalSource",
        "RehearsalSource");

    public static readonly RehearsalPair Restore = new(
        "Restore",
        "lithograph_beta_rehearsal_restore",
        @"D:\LithographBetaFiles\rehearsal-restore",
        "lithograph_beta_rehearsal_restore_owner",
        "ConnectionStrings:RehearsalRestore",
        "RehearsalRestore");

    public static readonly IReadOnlyList<RehearsalPair> All = [Source, Restore];

    public static readonly string[] LoopbackUrls =
    [
        $"https://127.0.0.1:{Port}",
        $"https://[::1]:{Port}",
    ];

    public static bool IsNamedEnvironment(string? environmentName) =>
        string.Equals(environmentName, EnvironmentName, StringComparison.Ordinal);

    public static RehearsalPair? ByName(string? name) =>
        All.FirstOrDefault(pair => string.Equals(pair.Name, name, StringComparison.Ordinal));

    public static RehearsalPair? ByDatabase(string? database) =>
        All.FirstOrDefault(pair => string.Equals(pair.Database, database, StringComparison.Ordinal));

    public static bool NamesRehearsalDatabase(string? database) =>
        All.Any(pair => string.Equals(pair.Database, database, StringComparison.OrdinalIgnoreCase));

    public static bool IsAllowedUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        return LoopbackUrls.Any(allowed => string.Equals(allowed, url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record RehearsalPair(
    string Name,
    string Database,
    string Directory,
    string Username,
    string ConnectionKey,
    string MigrationTarget);
