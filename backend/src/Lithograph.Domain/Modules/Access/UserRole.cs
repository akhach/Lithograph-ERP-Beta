namespace Lithograph.Domain.Modules.Access;

public sealed class UserRole
{
    public Guid UserId { get; set; }

    public Guid RoleId { get; set; }

    public DateTimeOffset AssignedAt { get; set; }

    public UserAccount User { get; set; } = null!;

    public Role Role { get; set; } = null!;
}
