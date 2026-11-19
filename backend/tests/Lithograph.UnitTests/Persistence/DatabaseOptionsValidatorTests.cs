using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;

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
    [InlineData("Development", "lithograph_beta_rehearsal")]
    [InlineData("Testing", "lithograph_beta_dev")]
    [InlineData("Testing", "lithograph_beta_dev_test")]
    [InlineData("Testing", "LITHOGRAPH_BETA_TEST")]
    [InlineData("Testing", "lithograph_beta_rehearsal")]
    [InlineData("Testing", "lithograph_beta_rehearsal_restore")]
    [InlineData("Production", "lithograph_beta_dev")]
    [InlineData("Production", "lithograph_beta_test")]
    [InlineData("Production", "lithograph_beta_rehearsal")]
    [InlineData("Rehearsal", "lithograph_beta_dev")]
    [InlineData("Rehearsal", "lithograph_beta_test")]
    [InlineData("Rehearsal", "lithograph_company")]
    public void WrongDatabaseForEnvironment_IsRejected_WithoutEchoingPassword(string environment, string database)
    {
        var failures = DatabaseOptionsValidator.GetFailures(
            environment,
            $"Host=localhost;Database={database};Username=app;Password={PasswordSentinel}");

        var failure = Assert.Single(failures);
        Assert.DoesNotContain(PasswordSentinel, failure, StringComparison.Ordinal);
    }

    [Fact]
    public void RehearsalSourcePair_IsAccepted_OnLoopbackWithItsOwnLogin()
    {
        var connection =
            $"Host=localhost;Database={RehearsalPairs.Source.Database};Username={RehearsalPairs.Source.Username};Password={PasswordSentinel}";

        Assert.Empty(DatabaseOptionsValidator.GetFailures(RehearsalPairs.EnvironmentName, connection));
    }

    [Fact]
    public void RehearsalRestorePair_RejectsTheDevelopmentLogin_WithoutEchoingThePassword()
    {
        var failures = DatabaseOptionsValidator.GetFailures(
            RehearsalPairs.EnvironmentName,
            $"Host=127.0.0.1;Database={RehearsalPairs.Restore.Database};Username=lithograph_beta_dev_owner;Password={PasswordSentinel}");

        var failure = Assert.Single(failures);
        Assert.Contains(RehearsalPairs.Restore.Username, failure, StringComparison.Ordinal);
        Assert.DoesNotContain(PasswordSentinel, failure, StringComparison.Ordinal);
        Assert.DoesNotContain("lithograph_beta_dev_owner", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void RehearsalPair_RejectsARemoteHost()
    {
        var failures = DatabaseOptionsValidator.GetFailures(
            RehearsalPairs.EnvironmentName,
            $"Host=192.168.1.20;Database={RehearsalPairs.Source.Database};Username={RehearsalPairs.Source.Username};Password={PasswordSentinel}");

        Assert.Contains("loopback", Assert.Single(failures), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("RehearsalSource")]
    [InlineData("RehearsalRestore")]
    public void MigrationTarget_ResolvesTheKnownInstallations(string target)
    {
        var resolved = LithographDbContextFactory.Resolve(target);

        Assert.Equal(target, resolved.Target);
        Assert.False(string.IsNullOrWhiteSpace(resolved.SecretsId));
        Assert.False(string.IsNullOrWhiteSpace(resolved.Key));
    }

    [Fact]
    public void MigrationTarget_KeepsRehearsalDatabasesDistinct()
    {
        var source = LithographDbContextFactory.Resolve(RehearsalPairs.Source.MigrationTarget);
        var restore = LithographDbContextFactory.Resolve(RehearsalPairs.Restore.MigrationTarget);

        Assert.Equal(RehearsalPairs.Source.Database, source.RequiredDatabase);
        Assert.Equal(RehearsalPairs.Restore.Database, restore.RequiredDatabase);
        Assert.NotEqual(source.Key, restore.Key);
        Assert.Equal(RehearsalPairs.EnvironmentName, source.Environment);
    }

    [Fact]
    public void MigrationTarget_RejectsAnUnknownName()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => LithographDbContextFactory.Resolve("Production"));

        Assert.Contains(RehearsalPairs.Source.MigrationTarget, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingHostAndDatabase_AreReported()
    {
        var failures = DatabaseOptionsValidator.GetFailures("Development", "Username=app");

        Assert.Equal(2, failures.Count);
    }
}
