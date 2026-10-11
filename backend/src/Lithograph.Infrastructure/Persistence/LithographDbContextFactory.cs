using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Persistence;

/// <summary>
/// Builds a context for <c>dotnet ef</c>. The target is <c>LITHOGRAPH_MIGRATION_TARGET</c>
/// (<c>Development</c> or <c>Testing</c>). The connection string is read inside the process and is not logged.
/// </summary>
public sealed class LithographDbContextFactory : IDesignTimeDbContextFactory<LithographDbContext>
{
    public const string TargetVariable = "LITHOGRAPH_MIGRATION_TARGET";

    public LithographDbContext CreateDbContext(string[] args)
    {
        var target = Environment.GetEnvironmentVariable(TargetVariable);
        if (string.IsNullOrWhiteSpace(target))
        {
            target = "Development";
        }

        var (secretsId, key, environment) = target switch
        {
            "Development" => ("lithograph-beta-api", DatabaseOptions.ConnectionStringKey, "Development"),
            "Testing" => ("lithograph-beta-integration-tests", "ConnectionStrings:LithographTest", DatabaseOptionsValidator.TestingEnvironment),
            _ => throw new InvalidOperationException($"{TargetVariable} must be Development or Testing."),
        };

        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets(secretsId)
            .AddEnvironmentVariables()
            .Build()[key];

        var failures = DatabaseOptionsValidator.GetFailures(environment, connectionString);
        if (failures.Count > 0)
        {
            throw new InvalidOperationException(string.Join(' ', failures));
        }

        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql(connectionString!);
        return new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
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
