namespace Lithograph.Application.Modules.Access;

public sealed record PermissionResponse(
    Guid Id,
    string Code,
    string Name,
    string Module,
    string? SensitivityClass,
    bool Enforced,
    string? Description);

public sealed record RoleSummaryResponse(Guid Id, string Name, string? Description, bool IsSystem, int UserCount);

public sealed record RoleDetailResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    int UserCount,
    IReadOnlyList<Guid> PermissionIds);

public sealed record UserSummaryResponse(Guid Id, string Username, bool IsActive, IReadOnlyList<string> Roles);

public sealed record UserRoleResponse(Guid Id, string Name, bool IsSystem);

public sealed record UserDetailResponse(
    Guid Id,
    string Username,
    bool IsActive,
    IReadOnlyList<UserRoleResponse> Roles,
    IReadOnlyList<string> EffectivePermissions);

public sealed record AccessChangeResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    string? ActorUsername,
    string SubjectType,
    Guid SubjectId,
    string? SubjectName,
    string Action,
    string Summary);

public sealed record UserWrite(string? Username, string? Password, bool IsActive, IReadOnlyList<Guid>? RoleIds);

public sealed record RoleWrite(string? Name, string? Description, IReadOnlyList<Guid>? PermissionIds);

public interface IAccessAdministration
{
    Task<IReadOnlyList<UserSummaryResponse>> ListUsersAsync(CancellationToken cancellationToken = default);

    Task<UserDetailResponse> GetUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<UserDetailResponse> CreateUserAsync(Caller actor, UserWrite request, CancellationToken cancellationToken = default);

    Task<UserDetailResponse> UpdateUserAsync(Caller actor, Guid userId, UserWrite request, CancellationToken cancellationToken = default);

    Task ResetPasswordAsync(Caller actor, Guid userId, string? password, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoleSummaryResponse>> ListRolesAsync(CancellationToken cancellationToken = default);

    Task<RoleDetailResponse> GetRoleAsync(Guid roleId, CancellationToken cancellationToken = default);

    Task<RoleDetailResponse> CreateRoleAsync(Caller actor, RoleWrite request, CancellationToken cancellationToken = default);

    Task<RoleDetailResponse> UpdateRoleAsync(Caller actor, Guid roleId, RoleWrite request, CancellationToken cancellationToken = default);

    Task DeleteRoleAsync(Caller actor, Guid roleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AccessChangeResponse>> ListChangesAsync(Guid? subjectId, CancellationToken cancellationToken = default);
}
