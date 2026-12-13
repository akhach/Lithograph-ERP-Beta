using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Api.Modules.Purchasing;
using Lithograph.Api.Modules.Reporting;
using Lithograph.Infrastructure;

OfficeEnvironment.RequireNonOperationalProcess();
OfficeEnvironment.CheckArguments(args);
var app = BuildApplication(WebApplication.CreateBuilder(args));

RehearsalHost.UseFrontendFiles(app);
app.UseLithographErrorHandling();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<CsrfMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();
app.MapLithographHealthEndpoints();
app.MapControllers();
app.MapAllocatedPurchaseCosts();
app.MapAllocatedCostTemplates();
RehearsalHost.MapFrontend(app);

app.Run();

public partial class Program
{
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
