using System.Data.Common;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Builds a context for <c>dotnet ef</c>. The target is <c>LITHOGRAPH_MIGRATION_TARGET</c>
/// (<c>Development</c>, <c>Testing</c>, <c>RehearsalSource</c>, or <c>RehearsalRestore</c>).
/// The connection string is read inside the process and is not logged.
/// </summary>
public sealed class LithographDbContextFactory : IDesignTimeDbContextFactory<LithographDbContext>
{
    public const string TargetVariable = "LITHOGRAPH_MIGRATION_TARGET";

    public LithographDbContext CreateDbContext(string[] args)
    {
        OfficeEnvironment.RequireNonOperationalProcess();
        var selected = SelectTarget(Environment.GetEnvironmentVariable(TargetVariable), args);
        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets(selected.SecretsId)
            .AddEnvironmentVariables()
            .Build()[selected.Key];

        var guard = new MigrationConnectionGuard(selected, connectionString);
        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql(connectionString!);
        options.AddInterceptors(guard);
        return new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
    }

    internal static MigrationTarget SelectTarget(string? target, string[] args)
    {
        OfficeEnvironment.CheckArguments(args);
        return Resolve(string.IsNullOrWhiteSpace(target) ? "Development" : target);
    }

    public static MigrationTarget Resolve(string target) => target switch
    {
        "Development" => new("Development", "lithograph-beta-api", DatabaseOptions.ConnectionStringKey, "Development", null),
        "Testing" => new("Testing", "lithograph-beta-integration-tests", "ConnectionStrings:LithographTest", DatabaseOptionsValidator.TestingEnvironment, null),
        _ when RehearsalPairs.All.FirstOrDefault(pair => pair.MigrationTarget == target) is { } pair =>
            new(target, RehearsalPairs.SecretsId, pair.ConnectionKey, RehearsalPairs.EnvironmentName, pair.Database),
        _ => throw new InvalidOperationException(
            $"{TargetVariable} must be Development, Testing, {RehearsalPairs.Source.MigrationTarget}, or {RehearsalPairs.Restore.MigrationTarget}."),
    };

    public sealed record MigrationTarget(
        string Target,
        string SecretsId,
        string Key,
        string Environment,
        string? RequiredDatabase);
}

// EF tooling can override the factory's connection string after target selection.
internal sealed class MigrationConnectionGuard : DbConnectionInterceptor
{
    private readonly LithographDbContextFactory.MigrationTarget selected;
    private readonly (string? Host, int Port, string? Login) endpoint;

    public MigrationConnectionGuard(LithographDbContextFactory.MigrationTarget selected, string? connectionString)
    {
        this.selected = selected;
        var settings = ValidateTarget(connectionString);
        endpoint = (settings.Host, settings.Port, settings.Username);
    }

    private NpgsqlConnectionStringBuilder ValidateTarget(string? connectionString)
    {
        var failures = DatabaseOptionsValidator.GetFailures(selected.Environment, connectionString);
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(string.Join(' ', failures));
        }

        var settings = new NpgsqlConnectionStringBuilder(connectionString);
        if (selected.RequiredDatabase is not null && settings.Database != selected.RequiredDatabase)
        {
            throw new InvalidOperationException(
                $"{LithographDbContextFactory.TargetVariable} value '{selected.Target}' must use the database '{selected.RequiredDatabase}'.");
        }

        return settings;
    }

    public override DbConnection ConnectionCreated(ConnectionCreatedEventData eventData, DbConnection result)
    {
        Check(result, eventData.Context, eventData.ConnectionId);
        return result;
    }

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Check(connection, eventData.Context, eventData.ConnectionId);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(ConnectionOpening(connection, eventData, result));

    private void Check(DbConnection connection, DbContext? context, Guid connectionId)
    {
        // EF retains the configured string even when Npgsql redacts the password on reopen.
        // Validate the primary target first, including when EF is opening a provider clone.
        var primary = context?.GetService<IRelationalConnection>();
        var application = ValidateTarget(primary is null ? connection.ConnectionString : primary.ConnectionString);
        var settings = new NpgsqlConnectionStringBuilder(connection.ConnectionString);

        // Npgsql 10 CreateAdminConnection uses a separate relational connection and disables
        // pooling and multiplexing. The application connection itself may never target postgres.
        var maintenance = primary is not null && primary.ConnectionId != connectionId
            && settings.Database == "postgres" && !settings.Pooling && !settings.Multiplexing;
        if ((application.Host, application.Port, application.Username) != endpoint
            || (settings.Host, settings.Port, settings.Username) != endpoint
            || DatabaseOptionsValidator.UsesOfficeIdentity(settings)
            || (!maintenance && settings.Database != application.Database))
        {
            throw new InvalidOperationException("The migration connection does not match the selected target.");
        }
    }
}

public static class LithographDbContextBuilder
{
    public static DbContextOptionsBuilder UseLithographNpgsql(this DbContextOptionsBuilder builder, string connectionString)
    {
        builder.UseNpgsql(connectionString, Configure);
        builder.ReplaceService<IModelCacheKeyFactory, LithographModelCacheKeyFactory>();
        return builder;
    }

    public static DbContextOptionsBuilder UseLithographNpgsql(this DbContextOptionsBuilder builder, Npgsql.NpgsqlDataSource dataSource)
    {
        builder.UseNpgsql(dataSource, Configure);
        builder.ReplaceService<IModelCacheKeyFactory, LithographModelCacheKeyFactory>();
        return builder;
    }

    private static void Configure(Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.NpgsqlDbContextOptionsBuilder options)
    {
        options.MigrationsHistoryTable(LithographSchema.MigrationsHistoryTable, LithographSchema.Platform);
        options.MigrationsAssembly(typeof(LithographDbContext).Assembly.GetName().Name);
    }
}
