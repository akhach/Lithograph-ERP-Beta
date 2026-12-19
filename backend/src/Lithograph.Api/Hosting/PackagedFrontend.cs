using Lithograph.Infrastructure;

namespace Lithograph.Api.Hosting;

/// <summary>
/// For a verified package only. Install after routing, authentication, CSRF and rate limiting,
/// before authorization.
/// </summary>
public static class PackagedFrontend
{
    // Mirror ordinary BrowserRouter pages only; neither the React wildcard nor test/dev routes
    // are permission to turn arbitrary paths into public documents.
    private static readonly string[] Documents =
    [
        "/", "/index.html", "/orders/new", "/orders/{id:guid}", "/projects", "/projects/new", "/projects/{id:guid}",
        "/partners", "/partners/companies/{id:guid}", "/partners/contacts/{id:guid}",
        "/purchasing", "/cash", "/salaries", "/reports", "/settings", "/settings/employees", "/settings/company",
        "/settings/order-types", "/settings/parameters", "/settings/calculator",
    ];

    public static void UsePackagedFrontend(this WebApplication app) => UsePackagedFrontend(app, AppContext.BaseDirectory);

    public static void UsePackagedFrontend(WebApplication app, string applicationBase, string? expectedManifest = null)
    {
        var files = PackagedFrontendFiles.Load(applicationBase, expectedManifest);
        var documents = app.Environment.EnvironmentName is OfficeEnvironment.Name or OfficeEnvironment.Local
            ? Documents.Append("/settings/system-status") : Documents;
        if (app.Environment.EnvironmentName == OfficeEnvironment.Local)
            documents = documents.Append("/settings/business-initialization");
        foreach (var route in documents)
        {
            app.MapMethods(route, [HttpMethods.Get, HttpMethods.Head], context =>
            {
                context.Response.Headers.Vary = "Accept";
                if (!WantsDocument(context.Request))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                }

                return Send(context, files["/index.html"], "text/html");
            }).WithOrder(int.MaxValue).AllowAnonymous();
        }

        foreach (var (path, bytes) in files)
        {
            if (path == "/index.html")
            {
                continue;
            }

            var type = path.EndsWith(".js", StringComparison.Ordinal) ? "text/javascript" : "text/css";
            app.MapMethods(path, [HttpMethods.Get, HttpMethods.Head], context =>
            {
                if (context.Request.Path.Value != path)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return Task.CompletedTask;
                }

                return Send(context, bytes, type);
            }).WithOrder(int.MaxValue).AllowAnonymous();
        }

        // No anonymous catch-all endpoint. Only a routing miss gets a 404 here; selected
        // endpoints (including method rejection) still go through normal authorization.
        app.Use((context, next) =>
        {
            if (context.GetEndpoint() is not null)
            {
                return next(context);
            }

            if (!context.Response.HasStarted && context.Response.StatusCode == StatusCodes.Status200OK)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }

            return Task.CompletedTask;
        });
    }

    private static bool WantsDocument(HttpRequest request)
    {
        var accepts = request.GetTypedHeaders().Accept;
        if (accepts is null)
        {
            return false;
        }

        double Quality(string mediaType) => accepts
            .Where(item => item.MediaType.Equals(mediaType, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.Quality ?? 1)
            .DefaultIfEmpty(0)
            .Max();

        return Quality("text/html") > Quality("application/json");
    }

    private static Task Send(HttpContext context, ReadOnlyMemory<byte> bytes, string type)
    {
        var response = context.Response;
        response.ContentType = type + "; charset=utf-8";
        response.ContentLength = bytes.Length;
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = "no-cache";
        return HttpMethods.IsHead(context.Request.Method)
            ? Task.CompletedTask
            : response.Body.WriteAsync(bytes, context.RequestAborted).AsTask();
    }
}
