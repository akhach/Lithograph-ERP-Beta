namespace Lithograph.Domain.Modules.Access;

public sealed class Permission
{
    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Module { get; set; } = string.Empty;

    public string? SensitivityClass { get; set; }

    /// <summary>False when the code is in the catalog but no screen or endpoint uses it yet.</summary>
    public bool Enforced { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public ICollection<RolePermission> RoleAssignments { get; } = new List<RolePermission>();
}
