namespace Lithograph.Domain.Modules.Calculation;

/// <summary>
/// Director authorization of one released output (Q-41). The hash is the authorized dependency configuration.
/// Release grants visibility of that output, not customer-price approval.
/// </summary>
public sealed class ReleaseAuthorization
{
    public Guid Id { get; set; }

    public Guid VersionId { get; set; }

    public string FieldId { get; set; } = string.Empty;

    public Guid AuthorizedByUserId { get; set; }

    public DateTimeOffset AuthorizedAt { get; set; }

    public string ConfigurationHash { get; set; } = string.Empty;
}
