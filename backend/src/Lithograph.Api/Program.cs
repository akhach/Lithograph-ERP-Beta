using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLithographInfrastructure(builder.Configuration);
builder.Services.AddLithographApiAuthentication();
builder.Services.AddControllers().ConfigureLithographValidationErrors();

var app = builder.Build();

app.UseLithographErrorHandling();
app.UseRouting();
app.UseAuthentication();
app.UseMiddleware<CsrfMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();
app.MapLithographHealthEndpoints();
app.MapControllers();
app.MapFallback(() => Results.StatusCode(StatusCodes.Status404NotFound)).AllowAnonymous();

app.Run();

public partial class Program;
