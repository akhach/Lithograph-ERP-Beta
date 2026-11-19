using Lithograph.Infrastructure.Rehearsal;
using Npgsql;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>
/// Must approve the target before any test touches a real database, and before any future destructive reset.
/// All conditions are required; a database-name suffix alone is never sufficient (P-18).
/// </summary>
public static class TestDatabaseGuard
{
    public const string TestingEnvironment = "Testing";
    public const string AllowedDatabase = "lithograph_beta_test";
    public const string DevelopmentDatabase = "lithograph_beta_dev";

    public static string Approve(string environmentName, string? testConnectionString, string? applicationConnectionString)
    {
        if (!string.Equals(environmentName, TestingEnvironment, StringComparison.Ordinal))
        {
            throw new UnsafeTestDatabaseException($"The host environment must be exactly '{TestingEnvironment}'.");
        }

        if (string.IsNullOrWhiteSpace(testConnectionString))
        {
            throw new TestDatabaseNotConfiguredException();
        }

        var test = Parse(testConnectionString, TestSettings.TestConnectionKey);

        if (string.Equals(test.Database, DevelopmentDatabase, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnsafeTestDatabaseException("The test connection targets the development database.");
        }

        if (RehearsalPairs.NamesRehearsalDatabase(test.Database))
        {
            throw new UnsafeTestDatabaseException("The test reset cannot target a rehearsal database.");
        }

        if (!string.Equals(test.Database, AllowedDatabase, StringComparison.Ordinal))
        {
            throw new UnsafeTestDatabaseException($"The test connection must target exactly '{AllowedDatabase}'.");
        }

        if (!string.IsNullOrWhiteSpace(applicationConnectionString))
        {
            if (string.Equals(testConnectionString, applicationConnectionString, StringComparison.Ordinal))
            {
                throw new UnsafeTestDatabaseException("The test connection is the same setting as the application connection.");
            }

            var application = Parse(applicationConnectionString, TestSettings.ApplicationConnectionKey);
            if (SameTarget(test, application))
            {
                throw new UnsafeTestDatabaseException("The test connection targets the same database as the application connection.");
            }
        }

        return testConnectionString;
    }

    private static NpgsqlConnectionStringBuilder Parse(string connectionString, string key)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException)
        {
            throw new UnsafeTestDatabaseException($"'{key}' is not a valid PostgreSQL connection string.");
        }
    }

    private static bool SameTarget(NpgsqlConnectionStringBuilder left, NpgsqlConnectionStringBuilder right) =>
        string.Equals(left.Host, right.Host, StringComparison.OrdinalIgnoreCase)
        && left.Port == right.Port
        && string.Equals(left.Database, right.Database, StringComparison.OrdinalIgnoreCase);
}

public sealed class UnsafeTestDatabaseException(string reason)
    : InvalidOperationException($"Refusing to use the test database: {reason}");

public sealed class TestDatabaseNotConfiguredException()
    : InvalidOperationException($"'{TestSettings.TestConnectionKey}' is not configured.");
