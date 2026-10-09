using Lithograph.Api.Errors;
using Lithograph.Api.Health;
using Lithograph.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLithographInfrastructure(builder.Configuration);
builder.Services.AddControllers().ConfigureLithographValidationErrors();

var app = builder.Build();

app.UseLithographErrorHandling();
app.MapLithographHealthEndpoints();
app.MapControllers();

app.Run();

public partial class Program;
