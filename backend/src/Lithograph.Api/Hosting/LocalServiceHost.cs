using System.Net;
using System.Runtime.Versioning;
using Lithograph.Api.Authentication;
using Lithograph.Api.Errors;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace Lithograph.Api.Hosting;

internal static class LocalServiceHost
{
    internal static bool Selected(string[] args, bool service, string? dotnet, string? aspnet, IEnumerable<string> keys) =>
        service && args is ["--local-service", _, _] && dotnet == OfficeEnvironment.Local && aspnet == OfficeEnvironment.Local
        && !keys.Any(key => key is not ("DOTNET_ENVIRONMENT" or "ASPNETCORE_ENVIRONMENT")
            && (key.StartsWith("PG", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("CORECLR_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("COR_", StringComparison.OrdinalIgnoreCase)));

    [SupportedOSPlatform("windows")]
    internal static async Task<int> ExecuteAsync(string[] args)
    {
        try
        {
            if (!Selected(args, WindowsServiceHelpers.IsWindowsService(), Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"),
                Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), Environment.GetEnvironmentVariables().Keys.Cast<string>()))
            {
                return 1;
            }

            var installation = new LocalInstallation(args[1], args[2]);
            var path = OfficeServiceRun.RequireApplicationBase(AppContext.BaseDirectory, installation.Release);
            var builder = Builder(path);
            builder.WebHost.UseKestrel(options =>
            {
                options.AddServerHeader = false;
                options.Listen(IPAddress.Loopback, OfficeEnvironment.LocalPort, socket =>
                    socket.UseHttps(https => https.ServerCertificateSelector = (_, name) => installation.SelectCertificate(name)));
            });
            installation.Register(builder.Services);
            OfficeServiceHost.ConfigureLifetime(builder, installation.Run, installation, installation.Release, path,
                OfficeEnvironment.Local, dispatcher: null, monitor: true, installation.OpenAsync);

            var app = builder.Build();
            app.UseOfficeHttps(installation.Run);
            Program.MapApplication(app, path, args[2]);
            await app.RunAsync();
            return 0;
        }
        catch (Exception)
        {
            // Never fall through to another profile or emit protected configuration.
            return 1;
        }
    }

    internal static WebApplicationBuilder Builder(string path)
    {
        var builder = WebApplication.CreateEmptyBuilder(new()
        {
            ApplicationName = typeof(Program).Assembly.GetName().Name,
            ContentRootPath = path,
            EnvironmentName = OfficeEnvironment.Local,
        });
        builder.Logging.ClearProviders();
        // Only antiforgery uses Data Protection. Session authority is in PostgreSQL.
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddLithographApiAuthentication();
        builder.Services.AddControllers().ConfigureLithographValidationErrors();
        return builder;
    }
}
