namespace Lithograph.Domain.Modules.Probe;

/// <summary>
/// Not a business entity and not mapped unless a test opts in.
/// Its namespace makes a tracked write look like another module.
/// </summary>
public sealed class BoundaryProbeRecord
{
    public Guid Id { get; set; }
}
