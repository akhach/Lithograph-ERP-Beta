using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>Hosts the API in the Testing environment with an explicitly supplied connection setting.</summary>
public sealed class LithographApiFactory(string? connectionString, bool includeErrorProbe = false) : WebApplicationFactory<Program>
{
    /// <summary>A closed local port and no password: lets tests run the host without any database.</summary>
    public const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=lithograph_beta_test;Username=unreachable_probe;Timeout=2;Pooling=false";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(TestDatabaseGuard.TestingEnvironment);

        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { [TestSettings.ApplicationConnectionKey] = connectionString ?? string.Empty }));

        if (includeErrorProbe)
        {
            builder.ConfigureTestServices(services =>
                services.AddControllers().AddApplicationPart(typeof(ErrorProbeController).Assembly));
        }
    }
}
