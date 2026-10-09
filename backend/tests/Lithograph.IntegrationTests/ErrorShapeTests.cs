using System.Net;
using System.Net.Http.Json;
using Lithograph.Api.Errors;
using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class ErrorShapeTests
{
    [Fact]
    public async Task UnknownRoute_ReturnsNotFound_InTheStandardShape()
    {
        await using var factory = new LithographApiFactory(LithographApiFactory.UnreachableDatabase);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/does-not-exist", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiError>(TestContext.Current.CancellationToken);
        Assert.Equal("NOT_FOUND", error?.Code);
        Assert.False(string.IsNullOrWhiteSpace(error?.Message));
    }

    [Fact]
    public async Task UnhandledException_ReturnsGenericInternalError_WithoutExceptionDetail()
    {
        await using var factory = new LithographApiFactory(LithographApiFactory.UnreachableDatabase, includeErrorProbe: true);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-only/errors/unhandled", TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiError>(TestContext.Current.CancellationToken);
        Assert.Equal("INTERNAL_ERROR", error?.Code);
        Assert.DoesNotContain(ErrorProbeController.ExceptionSentinel, text, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidModel_ReturnsValidationFailed_WithFieldErrors()
    {
        await using var factory = new LithographApiFactory(LithographApiFactory.UnreachableDatabase, includeErrorProbe: true);
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/test-only/errors/validated",
            new { name = (string?)null, quantity = 50 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiError>(TestContext.Current.CancellationToken);
        Assert.Equal("VALIDATION_FAILED", error?.Code);
        Assert.NotNull(error?.Errors);
        Assert.Contains(error.Errors.Keys, key => key.Equals("Name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(error.Errors.Keys, key => key.Equals("Quantity", StringComparison.OrdinalIgnoreCase));
    }
}
