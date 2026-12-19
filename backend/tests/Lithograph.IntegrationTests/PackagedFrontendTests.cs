using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Features;

namespace Lithograph.IntegrationTests;

public sealed class PackagedFrontendTests : IDisposable
{
    private const string Id = "11111111-1111-4111-8111-111111111111";
    private const string FileUrl = "/api/files/" + Id + "/content";
    private const string Index = """<html><link href="/assets/site.css"><script type="module" src="/assets/main.js"></script></html>""";
    private const string Secret = "synthetic-private-sentinel";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("frontend-");
    internal string App => Path.Combine(root.FullName, "app");
    private string Web => Path.Combine(App, "wwwroot");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public PackagedFrontendTests()
    {
        Directory.CreateDirectory(Path.Combine(Web, "assets"));
        File.WriteAllText(Path.Combine(Web, "index.html"), Index);
        File.WriteAllText(Path.Combine(Web, "assets/main.js"), "export default 42;");
        File.WriteAllText(Path.Combine(Web, "assets/site.css"), "body {}");
        Seal("index.html", "assets/main.js", "assets/site.css");
    }

    private void Seal(params string[] paths)
    {
        var files = paths.Select(relative =>
        {
            var content = File.ReadAllBytes(Path.Combine(Web, relative));
            return new { path = "app/wwwroot/" + relative, bytes = content.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(content)) };
        }).ToArray();
        var json = JsonSerializer.SerializeToUtf8Bytes(new { format = 1, product = "Lithograph ERP Beta", frontendMode = "production", files });
        File.WriteAllBytes(Path.Combine(root.FullName, "release-manifest.json"), json);
        var sums = files.Select(file => $"{file.sha256}  {file.path}").Append($"{Convert.ToHexStringLower(SHA256.HashData(json))}  release-manifest.json");
        File.WriteAllText(Path.Combine(root.FullName, "SHA256SUMS"), string.Join('\n', sums) + "\n");
    }

    public void Dispose() => root.Delete(recursive: true);

    [Fact]
    public async Task MonitoringPathsAreTerminalBeforeShellAndSessionDuringPause()
    {
        var scenario = new OfficeLifecycleScenario();
        scenario.Boundaries = scenario.Boundaries with { Release = root.FullName };
        var access = new FrontendTestHost.SyntheticAccess();
        await using var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: scenario.Lifecycle,
            transport: context => context.Features.Get<IHttpRequestFeature>()!.RawTarget = context.Request.Path.Value!);
        PackagedFrontend.UsePackagedFrontend(app, App);
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        using var client = app.Browser();
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        await scenario.Lifecycle.StartAsync(Token);
        await scenario.Lifecycle.PollAsync();
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        scenario.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        scenario.Clock.Advance(30);
        await scenario.Lifecycle.PollAsync();
        using var live = await client.GetAsync(HealthEndpoints.LivenessPath, Token);
        Assert.Equal("live", await live.Content.ReadAsStringAsync(Token));
        using var ready = await client.GetAsync(HealthEndpoints.ReadinessPath, Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("unavailable", await ready.Content.ReadAsStringAsync(Token));
        foreach (var path in new[] { "/orders/new", "/assets/main.js", "/health/live/orders/new", "/healthiness", FileUrl })
        {
            using var closed = await client.GetAsync(path, Token);
            Assert.False(closed.IsSuccessStatusCode);
            Assert.Empty(await closed.Content.ReadAsByteArrayAsync(Token));
        }

        Assert.Equal((0, 0), (access.SessionChecks, access.FileReads));
        await scenario.Lifecycle.StopAsync();
    }

    [Fact]
    public async Task OfficeDocumentsAssetsApiAndFilesShareOneAdmittedOrigin()
    {
        var scenario = new OfficeLifecycleScenario();
        scenario.Boundaries = scenario.Boundaries with { Release = root.FullName };
        var access = new FrontendTestHost.SyntheticAccess();
        await using var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: scenario.Lifecycle);
        PackagedFrontend.UsePackagedFrontend(app, App);
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        using var client = app.Browser();
        await scenario.Lifecycle.StartAsync(Token);
        using var closed = await client.GetAsync("/", Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, closed.StatusCode);
        await scenario.Lifecycle.PollAsync();
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        await AssertPublicAsync(client, "/orders/new", "text/html", Index);
        await AssertPublicAsync(client, "/settings/system-status", "text/html", Index);
        await ErrorAsync(await client.GetAsync("/settings/business-initialization", Token), HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertPublicAsync(client, "/assets/main.js", "text/javascript", "export default 42;");
        await ErrorAsync(await client.GetAsync("/api/missing", Token), HttpStatusCode.NotFound, "NOT_FOUND");
        await ErrorAsync(await client.GetAsync(FileUrl, Token), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        using var file = await client.GetAsync(FileUrl, Token);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal("image/png", file.Content.Headers.ContentType?.MediaType);
        client.DefaultRequestHeaders.Host = "other.invalid";
        foreach (var path in new[] { "/", "/assets/main.js", "/api/auth/me", FileUrl })
        {
            using var rejected = await client.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, rejected.StatusCode);
            Assert.Empty(await rejected.Content.ReadAsByteArrayAsync(Token));
        }

        Assert.Equal(1, access.FileReads);
        await scenario.Lifecycle.StopAsync();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/orders/new?customer=42")]
    [InlineData("/orders/" + Id)]
    [InlineData("/projects")]
    [InlineData("/projects/new")]
    [InlineData("/projects/" + Id + "?tab=orders")]
    [InlineData("/partners")]
    [InlineData("/partners/companies/" + Id)]
    [InlineData("/partners/contacts/" + Id)]
    [InlineData("/settings")]
    [InlineData("/settings/employees")]
    [InlineData("/settings/company")]
    [InlineData("/settings/order-types")]
    [InlineData("/settings/parameters")]
    [InlineData("/settings/calculator")]
    [InlineData("/reports")]
    [InlineData("/cash")]
    [InlineData("/purchasing")]
    [InlineData("/salaries")]
    public async Task DocumentNavigationAndRefresh(string path)
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        await AssertPublicAsync(client, path, "text/html", Index);
        await AssertPublicAsync(client, path, "text/html", Index);
    }

    [Fact]
    public async Task AssetsServeOnlyTheVerifiedSnapshot()
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        client.DefaultRequestHeaders.Accept.Clear();
        File.WriteAllText(Path.Combine(Web, "assets/main.js"), Secret);
        await AssertPublicAsync(client, "/assets/main.js?v=1", "text/javascript", "export default 42;");
        await AssertPublicAsync(client, "/assets/site.css", "text/css", "body {}");
    }

    private static async Task AssertPublicAsync(HttpClient client, string path, string mediaType, string content)
    {
        using var response = await client.GetAsync(path, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(Encoding.UTF8.GetBytes(content), await response.Content.ReadAsByteArrayAsync(Token));
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, path), Token);
        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Equal(mediaType, head.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Encoding.UTF8.GetByteCount(content), head.Content.Headers.ContentLength);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(Token));
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json, text/html;q=0.1")]
    [InlineData("*/*")]
    [InlineData("text/html;q=0, */*")]
    [InlineData(null)]
    public async Task NonDocumentRequestDoesNotGetShell(string? accept)
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        client.DefaultRequestHeaders.Accept.Clear();
        if (accept is not null)
        {
            client.DefaultRequestHeaders.Accept.ParseAdd(accept);
        }

        await ErrorAsync(await client.GetAsync("/projects", Token), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task NoFileBrowsingOrUnlistedContentEvenWithHtmlAccept()
    {
        foreach (var file in new[] { "app/Lithograph.Api.dll", "app/appsettings.json", "app/Lithograph.Api.runtimeconfig.json",
                     "app/Lithograph.Api.deps.json", "RELEASE-INFO.txt", "notices/managed.txt", "artwork/private.png",
                     "app/wwwroot/assets/private.js", "app/wwwroot/assets/main.js.map", "app/wwwroot/private.key",
                     "app/wwwroot/.env", "app/wwwroot/installation.json", "app/wwwroot/backup.dump" })
        {
            var path = Path.Combine(root.FullName, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Secret);
        }

        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        foreach (var path in new[] { "/assets", "/assets/", "/assets/missing.js", "/assets/private.js", "/assets/main.js.map",
                     "/assets/MAIN.js", "/assets/%2e%2e%2fappsettings.json", "/private.key", "/.env", "/installation.json", "/backup.dump",
                     "/Lithograph.Api.dll", "/appsettings.json", "/Lithograph.Api.runtimeconfig.json", "/Lithograph.Api.deps.json",
                     "/release-manifest.json", "/SHA256SUMS", "/RELEASE-INFO.txt", "/notices/managed.txt", "/artwork/private.png",
                     "/src/main.tsx", "/@vite/client", "/dev/components", "/reports/pilot-designer", "/orders/missing.js",
                     "/settings/system-status", "/settings/business-initialization" })
        {
            await ErrorAsync(await client.GetAsync(path, Token), HttpStatusCode.NotFound, "NOT_FOUND");
        }
    }

    [Fact]
    public async Task ApiUnknownRoutesAndRealErrorsStayJson()
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        using var success = await client.GetAsync("/api/auth/setup-status", Token);
        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.Equal("application/json", success.Content.Headers.ContentType?.MediaType);
        Assert.Equal(new SetupStatusResponse(false), await success.Content.ReadFromJsonAsync<SetupStatusResponse>(Token));
        foreach (var unknown in new[] { "/api", "/API/", "/api/unknown", "/Api/missing.js", "/api/reports/allocated-cost-templates",
                     "/api/reports/allocated-purchase-costs", "/health", "/HEALTH/not-found" })
        {
            await ErrorAsync(await client.GetAsync(unknown, Token), HttpStatusCode.NotFound, "NOT_FOUND");
        }

        await ErrorAsync(await client.GetAsync("/test-only/errors/unhandled", Token), HttpStatusCode.InternalServerError, "INTERNAL_ERROR");
        await ErrorAsync(await client.PostAsJsonAsync("/test-only/errors/validated", new { quantity = 99 }, Token),
            HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task RealSessionAndAuthorizationMiddlewareKeepApiAndFilesPrivate()
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        await AssertPublicAsync(client, "/", "text/html", Index);
        foreach (var path in new[] { "/api/auth/me", "/api/access/users", FileUrl, "/test-only/auth/open" })
        {
            await ErrorAsync(await client.GetAsync(path, Token), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        }

        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=expired");
        await ErrorAsync(await client.GetAsync(FileUrl, Token), HttpStatusCode.Unauthorized, "SESSION_EXPIRED");
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        await ErrorAsync(await client.GetAsync("/api/access/users", Token), HttpStatusCode.Forbidden, "FORBIDDEN");
        using var image = await client.GetAsync(FileUrl, Token);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", image.Content.Headers.ContentDisposition?.DispositionType);
        // Antiforgery applies its own cache directives on response start. Compare the
        // final headers to the ordinary pipeline, not just the controller assignment.
        await using var baseline = await FrontendTestHost.StartAsync(null);
        using var ordinary = baseline.Browser();
        ordinary.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        using var original = await ordinary.GetAsync(FileUrl, Token);
        Assert.Equal(HttpStatusCode.OK, original.StatusCode);
        Assert.Equal(original.Headers.CacheControl, image.Headers.CacheControl);
        Assert.True(image.Headers.CacheControl?.NoCache);
        Assert.True(image.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", image.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(new byte[] { 1, 2, 3 }, await image.Content.ReadAsByteArrayAsync(Token));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task CsrfAndUnsupportedMethodsNeverReturnHtml(string method)
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        using var api = new HttpRequestMessage(new HttpMethod(method), "/api/auth/me");
        await ErrorAsync(await client.SendAsync(api, Token), HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        using var navigation = new HttpRequestMessage(new HttpMethod(method), "/orders/new");
        await ErrorAsync(await client.SendAsync(navigation, Token), HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED");
        await ErrorAsync(await client.GetAsync("/api/auth/login", Token), HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED");
    }

    [Fact]
    public async Task AnonymousMethodRejectionStillRunsAuthenticationAndCsrfFirst()
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        await ErrorAsync(await client.PostAsync("/api/unknown", null, Token), HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        await ErrorAsync(await client.PostAsync("/projects", null, Token), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ErrorAsync(await client.GetAsync("/api/auth/login", Token), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task AnonymousCsrfBootstrapLoginCookieAndRateLimitRemainEffective()
    {
        await using var app = await FrontendTestHost.StartAsync(App);
        using var client = app.Browser();
        var input = new { username = "synthetic", password = "not-a-credential" };
        await ErrorAsync(await client.PostAsJsonAsync("/api/auth/login", input, Token), HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        using var bootstrap = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.NoContent, bootstrap.StatusCode);
        var csrf = SecureCookie(bootstrap, AccessCookies.CsrfCookieName);
        client.DefaultRequestHeaders.Add("Cookie", csrf);
        client.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, bootstrap.Headers.GetValues(AccessCookies.CsrfHeaderName).Single());
        using var login = await client.PostAsJsonAsync("/api/auth/login", input, Token);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("application/json", login.Content.Headers.ContentType?.MediaType);
        SecureCookie(login, AccessCookies.SessionName);
        await ErrorAsync(await client.PostAsJsonAsync("/api/auth/login", input, Token), HttpStatusCode.TooManyRequests, "LOGIN_RATE_LIMITED");
    }

    private static string SecureCookie(HttpResponseMessage response, string name)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(name + "=", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        return cookie.Split(';')[0];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HealthEndpointsKeepTheirContracts(bool ready)
    {
        await using var app = await FrontendTestHost.StartAsync(App, ready: ready);
        using var client = app.Browser();
        using var live = await client.GetAsync("/health/live", Token);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal("application/json", live.Content.Headers.ContentType?.MediaType);
        Assert.Empty((await live.Content.ReadFromJsonAsync<HealthResponse>(Token))!.Checks);
        using var response = await client.GetAsync("/health/ready", Token);
        Assert.Equal(ready ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var check = Assert.Single((await response.Content.ReadFromJsonAsync<HealthResponse>(Token))!.Checks);
        Assert.Equal("synthetic", check.Name);
        Assert.Equal(ready ? "Healthy" : "Unhealthy", check.Status);
    }

    private static async Task ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            var body = await response.Content.ReadAsStringAsync(Token);
            Assert.DoesNotContain(Index, body, StringComparison.Ordinal);
            Assert.DoesNotContain(Secret, body, StringComparison.Ordinal);
            Assert.DoesNotContain(ErrorProbeController.ExceptionSentinel, body, StringComparison.Ordinal);
            Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ApiError>(Token))?.Code);
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public async Task OrdinaryNonRehearsalFallbackDoesNotSelectThePackage(string environment)
    {
        await using var app = await FrontendTestHost.StartAsync(null, environment);
        using var client = app.Browser();
        await ErrorAsync(await client.GetAsync("/projects", Token), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public void MissingPackageCannotFallBackToRehearsal()
    {
        var dist = Directory.CreateDirectory(Path.Combine(root.FullName, "frontend/dist"));
        File.WriteAllText(Path.Combine(dist.FullName, "index.html"), Secret);
        var content = Path.Combine(root.FullName, "backend/src/Lithograph.Api");
        Assert.Equal(dist.FullName, RehearsalHost.FrontendDirectory(content));
        File.Delete(Path.Combine(Web, "index.html"));
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Directory.Delete(Web, recursive: true);
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Assert.False(Directory.Exists(Web));
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load("app"));
    }

    [Fact]
    public void RejectsRedirectedAssetDirectoryAndHardLinkedAssetEvenWithMatchingBytes()
    {
        var assets = Path.Combine(Web, "assets");
        var moved = Path.Combine(Web, "moved");
        Directory.Move(assets, moved);
        Link("mklink /J assets moved");
        try
        {
            Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        }
        finally
        {
            Directory.Delete(assets);
        }

        Directory.Move(moved, assets);
        Link(@"mklink /H second.js assets\main.js");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));

        void Link(string command)
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c " + command)
            {
                WorkingDirectory = Web,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            Assert.NotNull(process);
            Assert.True(process.WaitForExit(10000));
            Assert.Equal(0, process.ExitCode);
        }
    }

    [Fact]
    public void MissingOrContradictoryChecksumsAndInvalidIndexAreRejected()
    {
        var sums = Path.Combine(root.FullName, "SHA256SUMS");
        File.AppendAllText(sums, $"{new string('0', 64)}  app/wwwroot/assets/main.js\n");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        File.Delete(sums);
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        foreach (var html in new[] { "<html>invalid</html>", Index + "<script>inline()</script>",
                     Index + """<link href="https://synthetic.invalid/other.css">""" })
        {
            File.WriteAllText(Path.Combine(Web, "index.html"), html);
            Seal("index.html", "assets/main.js", "assets/site.css");
            Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        }
    }

    [Fact]
    public void RefusesDamagedOrUnsafeInventoriesAndChangedFiles()
    {
        File.WriteAllText(Path.Combine(Web, "private.json"), Secret);
        Seal("index.html", "assets/main.js", "assets/site.css", "private.json");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Seal("index.html", "assets/main.js", "assets/site.css", "assets/../assets/main.js");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Seal("index.html", "assets/main.js", "assets/site.css", "assets/main.js");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Seal("index.html", "assets/site.css");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        Seal("index.html", "assets/main.js", "assets/site.css");
        File.WriteAllText(Path.Combine(Web, "assets/main.js"), Secret);
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
        File.WriteAllText(Path.Combine(root.FullName, "release-manifest.json"), "{");
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(App));
    }
}
