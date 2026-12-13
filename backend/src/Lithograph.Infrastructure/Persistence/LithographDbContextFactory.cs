using System.Data.Common;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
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
        var target = Environment.GetEnvironmentVariable(TargetVariable);
        var selected = Resolve(string.IsNullOrWhiteSpace(target) ? "Development" : target);
        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets(selected.SecretsId)
            .AddEnvironmentVariables()
            .Build()[selected.Key];

        var failures = DatabaseOptionsValidator.GetFailures(selected.Environment, connectionString);
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(string.Join(' ', failures));
        }

        if (selected.RequiredDatabase is not null)
        {
            var database = new NpgsqlConnectionStringBuilder(connectionString).Database;
            if (!string.Equals(database, selected.RequiredDatabase, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{TargetVariable} value '{selected.Target}' must use the database '{selected.RequiredDatabase}'.");
            }
        }

        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql(connectionString!);
        options.AddInterceptors(new MigrationConnectionGuard());
        return new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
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
    public override DbConnection ConnectionCreated(ConnectionCreatedEventData eventData, DbConnection result)
    {
        Check(result);
        return result;
    }

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Check(connection);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(ConnectionOpening(connection, eventData, result));

    private static void Check(DbConnection connection)
    {
        var settings = new NpgsqlConnectionStringBuilder(connection.ConnectionString);
        if (string.IsNullOrWhiteSpace(settings.Database) || DatabaseOptionsValidator.UsesOfficeIdentity(settings))
        {
            throw new InvalidOperationException("A named non-Office migration connection is required.");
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
