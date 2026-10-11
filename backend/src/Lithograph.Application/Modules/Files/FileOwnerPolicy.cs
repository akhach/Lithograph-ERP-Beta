using Lithograph.Application.Modules.Access;

namespace Lithograph.Application.Modules.Files;

public enum FileOwnerAction
{
    Attach,
    Read,
    Detach,
}

public enum FileOwnerAnswer
{
    Allow,
    Deny,
    Missing,
}

/// <summary>
/// Access to an attached file follows the owning record. Detach requires this policy to allow it.
/// An owner type with no registered policy is rejected.
/// </summary>
public interface IFileOwnerPolicy
{
    string OwnerType { get; }

    Task<FileOwnerAnswer> EvaluateAsync(
        Caller caller,
        Guid ownerId,
        Guid fileId,
        FileOwnerAction action,
        CancellationToken cancellationToken);
}
