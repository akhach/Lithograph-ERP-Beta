using System.Net;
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
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Health;
using Lithograph.UnitTests;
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
    internal static WebApplication BuildApi(string environment, bool ready = true, SyntheticAccess? access = null,
        IOfficeInitializationReader? initialization = null, OfficeLifecycle? lifecycle = null,
        Action<HttpContext>? transport = null, IDirectorMembership? directors = null,
        Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddLithographApiAuthentication();
        builder.Services.Configure<AuthenticationOptions>(options => options.LoginPermitLimit = 1);
        access ??= new SyntheticAccess();
        builder.Services.AddSingleton<ISessionValidator>(access);
        builder.Services.AddSingleton<IAccessService>(access);
        builder.Services.AddSingleton<IEmployeeIdentity>(access);
        if (directors is not null)
        {
            builder.Services.AddSingleton(directors);
        }

        if (initialization is not null)
        {
            builder.Services.AddSingleton(initialization);
        }

        builder.Services.AddScoped<ICallerAccess, SyntheticCaller>();
        builder.Services.AddSingleton<IStoredFileAdministration>(new SyntheticFiles(access));
        builder.Services.AddHealthChecks().AddCheck("synthetic",
            () => ready ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy(), tags: [HealthCheckTags.Readiness]);
        builder.Services.AddControllers()
            .AddApplicationPart(typeof(AuthController).Assembly)
            .AddApplicationPart(typeof(ErrorProbeController).Assembly)
            .ConfigureLithographValidationErrors();

        configure?.Invoke(builder.Services);
        var app = builder.Build();
        if (lifecycle is not null)
        {
            // TestServer has no physical connection. Supply transport facts independently
            // of the Host header and intended endpoint; exercise the real request guard.
            app.Use((context, next) =>
            {
                context.Connection.LocalIpAddress = IPAddress.Parse(OfficeLifecycleScenario.Address);
                context.Connection.LocalPort = 443;
                transport?.Invoke(context);
                return next(context);
            });
            app.UseOfficeHttps(new OfficeServiceRun(lifecycle));
        }

        app.UseLithographErrorHandling();
        app.UseRouting();
        app.UseAuthentication();
        app.UseMiddleware<CsrfMiddleware>();
        app.UseRateLimiter();
        app.UsePilotPolicy();
        return app;
    }

    internal static async Task<WebApplication> StartAsync(string? packageBase, string environment = "Production", bool ready = true)
    {
        var app = BuildApi(environment, ready);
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
    internal static readonly Guid DirectorId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly CurrentUserResponse Director = new(DirectorId, "synthetic-director", [DirectorRole.Name],
        PermissionCatalog.All.Select(permission => permission.Code).ToArray());

    internal sealed class SyntheticCaller(IHttpContextAccessor accessor) : ICallerAccess
    {
        public Task<Caller?> GetAsync(CancellationToken cancellationToken)
        {
            var user = accessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return Task.FromResult<Caller?>(null);
            }

            return Task.FromResult<Caller?>(CurrentUserId.Require(user) == DirectorId
                ? new Caller(DirectorId, Director.Username, Director.Permissions.ToHashSet())
                : new Caller(UserId, "synthetic", new HashSet<string>()));
        }
    }

    internal sealed class SyntheticAccess : ISessionValidator, IAccessService, IEmployeeIdentity
    {
        private static readonly CurrentUserResponse User = new(UserId, "synthetic", [], []);
        internal bool RequiresSetup { get; init; }
        internal int SetupCalls { get; private set; }
        internal int StatusCalls { get; private set; }
        internal int LoginCalls { get; private set; }
        internal int LogoutCalls { get; private set; }
        internal int SessionChecks { get; private set; }
        internal int FileReads { get; set; }
        internal Func<string, SessionValidation?>? SessionOverride { get; set; }

        public Task<SessionValidation> ValidateAsync(string sessionToken, CancellationToken cancellationToken)
        {
            SessionChecks++;
            return Task.FromResult(SessionOverride?.Invoke(sessionToken) ?? (sessionToken switch
            {
                "valid" => new SessionValidation(SessionStatus.Valid, UserId, User.Username),
                "director-session" => new SessionValidation(SessionStatus.Valid, DirectorId, Director.Username),
                _ => new SessionValidation(SessionStatus.Expired, null, null),
            }));
        }

        public Task<SetupStatusResponse> GetSetupStatusAsync(CancellationToken cancellationToken)
        {
            StatusCalls++;
            return Task.FromResult(new SetupStatusResponse(RequiresSetup));
        }

        public Task<EmployeeBadge?> FindForUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<EmployeeBadge?>(null);
        public Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(userId == DirectorId ? Director : User);
        public Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
        {
            LoginCalls++;
            return Task.FromResult(new LoginResult(User, "valid", DateTimeOffset.UtcNow.AddMinutes(1)));
        }

        public Task SetupDirectorAsync(string password, CancellationToken cancellationToken)
        {
            SetupCalls++;
            return Task.CompletedTask;
        }

        public Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken)
        {
            LogoutCalls++;
            return Task.CompletedTask;
        }
        public Task ChangePasswordAsync(Guid userId, string? currentSessionToken, string currentPassword, string newPassword,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class SyntheticFiles(SyntheticAccess access) : IStoredFileAdministration
    {
        public Task<StoredFileContent> OpenContentAsync(Caller caller, Guid fileId, CancellationToken cancellationToken)
        {
            access.FileReads++;
            return Task.FromResult(new StoredFileContent(new MemoryStream([1, 2, 3]), "image/png", "synthetic.png"));
        }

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
