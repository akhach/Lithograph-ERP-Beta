using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.IntegrationTests;

public sealed class OfficeHttpsHttpTests
{
    private const string FileUrl = "/api/files/00000000-0000-4000-8000-000000000001/content";
    private static readonly object Input = new { username = "synthetic", password = Sentinel };
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly OfficeLifecycleScenario scenario = new();
    private readonly FrontendTestHost.SyntheticAccess access = new();
    private Action<HttpContext>? transport;

    private async Task<WebApplication> StartAsync()
    {
        var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: scenario.Lifecycle,
            transport: context => transport?.Invoke(context));
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await scenario.Lifecycle.StartAsync(Token)).State);
        await scenario.Lifecycle.PollAsync();
        Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
        return app;
    }

    [Theory]
    [InlineData("http")]
    [InlineData("forwarded")]
    [InlineData("claimed-https")]
    [InlineData("claimed-host")]
    [InlineData("claimed-port")]
    [InlineData("alternate-host")]
    [InlineData("ip-host")]
    [InlineData("missing-host")]
    [InlineData("two-hosts")]
    [InlineData("authority")]
    [InlineData("absolute-target")]
    [InlineData("trailing-dot")]
    [InlineData("wrong-port")]
    [InlineData("cross-origin")]
    [InlineData("duplicate-origin")]
    [InlineData("opaque-origin")]
    [InlineData("insecure-origin")]
    [InlineData("origin-port")]
    [InlineData("local-port")]
    [InlineData("local-address")]
    [InlineData("unknown-interface")]
    [InlineData("mapped")]
    public async Task InvalidTransportOrAuthorityNeverReachesSessionOrOperations(string problem)
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        // Start with an authenticated Director and a matching, real antiforgery token.
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        var sessions = access.SessionChecks;
        Assert.True(sessions > 0);
        var prefix = problem is "http" or "claimed-https" ? "http://synthetic.invalid" : "";

        transport = context =>
        {
            var headers = context.Request.Headers;
            switch (problem)
            {
                case "http": break;
                case "forwarded": headers["Forwarded"] = "proto=https;host=synthetic.invalid"; break;
                case "claimed-https": headers["X-Forwarded-Proto"] = "https"; break;
                case "claimed-host":
                    headers.Host = "other.invalid";
                    headers["x-forwarded-host"] = "synthetic.invalid";
                    break;
                case "claimed-port": headers["X-Forwarded-Port"] = "443"; break;
                case "alternate-host": headers.Host = Sentinel + ".invalid"; break;
                case "ip-host": headers.Host = Address; break;
                case "missing-host": headers.Remove("Host"); break;
                case "two-hosts": headers.Append("Host", "other.invalid"); break;
                case "authority": headers[":authority"] = "other.invalid"; break;
                case "absolute-target": context.Features.Get<IHttpRequestFeature>()!.RawTarget = "https://other.invalid/"; break;
                case "trailing-dot": headers.Host = "synthetic.invalid."; break;
                case "wrong-port": headers.Host = "synthetic.invalid:8443"; break;
                case "cross-origin": headers.Origin = "https://other.invalid"; break;
                case "duplicate-origin": headers.Origin = new[] { "https://synthetic.invalid", "https://other.invalid" }; break;
                case "opaque-origin": headers.Origin = "null"; break;
                case "insecure-origin": headers.Origin = "http://synthetic.invalid"; break;
                case "origin-port": headers.Origin = "https://synthetic.invalid:8443"; break;
                case "local-port": context.Connection.LocalPort = 8443; break;
                case "local-address": context.Connection.LocalIpAddress = IPAddress.Parse("192.168.20.14"); break;
                case "unknown-interface": context.Connection.LocalIpAddress = null; break;
                case "mapped": context.Connection.LocalIpAddress = IPAddress.Parse(Address).MapToIPv6(); break;
                default: throw new InvalidOperationException();
            }
        };

        foreach (var path in new[] { "/api/auth/me", FileUrl, "/api/auth/login", "/api/auth/setup", "/api/auth/logout" })
        {
            using var response = path is FileUrl or "/api/auth/me"
                ? await client.GetAsync(prefix + path, Token)
                : await client.PostAsJsonAsync(prefix + path, Input, Token);
            Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.ServiceUnavailable);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.False(response.Headers.Contains(AccessCookies.CsrfHeaderName));
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
            foreach (var detail in new[] { Sentinel, CertificateId, Address, "synthetic.invalid" })
            {
                Assert.DoesNotContain(detail, response.Headers.ToString(), StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.Equal(sessions, access.SessionChecks);
        Assert.Equal((0, 0, 0, 0), (access.FileReads, access.LoginCalls, access.LogoutCalls, access.SetupCalls));
        await scenario.Lifecycle.StopAsync();
    }

    [Fact]
    public async Task NonDefaultPortMustMatchBothTransportAndAuthority()
    {
        scenario.Https = _ => new(ValidHttps with
        {
            Endpoints = [OfficeLifecycleScenario.Endpoint with { Origin = "https://synthetic.invalid:8443", Port = 8443 }],
            Binding = Binding with { Port = 8443 },
        });
        await using var app = await StartAsync();
        using var client = app.Browser();
        client.BaseAddress = new Uri("https://synthetic.invalid:8443");
        using var mismatch = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, mismatch.StatusCode);
        transport = context => context.Connection.LocalPort = 8443;
        using var valid = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.NoContent, valid.StatusCode);
        client.DefaultRequestHeaders.Host = "synthetic.invalid";
        using var omitted = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, omitted.StatusCode);
        await scenario.Lifecycle.StopAsync();
    }

    [Fact]
    public async Task SameOriginCookiesRemainHostOnlyAndCsrfIsBoundToIdentityThroughLogout()
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        client.DefaultRequestHeaders.Host = "SYNTHETIC.invalid:443";
        client.DefaultRequestHeaders.Add("Origin", "https://synthetic.invalid");
        await ForbiddenAsync(client, "login", "CSRF_VALIDATION_FAILED");
        await ForbiddenAsync(client, "setup", "CSRF_VALIDATION_FAILED");
        using var csrf = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.NoContent, csrf.StatusCode);
        var csrfCookie = Cookie(csrf, AccessCookies.CsrfCookieName);
        var anonymousToken = csrf.Headers.GetValues(AccessCookies.CsrfHeaderName).Single();
        client.DefaultRequestHeaders.Add("Cookie", csrfCookie);
        client.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, anonymousToken);
        using var login = await client.PostAsJsonAsync("/api/auth/login", Input, Token);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var session = Cookie(login, AccessCookies.SessionName);
        using var limited = await client.PostAsJsonAsync("/api/auth/login", Input, Token);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        using var restored = app.Browser();
        restored.DefaultRequestHeaders.Add("Cookie", $"{csrfCookie}; {session}");
        var user = await restored.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", Token);
        Assert.Equal("synthetic", user?.Username);
        using var denied = await restored.GetAsync("/api/access/users", Token);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        restored.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, anonymousToken);
        await ForbiddenAsync(restored, "logout", "CSRF_VALIDATION_FAILED");
        Assert.Equal(0, access.LogoutCalls);
        restored.DefaultRequestHeaders.Remove(AccessCookies.CsrfHeaderName);
        restored.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, login.Headers.GetValues(AccessCookies.CsrfHeaderName).Single());
        await ForbiddenAsync(restored, "setup", "FORBIDDEN");
        using var logout = await restored.PostAsJsonAsync("/api/auth/logout", new { }, Token);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(AccessCookies.SessionName + "=", Cookie(logout, AccessCookies.SessionName));
        Assert.Equal((1, 1, 0), (access.LoginCalls, access.LogoutCalls, access.SetupCalls));
        await scenario.Lifecycle.StopAsync();
    }

    private static async Task ForbiddenAsync(HttpClient client, string action, string code)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/" + action, Input, Token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    private static string Cookie(HttpResponseMessage response, string name)
    {
        var value = response.Headers.GetValues("Set-Cookie").Single(s => s.StartsWith(name + "=", StringComparison.Ordinal));
        Assert.Contains("; secure", value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=lax", value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; path=/", value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", value, StringComparison.OrdinalIgnoreCase);
        return value.Split(';')[0];
    }
}
