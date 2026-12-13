namespace Lithograph.Infrastructure;

// An installation identifier, independent of the Access first-run singleton.
internal sealed record InstallationIdentity
{
    private readonly Guid value;

    private InstallationIdentity(Guid value) => this.value = value;

    // Only lowercase, hyphenated UUID text (8-4-4-4-12). TryParseExact alone
    // also accepts surrounding whitespace and uppercase hexadecimal digits.
    internal static InstallationIdentity? Parse(string? text) =>
        Guid.TryParseExact(text, "D", out var id) && id != Guid.Empty && text == id.ToString("D")
            ? new InstallationIdentity(id)
            : null;

    public override string ToString() => nameof(InstallationIdentity);
}

internal enum PairingIssue
{
    Missing,
    Unavailable,
    Invalid,
    Ambiguous,
    ReadFailed,
    Mismatch,
    None,
}

// The default read is missing. A failed read cannot also carry a usable identity.
internal readonly struct IdentityRead
{
    private IdentityRead(PairingIssue issue, InstallationIdentity? identity = null) =>
        (Issue, Identity) = (issue, identity);

    internal PairingIssue Issue { get; }
    internal InstallationIdentity? Identity { get; }

    internal static IdentityRead Unavailable => new(PairingIssue.Unavailable);
    internal static IdentityRead Ambiguous => new(PairingIssue.Ambiguous);
    internal static IdentityRead Failed => new(PairingIssue.ReadFailed);

    internal static IdentityRead FromValues(params ReadOnlySpan<string?> values) => values switch
    {
        [] or [null] => new(PairingIssue.Missing),
        [var text] => InstallationIdentity.Parse(text) is { } identity
            ? new(PairingIssue.None, identity)
            : new(PairingIssue.Invalid),
        _ => Ambiguous,
    };
}

internal enum PairingStage
{
    NotChecked,
    Environment,
    DatabaseConfiguration,
    ArtworkStorage,
    ConfigurationIdentity,
    DatabaseIdentity,
    ArtworkIdentity,
    Paired,
}

internal readonly record struct PairingResult(PairingStage Stage, PairingIssue Issue)
{
    internal bool Matches => Stage == PairingStage.Paired && Issue == PairingIssue.None;
}

internal static class InstallationPairing
{
    internal static PairingResult Compare(IdentityRead expected, IdentityRead database, IdentityRead artwork) =>
        CheckExpected(expected)
        ?? CheckResource(expected, database, PairingStage.DatabaseIdentity)
        ?? CheckResource(expected, artwork, PairingStage.ArtworkIdentity)
        ?? new PairingResult(PairingStage.Paired, PairingIssue.None);

    internal static PairingResult? CheckExpected(IdentityRead expected) =>
        expected.Identity is null ? new(PairingStage.ConfigurationIdentity, expected.Issue) : null;

    internal static PairingResult? CheckResource(IdentityRead expected, IdentityRead resource, PairingStage stage)
    {
        if (resource.Identity is null)
        {
            return new(stage, resource.Issue);
        }

        return resource.Identity != expected.Identity ? new(stage, PairingIssue.Mismatch) : null;
    }
}
