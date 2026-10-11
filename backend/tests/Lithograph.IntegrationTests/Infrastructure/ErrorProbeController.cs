using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>Test-only endpoints, registered only when a factory opts in, to exercise the error pipeline.</summary>
[ApiController]
[AllowAnonymous]
[Route("test-only/errors")]
public sealed class ErrorProbeController : ControllerBase
{
    public const string ExceptionSentinel = "Sentinel exception detail that must not reach the client";

    [HttpGet("unhandled")]
    public IActionResult Unhandled() => throw new InvalidOperationException(ExceptionSentinel);

    [HttpPost("validated")]
    public IActionResult Validated(ProbeRequest request) => Ok(request);

    public sealed record ProbeRequest([Required] string? Name, [Range(1, 10)] int Quantity);
}

/// <summary>No auth attribute: the fallback policy must reject an anonymous caller.</summary>
[ApiController]
[Route("test-only/auth")]
public sealed class AuthProbeController : ControllerBase
{
    [HttpGet("open")]
    public IActionResult Open() => NoContent();
}
