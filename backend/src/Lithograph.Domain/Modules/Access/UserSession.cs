namespace Lithograph.Domain.Modules.Access;

/// <summary>A server session. Only the hash of the cookie token is stored.</summary>
public sealed class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset LastActivityAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public UserAccount User { get; set; } = null!;
}
