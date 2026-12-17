using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Lithograph.Api.Authentication;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.IntegrationTests;

public sealed class OfficeIncidentHttpTests
{
    private const string Status = "/api/system-status";
    private const string Ack = Status + "/acknowledge";
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private readonly FrontendTestHost.SyntheticAccess access = new();
    private readonly Membership directors = new();
    private readonly OfficeLifecycleScenario s = new() { FreeBytes = 200 };
    private Action<HttpContext>? transport;
    private OfficeLifecycle Run => s.Lifecycle;
    private OfficeIncident Active => Assert.Single(Run.IncidentSnapshot().Active);

    private sealed class Membership : IDirectorMembership
    {
        internal int Reads;
        internal Func<Guid, Task<bool>> Verify = id => Task.FromResult(id == FrontendTestHost.DirectorId);
        public Task<bool> IsActiveDirectorAsync(Guid userId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Reads);
            return Verify(userId);
        }
    }

    private async Task<WebApplication> StartAsync()
    {
        var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: Run,
            transport: context => transport?.Invoke(context), directors: directors);
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        await Run.StartAsync(Token);
        await Run.PollAsync();
        Assert.True(Run.AuthorizeOrdinaryWork());
        return app;
    }

    private static Task<HttpResponseMessage> AcknowledgeAsync(HttpClient client, OfficeIncident item) =>
        client.PostAsJsonAsync(Ack, new { item.OccurrenceId, item.Revision }, Token);

    private static async Task<OfficeStatus> ReadAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Status, Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.Content.ReadAsStringAsync(Token);
        NoSecrets(json);
        return JsonSerializer.Deserialize<OfficeStatus>(json, JsonSerializerOptions.Web)!;
    }

    private static void NoSecrets(string text)
    {
        foreach (var value in new[] { Sentinel, "synthetic-director", "director-session", "lithograph_beta_office",
                     "IOException", "Exception:", FrontendTestHost.DirectorId.ToString(), CertificateId, Address,
                     "synthetic.invalid", @"E:\Persistent", ChainPolicyId, Digest })
        {
            Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private async Task DeniedAsync(HttpClient client, HttpStatusCode status)
    {
        var item = Active;
        using var read = await client.GetAsync(Status, Token);
        using var ack = await AcknowledgeAsync(client, item);
        foreach (var response in new[] { read, ack })
        {
            Assert.Equal(status, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync(Token);
            Assert.DoesNotContain(item.OccurrenceId.ToString(), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("capacity", text, StringComparison.OrdinalIgnoreCase);
            NoSecrets(text);
            NoSecrets(response.Headers.ToString());
        }

        Assert.Equal(item, Active);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    [InlineData("Rehearsal")]
    [InlineData("Office")]
    public async Task ControllerDiscoveryCannotExposeOfficeRoutes(string environment)
    {
        await using var app = FrontendTestHost.BuildApi(environment, directors: directors);
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();
        Assert.DoesNotContain(routes, r => r.RoutePattern.RawText?.Contains("system-status", StringComparison.OrdinalIgnoreCase) == true);
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        using var read = await client.GetAsync(Status, Token);
        using var ack = await client.PostAsJsonAsync(Ack, new { }, Token);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ack.StatusCode);
        Assert.Equal(0, directors.Reads);
    }

    [Fact]
    public async Task AnonymousOrForgedPrincipalIsNotASession()
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client);
        await DeniedAsync(client, HttpStatusCode.Unauthorized);
        transport = context => context.User = SessionPrincipal.Create(FrontendTestHost.DirectorId, "synthetic-director");
        using var forged = await client.GetAsync(Status, Token);
        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
        Assert.Equal(0, directors.Reads);
        Assert.Null(Active.AcknowledgedUtc);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("director-session")]
    public async Task NeitherEmployeeNorAllPermissionsAndDirectorLabelReplaceMembership(string session)
    {
        directors.Verify = _ => Task.FromResult(false);
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, session);
        using var me = await client.GetAsync("/api/auth/me", Token);
        Assert.Equal("employee", Assert.Single(me.Headers.GetValues("X-Office-View")));
        var user = await me.Content.ReadFromJsonAsync<CurrentUserResponse>(Token);
        Assert.NotNull(user);
        var admin = session == "director-session";
        Assert.Equal(admin, user.Permissions.Contains(PermissionCatalog.AdministerUsers.Code));
        Assert.Equal(admin, user.Permissions.Contains(PermissionCatalog.AdministerRoles.Code));
        Assert.Equal(admin, user.Roles.Contains(DirectorRole.Name));
        await DeniedAsync(client, HttpStatusCode.Forbidden);
        using var unknown = await AcknowledgeAsync(client, Active with { OccurrenceId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, unknown.StatusCode);
        Assert.Equal(4, directors.Reads);
    }

    [Fact]
    public async Task NavigationHintCannotAuthorizeLaterReads()
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        using var me = await client.GetAsync("/api/auth/me", Token);
        Assert.Equal("director", Assert.Single(me.Headers.GetValues("X-Office-View")));
        directors.Verify = _ => Task.FromResult(false);
        await DeniedAsync(client, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("session")]
    [InlineData("inactive")]
    [InlineData("expired")]
    [InlineData("revoked")]
    public async Task AuthorityIsRecheckedAndFailuresAreSanitized(string loss)
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        await ReadAsync(client);
        using var logs = new LogCapture();
        app.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        if (loss is "membership" or "inactive")
        {
            directors.Verify = _ => loss == "inactive" ? Task.FromResult(false) : throw new IOException(Connection);
            await DeniedAsync(client, loss == "inactive" ? HttpStatusCode.Forbidden : HttpStatusCode.ServiceUnavailable);
            Assert.Equal(3, directors.Reads);
        }
        else
        {
            access.SessionOverride = _ => loss == "session" ? throw new IOException(Connection) :
                new SessionValidation(loss == "expired" ? SessionStatus.Expired : SessionStatus.Revoked, null, null);
            using var read = await client.GetAsync(Status, Token);
            Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
            using var ack = await AcknowledgeAsync(client, Active);
            // Previously valid identity-bound CSRF cannot authenticate a revoked session.
            Assert.Equal(HttpStatusCode.Forbidden, ack.StatusCode);
            Assert.Equal(1, directors.Reads);
            NoSecrets(await read.Content.ReadAsStringAsync(Token));
            NoSecrets(await ack.Content.ReadAsStringAsync(Token));
        }

        Assert.Null(Active.AcknowledgedUtc);
        var captured = logs.Snapshot();
        Assert.NotEmpty(captured);
        foreach (var message in captured)
        {
            Assert.DoesNotContain(Sentinel, message, StringComparison.Ordinal);
            Assert.DoesNotContain("director-session", message, StringComparison.Ordinal);
            Assert.DoesNotContain(CertificateId, message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ReadIsPassiveAndSharedAcknowledgementRequiresCurrentAuthorityAndCsrf()
    {
        await using var app = await StartAsync();
        using var first = app.Browser();
        using var second = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(first, "director-session");
        await OfficeSetupHttpTests.BootstrapAsync(second, "valid");
        directors.Verify = _ => Task.FromResult(true); // two independently verified members
        var item = Active;
        var counts = Run.Notifications.Counts;
        var reads = s.Observations.Values.Sum();
        s.Clock.Advance(3);
        for (var i = 0; i < 4; i++)
        {
            var snapshot = await ReadAsync(first);
            Assert.Equal("Warning", snapshot.Availability);
            Assert.Equal(item, Assert.Single(snapshot.Active));
            Assert.Empty(snapshot.Recent);
        }

        using var missing = app.Browser();
        missing.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=director-session");
        using var denied = await AcknowledgeAsync(missing, item);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        missing.DefaultRequestHeaders.Add(AccessCookies.CsrfHeaderName, "invalid");
        using var invalid = await AcknowledgeAsync(missing, item);
        Assert.Equal(HttpStatusCode.Forbidden, invalid.StatusCode);
        Assert.Null(Active.AcknowledgedUtc);
        Assert.Equal(4, directors.Reads);
        using var ack = await AcknowledgeAsync(first, item);
        Assert.Equal(HttpStatusCode.NoContent, ack.StatusCode);
        Assert.True(ack.Headers.CacheControl?.NoStore);
        var seen = Active;
        Assert.Equal(Epoch.AddSeconds(3), seen.AcknowledgedUtc);
        s.Clock.Advance(1);
        using var repeated = await AcknowledgeAsync(second, item);
        Assert.Equal(HttpStatusCode.NoContent, repeated.StatusCode);
        Assert.Equal(seen, Assert.Single((await ReadAsync(second)).Active));
        Assert.Equal(7, directors.Reads);
        Assert.Equal(reads, s.Observations.Values.Sum());
        Assert.Equal(counts, Run.Notifications.Counts);
        Assert.Equal(BusinessAvailability.Warning, Run.Readiness.Availability);
        directors.Verify = _ => Task.FromResult(false);
        await DeniedAsync(first, HttpStatusCode.Forbidden);
        Assert.Equal(9, directors.Reads);
    }

    [Fact]
    public async Task IncidentProcessingCannotEnableActualOfficeConstruction()
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        var occurrence = Assert.Single((await ReadAsync(client)).Active);
        using var ack = await AcknowledgeAsync(client, occurrence);
        Assert.Equal(HttpStatusCode.NoContent, ack.StatusCode);
        s.FreeBytes = 500;
        await MinuteAsync();
        Assert.Equal(BusinessAvailability.Available, Run.Readiness.Availability);
        Assert.Equal(occurrence.OccurrenceId, Assert.Single((await ReadAsync(client)).Recent).OccurrenceId);
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        var before = builder.Services.ToArray();
        var error = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
        Assert.Equal(OfficeEnvironment.Unavailable, error.Message);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);
        Assert.Equal(0, access.SetupCalls);
        await Run.StopAsync();
    }

    [Fact]
    public async Task ConflictAndMalformedRequestsDoNotChangeOccurrenceOrExposeDetails()
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        var original = Active;
        using var stale = await AcknowledgeAsync(client, original with { Revision = original.Revision + 1 });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var malformed = await client.PostAsync(Ack, new StringContent(
            $$"""{"occurrenceId":"{{original.OccurrenceId}}","revision":1,"revision":2,"other":"{{Sentinel}}"}""",
            Encoding.UTF8, "application/json"), Token);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        NoSecrets(await malformed.Content.ReadAsStringAsync(Token));
        Assert.Equal(original, Active);
        s.FreeBytes = 500;
        await MinuteAsync();
        using var resolved = await AcknowledgeAsync(client, original);
        Assert.Equal(HttpStatusCode.Conflict, resolved.StatusCode);
        var recent = Assert.Single((await ReadAsync(client)).Recent);
        Assert.Equal(original.OccurrenceId, recent.OccurrenceId);
        Assert.NotNull(recent.RecoveredUtc);
        s.FreeBytes = 150;
        await MinuteAsync();
        using var recurrence = await AcknowledgeAsync(client, original);
        Assert.Equal(HttpStatusCode.Conflict, recurrence.StatusCode);
        Assert.NotEqual(original.OccurrenceId, Active.OccurrenceId);
        Assert.Null(Active.AcknowledgedUtc);
    }

    private async Task MinuteAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            s.Clock.Advance(30);
            await Run.PollAsync();
        }
    }

    [Theory]
    [InlineData("http")]
    [InlineData("forwarded")]
    [InlineData("authority")]
    [InlineData("binding")]
    [InlineData("origin")]
    [InlineData("pause")]
    [InlineData("revoke")]
    public async Task TransportAndAdmissionPrecedeAllAuthorityAndAcknowledgement(string reason)
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        var item = Active;
        var sessions = access.SessionChecks;
        switch (reason)
        {
            case "http": transport = context => context.Request.Scheme = "http"; break;
            case "forwarded": client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https"); break;
            case "authority": client.DefaultRequestHeaders.Host = "other.invalid"; break;
            case "binding": transport = context => context.Connection.LocalPort = 8443; break;
            case "origin": client.DefaultRequestHeaders.Add("Origin", "https://other.invalid"); break;
            case "pause":
                s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
                s.Clock.Advance(30);
                await Run.PollAsync();
                break;
            case "revoke": Run.RevokeOrdinaryWork(); break;
        }

        using var read = await client.GetAsync(Status, Token);
        using var ack = await AcknowledgeAsync(client, item);
        foreach (var response in new[] { read, ack })
        {
            Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.ServiceUnavailable);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        Assert.Equal(0, directors.Reads);
        Assert.Equal(sessions, access.SessionChecks);
        Assert.Contains(item, Run.IncidentSnapshot().Active);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SlowMembershipCannotHoldMonitoringOrAcknowledgeAfterClosure(bool recover)
    {
        await using var app = await StartAsync();
        using var client = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(client, "director-session");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var permission = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        directors.Verify = _ =>
        {
            entered.SetResult();
            return permission.Task;
        };
        var request = AcknowledgeAsync(client, Active);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
            if (recover)
            {
                s.FreeBytes = 500;
            }
            else
            {
                s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
            }

            await MinuteAsync().WaitAsync(TimeSpan.FromSeconds(5), Token);
        }
        finally
        {
            permission.SetResult(true);
        }

        using var response = await request.WaitAsync(TimeSpan.FromSeconds(5), Token);
        Assert.Equal(recover ? HttpStatusCode.Conflict : HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var status = Run.IncidentSnapshot();
        Assert.All(status.Active.Concat(status.Recent), item => Assert.Null(item.AcknowledgedUtc));
    }
}
