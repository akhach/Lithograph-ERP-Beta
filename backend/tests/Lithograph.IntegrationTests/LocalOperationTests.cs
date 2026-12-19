using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Lithograph.Api.Hosting;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.People;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Lithograph.Infrastructure.OfficeEnvironment;

namespace Lithograph.IntegrationTests;

// Real local web composition with TestServer, synthetic dispatcher and supplied
// module responses. No native dispatch, machine readers, sockets or database.
public sealed class LocalOperationTests : IHostLifetime, IOfficeInitializationReader, IDirectorMembership, IAccountAdministration
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly OfficeLifecycleScenario scenario = OfficeLifecycleScenario.SinglePc();
    private readonly FrontendTestHost.SyntheticAccess access = new();
    private IPAddress peer = IPAddress.Loopback;

    [Fact]
    public void OnlyExactServiceInvocationAndCleanSelectionCanReachLocalComposition()
    {
        string[] args = ["--local-service", @"X:\LithographOffice", OfficeLifecycleScenario.Digest];
        Assert.True(LocalServiceHost.Selected(args, true, Local, Local, ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT"]));
        Assert.False(LocalServiceHost.Selected(args, false, Local, Local, []));
        Assert.False(LocalServiceHost.Selected([.. args, "--urls=http://*:8000"], true, Local, Local, []));
        foreach (var key in new[] { "PGOPTIONS", "ASPNETCORE_URLS", "DOTNET_STARTUP_HOOKS" })
        {
            Assert.False(LocalServiceHost.Selected(args, true, Local, Local, [key]));
        }
        foreach (var other in new[] { null, "", "Office", "Testing", "localoperation", "LocalOperation " })
        {
            Assert.False(LocalServiceHost.Selected(args, true, Local, other, []));
            Assert.False(LocalServiceHost.Selected(args, true, other, Local, []));
        }
        Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(
            WebApplication.CreateEmptyBuilder(new() { EnvironmentName = Local })));
    }

    [Fact]
    public async Task NoStartupWritersOrUnverifiedResourceFallback()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        await using var installation = new LocalInstallation(@"X:\LithographOffice", OfficeLifecycleScenario.Digest);
        var services = new ServiceCollection();
        installation.Register(services);
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IHostedService));
        Assert.Contains(services, d => d.ServiceType == typeof(IAccountAdministration));
        Assert.Contains(services, d => d.ServiceType == typeof(IOfficeInitializationReader));
        await using var provider = services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<DatabaseOptions>>().Value);
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<FileStorageOptions>>().Value);
    }

    internal async Task<WebApplication> StartAsync(string path)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var release = Path.GetDirectoryName(path)!;
        scenario.Boundaries = scenario.Boundaries with { Release = release };
        var run = new OfficeServiceRun(scenario.Lifecycle);
        var builder = LocalServiceHost.Builder(path);
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<ISessionValidator>(access);
        builder.Services.AddSingleton<IAccessService>(access);
        builder.Services.AddSingleton<IEmployeeIdentity>(access);
        builder.Services.AddSingleton<IOfficeInitializationReader>(this);
        builder.Services.AddSingleton<IDirectorMembership>(this);
        builder.Services.AddSingleton<IAccountAdministration>(this);
        builder.Services.AddScoped<ICallerAccess, FrontendTestHost.SyntheticCaller>();
        OfficeServiceHost.ConfigureLifetime(builder, run, new MemoryStream(), release, path, Local,
            new(this, () => throw new InvalidOperationException(), _ => { }), monitor: true, async token =>
            {
                Assert.Null(scenario.Lifecycle.TryAdmit());
                await run.PollAsync().WaitAsync(token);
                Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
            });
        var app = builder.Build();
        app.Use((context, next) =>
        {
            context.Connection.LocalIpAddress = IPAddress.Loopback;
            context.Connection.RemoteIpAddress = peer;
            context.Connection.LocalPort = 443;
            return next(context);
        });
        app.UseOfficeHttps(run);
        var manifest = await File.ReadAllBytesAsync(Path.Combine(release, "release-manifest.json"), Token);
        Program.MapApplication(app, path, Convert.ToHexStringLower(SHA256.HashData(manifest)));
        await app.StartAsync(Token);
        Assert.Empty(app.Services.GetServices<ILoggerProvider>());
        Assert.False(app.Services.GetRequiredService<WorkTrackingPilot>().Enabled);
        return app;
    }

    internal static HttpClient Browser(WebApplication app)
    {
        var client = app.Browser();
        client.BaseAddress = new(LocalOrigin);
        return client;
    }

    [Fact]
    public async Task PinnedLocalOriginProtectsTheWholePackageBeforeSessionHandling()
    {
        using var package = new PackagedFrontendTests();
        Assert.Throws<InvalidOperationException>(() => PackagedFrontendFiles.Load(package.App, OfficeLifecycleScenario.Digest));
        await using var app = await StartAsync(package.App);
        using var client = Browser(app);
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=director-session");
        foreach (var path in new[] { "/", "/assets/main.js", "/api/auth/me", "/api/system-status", "/api/finance/accounts" })
        {
            foreach (var origin in new[] { "http://lithograph.localhost", "https://localhost", "https://lithograph.localhost:444" })
            {
                using var response = await client.GetAsync(origin + path, Token);
                Assert.False(response.IsSuccessStatusCode);
                Assert.False(response.Headers.Contains("Set-Cookie"));
            }
            peer = IPAddress.Parse("192.168.1.100");
            using var remote = await client.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.BadRequest, remote.StatusCode);
            peer = IPAddress.Loopback;
        }
        using var missing = await client.PostAsJsonAsync("/api/auth/logout", new { }, Token);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        foreach (var header in new[] { ("Origin", "https://other.invalid"), ("Forwarded", "proto=https"), ("Sec-Fetch-Site", "cross-site") })
        {
            client.DefaultRequestHeaders.Add(header.Item1, header.Item2);
            using var rejected = await client.GetAsync("/api/auth/me", Token);
            Assert.False(rejected.IsSuccessStatusCode);
            client.DefaultRequestHeaders.Remove(header.Item1);
        }
        Assert.Equal(0, access.SessionChecks);
        await app.StopAsync(Token);
        Assert.Null(scenario.Lifecycle.TryAdmit());
    }

    [Fact]
    public async Task NormalFinancialAuthorizationAndDiagnosticsWithoutHttpSetupOrTestingReports()
    {
        using var package = new PackagedFrontendTests();
        await using var app = await StartAsync(package.App);
        using var director = Browser(app);
        using var employee = Browser(app);
        director.DefaultRequestHeaders.Add("Origin", LocalOrigin);
        using var csrf = await director.PostAsJsonAsync("/api/auth/logout", new { }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, csrf.StatusCode);
        Assert.Equal(0, access.LogoutCalls);
        using var status = await director.GetAsync("/api/auth/setup-status", Token);
        Assert.False((await status.Content.ReadFromJsonAsync<SetupStatusResponse>(Token))!.RequiresSetup);
        await OfficeSetupHttpTests.BootstrapAsync(director, "director-session");
        await OfficeSetupHttpTests.BootstrapAsync(employee, "valid");
        using var opening = await director.GetAsync("/settings/business-initialization", Token);
        Assert.Equal(HttpStatusCode.OK, opening.StatusCode);
        Assert.Equal("text/html", opening.Content.Headers.ContentType?.MediaType);
        var me = await director.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", Token);
        Assert.True(me!.LocalFinancialOpening);
        Assert.DoesNotContain("finance.view_salary", me.Permissions);
        using var setup = await director.PostAsJsonAsync("/api/auth/setup", new { password = OfficeLifecycleScenario.Sentinel }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, setup.StatusCode);
        Assert.Equal(0, access.SetupCalls);
        foreach (var path in new[] { "/api/finance/accounts", "/api/system-status" })
        {
            using var allowed = await director.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
            using var denied = await employee.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        foreach (var path in new[] { "/api/reports/allocated-purchase-costs", "/api/reports/allocated-cost-templates",
                     "/reports/pilot-designer", "/dev/components" })
        {
            using var absent = await director.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        }
        using var logout = await director.PostAsJsonAsync("/api/auth/logout", new { }, Token);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("secure", logout.Headers.GetValues("Set-Cookie").First(), StringComparison.OrdinalIgnoreCase);
        await app.StopAsync(Token);
    }

    Task IHostLifetime.WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    Task IHostLifetime.StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public async ValueTask<(InstallationPrerequisites, OfficeInitializationFacts?)> ReadAsync(CancellationToken token) =>
        (InstallationPrerequisites.VerifiedThroughSchema, await scenario.Initialization(token));
    public Task<bool> IsActiveDirectorAsync(Guid userId, CancellationToken token) => Task.FromResult(userId == FrontendTestHost.DirectorId);
    public Task<AccountListResponse> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken token)
        => Task.FromResult(new AccountListResponse([], "AMD", "0", page, pageSize, 0));
    public Task<AccountResponse> ReadAsync(Caller actor, Guid id, CancellationToken token) => throw new NotSupportedException();
    public Task<AccountResponse> CreateAsync(Caller actor, AccountInput input, Guid key, CancellationToken token) => throw new NotSupportedException();
    public Task<AccountResponse> ResolveAsync(Caller actor, Guid key, CancellationToken token) => throw new NotSupportedException();
    public Task<AccountHistoryResponse> HistoryAsync(Caller actor, Guid id, int page, int size, CancellationToken token) => throw new NotSupportedException();
}
