using Lithograph.Application.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.Api.Errors;

public static class ErrorHandling
{
    public static IMvcBuilder ConfigureLithographValidationErrors(this IMvcBuilder builder) =>
        builder.ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(entry => entry.Value is { Errors.Count: > 0 })
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value!.Errors
                        .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage) ? "The value is invalid." : error.ErrorMessage)
                        .ToArray());

            return new BadRequestObjectResult(
                new ApiError(ErrorCodes.ValidationFailed, "One or more fields are invalid.", errors));
        });

    public static WebApplication UseLithographErrorHandling(this WebApplication app)
    {
        // Expected request failures keep their status and code. Anything else is a generic 500 with no exception text.
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (exception is RequestException request)
            {
                context.Response.StatusCode = request.StatusCode;
                await context.Response.WriteAsJsonAsync(
                    new ApiError(request.Code, request.Message, request.Errors),
                    context.RequestAborted);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(
                new ApiError(ErrorCodes.InternalError, "An unexpected error occurred."),
                context.RequestAborted);
        }));
        app.UseStatusCodePages(context => WriteStatusCodeErrorAsync(context.HttpContext));
        return app;
    }

    private static Task WriteStatusCodeErrorAsync(HttpContext httpContext)
    {
        var (code, message) = httpContext.Response.StatusCode switch
        {
            StatusCodes.Status400BadRequest => (ErrorCodes.BadRequest, "The request is invalid."),
            StatusCodes.Status401Unauthorized => (ErrorCodes.Unauthenticated, "Authentication is required."),
            StatusCodes.Status403Forbidden => (ErrorCodes.Forbidden, "You do not have permission for this action."),
            StatusCodes.Status404NotFound => (ErrorCodes.NotFound, "The requested resource was not found."),
            StatusCodes.Status405MethodNotAllowed => (ErrorCodes.MethodNotAllowed, "This method is not allowed for the resource."),
            StatusCodes.Status415UnsupportedMediaType => (ErrorCodes.UnsupportedMediaType, "The request content type is not supported."),
            _ => (ErrorCodes.HttpError, "The request could not be completed."),
        };

        return httpContext.Response.WriteAsJsonAsync(new ApiError(code, message), httpContext.RequestAborted);
    }
}
