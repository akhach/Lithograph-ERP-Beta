using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Validates the connection setting at startup. Messages never echo the connection string,
/// because it may contain a password.
/// </summary>
public sealed class DatabaseOptionsValidator(IHostEnvironment environment) : IValidateOptions<DatabaseOptions>
{
    public const string DevelopmentDatabase = "lithograph_beta_dev";
    public const string TestDatabase = "lithograph_beta_test";
    public const string TestingEnvironment = "Testing";

    private const string Key = DatabaseOptions.ConnectionStringKey;

    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        var failures = GetFailures(environment.EnvironmentName, options.ConnectionString);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    public static IReadOnlyList<string> GetFailures(string environmentName, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return [$"'{Key}' is not configured. Set it with dotnet user-secrets or an environment variable; it must not be stored in tracked files."];
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            return [$"'{Key}' is not a valid PostgreSQL connection string."];
        }

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(builder.Host))
        {
            failures.Add($"'{Key}' must specify a host.");
        }

        if (string.IsNullOrWhiteSpace(builder.Database))
        {
            failures.Add($"'{Key}' must specify a database.");
            return failures;
        }

        var required = RequiredDatabaseFor(environmentName);
        if (required is not null)
        {
            if (!string.Equals(builder.Database, required, StringComparison.Ordinal))
            {
                failures.Add($"In the {environmentName} environment '{Key}' must target the database '{required}'.");
            }
        }
        else if (RehearsalPairs.IsNamedEnvironment(environmentName))
        {
            failures.AddRange(RehearsalDatabaseFailures(builder));
        }
        else if (builder.Database is DevelopmentDatabase or TestDatabase)
        {
            failures.Add($"The beta development and test databases may only be used in the Development and {TestingEnvironment} environments.");
        }
        else if (RehearsalPairs.NamesRehearsalDatabase(builder.Database))
        {
            failures.Add($"The rehearsal databases may only be used in the {RehearsalPairs.EnvironmentName} environment.");
        }

        return failures;
    }

    private static IReadOnlyList<string> RehearsalDatabaseFailures(NpgsqlConnectionStringBuilder builder)
    {
        var pair = RehearsalPairs.ByDatabase(builder.Database);
        if (pair is null)
        {
            return [$"In the {RehearsalPairs.EnvironmentName} environment '{Key}' must target the database '{RehearsalPairs.Source.Database}' or '{RehearsalPairs.Restore.Database}'."];
        }

        var failures = new List<string>();
        if (!IsLoopbackHost(builder.Host))
        {
            failures.Add($"In the {RehearsalPairs.EnvironmentName} environment '{Key}' must use a loopback host.");
        }

        if (!string.Equals(builder.Username, pair.Username, StringComparison.Ordinal))
        {
            failures.Add($"In the {RehearsalPairs.EnvironmentName} environment '{Key}' must use the dedicated login '{pair.Username}'.");
        }

        if (string.IsNullOrEmpty(builder.Password))
        {
            failures.Add($"In the {RehearsalPairs.EnvironmentName} environment '{Key}' must include a password. The password is not reported.");
        }

        return failures;
    }

    private static bool IsLoopbackHost(string? host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "::1", StringComparison.Ordinal)
        || string.Equals(host, "[::1]", StringComparison.Ordinal);

    public static string? RequiredDatabaseFor(string environmentName)
    {
        if (string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
        {
            return DevelopmentDatabase;
        }

        return string.Equals(environmentName, TestingEnvironment, StringComparison.OrdinalIgnoreCase) ? TestDatabase : null;
    }
}
