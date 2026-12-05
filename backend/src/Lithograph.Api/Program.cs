using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Api.Hosting;
using Lithograph.Api.Modules.Purchasing;
using Lithograph.Api.Modules.Reporting;
using Lithograph.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

RehearsalHost.Configure(builder);
builder.Services.AddLithographInfrastructure(builder.Configuration);
builder.Services.AddLithographApiAuthentication();
builder.Services.AddControllers().ConfigureLithographValidationErrors();

var app = builder.Build();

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

public partial class Program;
