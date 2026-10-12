namespace Lithograph.Application.Modules.Access;

public interface IDirectorMembership
{
    Task<bool> IsActiveDirectorAsync(Guid userId, CancellationToken cancellationToken = default);
}
