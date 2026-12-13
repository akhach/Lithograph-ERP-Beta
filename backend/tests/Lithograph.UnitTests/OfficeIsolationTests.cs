using Lithograph.Api.Authentication;
using Lithograph.Api.Hosting;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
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
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckArguments(["--environment=Office", "--environment", "Testing"]));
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
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckArguments(["--environment", name, "--environment=Development"]));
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
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckArguments(["/ENVIRONMENT=Office", $"environment={name}"]));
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
    public void NoOfficeMigrationTargetOrArgumentFallback()
    {
        Assert.Throws<InvalidOperationException>(() => LithographDbContextFactory.Resolve("Office"));
        Assert.Equal("Development", LithographDbContextFactory.SelectTarget(null, []).Target);
        Assert.Equal("Testing", LithographDbContextFactory.SelectTarget("Testing", ["--environment", "Testing"]).Target);
        string[][] invalid =
        [
            ["--environment", "Office"], ["--environment=office"], ["environment=Office "],
            ["/ENVIRONMENT=Office", "--environment=Development"], ["--environment"],
            ["DOTNET_ENVIRONMENT=Office"], ["--ASPNETCORE_ENVIRONMENT", "Office"],
        ];
        foreach (var args in invalid)
        {
            Assert.Throws<InvalidOperationException>(() => LithographDbContextFactory.SelectTarget(null, args));
            Assert.Throws<InvalidOperationException>(() => LithographDbContextFactory.SelectTarget("Testing", args));
        }

        foreach (var target in new[] { "Development", "Testing", "RehearsalSource", "RehearsalRestore" })
        {
            var selected = LithographDbContextFactory.Resolve(target);
            Assert.Throws<InvalidOperationException>(() => new MigrationConnectionGuard(selected, Connection));
        }
    }

    private static string MigrationSettings(string target)
    {
        var pair = RehearsalPairs.All.SingleOrDefault(p => p.MigrationTarget == target);
        var database = pair?.Database ?? DatabaseOptionsValidator.RequiredDatabaseFor(target);
        return $"Host=127.0.0.1;Port=1;Database={database};Username={pair?.Username ?? "synthetic"};Password={Sentinel}";
    }

    [Theory]
    [InlineData("Development", "Testing")]
    [InlineData("Testing", "Development")]
    [InlineData("RehearsalSource", "RehearsalRestore")]
    [InlineData("RehearsalRestore", "RehearsalSource")]
    public async Task MigrationGuardBindsCreationAndBothOpenCallbacksToSelection(string target, string other)
    {
        var original = MigrationSettings(target);
        var guard = new MigrationConnectionGuard(LithographDbContextFactory.Resolve(target), original);
        using var connection = new NpgsqlConnection(original);
        var id = Guid.NewGuid();
        var created = new ConnectionCreatedEventData(null!, null!, connection, null, id, default, default);
        var opening = new ConnectionEventData(null!, null!, connection, null, id, false, default);
        Assert.Same(connection, guard.ConnectionCreated(created, connection));
        guard.ConnectionOpening(connection, opening, default);
        await guard.ConnectionOpeningAsync(connection, opening, default, TestContext.Current.CancellationToken);

        string[] replacements =
        [
            MigrationSettings(other), Connection, $"{original};Database=", $"{original};Database=unrelated", $"{original};Database=legacy",
            $"{original};Database=lithograph_beta_office", $"{original};Username=lithograph_beta_office_app",
            $"{original};Database=postgres;Pooling=false;Multiplexing=false", $"{original};Host=remote.invalid",
            $"{original};Port=2", $"{original};Username=another_login",
        ];
        foreach (var replacement in replacements)
        {
            connection.ConnectionString = replacement;
            var creation = Assert.Throws<InvalidOperationException>(() => guard.ConnectionCreated(created, connection));
            var sync = Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(connection, opening, default));
            var asyncError = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await guard.ConnectionOpeningAsync(connection, opening, default, TestContext.Current.CancellationToken));
            foreach (var error in new[] { creation, sync, asyncError })
            {
                Assert.DoesNotContain(Sentinel, error.ToString(), StringComparison.Ordinal);
            }

            Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
        }
    }

    [Fact]
    public void EfLateOverrideCannotMasqueradeAsProviderMaintenance()
    {
        var original = MigrationSettings("RehearsalSource");
        var guard = new MigrationConnectionGuard(LithographDbContextFactory.Resolve("RehearsalSource"), original);
        var options = new DbContextOptionsBuilder().UseNpgsql(original).AddInterceptors(guard).Options;
        using var context = new DbContext(options);
        var primary = context.GetService<IRelationalConnection>();
        var application = context.Database.GetDbConnection();
        var admin = $"{original};Database=postgres;Pooling=false;Multiplexing=false";
        using var clone = new NpgsqlConnection(admin);
        ConnectionEventData Opening(Guid id) => new(null!, null!, clone, context, id, false, default);
        var secondary = Opening(Guid.NewGuid());
        guard.ConnectionOpening(clone, secondary, default);
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, Opening(primary.ConnectionId), default));
        clone.ConnectionString = $"{admin};Pooling=true";
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, secondary, default));
        clone.ConnectionString = $"{admin};Database=unrelated";
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, secondary, default));
        clone.ConnectionString = $"{admin};Username=lithograph_beta_office_app";
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, secondary, default));
        clone.ConnectionString = admin;
        context.Database.SetConnectionString($"{original};Password=");
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, secondary, default));
        context.Database.SetConnectionString(admin);
        Assert.Throws<InvalidOperationException>(() => guard.ConnectionOpening(clone, secondary, default));
        Assert.Equal(System.Data.ConnectionState.Closed, application.State);
        Assert.Equal(System.Data.ConnectionState.Closed, clone.State);

        using var substituted = new DbContext(options);
        substituted.Database.SetConnectionString(MigrationSettings("RehearsalRestore"));
        Assert.Throws<InvalidOperationException>(() => substituted.Database.GetDbConnection());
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
