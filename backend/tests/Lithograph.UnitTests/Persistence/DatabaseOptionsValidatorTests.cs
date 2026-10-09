using Lithograph.Infrastructure.Persistence;

namespace Lithograph.UnitTests.Persistence;

public sealed class DatabaseOptionsValidatorTests
{
    private const string PasswordSentinel = "Sentinel-Value-Not-A-Real-Password";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingConnectionString_IsRejected_NamingTheKey(string? connectionString)
    {
        var failure = Assert.Single(DatabaseOptionsValidator.GetFailures("Development", connectionString));

        Assert.Contains(DatabaseOptions.ConnectionStringKey, failure, StringComparison.Ordinal);
    }

    [Fact]
    public void UnparseableConnectionString_IsRejected_WithoutEchoingIt()
    {
        var failures = DatabaseOptionsValidator.GetFailures(
            "Development",
            $"Host=localhost;Password={PasswordSentinel};NotAKeyword=1");

        var failure = Assert.Single(failures);
        Assert.Contains("not a valid PostgreSQL connection string", failure, StringComparison.Ordinal);
        Assert.DoesNotContain(PasswordSentinel, failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development", "lithograph_beta_dev")]
    [InlineData("Testing", "lithograph_beta_test")]
    [InlineData("Production", "lithograph_company")]
    public void ExpectedDatabaseForEnvironment_IsAccepted(string environment, string database)
    {
        Assert.Empty(DatabaseOptionsValidator.GetFailures(environment, $"Host=localhost;Database={database};Username=app"));
    }

    [Theory]
    [InlineData("Development", "lithograph_beta_test")]
    [InlineData("Development", "postgres")]
    [InlineData("Testing", "lithograph_beta_dev")]
    [InlineData("Testing", "lithograph_beta_dev_test")]
    [InlineData("Testing", "LITHOGRAPH_BETA_TEST")]
    [InlineData("Production", "lithograph_beta_dev")]
    [InlineData("Production", "lithograph_beta_test")]
    public void WrongDatabaseForEnvironment_IsRejected_WithoutEchoingPassword(string environment, string database)
    {
        var failures = DatabaseOptionsValidator.GetFailures(
            environment,
            $"Host=localhost;Database={database};Username=app;Password={PasswordSentinel}");

        var failure = Assert.Single(failures);
        Assert.DoesNotContain(PasswordSentinel, failure, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingHostAndDatabase_AreReported()
    {
        var failures = DatabaseOptionsValidator.GetFailures("Development", "Username=app");

        Assert.Equal(2, failures.Count);
    }
}
