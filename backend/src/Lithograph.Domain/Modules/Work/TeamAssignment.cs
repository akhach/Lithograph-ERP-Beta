namespace Lithograph.Domain.Modules.Work;

public sealed class TeamAssignment
{
    public Guid Id { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid? OrderId { get; set; }

    public string Role { get; set; } = string.Empty;

    public Guid EmployeeId { get; set; }
}
