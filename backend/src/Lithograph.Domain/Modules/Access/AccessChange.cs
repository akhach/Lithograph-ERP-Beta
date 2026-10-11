namespace Lithograph.Domain.Modules.Access;

/// <summary>One access assignment change. The summary never contains a password, hash, or session token.</summary>
public sealed class AccessChange
{
    public Guid Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public Guid? ActorUserId { get; set; }

    public string SubjectType { get; set; } = string.Empty;

    public Guid SubjectId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public UserAccount? Actor { get; set; }
}

public static class AccessSubjects
{
    public const string User = "user";

    public const string Role = "role";
}

public static class AccessActions
{
    public const string UserCreated = "user.created";

    public const string UserUpdated = "user.updated";

    public const string PasswordReset = "user.password_reset";

    public const string PasswordChanged = "user.password_changed";

    public const string RoleCreated = "role.created";

    public const string RoleUpdated = "role.updated";

    public const string RoleDeleted = "role.deleted";

    public const string CatalogSynchronized = "role.catalog_synchronized";
}
