using System.Security.Cryptography.X509Certificates;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.UserSecrets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Api.Hosting;

/// <summary>
/// Binds the rehearsal host to loopback HTTPS and serves the built frontend from that same origin.
/// </summary>
public static class RehearsalHost
{
    public static void Configure(WebApplicationBuilder builder)
    {
        if (!RehearsalPairs.IsNamedEnvironment(builder.Environment.EnvironmentName))
        {
            return;
        }

        builder.Configuration.AddUserSecrets(RehearsalPairs.SecretsId);
        CopyPairConnection(builder.Configuration);
        builder.WebHost.PreferHostingUrls(false);
        builder.WebHost.UseUrls(RehearsalPairs.LoopbackUrls);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ConfigureHttpsDefaults(https =>
            {
                https.ServerCertificate = RehearsalCertificate.Load();
            });
        });
    }

    public static void UseFrontendFiles(WebApplication app)
    {
        if (!RehearsalPairs.IsNamedEnvironment(app.Environment.EnvironmentName))
        {
            return;
        }

        var dist = FrontendDirectory(app.Environment.ContentRootPath);
        var provider = new PhysicalFileProvider(dist);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = provider });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
    }

    public static void MapFrontend(WebApplication app)
    {
        if (!RehearsalPairs.IsNamedEnvironment(app.Environment.EnvironmentName))
        {
            app.MapFallback(() => Results.StatusCode(StatusCodes.Status404NotFound)).AllowAnonymous();
            return;
        }

        var dist = FrontendDirectory(app.Environment.ContentRootPath);
        app.MapFallback(async context =>
        {
            var path = context.Request.Path.Value ?? string.Empty;
            if (path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/health", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(Path.Combine(dist, "index.html"), context.RequestAborted);
        }).AllowAnonymous();
    }

    public static string FrontendDirectory(string contentRoot)
    {
        var dist = Path.GetFullPath(Path.Combine(contentRoot, "..", "..", "..", "frontend", "dist"));
        if (!File.Exists(Path.Combine(dist, "index.html")))
        {
            throw new InvalidOperationException(
                "The rehearsal host serves the built frontend. From frontend\\, run npm.cmd run build, then start the rehearsal host again.");
        }

        return dist;
    }

    private static void CopyPairConnection(ConfigurationManager configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration[DatabaseOptions.ConnectionStringKey]))
        {
            return;
        }

        var pair = RehearsalPairs.ByName(configuration[RehearsalPairs.PairKey]);
        if (pair is null)
        {
            return;
        }

        configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [DatabaseOptions.ConnectionStringKey] = configuration[pair.ConnectionKey] ?? string.Empty,
        });
    }
}

public static class RehearsalCertificate
{
    public const string FriendlyName = "ASP.NET Core HTTPS development certificate";

    public static X509Certificate2 Load()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        X509Certificate2? selected = null;
        foreach (var certificate in store.Certificates)
        {
            if (!certificate.HasPrivateKey)
            {
                continue;
            }

            if (!string.Equals(certificate.FriendlyName, FriendlyName, StringComparison.Ordinal))
            {
                continue;
            }

            if (!certificate.Subject.Contains("CN=localhost", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (selected is null || certificate.NotAfter > selected.NotAfter)
            {
                selected = certificate;
            }
        }

        if (selected is null)
        {
            throw new InvalidOperationException(
                "The rehearsal host needs the ASP.NET Core HTTPS development certificate in the Current User personal store. On this computer run: dotnet dev-certs https --trust. Do not change certificate trust on other computers.");
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        if (!chain.Build(selected))
        {
            throw new InvalidOperationException(
                "The local ASP.NET Core HTTPS development certificate is not trusted by this computer. On this computer run: dotnet dev-certs https --trust. Do not change certificate trust on other computers, and do not bypass the browser warning.");
        }

        return X509CertificateLoader.LoadPkcs12(selected.Export(X509ContentType.Pfx), ReadOnlySpan<char>.Empty);
    }
}
