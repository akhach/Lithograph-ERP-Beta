using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Api.Modules.Purchasing;
using Lithograph.Api.Modules.Reporting;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;

if (args.Any(arg => arg.StartsWith("--local-service", StringComparison.OrdinalIgnoreCase)))
{
    Environment.ExitCode = OperatingSystem.IsWindows() ? await LocalServiceHost.ExecuteAsync(args) : 1;
    return;
}

// A separate, exact console command. Never construct a web/service host on
// this path, including malformed requests and interrupted maintenance.
if (args.Any(arg => arg.StartsWith("--local-recovery", StringComparison.OrdinalIgnoreCase)))
{
    Environment.ExitCode = OperatingSystem.IsWindows()
        ? await LocalRecovery.ExecuteAsync(args, OfficeServiceHost.RequireDisabled)
        : 1;
    return;
}

if (args.Any(arg => arg.StartsWith("--office-maintenance", StringComparison.OrdinalIgnoreCase)))
{
    Environment.ExitCode = OperatingSystem.IsWindows()
        ? await OfficeMaintenance.ExecuteAsync(args, OfficeServiceHost.RequireDisabled)
        : 1;
    return;
}

OfficeEnvironment.RequireNonOperationalProcess();
OfficeEnvironment.CheckArguments(args);
var app = BuildApplication(WebApplication.CreateBuilder(args));

RehearsalHost.UseFrontendFiles(app);
Program.MapApplication(app);
app.MapLithographHealthEndpoints();
RehearsalHost.MapFrontend(app);

app.Run();

public partial class Program
{
    internal static void MapApplication(WebApplication app, string? packageBase = null, string? expectedManifest = null)
    {
        app.UseLithographErrorHandling();
        app.UseRouting();
        app.UseAuthentication();
        app.UseMiddleware<CsrfMiddleware>();
        app.UseRateLimiter();
        app.UsePilotPolicy();
        if (packageBase is not null)
        {
            PackagedFrontend.UsePackagedFrontend(app, packageBase, expectedManifest);
        }
        app.UseAuthorization();
        app.MapControllers();
        app.MapAllocatedPurchaseCosts();
        app.MapAllocatedCostTemplates();
    }

    public static WebApplication BuildApplication(WebApplicationBuilder builder)
    {
        OfficeHost.CheckHost(builder.Environment, builder.Configuration);
        RehearsalHost.Configure(builder);
        builder.Services.AddLithographInfrastructure(builder.Configuration);
        builder.Services.AddLithographApiAuthentication();
        builder.Services.AddControllers().ConfigureLithographValidationErrors();

        var app = builder.Build();
        // A host factory can supply additional configuration during Build, before StartAsync.
        OfficeHost.CheckHost(app.Environment, builder.Configuration);
        return app;
    }
}
