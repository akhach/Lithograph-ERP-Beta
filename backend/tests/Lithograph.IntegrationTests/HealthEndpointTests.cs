using System.Net;
using System.Net.Http.Json;
using Lithograph.Api.Health;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class HealthEndpointTests
{
    [Fact]
    public async Task Liveness_IsHealthy_WithoutADatabase()
    {
        await using var factory = new LithographApiFactory(LithographApiFactory.UnreachableDatabase);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.LivenessPath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);
        Assert.Equal("Healthy", body?.Status);
        Assert.Empty(body!.Checks);
    }

    [Fact]
    public async Task Readiness_IsUnhealthy_WhenTheDatabaseIsUnreachable_AndLeaksNoConnectionDetails()
    {
        await using var factory = new LithographApiFactory(LithographApiFactory.UnreachableDatabase);
        using var client = factory.CreateClient();

        var response = await client.GetAsync(HealthEndpoints.ReadinessPath, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);
        Assert.Equal("Unhealthy", body?.Status);
        var check = Assert.Single(body!.Checks);
        Assert.Equal("database", check.Name);
        Assert.Equal("Database unreachable.", check.Description);
        Assert.DoesNotContain("127.0.0.1", text, StringComparison.Ordinal);
        Assert.DoesNotContain("unreachable_probe", text, StringComparison.Ordinal);
        Assert.DoesNotContain("lithograph_beta_test", text, StringComparison.Ordinal);
    }
}
