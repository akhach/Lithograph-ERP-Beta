using System.Text.Json.Serialization;

namespace Lithograph.Application.Modules.Access;

public static class AccessCookies
{
    public const string SessionName = "lithograph.session";

    public const string CsrfCookieName = "lithograph.csrf";

    public const string CsrfHeaderName = "X-CSRF-Token";
}

public sealed class AuthenticationOptions
{
    public const string SectionName = "Authentication";

    public int SessionLifetimeHours { get; set; } = 12;

    public int SessionIdleHours { get; set; } = 8;

    public int ActivityTouchMinutes { get; set; } = 5;

    public int LoginPermitLimit { get; set; } = 10;

    public int LoginWindowSeconds { get; set; } = 60;

    public int LockTimeoutSeconds { get; set; } = 5;
}

public enum SessionStatus
{
    Valid,
    Missing,
    Expired,
    Revoked,
}

public sealed record SessionValidation(SessionStatus Status, Guid? UserId, string? Username);

public sealed record SetupStatusResponse(bool RequiresSetup);

public sealed record SessionEmployeeBadge(string Initials, string AvatarColor, string FullName);

public sealed record CurrentUserResponse(
    Guid Id,
    string Username,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    SessionEmployeeBadge? Employee = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WorkTrackingOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LocalFinancialOpening { get; init; }
}

public sealed record LoginResult(CurrentUserResponse User, string SessionToken, DateTimeOffset ExpiresAt);

/// <summary>Test seam. Production does nothing. A thrown exception must leave the setup transaction uncommitted.</summary>
public interface IAccessSetupFault
{
    void AfterDirectorPersisted();
}

public interface IAccessCatalog
{
    Task SynchronizeAsync(CancellationToken cancellationToken = default);
}

public interface ISessionValidator
{
    Task<SessionValidation> ValidateAsync(string sessionToken, CancellationToken cancellationToken = default);
}

public interface IAccessService
{
    Task<SetupStatusResponse> GetSetupStatusAsync(CancellationToken cancellationToken = default);

    Task SetupDirectorAsync(string password, CancellationToken cancellationToken = default);

    Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken = default);

    Task LogoutAsync(string? sessionToken, CancellationToken cancellationToken = default);

    Task<CurrentUserResponse> GetCurrentUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(
        Guid userId,
        string? currentSessionToken,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);
}
