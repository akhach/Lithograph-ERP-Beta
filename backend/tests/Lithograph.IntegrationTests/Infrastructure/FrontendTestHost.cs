using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Api.Modules.Access;
using Lithograph.Api.Modules.Purchasing;
using Lithograph.Api.Modules.Reporting;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.People;
using Lithograph.Infrastructure.Health;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Lithograph.IntegrationTests.Infrastructure;

// No Program startup, infrastructure registration, user secrets, persisted keys or sockets.
internal static class FrontendTestHost
{
    internal static async Task<WebApplication> StartAsync(string? packageBase, string environment = "Production", bool ready = true)
    {
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddLithographApiAuthentication();
        builder.Services.Configure<AuthenticationOptions>(options => options.LoginPermitLimit = 1);
        builder.Services.AddSingleton<ISessionValidator, SyntheticAccess>();
        builder.Services.AddSingleton<IAccessService, SyntheticAccess>();
        builder.Services.AddSingleton<IEmployeeIdentity, SyntheticAccess>();
        builder.Services.AddScoped<ICallerAccess, SyntheticCaller>();
        builder.Services.AddSingleton<IStoredFileAdministration, SyntheticFiles>();
        builder.Services.AddHealthChecks().AddCheck("synthetic",
            () => ready ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy(), tags: [HealthCheckTags.Readiness]);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(AuthController).Assembly)
            .AddApplicationPart(typeof(ErrorProbeController).Assembly)
            .ConfigureLithographValidationErrors();

        var app = builder.Build();
        app.UseLithographErrorHandling();
        app.UseRouting();
        app.UseAuthentication();
        app.UseMiddleware<CsrfMiddleware>();
        app.UseRateLimiter();
        if (packageBase is not null)
        {
            PackagedFrontend.UsePackagedFrontend(app, packageBase);
        }

        app.UseAuthorization();
        app.MapLithographHealthEndpoints();
        app.MapControllers();
        if (packageBase is null)
        {
            RehearsalHost.MapFrontend(app);
        }
        else
        {
            app.MapAllocatedPurchaseCosts();
            app.MapAllocatedCostTemplates();
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    internal static HttpClient Browser(this WebApplication app)
    {
        var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://synthetic.invalid");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");
        return client;
    }

    private static readonly Guid UserId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    private sealed class SyntheticCaller(IHttpContextAccessor accessor) : ICallerAccess
    {
        public Task<Caller?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(accessor.HttpContext?.User.Identity?.IsAuthenticated == true
                ? new Caller(UserId, "synthetic", new HashSet<string>()) : null);
    }

    private sealed class SyntheticAccess : ISessionValidator, IAccessService, IEmployeeIdentity
    {
        private static readonly CurrentUserResponse User = new(UserId, "synthetic", [], []);

        public Task<SessionValidation> ValidateAsync(string sessionToken, CancellationToken cancellationToken) =>
            Task.FromResult(sessionToken == "valid"
                ? new SessionValidation(SessionStatus.Valid, UserId, User.Username)
                : new SessionValidation(SessionStatus.Expired, null, null));

        public Task<SetupStatusResponse> GetSetupStatusAsync(CancellationToken cancellationToken) => Task.FromResult(new SetupStatusResponse(false));
        public Task<EmployeeBadge?> FindForUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<EmployeeBadge?>(null);
        public Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(User);
        public Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken) =>
            Task.FromResult(new LoginResult(User, "valid", DateTimeOffset.UtcNow.AddMinutes(1)));

        public Task SetupDirectorAsync(string password, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ChangePasswordAsync(Guid userId, string? currentSessionToken, string currentPassword, string newPassword,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SyntheticFiles : IStoredFileAdministration
    {
        public Task<StoredFileContent> OpenContentAsync(Caller caller, Guid fileId, CancellationToken cancellationToken) =>
            Task.FromResult(new StoredFileContent(new MemoryStream([1, 2, 3]), "image/png", "synthetic.png"));

        public Task<StoredFileResponse> UploadAsync(Caller caller, Stream content, string? displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<StoredFileResponse> GetAsync(Caller caller, Guid fileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(Caller caller, Guid fileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StoredFileResponse> AttachAsync(Caller caller, Guid fileId, string? ownerType, Guid? ownerId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<StoredFileResponse> DetachAsync(Caller caller, Guid fileId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RemoveAbandonedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
