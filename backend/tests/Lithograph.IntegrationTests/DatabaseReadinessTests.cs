using System.Net;
using Lithograph.Api.Health;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

[Trait("Category", "Database")]
public sealed class DatabaseReadinessTests
{
    [Fact]
    public async Task Readiness_IsHealthy_AgainstTheConfiguredTestDatabase()
    {
        var testConnection = TestSettings.TestConnectionString;
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(testConnection),
            $"'{TestSettings.TestConnectionKey}' is not configured. Database readiness was NOT verified.");

        var connectionString = TestDatabaseGuard.Approve(
            TestDatabaseGuard.TestingEnvironment,
            testConnection,
            TestSettings.ApplicationConnectionString);

        await using var factory = new LithographApiFactory(connectionString);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.ReadinessPath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
