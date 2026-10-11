namespace Lithograph.Domain.Modules.Work;

public sealed class WorkOrder
{
    public Guid Id { get; set; }

    public string ReferenceNumber { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public Guid? ProjectId { get; set; }

    public Guid? CustomerCompanyId { get; set; }

    public Guid? CustomerContactId { get; set; }

    public Guid? RepresentativeContactId { get; set; }

    public Guid OrderTypeId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int Quantity { get; set; }

    public string WorkState { get; set; } = string.Empty;

    public DateTimeOffset? WorkFinishedAt { get; set; }

    public DateTimeOffset? CancelledAt { get; set; }

    public string? CancellationReason { get; set; }

    public DateTimeOffset? Deadline { get; set; }

    public bool IsUrgent { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid CreatedByUserId { get; set; }
}
