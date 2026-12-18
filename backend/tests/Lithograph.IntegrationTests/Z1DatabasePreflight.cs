using Lithograph.IntegrationTests.Infrastructure;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed class Z1DatabasePreflight
{
    [Fact(Explicit = true)]
    public async Task CheckIdleTestingTarget()
    {
        var approved = TestDatabaseGuard.Approve(TestSettings.TestingProcess,
            TestSettings.TestConnectionString, TestSettings.ApplicationConnectionString);
        var settings = new NpgsqlConnectionStringBuilder(approved);
        Assert.True(settings.Host is "localhost" or "127.0.0.1" or "::1");
        await using var connection = new NpgsqlConnection(approved);
        var ct = TestContext.Current.CancellationToken;
        await connection.OpenAsync(ct);
        await using var check = new NpgsqlCommand("""
            select current_database(), count(*) from pg_stat_activity
            where datname = current_database() and pid <> pg_backend_pid()
            """, connection);
        await using var reader = await check.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal(TestDatabaseGuard.AllowedDatabase, reader.GetString(0));
        Assert.Equal(0L, reader.GetInt64(1));
    }
}
