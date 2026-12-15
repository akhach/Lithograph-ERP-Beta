using System.Net;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.IntegrationTests;

public sealed class OfficeHealthHttpTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly OfficeLifecycleScenario s = new();
    private readonly FrontendTestHost.SyntheticAccess access = new();
    private Action<HttpContext>? transport;
    private int dispatches;

    private async Task<WebApplication> StartAsync()
    {
        var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: s.Lifecycle, transport: context =>
        {
            // TestServer does not supply the original wire target. Supply it explicitly
            // for these literal paths; malformed/absent targets are tested separately.
            var feature = context.Features.Get<IHttpRequestFeature>()!;
            if (string.IsNullOrEmpty(feature.RawTarget))
            {
                feature.RawTarget = context.Request.Path + context.Request.QueryString;
            }

            transport?.Invoke(context);
        });
        app.Use(async (context, next) =>
        {
            dispatches++;
            await next(context);
        });
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        await s.Lifecycle.StartAsync(Token);
        return app;
    }

    private static HttpClient Client(WebApplication app)
    {
        var client = app.Browser();
        client.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=director-session; {AccessCookies.CsrfCookieName}={Sentinel}");
        client.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, Sentinel);
        return client;
    }

    private void NoOrdinaryWork()
    {
        Assert.Equal(0, dispatches);
        Assert.Equal((0, 0, 0, 0, 0, 0), (access.SessionChecks, access.FileReads, access.SetupCalls,
            access.LoginCalls, access.LogoutCalls, access.StatusCalls));
    }

    private async Task CheckAsync(HttpClient client, bool ready)
    {
        var probes = s.Observations.Values.Sum();
        foreach (var live in new[] { true, false })
        {
            using var response = await client.GetAsync(live ? HealthEndpoints.LivenessPath : HealthEndpoints.ReadinessPath, Token);
            Assert.Equal(live || ready ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(live ? "live" : ready ? "ready" : "unavailable", await response.Content.ReadAsStringAsync(Token));
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.False(response.Headers.Contains(AccessCookies.CsrfHeaderName));
            foreach (var detail in new[] { Sentinel, CertificateId, Address, "director-session", "synthetic.invalid" })
            {
                Assert.DoesNotContain(detail, response.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.Equal(probes, s.Observations.Values.Sum());
        NoOrdinaryWork();
    }

    [Fact]
    public async Task DuplicateGuardCannotSelectAnotherRun()
    {
        await using var app = FrontendTestHost.BuildApi("Office", lifecycle: s.Lifecycle);
        var other = new OfficeLifecycleScenario();
        Assert.Throws<InvalidOperationException>(() => app.UseOfficeHttps(new(other.Lifecycle)));
        Assert.Empty(other.Observations);
        Assert.Empty(s.Observations);
    }

    [Fact]
    public async Task StatusDoesNotProbeAuthorizeOrValidateSessionsEvenDuringRecovery()
    {
        await using var app = await StartAsync();
        using var client = Client(app);
        await CheckAsync(client, false);
        Assert.Empty(s.Observations);
        await s.Lifecycle.PollAsync();
        await CheckAsync(client, false);
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        await CheckAsync(client, true);
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        s.Clock.Advance(30);
        await s.Lifecycle.PollAsync();
        for (var i = 0; i < 5; i++)
        {
            await CheckAsync(client, false);
        }

        foreach (var path in new[] { "/", "/api/auth/me", "/api/files/11111111-1111-4111-8111-111111111111/content" })
        {
            using var response = await client.GetAsync(path, Token);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }

        NoOrdinaryWork();
        s.DatabaseStatus = DependencyAvailability.Available;
        s.FreeBytes = 200;
        s.Clock.Advance(30);
        await s.Lifecycle.PollAsync();
        await CheckAsync(client, false);
        s.Clock.Advance(30);
        await s.Lifecycle.PollAsync();
        Assert.Equal(BusinessAvailability.Warning, s.Lifecycle.Readiness.Availability);
        await CheckAsync(client, true);
        s.Clock.Advance(60);
        await CheckAsync(client, false);
        Assert.Equal(ReadinessIssue.Stale, s.Lifecycle.Readiness.Issue);
        await s.Lifecycle.StopAsync();
        using var stopped = await client.GetAsync(HealthEndpoints.ReadinessPath, Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, stopped.StatusCode);
        NoOrdinaryWork();
    }

    [Fact]
    public async Task FailedReadIsSanitizedEvenWithCookieAndDiagnosticCapture()
    {
        await using var app = await StartAsync();
        using var client = Client(app);
        using var logs = new LogCapture();
        app.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        await s.Lifecycle.PollAsync();
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        s.Observe = (_, _) => throw new IOException(Connection + CertificateId);
        s.Clock.Advance(30);
        await s.Lifecycle.PollAsync();
        Assert.Equal(ReadinessIssue.Provider, s.Lifecycle.Readiness.Issue);
        await CheckAsync(client, false);
        var captured = logs.Snapshot();
        Assert.NotEmpty(captured);
        foreach (var detail in new[] { Sentinel, Connection, CertificateId, "director-session", Address, s.Target.ArtworkPath })
        {
            Assert.DoesNotContain(captured, text => text.Contains(detail, StringComparison.Ordinal));
        }

        await s.Lifecycle.StopAsync();
    }

    [Theory]
    [InlineData("http")]
    [InlineData("host")]
    [InlineData("interface")]
    [InlineData("port")]
    [InlineData("forwarded")]
    [InlineData("forwarded-https")]
    [InlineData("origin")]
    [InlineData("expired")]
    [InlineData("trust")]
    [InlineData("path-base")]
    [InlineData("ambiguous-target")]
    [InlineData("missing-target")]
    [InlineData("selected-endpoint")]
    public async Task NoAnonymousResponseForInvalidTransportOrAmbiguousRoute(string problem)
    {
        await using var app = await StartAsync();
        using var client = Client(app);
        await s.Lifecycle.PollAsync();
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        if (problem == "expired")
        {
            s.Clock.UtcOffset = TimeSpan.FromDays(45);
        }
        else if (problem == "trust")
        {
            s.Https = _ => new(ValidHttps with { Matches = [Certificate with { TrustPolicySatisfied = false }] });
            for (var tick = 0; tick < 10; tick++)
            {
                s.Clock.Advance(30);
                await s.Lifecycle.PollAsync();
            }
        }

        transport = context =>
        {
            switch (problem)
            {
                case "http": context.Request.Scheme = "http"; break;
                case "host": context.Request.Headers.Host = "other.invalid"; break;
                case "interface": context.Connection.LocalIpAddress = IPAddress.Loopback; break;
                case "port": context.Connection.LocalPort = 8443; break;
                case "forwarded": context.Request.Headers["Forwarded"] = "proto=https"; break;
                case "forwarded-https":
                    context.Request.Scheme = "http";
                    context.Request.Headers["X-Forwarded-Proto"] = "https";
                    break;
                case "origin": context.Request.Headers.Origin = "https://other.invalid"; break;
                case "path-base": context.Request.PathBase = "/alternate"; break;
                case "ambiguous-target": context.Features.Get<IHttpRequestFeature>()!.RawTarget = "/health/%6cive"; break;
                case "missing-target": context.Features.Get<IHttpRequestFeature>()!.RawTarget = ""; break;
                case "selected-endpoint":
                    context.SetEndpoint(new Microsoft.AspNetCore.Http.Endpoint(_ => throw new InvalidOperationException(), null, "other"));
                    break;
            }
        };
        foreach (var path in new[] { HealthEndpoints.LivenessPath, HealthEndpoints.ReadinessPath })
        {
            using var response = await client.GetAsync(path, Token);
            Assert.False(response.IsSuccessStatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        NoOrdinaryWork();
        await s.Lifecycle.StopAsync();
    }

    [Theory]
    [InlineData("POST", "/health/ready")]
    [InlineData("HEAD", "/health/live")]
    [InlineData("OPTIONS", "/health/live")]
    [InlineData("DELETE", "/health/ready")]
    [InlineData("GET", "/health")]
    [InlineData("GET", "/HEALTH/live")]
    [InlineData("GET", "/health/live/")]
    [InlineData("GET", "/health//ready")]
    [InlineData("GET", "/health/ready?details=1")]
    [InlineData("GET", "/health/live/api/auth/me")]
    [InlineData("GET", "/health/ready/assets/file.js")]
    [InlineData("GET", "/health/ready;other")]
    public async Task ReservedPathsCannotReachFallbackOrBusinessDispatch(string method, string path)
    {
        await using var app = await StartAsync();
        using var client = Client(app);
        await s.Lifecycle.PollAsync();
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
        NoOrdinaryWork();
        await s.Lifecycle.StopAsync();
    }
}
