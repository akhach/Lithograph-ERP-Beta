using Lithograph.Api.Authentication;
using Lithograph.Api.Hosting;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Lithograph.UnitTests;

public sealed class OfficeIsolationTests
{
    private const string Sentinel = "synthetic-not-a-credential";
    private const string Identity = "Database=lithograph_beta_office;Username=lithograph_beta_office_app";
    private const string Connection = $"Host=127.0.0.1;Port=5432;{Identity};Password={Sentinel}";

    [Fact]
    public void OnlyExplicitUnambiguousOfficeIsRecognized()
    {
        Assert.True(OfficeEnvironment.IsSelected("Office", ["Office"]));
        Assert.False(OfficeEnvironment.IsSelected("Office", []));
        Assert.False(OfficeEnvironment.IsSelected(null, ["Office"]));
        Assert.False(OfficeEnvironment.IsSelected("Production", ["Office"]));
        Assert.False(OfficeEnvironment.IsSelected("Office", ["Office", "Testing"]));
        Assert.False(CookieSecurity.AllowsInsecureHttp("Office"));
        OfficeEnvironment.CheckProcess(null, null);
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckProcess("Office", "Testing"));
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckProcess("Development", "Office"));
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckProcess("office ", "Rehearsal"));
        Assert.Throws<InvalidOperationException>(() => OfficeHost.CheckArguments(["--environment=Office", "--environment", "Testing"]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("office")]
    [InlineData("Office ")]
    [InlineData(" Office")]
    [InlineData("Office2")]
    [InlineData("Off ice")]
    [InlineData("testing")]
    [InlineData("rehearsal")]
    public void MalformedSelectionCannotFallBack(string name)
    {
        Assert.False(OfficeEnvironment.IsSelected(name, [name]));
        Assert.Throws<InvalidOperationException>(() => OfficeHost.CheckArguments(["--environment", name, "--environment=Development"]));
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.RequireNonOperational(name));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("development")]
    [InlineData("Testing")]
    [InlineData("Rehearsal")]
    [InlineData("Production")]
    public void OrdinaryHostNamesRemainNonOfficeButCannotMaskOffice(string name)
    {
        OfficeEnvironment.RequireNonOperational(name);
        Assert.False(OfficeEnvironment.IsSelected(name, [name]));
        Assert.Throws<InvalidOperationException>(() => OfficeHost.CheckArguments(["/ENVIRONMENT=Office", $"environment={name}"]));
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = name });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["environment"] = "Office" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["environment"] = name });
        Assert.Throws<InvalidOperationException>(() => OfficeHost.CheckHost(builder.Environment, builder.Configuration));
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void DedicatedLocalConnectionPassesPureValidation(string host) =>
        Assert.Empty(DatabaseOptionsValidator.GetFailures("Office", $"Host={host};{Identity};Password={Sentinel}"));

    [Theory]
    [InlineData("Database=lithograph_beta_dev")]
    [InlineData("Database=lithograph_beta_test")]
    [InlineData("Database=lithograph_beta_rehearsal")]
    [InlineData("Database=lithograph_beta_rehearsal_restore")]
    [InlineData("Database=postgres")]
    [InlineData("Database=legacy")]
    [InlineData("Database=LITHOGRAPH_BETA_OFFICE")]
    [InlineData("Username=postgres")]
    [InlineData("Username=LITHOGRAPH_BETA_OFFICE_APP")]
    [InlineData("Host=remote.invalid")]
    [InlineData("Host=localhost,remote.invalid")]
    [InlineData("Host=localhost,127.0.0.1")]
    [InlineData("Port=65536")]
    [InlineData("Port=0")]
    [InlineData("Port=999999999999999999")]
    [InlineData("Options=-c role=postgres")]
    [InlineData("Password=")]
    [InlineData("NotAKeyword=1")]
    public void InvalidOfficeConnectionIsSanitized(string change)
    {
        var failures = DatabaseOptionsValidator.GetFailures("Office", $"{Connection};{change}");
        Assert.NotEmpty(failures);
        Assert.DoesNotContain(Sentinel, string.Join(' ', failures), StringComparison.Ordinal);
    }

    [Fact]
    public void NoImplicitHostLoginDatabaseOrPassword()
    {
        foreach (var text in new[] { "", Identity, $"Host=localhost;{Identity}", $"{Identity};Password={Sentinel}",
                     $"Host=localhost;Database=lithograph_beta_office;Password={Sentinel}",
                     $"Host=localhost;Username=lithograph_beta_office_app;Password={Sentinel}" })
        {
            Assert.NotEmpty(DatabaseOptionsValidator.GetFailures("Office", text));
        }
    }

    [Theory]
    [InlineData("Testing", "lithograph_beta_test")]
    [InlineData("Development", "lithograph_beta_dev")]
    [InlineData("Rehearsal", "lithograph_beta_rehearsal")]
    [InlineData("Production", "other")]
    [InlineData("office", "other")]
    [InlineData("", "other")]
    public void NonOfficeCannotBorrowEitherIdentity(string environment, string database)
    {
        Assert.NotEmpty(DatabaseOptionsValidator.GetFailures(environment, $"Host=localhost;Database=lithograph_beta_office;Username=other"));
        Assert.NotEmpty(DatabaseOptionsValidator.GetFailures(environment, $"Host=localhost;Database={database};User ID=lithograph_beta_office_app"));
    }

    [Fact]
    public void NoMigrationTargetOrLateOverrideForOffice()
    {
        Assert.Throws<InvalidOperationException>(() => LithographDbContextFactory.Resolve("Office"));
        foreach (var target in new[] { "Development", "Testing", "RehearsalSource", "RehearsalRestore" })
        {
            var selected = LithographDbContextFactory.Resolve(target);
            Assert.NotEmpty(DatabaseOptionsValidator.GetFailures(selected.Environment, Connection));
        }

        using var unopened = new NpgsqlConnection(Connection);
        var guard = new MigrationConnectionGuard();
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionCreated(null!, unopened));
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(unopened, null!, default));
        Assert.Equal(System.Data.ConnectionState.Closed, unopened.State);
    }

    [Fact]
    public void OfficeRefusedBeforeApplicationRegistrationBuildOrStart()
    {
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        builder.Configuration[DatabaseOptions.ConnectionStringKey] = Connection;
        builder.Configuration["Access:SynchronizeOnStartup"] = "true";
        builder.Configuration["Files:StoragePath"] = OfficeStorageTests.Artwork;
        Assert.Empty(DatabaseOptionsValidator.GetFailures("Office", Connection));
        Assert.True(StoragePathGuard.AcceptsOffice(OfficeStorageTests.Artwork, OfficeStorageTests.Roots, OfficeStorageTests.Direct));

        var before = builder.Services.ToArray();
        var failure = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
        Assert.Equal(OfficeEnvironment.Unavailable, failure.Message);
        Assert.DoesNotContain(Sentinel, failure.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);
    }

    [Fact]
    public void OptionsAloneCannotPrepareOfficeOrProbeWithReservedLogin()
    {
        var missing = FileStorageRules.NewTestPath();
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration[DatabaseOptions.ConnectionStringKey] = Connection;
        var validator = new FileStorageOptionsValidator(builder.Environment, builder.Configuration);
        var options = new FileStorageOptions { StoragePath = missing };
        Assert.True(validator.Validate(null, options).Failed);
        builder.Environment.EnvironmentName = "Testing";
        builder.Configuration[DatabaseOptions.ConnectionStringKey] = $"{Connection};Database=lithograph_beta_test";
        Assert.True(validator.Validate(null, options).Failed);
        Assert.False(Directory.Exists(missing));
    }
}
