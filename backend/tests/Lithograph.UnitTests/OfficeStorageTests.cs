using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Rehearsal;

namespace Lithograph.UnitTests;

public sealed class OfficeStorageTests
{
    internal const string Artwork = @"E:\Persistent\Images";
    private const string Temporary = @"C:\Scratch";
    private const string Disposable = Temporary + @"\lithograph-beta-files\0123456789abcdef0123456789abcdef";
    internal static readonly OfficeStorageBoundaries Roots = new(
        Temporary, @"E:\Published\App", @"E:\Public", @"F:\Source", @"E:\Copies", @"E:\Restricted");

    internal static DirectoryFacts Direct(string path) => new(path, true, false, false);

    [Theory]
    [InlineData(Artwork)]
    [InlineData(@"e:/persistent/IMAGES//")]
    [InlineData(@"E:\Copies-2\Images")]
    [InlineData(@"E:\Published\Application")]
    [InlineData(@"D:\Lithograph ERP Beta Synthetic\Images")]
    [InlineData(@"D:\LithographBetaFiles2\Images")]
    public void PersistentAndIndependentSiblingsAreAccepted(string path) =>
        Assert.True(StoragePathGuard.AcceptsOffice(path, Roots, Direct));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("images")]
    [InlineData(@"E:images")]
    [InlineData(@"E:\")]
    [InlineData(@"\images")]
    [InlineData(@"\\server\share\images")]
    [InlineData(@"\\?\E:\Persistent\Images")]
    [InlineData(@"E:\Persistent\..\Copies")]
    [InlineData(@"E:\COPIES.\Images")]
    [InlineData(@"E:\COPIES~1\Images")]
    [InlineData(@"E:\Persistent\images:stream")]
    [InlineData(@"E:\Temp\Images")]
    [InlineData(@"C:\Scratch\Images")]
    [InlineData(@"E:\App\WWWROOT\Images")]
    [InlineData(@"E:\public")]
    [InlineData(@"F:\Source\Images")]
    [InlineData(@"e:\published\APP\")]
    [InlineData(@"E:\Published")]
    [InlineData(@"E:\Published\App\Images")]
    [InlineData(@"E:\Restricted\Images")]
    [InlineData(@"E:\Copies\Images")]
    [InlineData(FileStorageLocations.DevelopmentDirectory)]
    [InlineData(FileStorageLocations.StoreRoot)]
    [InlineData(@"D:\LithographBetaFiles\rehearsal")]
    [InlineData(@"D:\LithographBetaFiles\rehearsal-restore\Images")]
    [InlineData(@"D:\LithographBetaFiles\rehearsal-backup\files")]
    [InlineData(RehearsalPathGuard.ProtectedInstallation)]
    [InlineData(@"d:\LITHOGRAPH ERP\Images")]
    public void InvalidOrProtectedLocationsAreRejected(string? path) =>
        Assert.False(StoragePathGuard.AcceptsOffice(path, Roots, Direct));

    [Fact]
    public void MissingOrUnsafeFactsDoNotAuthorizeStorage()
    {
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, null, Direct));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots with { Backup = "" }, Direct));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == Roots.Backup ? null : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == Roots.Public ? Direct(Artwork) : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == FileStorageLocations.StoreRoot ? Direct(Artwork) : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == RehearsalPairs.Restore.Directory ? Direct(Artwork) : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == Artwork ? null : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, _ => throw new UnauthorizedAccessException()));
        foreach (var path in new[] { @"E:\Persistent", Artwork })
        {
            DirectoryFacts[] unsafeDirectories =
            [
                Direct(path) with { IsFixed = false },
                Direct(path) with { IsRedirected = true },
                Direct(path) with { HasGitEntry = true },
                Direct(path) with { HasGitEntry = null },
                Direct(path) with { FinalPath = null },
                Direct(@"E:\Other"),
            ];
            foreach (var unsafeFacts in unsafeDirectories)
            {
                Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == path ? unsafeFacts : Direct(p)));
            }
        }
    }

    [Fact]
    public void OnlyDirectDisposableLeafCanBeErased()
    {
        Assert.True(FileStorageRules.CanErase(Disposable, Temporary, Direct));
        foreach (var path in new[] { Artwork, @"E:\Persistent", Artwork + @"\Child", Temporary, Temporary + @"\",
                     Path.GetDirectoryName(Disposable)!, Disposable + @"\Child", Temporary + @"\Other", Roots.Backup })
        {
            Assert.False(FileStorageRules.CanErase(path, Temporary, Direct));
        }

        foreach (var redirect in new[] { Temporary, Path.GetDirectoryName(Disposable)!, Disposable })
        {
            Assert.False(FileStorageRules.CanErase(Disposable, Temporary, p => p == redirect ? Direct(Artwork) : Direct(p)));
            Assert.False(FileStorageRules.CanErase(Disposable, Temporary, p => p == redirect ? null : Direct(p)));
            Assert.False(FileStorageRules.CanErase(Disposable, Temporary, p => Direct(p) with { IsRedirected = p == redirect }));
        }
    }

    [Fact]
    public void NonOperationalStorageCannotSelectOffice()
    {
        foreach (var environment in new[] { "Testing", "Development", "Production", "Rehearsal" })
        {
            Assert.NotEmpty(FileStorageRules.GetFailures(environment, Artwork));
        }

        foreach (var pair in RehearsalPairs.All)
        {
            Assert.NotEmpty(RehearsalPathGuard.Failures(pair.Directory, _ => Artwork));
            Assert.NotEmpty(FileStorageRules.GetFailures("Rehearsal", pair.Directory, "Database=lithograph_beta_office"));
        }
    }
}
