using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Rehearsal;

namespace Lithograph.UnitTests;

public sealed class OfficeStorageTests
{
    internal const string Artwork = @"E:\Persistent\Images";
    private const string Temporary = @"C:\Scratch";
    private const string Disposable = Temporary + @"\lithograph-beta-files\0123456789abcdef0123456789abcdef";
    internal static readonly OfficeStorageBoundaries Roots = new(
        Temporary, @"E:\Published\App", @"E:\Public", new(@"F:\Source"), new(@"E:\Copies"), @"E:\Restricted");

    internal static DirectoryFacts.Existing Direct(string path) => new(path, true, false, false);

    [Fact]
    public void OfficeOnlyHostNeedsNeitherCheckoutNorDevelopmentDriveNorConnectedBackup()
    {
        const string images = @"C:\Persistent\Images";
        var inventory = new OfficeStorageBoundaries(Temporary, @"C:\Published", @"C:\Public",
            new(null, NotApplicable: true), new(@"X:\PairedCopies"));

        static DirectoryFacts OfficeOnly(string path) => path switch
        {
            @"D:\" or @"X:\" => new DirectoryFacts.ConfirmedAbsent(),
            _ when path.StartsWith(@"C:\", StringComparison.Ordinal) => Direct(path),
            _ => throw new InvalidOperationException("Unexpected lookup below an absent volume."),
        };

        Assert.True(StoragePathGuard.AcceptsOffice(images, inventory, OfficeOnly));
        Assert.True(StoragePathGuard.AcceptsOffice(images, inventory with { Backup = new(null, NotApplicable: true) }, OfficeOnly));
        Assert.False(StoragePathGuard.AcceptsOffice(images, inventory, p => p == @"X:\" ? null : OfficeOnly(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(images, inventory, p => p == @"D:\" ? null : OfficeOnly(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(images, inventory, p =>
            p == images ? new DirectoryFacts.ConfirmedAbsent() : OfficeOnly(p)));
    }

    [Fact]
    public void AbsentDirectoriesStillReserveTheirNamesAndRequireDirectExistingParents()
    {
        var inventory = Roots with { Backup = new(@"E:\Archive\Copies") };
        DirectoryFacts WithoutInstallations(string path) =>
            path == FileStorageLocations.StoreRoot || path == inventory.Checkout.Path || path == inventory.Backup.Path
                ? new DirectoryFacts.ConfirmedAbsent() : Direct(path);

        Assert.True(StoragePathGuard.AcceptsOffice(Artwork, inventory, WithoutInstallations));
        Assert.True(StoragePathGuard.AcceptsOffice(@"E:\Archive\Copies2", inventory, WithoutInstallations));
        Assert.False(StoragePathGuard.AcceptsOffice(@"E:\Archive", inventory, WithoutInstallations));
        Assert.False(StoragePathGuard.AcceptsOffice(@"E:\Archive\Copies\Images", inventory, WithoutInstallations));
        Assert.False(StoragePathGuard.AcceptsOffice(@"F:\Source\Images", inventory, WithoutInstallations));
        Assert.False(StoragePathGuard.AcceptsOffice(RehearsalPairs.Source.Directory, inventory, WithoutInstallations));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, inventory, p =>
            p == @"E:\Archive" ? Direct(p) with { IsRedirected = true } : WithoutInstallations(p)));
    }

    [Fact]
    public void UnknownOrConflictingInventoryCannotStandInForAbsence()
    {
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots with { Checkout = default }, Direct));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots with { Backup = new(Artwork, NotApplicable: true) }, Direct));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p =>
            p == Roots.Backup.Path ? throw new UnauthorizedAccessException() : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p =>
            p == Roots.Backup.Path ? Direct(p) with { FinalPath = null } : Direct(p)));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == RehearsalPairs.Source.Directory ? null : Direct(p)));
    }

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
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots with { Backup = new("") }, Direct));
        Assert.False(StoragePathGuard.AcceptsOffice(Artwork, Roots, p => p == Roots.Backup.Path ? null : Direct(p)));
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
                     Path.GetDirectoryName(Disposable)!, Disposable + @"\Child", Temporary + @"\Other", Roots.Backup.Path! })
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
