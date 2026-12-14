using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Api.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Lithograph.IntegrationTests;

public sealed class OfficeSetupHttpTests
{
    private const string Input = "synthetic-password-sentinel";
    private const string ProtectedDetail = "synthetic-provisioning-sentinel";
    private const string Setup = "/api/auth/setup";
    private const string Status = "/api/auth/setup-status";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly OfficeInitializationFacts Initialized = new(
        ProvisioningEvidence.Existing, AccessInitialization.Initialized, 2, 1, SetupCompletion.Committed);
    private static readonly OfficeInitializationFacts Fresh = new(
        ProvisioningEvidence.ConfirmedNew, AccessInitialization.RowAbsent, 0, 0, SetupCompletion.NoOutstandingAttempt);

    private sealed class Reader(OfficeInitializationFacts? facts) : IOfficeInitializationReader
    {
        internal int Reads { get; private set; }
        internal InstallationPrerequisites Prerequisites { get; init; } = InstallationPrerequisites.VerifiedThroughSchema;
        internal bool Throw { get; init; }

        public ValueTask<(InstallationPrerequisites, OfficeInitializationFacts?)> ReadAsync(CancellationToken cancellationToken)
        {
            Reads++;
            if (Throw)
            {
                throw new InvalidOperationException(ProtectedDetail);
            }

            return ValueTask.FromResult((Prerequisites, facts));
        }
    }

    private static async Task<WebApplication> ApiAsync(FrontendTestHost.SyntheticAccess access, Reader? reader,
        string environment = "Office", bool loopback = false)
    {
        // Same in-memory middleware as D2b, but no frontend mapping, infrastructure or profile configuration.
        var app = FrontendTestHost.BuildApi(environment, access: access, initialization: reader);
        if (loopback)
        {
            app.Use((context, next) =>
            {
                context.Connection.LocalIpAddress = IPAddress.Loopback;
                context.Connection.RemoteIpAddress = IPAddress.Loopback;
                return next(context);
            });
        }

        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        return app;
    }

    [Fact]
    public async Task MissingCsrfStillFailsBeforeSetup()
    {
        var access = new FrontendTestHost.SyntheticAccess();
        await using var app = await ApiAsync(access, null);
        using var client = app.Browser();
        using var response = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "CSRF_VALIDATION_FAILED");
        Assert.Equal(0, access.SetupCalls);
        Assert.Equal(0, access.LoginCalls);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("valid", false)]
    [InlineData("director-session", false)]
    [InlineData(null, true)]
    [InlineData("director-session", true)]
    public async Task ValidCsrfSessionAndOriginCanNeverAuthorizeOfficeSetup(string? session, bool loopback)
    {
        var access = new FrontendTestHost.SyntheticAccess { RequiresSetup = true };
        var reader = new Reader(Fresh);
        await using var app = await ApiAsync(access, reader, loopback: loopback);
        using var client = app.Browser();
        if (loopback)
        {
            client.BaseAddress = new Uri("https://localhost");
        }

        await BootstrapAsync(client, session);
        if (session is not null)
        {
            var user = await client.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", Token);
            Assert.NotNull(user);
            Assert.Equal(session == "director-session", user.Roles.Contains(DirectorRole.Name));
            Assert.Equal(session == "director-session", user.Permissions.Contains(PermissionCatalog.AdministerUsers.Code));
        }

        using var response = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        await AssertErrorAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(0, reader.Reads);
        Assert.Equal(0, access.StatusCalls);
        Assert.Equal(0, access.SetupCalls);
        Assert.Equal(0, access.LoginCalls);
    }

    [Fact]
    public async Task UnknownUninitializedAndInconsistentInstallationsNeverInviteHttpSetup()
    {
        Reader?[] failures =
        [
            null, new(null), new(Fresh), new(Fresh with { Provisioning = ProvisioningEvidence.Unknown }),
            new(Initialized with { ActiveProtectedDirectorCount = 0 }),
            new(Initialized with { State = AccessInitialization.Partial }),
            new(Initialized with { State = AccessInitialization.Uninitialized }),
            new(Initialized with { Completion = SetupCompletion.Uncertain }),
            new(Initialized) { Prerequisites = InstallationPrerequisites.PairingFailed },
            new(Initialized) { Prerequisites = InstallationPrerequisites.Rejected },
            new(Initialized) { Throw = true },
        ];
        foreach (var reader in failures)
        {
            var access = new FrontendTestHost.SyntheticAccess { RequiresSetup = true };
            await using var app = await ApiAsync(access, reader);
            using var client = app.Browser();
            await BootstrapAsync(client);
            using var status = await client.GetAsync(Status, Token);
            await AssertErrorAsync(status, HttpStatusCode.ServiceUnavailable, "HTTP_ERROR");
            using var setup = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
            await AssertErrorAsync(setup, HttpStatusCode.Forbidden, "FORBIDDEN");
            if (reader is not null)
            {
                Assert.Equal(1, reader.Reads);
            }

            Assert.Equal(0, access.StatusCalls);
            Assert.Equal(0, access.SetupCalls);
            Assert.Equal(0, access.LoginCalls);
        }
    }

    [Fact]
    public async Task ReaderFailureAndRejectedPasswordDoNotReachApplicationLogs()
    {
        var access = new FrontendTestHost.SyntheticAccess();
        using var logs = new LogCapture();
        await using var app = await ApiAsync(access, new Reader(null) { Throw = true });
        app.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        using var client = app.Browser();
        await BootstrapAsync(client);
        using var status = await client.GetAsync(Status, Token);
        await AssertErrorAsync(status, HttpStatusCode.ServiceUnavailable, "HTTP_ERROR");
        using var setup = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        await AssertErrorAsync(setup, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(0, access.SetupCalls);
        Assert.Equal(0, access.LoginCalls);
        var messages = logs.Snapshot();
        Assert.NotEmpty(messages);
        Assert.DoesNotContain(messages, message => message.Contains(Input, StringComparison.Ordinal)
            || message.Contains(ProtectedDetail, StringComparison.Ordinal));
    }

    [Fact]
    public async Task InitializedOfficeSupportsLoginAndSessionRestorationButNotSetup()
    {
        var reader = new Reader(Initialized);
        var access = new FrontendTestHost.SyntheticAccess { RequiresSetup = true };
        await using var app = await ApiAsync(access, reader);
        using var client = app.Browser();
        await BootstrapAsync(client);
        await AssertInitializedAsync(client);
        using var anonymous = await client.GetAsync("/api/auth/me", Token);
        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        using var setup = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        await AssertErrorAsync(setup, HttpStatusCode.Forbidden, "FORBIDDEN");

        using var login = await client.PostAsJsonAsync("/api/auth/login", new { username = "synthetic", password = Input }, Token);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(AccessCookies.SessionName + "=", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        using var restored = app.Browser();
        await BootstrapAsync(restored, cookie.Split(';')[0].Split('=')[1]);
        await AssertInitializedAsync(restored);
        var user = await restored.GetFromJsonAsync<CurrentUserResponse>("/api/auth/me", Token);
        Assert.Equal("synthetic", user?.Username);
        Assert.Equal(2, reader.Reads);
        Assert.Equal(0, access.StatusCalls);
        Assert.Equal(0, access.SetupCalls);
        Assert.Equal(1, access.LoginCalls);
    }

    [Theory]
    [InlineData("office")]
    [InlineData("Office ")]
    [InlineData("Production")]
    public async Task InvalidSelectionsAndDefaultsCannotOfferSetup(string environment)
    {
        var access = new FrontendTestHost.SyntheticAccess { RequiresSetup = true };
        await using var app = await ApiAsync(access, new Reader(Initialized), environment);
        using var client = app.Browser();
        await BootstrapAsync(client);
        using var status = await client.GetAsync(Status, Token);
        await AssertErrorAsync(status, HttpStatusCode.ServiceUnavailable, "HTTP_ERROR");
        using var setup = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        await AssertErrorAsync(setup, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Equal(0, access.SetupCalls);
        Assert.Equal(0, access.LoginCalls);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Rehearsal")]
    public async Task NonOfficeFirstRunStillDelegatesOnceWithoutLogin(string environment)
    {
        var access = new FrontendTestHost.SyntheticAccess { RequiresSetup = true };
        var reader = new Reader(null) { Throw = true };
        await using var app = await ApiAsync(access, reader, environment);
        using var client = app.Browser();
        await BootstrapAsync(client);
        var status = await client.GetFromJsonAsync<SetupStatusResponse>(Status, Token);
        Assert.True(status?.RequiresSetup);
        using var response = await client.PostAsJsonAsync(Setup, new { password = Input }, Token);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertNoSession(response);
        Assert.Equal(1, access.StatusCalls);
        Assert.Equal(1, access.SetupCalls);
        Assert.Equal(0, access.LoginCalls);
        Assert.Equal(0, reader.Reads);
    }

    internal static async Task BootstrapAsync(HttpClient client, string? session = null)
    {
        var sessionCookie = session is null ? null : $"{AccessCookies.SessionName}={session}";
        if (sessionCookie is not null)
        {
            client.DefaultRequestHeaders.Add("Cookie", sessionCookie);
        }

        using var response = await client.GetAsync("/api/auth/csrf", Token);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertNoSession(response);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(AccessCookies.CsrfCookieName + "=", StringComparison.Ordinal));
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0] + (sessionCookie is null ? "" : "; " + sessionCookie));
        client.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, response.Headers.GetValues(AccessCookies.CsrfHeaderName).Single());
    }

    private static async Task AssertInitializedAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Status, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertNoSession(response);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Single(body.EnumerateObject());
        Assert.False(body.GetProperty("requiresSetup").GetBoolean());
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertNoSession(response);
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.DoesNotContain(Input, text, StringComparison.Ordinal);
        Assert.DoesNotContain(ProtectedDetail, text, StringComparison.Ordinal);
        Assert.DoesNotContain("requiresSetup", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Director", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("provision", text, StringComparison.OrdinalIgnoreCase);
        var error = await response.Content.ReadFromJsonAsync<ApiError>(Token);
        Assert.Equal(code, error?.Code);
        Assert.Null(error?.Errors);
    }

    private static void AssertNoSession(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            Assert.DoesNotContain(cookies, cookie => cookie.StartsWith(AccessCookies.SessionName + "=", StringComparison.OrdinalIgnoreCase));
        }
    }
}
