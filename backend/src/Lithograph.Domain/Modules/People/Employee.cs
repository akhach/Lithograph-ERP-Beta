namespace Lithograph.Domain.Modules.People;

/// <summary>An employee record. The optional user id is a login link, not a permission grant.</summary>
public sealed class Employee
{
    public Guid Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string Initials { get; set; } = string.Empty;

    public string AvatarColor { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public Guid? UserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }
}
