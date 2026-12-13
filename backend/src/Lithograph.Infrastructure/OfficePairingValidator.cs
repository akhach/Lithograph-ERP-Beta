using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;

namespace Lithograph.Infrastructure;

// A read-only check of supplied facts, not an application startup path or authorization.
internal static class OfficePairingValidator
{
    internal static PairingResult Validate(
        string? environment, IReadOnlyCollection<string>? selections,
        string? connectionString, string? artworkPath, OfficeStorageBoundaries? boundaries,
        Func<string, DirectoryFacts?>? inspect,
        Func<IdentityRead>? readExpected, Func<IdentityRead>? readDatabase, Func<IdentityRead>? readArtwork)
    {
        if (selections is null || !OfficeEnvironment.IsSelected(environment, selections))
        {
            return new(PairingStage.Environment, PairingIssue.Invalid);
        }

        if (DatabaseOptionsValidator.GetFailures(OfficeEnvironment.Name, connectionString).Count != 0)
        {
            return new(PairingStage.DatabaseConfiguration, PairingIssue.Invalid);
        }

        try
        {
            if (inspect is null || !inspect.HasSingleTarget || !StoragePathGuard.AcceptsOffice(artworkPath, boundaries, inspect))
            {
                return new(PairingStage.ArtworkStorage, PairingIssue.Invalid);
            }
        }
        catch (Exception)
        {
            return new(PairingStage.ArtworkStorage, PairingIssue.ReadFailed);
        }

        var expected = Read(readExpected);
        if (InstallationPairing.CheckExpected(expected) is { } configurationFailure)
        {
            return configurationFailure;
        }

        var database = Read(readDatabase);
        if (InstallationPairing.CheckResource(expected, database, PairingStage.DatabaseIdentity) is { } databaseFailure)
        {
            return databaseFailure;
        }

        return InstallationPairing.Compare(expected, database, Read(readArtwork));
    }

    private static IdentityRead Read(Func<IdentityRead>? reader)
    {
        if (reader is null)
        {
            return IdentityRead.Unavailable;
        }

        // A multicast Func would silently discard every result except the last.
        if (!reader.HasSingleTarget)
        {
            return IdentityRead.Ambiguous;
        }

        try
        {
            return reader();
        }
        catch (Exception)
        {
            // Never propagate a source exception, which could contain protected data.
            return IdentityRead.Failed;
        }
    }
}
