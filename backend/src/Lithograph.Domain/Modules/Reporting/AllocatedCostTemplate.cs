namespace Lithograph.Domain.Modules.Reporting;

public static class PilotDesignAccess
{
    // Not a catalog entry. Only guarded test fixtures provision this capability.
    public const string Design = "reporting.design_allocated_cost_pilot";
}

public sealed class AllocatedCostTemplate
{
    public Guid Id { get; init; }
    public required string Draft { get; set; }
    public int Revision { get; set; }
    public int PublishedVersion { get; set; }
}

public sealed class AllocatedCostVersion
{
    public Guid TemplateId { get; init; }
    public int Version { get; init; }
    public required string Definition { get; init; }
}

public sealed class AllocatedCostShare
{
    public Guid TemplateId { get; init; }
    public Guid UserId { get; init; }
}
