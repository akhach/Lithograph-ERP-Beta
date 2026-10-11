namespace Lithograph.Application.Modules.Access;

/// <summary>The signed-in user and their permissions, loaded once for the current request.</summary>
public interface ICallerAccess
{
    Task<Caller?> GetAsync(CancellationToken cancellationToken);
}

public sealed record Caller(Guid UserId, string Username, IReadOnlySet<string> Permissions);
