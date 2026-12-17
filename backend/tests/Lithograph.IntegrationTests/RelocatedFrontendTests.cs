using System.Net;
using System.Text.RegularExpressions;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

// Explicit packaging check only. No application configuration or real resource discovery.
public sealed partial class RelocatedFrontendTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("LITHOGRAPH_TEST_RELOCATED_FRONTEND") == "1";

    [Fact(SkipUnless = nameof(Enabled), Skip = "Requires the separately verified disposable release copy.")]
    public async Task VerifiedReleaseServesItsOwnIndexAndReferencedAssets()
    {
        var scratch = Environment.GetEnvironmentVariable("DELTA_SCRATCH_DIR");
        Assert.False(string.IsNullOrWhiteSpace(scratch));
        var package = Path.Combine(scratch, "d2b-relocated", "app");
        var token = TestContext.Current.CancellationToken;
        await using var app = await new LocalOperationTests().StartAsync(package);
        using var client = LocalOperationTests.Browser(app);
        var index = await File.ReadAllBytesAsync(Path.Combine(package, "wwwroot", "index.html"), token);
        foreach (var path in new[] { "/", "/orders/new?from=refresh", "/projects", "/cash", "/salaries", "/settings/system-status" })
        {
            using var response = await client.GetAsync(path, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(index, await response.Content.ReadAsByteArrayAsync(token));
        }

        var references = AssetReference().Matches(System.Text.Encoding.UTF8.GetString(index));
        Assert.NotEmpty(references);
        foreach (Match reference in references)
        {
            var name = reference.Groups[1].Value;
            var bytes = await File.ReadAllBytesAsync(Path.Combine(package, "wwwroot", "assets", name), token);
            using var response = await client.GetAsync("/assets/" + name, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(name.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "text/css",
                response.Content.Headers.ContentType?.MediaType);
            Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync(token));
        }

        using var miss = await client.GetAsync("/api/missing", token);
        Assert.Equal(HttpStatusCode.NotFound, miss.StatusCode);
        Assert.Equal("application/json", miss.Content.Headers.ContentType?.MediaType);
        await app.StopAsync(token);
    }

    [GeneratedRegex("""(?:src|href)=["']/assets/([a-zA-Z0-9_.-]+\.(?:js|css))["']""")]
    private static partial Regex AssetReference();
}
