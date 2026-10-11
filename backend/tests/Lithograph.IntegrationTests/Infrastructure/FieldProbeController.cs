using Lithograph.Application.Modules.Access;
using Microsoft.AspNetCore.Mvc;

namespace Lithograph.IntegrationTests.Infrastructure;

/// <summary>Test-only projection. Registered with the other probes. Anonymous callers are rejected by the fallback policy.</summary>
[ApiController]
[Route("test-only/fields")]
public sealed class FieldProbeController(ICallerAccess callers) : ControllerBase
{
    [HttpGet("sample")]
    public async Task<IActionResult> Sample([FromQuery] string? sort, CancellationToken cancellationToken)
    {
        var caller = await callers.GetAsync(cancellationToken);
        var permissions = caller?.Permissions ?? new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(sort))
        {
            var classes = sort switch
            {
                "sellingPrice" => new[] { "selling_price" },
                "estimatedCost" => new[] { "estimated_cost" },
                "margin" => new[] { "selling_price", "estimated_cost" },
                _ => throw Lithograph.Application.Errors.RequestException.Validation("sort", "Unknown field."),
            };
            FieldQueryGuard.RejectHidden(permissions, sort, classes);
        }

        return Ok(new
        {
            sellingPrice = FieldProjection.Value(permissions, 1200m, "selling_price"),
            estimatedCost = FieldProjection.Value(permissions, 400m, "estimated_cost"),
            margin = FieldProjection.Value(permissions, 800m, "selling_price", "estimated_cost"),
        });
    }
}
