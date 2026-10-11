using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.People;

public sealed record EmployeeResponse(
    Guid Id,
    string FullName,
    string Initials,
    string AvatarColor,
    bool IsActive,
    Guid? UserId,
    string? Username,
    bool? UserIsActive);

public sealed record LoginAccountChoice(Guid Id, string Username, bool IsActive, bool Linked);

public sealed record EmployeeWrite(string? FullName, string? Initials, string? AvatarColor, bool IsActive, Guid? UserId);

public sealed record EmployeeBadge(string Initials, string AvatarColor, string FullName);

public interface IEmployeeIdentity
{
    Task<EmployeeBadge?> FindForUserAsync(Guid userId, CancellationToken cancellationToken = default);
}

public interface IEmployeeAdministration
{
    Task<IReadOnlyList<EmployeeResponse>> ListAsync(string? search, string? status, CancellationToken cancellationToken = default);

    Task<EmployeeResponse> GetAsync(Guid employeeId, CancellationToken cancellationToken = default);

    Task<EmployeeResponse> CreateAsync(Caller actor, EmployeeWrite request, CancellationToken cancellationToken = default);

    Task<EmployeeResponse> UpdateAsync(Caller actor, Guid employeeId, EmployeeWrite request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LoginAccountChoice>> ListLoginAccountsAsync(CancellationToken cancellationToken = default);
}
