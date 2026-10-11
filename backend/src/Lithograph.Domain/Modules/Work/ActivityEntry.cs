namespace Lithograph.Domain.Modules.Work;

public sealed class ActivityEntry
{
    public Guid Id { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid? OrderId { get; set; }

    public Guid ActorUserId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}
