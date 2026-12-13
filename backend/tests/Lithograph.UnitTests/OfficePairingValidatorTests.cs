using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using static Lithograph.UnitTests.InstallationPairingTests;

namespace Lithograph.UnitTests;

public sealed class OfficePairingValidatorTests
{
    private const string Sentinel = "synthetic-sensitive-sentinel";
    private const string Connection = "Host=127.0.0.1;Port=1;Database=lithograph_beta_office;"
        + $"Username=lithograph_beta_office_app;Password={Sentinel}";

    private sealed class Scenario
    {
        internal List<string> Trace { get; } = [];
        internal string? Effective { get; init; } = "Office";
        internal string[]? Selections { get; init; } = ["Office"];
        internal string? DatabaseConfiguration { get; init; } = Connection;
        internal OfficeStorageBoundaries? Boundaries { get; init; } = OfficeStorageTests.Roots;
        internal Func<string, DirectoryFacts?> Inspect { get; init; } = OfficeStorageTests.Direct;
        internal Func<IdentityRead>? Expected { get; init; } = () => IdentityRead.FromValues(A);
        internal Func<IdentityRead>? Database { get; init; } = () => IdentityRead.FromValues(A);
        internal Func<IdentityRead>? Artwork { get; init; } = () => IdentityRead.FromValues(A);

        internal PairingResult Validate() => OfficePairingValidator.Validate(
            Effective, Selections, DatabaseConfiguration, OfficeStorageTests.Artwork, Boundaries,
            path =>
            {
                if (Trace.Count == 0 || Trace[^1] != "storage")
                {
                    Trace.Add("storage");
                }

                return Inspect(path);
            },
            Track("expected", Expected), Track("database", Database), Track("artwork", Artwork));

        private Func<IdentityRead>? Track(string source, Func<IdentityRead>? read) => read is null ? null : () =>
        {
            Trace.Add(source);
            return read();
        };
    }

    [Fact]
    public void EnvironmentAndConnectionFailuresStopBeforeStorageInspection()
    {
        var fallback = new Scenario { Effective = "Production" };
        Assert.Equal(PairingStage.Environment, fallback.Validate().Stage);
        Assert.Empty(fallback.Trace);

        foreach (var selections in new string[]?[] { null, [], ["office"], ["Office", "Testing"] })
        {
            var scenario = new Scenario { Selections = selections, DatabaseConfiguration = null };
            Assert.Equal(PairingStage.Environment, scenario.Validate().Stage);
            Assert.Empty(scenario.Trace);
        }

        var wrong = new Scenario { DatabaseConfiguration = $"{Connection};Host=remote.invalid" };
        var result = wrong.Validate();
        Assert.Equal(PairingStage.DatabaseConfiguration, result.Stage);
        Assert.DoesNotContain(Sentinel, result.ToString(), StringComparison.Ordinal);
        Assert.Empty(wrong.Trace);
    }

    [Fact]
    public void InvalidOrUnreadableBoundariesStopBeforeAnyIdentityRead()
    {
        var overlap = new Scenario { Boundaries = OfficeStorageTests.Roots with { Release = OfficeStorageTests.Artwork } };
        Assert.Equal(PairingStage.ArtworkStorage, overlap.Validate().Stage);
        Assert.Equal(["storage"], overlap.Trace);

        var failed = new Scenario { Inspect = _ => throw new InvalidOperationException(Sentinel) };
        Assert.Equal(new PairingResult(PairingStage.ArtworkStorage, PairingIssue.ReadFailed), failed.Validate());
        Assert.Equal(["storage"], failed.Trace);
    }

    [Fact]
    public void IdentityFailuresStopAtTheirSourceAndDoNotExposeReaderDetails()
    {
        (Func<IdentityRead> Read, PairingIssue Issue)[] failures =
        [
            (() => default, PairingIssue.Missing),
            (() => IdentityRead.Unavailable, PairingIssue.Unavailable),
            (() => IdentityRead.Failed, PairingIssue.ReadFailed),
            (() => IdentityRead.FromValues(Sentinel), PairingIssue.Invalid),
            (() => IdentityRead.FromValues(A, B), PairingIssue.Ambiguous),
            (() => throw new InvalidOperationException($"{Connection};{A}"), PairingIssue.ReadFailed),
        ];
        foreach (var (read, issue) in failures)
        {
            var expected = new Scenario { Expected = read };
            Assert.Equal(new PairingResult(PairingStage.ConfigurationIdentity, issue), expected.Validate());
            Assert.Equal(["storage", "expected"], expected.Trace);

            var database = new Scenario { Database = read };
            Assert.Equal(new PairingResult(PairingStage.DatabaseIdentity, issue), database.Validate());
            Assert.Equal(["storage", "expected", "database"], database.Trace);

            var artwork = new Scenario { Artwork = read };
            var result = artwork.Validate();
            Assert.Equal(new PairingResult(PairingStage.ArtworkIdentity, issue), result);
            Assert.DoesNotContain(Sentinel, result.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(A, result.ToString(), StringComparison.Ordinal);
            Assert.Equal(["storage", "expected", "database", "artwork"], artwork.Trace);
        }
    }

    [Fact]
    public void AbsentReadersDoNotProvideFallbackIdentities()
    {
        var missing = new Scenario { Expected = null };
        Assert.Equal(new PairingResult(PairingStage.ConfigurationIdentity, PairingIssue.Unavailable), missing.Validate());
        Assert.Equal(["storage"], missing.Trace);
        var database = new Scenario { Database = null };
        Assert.Equal(new PairingResult(PairingStage.DatabaseIdentity, PairingIssue.Unavailable), database.Validate());
        Assert.Equal(["storage", "expected"], database.Trace);
        var artwork = new Scenario { Artwork = null };
        Assert.Equal(new PairingResult(PairingStage.ArtworkIdentity, PairingIssue.Unavailable), artwork.Validate());
        Assert.Equal(["storage", "expected", "database"], artwork.Trace);
    }

    [Fact]
    public void MultipleReadersCannotOverrideAConflictingIdentity()
    {
        var calls = 0;
        Func<IdentityRead> conflicting = () => { calls++; return IdentityRead.FromValues(B); };
        conflicting += () => { calls++; return IdentityRead.FromValues(A); };
        var result = OfficePairingValidator.Validate("Office", ["Office"], Connection,
            OfficeStorageTests.Artwork, OfficeStorageTests.Roots, OfficeStorageTests.Direct,
            () => IdentityRead.FromValues(A), conflicting, () => IdentityRead.FromValues(A));
        Assert.Equal(new PairingResult(PairingStage.DatabaseIdentity, PairingIssue.Ambiguous), result);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void DecisiveDatabaseMismatchSkipsArtwork()
    {
        var database = new Scenario { Database = () => IdentityRead.FromValues(B) };
        Assert.Equal(new PairingResult(PairingStage.DatabaseIdentity, PairingIssue.Mismatch), database.Validate());
        Assert.Equal(["storage", "expected", "database"], database.Trace);

        var artwork = new Scenario { Artwork = () => IdentityRead.FromValues(B) };
        Assert.Equal(new PairingResult(PairingStage.ArtworkIdentity, PairingIssue.Mismatch), artwork.Validate());
        Assert.Equal(["storage", "expected", "database", "artwork"], artwork.Trace);
    }

    [Fact]
    public void MatchingOncePerSourceStillCannotBuildOrPrepareAnOfficeHost()
    {
        var scenario = new Scenario();
        Assert.True(scenario.Validate().Matches);
        Assert.Equal(["storage", "expected", "database", "artwork"], scenario.Trace);

        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        builder.Configuration[DatabaseOptions.ConnectionStringKey] = Connection;
        builder.Configuration["Files:StoragePath"] = OfficeStorageTests.Artwork;
        builder.Configuration["Access:SynchronizeOnStartup"] = "true";
        var before = builder.Services.ToArray();
        var refusal = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
        Assert.Equal(OfficeEnvironment.Unavailable, refusal.Message);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);

        var missing = FileStorageRules.NewTestPath();
        var options = new FileStorageOptionsValidator(builder.Environment, builder.Configuration);
        Assert.True(options.Validate(null, new FileStorageOptions { StoragePath = missing }).Failed);
        Assert.False(Directory.Exists(missing));
        Assert.Equal(["storage", "expected", "database", "artwork"], scenario.Trace);
    }
}
