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
        else if (builder.Database is DevelopmentDatabase or TestDatabase)
        {
            failures.Add($"The beta development and test databases may only be used in the Development and {TestingEnvironment} environments.");
        }

        return failures;
    }

    public static string? RequiredDatabaseFor(string environmentName)
    {
        if (string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
        {
            return DevelopmentDatabase;
        }

        return string.Equals(environmentName, TestingEnvironment, StringComparison.OrdinalIgnoreCase) ? TestDatabase : null;
    }
}
