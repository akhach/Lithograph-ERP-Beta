using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.IntegrationTests.Infrastructure;
using Lithograph.UnitTests;
using Microsoft.AspNetCore.Builder;

namespace Lithograph.IntegrationTests;

public sealed class OfficeAdmissionHttpTests
{
    private const string FileUrl = "/api/files/00000000-0000-4000-8000-000000000001/content";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectRequestsRequireAdmissionBeforeAuthenticationAndBusinessDispatch(bool initialized)
    {
        var scenario = new OfficeLifecycleScenario();
        if (!initialized)
        {
            scenario.Initialization = _ => default;
        }

        var lifecycle = scenario.Lifecycle;
        var access = new FrontendTestHost.SyntheticAccess();
        await using var app = FrontendTestHost.BuildApi("Office", access: access, lifecycle: lifecycle);
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync(Token);
        using var direct = app.Browser();
        direct.DefaultRequestHeaders.Add("Cookie", $"{AccessCookies.SessionName}=valid");
        await DeniedAsync();
        var result = await lifecycle.StartAsync(Token);
        Assert.Equal(initialized ? LifecycleState.PrerequisitesSatisfied : LifecycleState.Blocked, result.State);
        await DeniedAsync();
        await lifecycle.PollAsync();
        await DeniedAsync();
        Assert.Equal(initialized, lifecycle.AuthorizeOrdinaryWork());
        if (!initialized)
        {
            await DeniedAsync();
            return;
        }

        using var anonymous = app.Browser();
        using var unauthenticated = await anonymous.GetAsync(FileUrl, Token);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using var forbidden = await direct.GetAsync("/api/access/users", Token);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var missingCsrf = await anonymous.PostAsJsonAsync("/api/auth/login", new { }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, missingCsrf.StatusCode);
        using var image = await direct.GetAsync(FileUrl, Token);
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(1, access.FileReads);
        using var director = app.Browser();
        await OfficeSetupHttpTests.BootstrapAsync(director, "director-session");
        using var setup = await director.PostAsJsonAsync("/api/auth/setup", new { password = "synthetic-sentinel" }, Token);
        Assert.Equal(HttpStatusCode.Forbidden, setup.StatusCode);
        Assert.Contains("FORBIDDEN", await setup.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        await OfficeSetupHttpTests.BootstrapAsync(anonymous);
        using var login = await anonymous.PostAsJsonAsync("/api/auth/login",
            new { username = "synthetic", password = "synthetic-sentinel" }, Token);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(1, access.LoginCalls);
        Assert.True(access.SessionChecks > 0);
        Assert.Equal(0, access.StatusCalls);
        Assert.Equal(0, access.SetupCalls);

        using var held = lifecycle.TryAdmit();
        Assert.NotNull(held);
        var stop = lifecycle.StopAsync();
        await DeniedAsync();
        held.Dispose();
        Assert.Equal(LifecycleState.Stopped, (await stop).State);
        await DeniedAsync();

        async Task DeniedAsync()
        {
            var before = (access.SessionChecks, access.FileReads, access.LoginCalls);
            using var file = await direct.GetAsync(FileUrl, Token);
            using var me = await direct.GetAsync("/api/auth/me", Token);
            using var signIn = await direct.PostAsJsonAsync("/api/auth/login", new { }, Token);
            using var create = await direct.PostAsJsonAsync("/api/auth/setup", new { }, Token);
            foreach (var response in new[] { file, me, signIn, create })
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            }

            Assert.Equal(before, (access.SessionChecks, access.FileReads, access.LoginCalls));
            Assert.Equal(0, access.SetupCalls);
        }
    }
}
