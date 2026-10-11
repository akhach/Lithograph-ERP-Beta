namespace Lithograph.Domain.Modules.Access;

public sealed class UserAccount
{
    public Guid Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public string NormalizedUsername { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public ICollection<UserRole> RoleAssignments { get; } = new List<UserRole>();

    public ICollection<UserSession> Sessions { get; } = new List<UserSession>();
}
