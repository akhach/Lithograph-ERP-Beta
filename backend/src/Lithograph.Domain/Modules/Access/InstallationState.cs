namespace Lithograph.Domain.Modules.Access;

/// <summary>
/// Single installation row. Once <see cref="InitializedAt"/> is set, first-run setup stays closed
/// even if the director user row is later removed.
/// </summary>
public sealed class InstallationState
{
    public const short SingletonId = 1;

    public short Id { get; set; } = SingletonId;

    public DateTimeOffset? InitializedAt { get; set; }
}
