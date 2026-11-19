using Lithograph.Domain.Modules.Files;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Rehearsal;
using Microsoft.Extensions.Options;

namespace Lithograph.UnitTests.Files;

public sealed class FileStorageRulesTests
{
    [Fact]
    public void Retention_UsesUploadTimeUntilDetach_ThenDetachTime()
    {
        var cutoff = DateTimeOffset.Parse("2026-10-11T00:00:00Z");
        var old = cutoff.AddHours(-1);
        var recent = cutoff.AddHours(1);
        Assert.True(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.Temporary, old, null), cutoff));
        Assert.False(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.Temporary, recent, null), cutoff));
        Assert.False(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.Attached, old, null, "test"), cutoff));
        Assert.False(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.Retained, old, recent), cutoff));
        Assert.True(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.Retained, old, old), cutoff));
        Assert.True(FileLifecycle.IsReadyForDeletion(Sample(FileLifecycle.DeletionPending, recent, recent), cutoff));
        Assert.False(FileLifecycle.IsReadyForDeletion(null, cutoff));
    }

    private static StoredFile Sample(string lifecycle, DateTimeOffset uploadedAt, DateTimeOffset? detachedAt, string? ownerType = null) => new()
    {
        Lifecycle = lifecycle,
        UploadedAt = uploadedAt,
        DetachedAt = detachedAt,
        OwnerType = ownerType,
        OwnerId = ownerType is null ? null : Guid.CreateVersion7(),
    };

    [Fact]
    public void DevelopmentPath_IsTheDedicatedDirectory_AndTestingCannotUseIt()
    {
        Assert.Empty(FileStorageRules.GetFailures("Development", FileStorageLocations.DevelopmentDirectory));
        Assert.Contains(
            FileStorageLocations.DevelopmentDirectory,
            FileStorageRules.GetFailures("Development", Path.GetTempPath()).Single(),
            StringComparison.Ordinal);
        Assert.Contains(
            "development image directory",
            FileStorageRules.GetFailures("Testing", FileStorageLocations.DevelopmentDirectory).Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "web root",
            FileStorageRules.GetFailures("Testing", Path.Combine(Path.GetTempPath(), "wwwroot", "images")).Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "absolute",
            FileStorageRules.GetFailures("Testing", "images").Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.False(FileStorageRules.CanErase(FileStorageLocations.DevelopmentDirectory));
        Assert.False(FileStorageRules.CanErase(FileStorageLocations.StoreRoot));
        Assert.Throws<InvalidOperationException>(() => TestErase(FileStorageLocations.DevelopmentDirectory));
    }

    [Fact]
    public void Rehearsal_AcceptsOnlyTheMatchingPair_AndRejectsProtectedPaths()
    {
        var source = Connection(RehearsalPairs.Source);
        var restore = Connection(RehearsalPairs.Restore);

        Assert.Empty(FileStorageRules.GetFailures(RehearsalPairs.EnvironmentName, RehearsalPairs.Source.Directory, source));
        Assert.Empty(FileStorageRules.GetFailures(RehearsalPairs.EnvironmentName, RehearsalPairs.Restore.Directory, restore));
        Assert.Contains(
            "crossed pair",
            FileStorageRules.GetFailures(RehearsalPairs.EnvironmentName, RehearsalPairs.Restore.Directory, source).Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            RehearsalPairs.Source.Directory,
            FileStorageRules.GetFailures(RehearsalPairs.EnvironmentName, FileStorageLocations.DevelopmentDirectory, source).Single(),
            StringComparison.Ordinal);
        Assert.Contains(
            "protected directory",
            RehearsalPathGuard.Failures(RehearsalPairs.Source.Directory, _ => FileStorageLocations.DevelopmentDirectory).Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "protected directory",
            RehearsalPathGuard.Failures(RehearsalPairs.Source.Directory, _ => RehearsalPairs.Restore.Directory).Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "not the rehearsal directory",
            RehearsalPathGuard.Failures(RehearsalPairs.Source.Directory, _ => @"D:\RehearsalOutside").Single(),
            StringComparison.OrdinalIgnoreCase);
        Assert.False(FileStorageRules.CanErase(RehearsalPairs.Source.Directory));
        Assert.False(FileStorageRules.CanErase(RehearsalPairs.Restore.Directory));
        Assert.Contains("Rehearsal", FileStorageRules.GetFailures("Production", RehearsalPairs.Source.Directory).Single(), StringComparison.Ordinal);
    }

    [Fact]
    public void RehearsalPath_FollowsAJunctionAwayFromTheNamedDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "lithograph-rehearsal-link-" + Guid.NewGuid().ToString("N"));
        var target = Path.Combine(root, "target");
        var link = Path.Combine(root, "link");
        Directory.CreateDirectory(target);
        try
        {
            var created = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{link}\" \"{target}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
            });
            Assert.NotNull(created);
            Assert.True(created.WaitForExit(10000));
            Assert.Equal(0, created.ExitCode);
            Assert.True((File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0);

            var resolved = WindowsFinalPath.Resolve(link);
            Assert.NotNull(resolved);
            Assert.True(FileStorageRules.PathsEqual(resolved, target));
            Assert.False(FileStorageRules.PathsEqual(resolved, link));
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static string Connection(RehearsalPair pair) =>
        $"Host=localhost;Database={pair.Database};Username={pair.Username};Password=not-a-real-password";

    [Fact]
    public void Prepare_CreatesATemporaryDirectory_AndRejectsAFilePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lithograph-beta-files", Guid.NewGuid().ToString("N"));
        var blocked = directory + ".blocked";
        Directory.CreateDirectory(Path.GetDirectoryName(blocked)!);
        File.WriteAllText(blocked, "x");
        try
        {
            Assert.Empty(FileStorageRules.GetFailures("Testing", directory));
            Assert.Null(FileStorageRules.TryPrepare(directory));
            Assert.True(FileStorageRules.CanErase(directory));
            Assert.Contains("unavailable or not writable", FileStorageRules.TryPrepare(blocked), StringComparison.Ordinal);
            Assert.True(File.Exists(blocked));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }

            File.Delete(blocked);
        }
    }

    [Fact]
    public void DisplayName_DropsPathSegments_AndStorageNamesAreGenerated()
    {
        Assert.Equal("secret.png", FileNames.DisplayName(@"..\..\secret.png"));
        Assert.Equal("photo.webp", FileNames.DisplayName("folder/photo.webp"));
        Assert.Equal("image", FileNames.DisplayName(".."));
        Assert.Equal("image", FileNames.DisplayName("\r\n"));
        Assert.Equal(FileLimits.MaxDisplayNameLength, FileNames.DisplayName(new string('a', 400)).Length);

        var id = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        var storageName = FileNames.StorageName(id, ImageKind.Png);
        Assert.Equal("00112233445566778899aabbccddeeff.png", storageName);
        Assert.True(FileNames.IsFinalName(storageName));
        Assert.False(FileNames.IsFinalName(@"..\secret.png"));
        Assert.True(FileNames.IsPartialName(FileNames.PartialName(id)));
    }

    [Fact]
    public void Header_ReadsDeclaredDimensions()
    {
        var png = ImageHeaders.Read(Png(8193, 1));
        Assert.Equal(ImageSniff.Png, png.Sniff);
        Assert.Equal(8193, png.Width);
        Assert.Equal(1, png.Height);
        Assert.True(FileLimits.ExceedsPixelLimits(png.Width, png.Height));

        var jpeg = ImageHeaders.Read(Jpeg(8192, 1025));
        Assert.Equal(ImageSniff.Jpeg, jpeg.Sniff);
        Assert.Equal(8192, jpeg.Width);
        Assert.Equal(1025, jpeg.Height);

        var webp = ImageHeaders.Read(WebP(20000, 10));
        Assert.Equal(ImageSniff.Webp, webp.Sniff);
        Assert.Equal(20000, webp.Width);
        Assert.Equal(10, webp.Height);
        Assert.Equal(ImageSniff.Unsupported, ImageHeaders.Read("GIF89a"u8).Sniff);
        Assert.Equal(ImageSniff.Unrecognized, ImageHeaders.Read("%PDF-1.7"u8).Sniff);
    }

    [Fact]
    public void Inspector_RejectsDisguisedAndOversizedImages_BeforeUsingThem()
    {
        var root = Path.Combine(Path.GetTempPath(), "lithograph-beta-files", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            AssertMessage(Path.Combine(root, "huge.png"), Png(8193, 1), "8,192");
            AssertMessage(Path.Combine(root, "wide.png"), Png(8192, 1025), "8,388,608");
            AssertMessage(Path.Combine(root, "huge.jpg"), Jpeg(32767, 32767), "8,192");
            AssertMessage(Path.Combine(root, "huge.webp"), WebP(20000, 20000), "8,192");
            AssertMessage(Path.Combine(root, "photo.png"), "GIF89a"u8.ToArray(), "Only JPEG, PNG, and WebP");
            AssertMessage(Path.Combine(root, "scan.jpg"), "%PDF-1.7"u8.ToArray(), "not a valid");
            Assert.Equal(6, Directory.GetFiles(root).Length);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Store_RefusesANameThatEscapesTheDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "lithograph-beta-files", Guid.NewGuid().ToString("N"));
        var outside = Path.Combine(Path.GetTempPath(), "lithograph-secret-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(outside, "secret");
        try
        {
            var store = new ImageFileStore(Options.Create(new FileStorageOptions { StoragePath = root }));
            Assert.Throws<InvalidOperationException>(() => store.OpenRead(@"..\..\secret.png"));
            Assert.Throws<InvalidOperationException>(() => store.OpenRead(outside));
            Assert.False(store.DeleteIfExists(@"..\..\secret.png"));
            Assert.Equal("secret", File.ReadAllText(outside));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            File.Delete(outside);
        }
    }

    private static void AssertMessage(string path, byte[] content, string expected)
    {
        File.WriteAllBytes(path, content);
        var error = Assert.Throws<Lithograph.Application.Errors.RequestException>(() => ImageContentInspector.Inspect(path));
        Assert.Contains(expected, error.Errors!["file"].Single(), StringComparison.Ordinal);
    }

    private static byte[] Png(int width, int height)
    {
        var bytes = new byte[24];
        bytes[0] = 0x89;
        bytes[1] = 0x50;
        bytes[2] = 0x4E;
        bytes[3] = 0x47;
        bytes[4] = 0x0D;
        bytes[5] = 0x0A;
        bytes[6] = 0x1A;
        bytes[7] = 0x0A;
        bytes[11] = 13;
        bytes[12] = (byte)'I';
        bytes[13] = (byte)'H';
        bytes[14] = (byte)'D';
        bytes[15] = (byte)'R';
        WriteBe(bytes, 16, width);
        WriteBe(bytes, 20, height);
        return bytes;
    }

    private static byte[] Jpeg(int width, int height) =>
    [
        0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x07, 0x08,
        (byte)(height >> 8), (byte)height,
        (byte)(width >> 8), (byte)width,
    ];

    private static byte[] WebP(int width, int height)
    {
        var bytes = new byte[30];
        bytes[0] = (byte)'R';
        bytes[1] = (byte)'I';
        bytes[2] = (byte)'F';
        bytes[3] = (byte)'F';
        bytes[8] = (byte)'W';
        bytes[9] = (byte)'E';
        bytes[10] = (byte)'B';
        bytes[11] = (byte)'P';
        bytes[12] = (byte)'V';
        bytes[13] = (byte)'P';
        bytes[14] = (byte)'8';
        bytes[15] = (byte)'X';
        var widthMinus = width - 1;
        var heightMinus = height - 1;
        bytes[24] = (byte)widthMinus;
        bytes[25] = (byte)(widthMinus >> 8);
        bytes[26] = (byte)(widthMinus >> 16);
        bytes[27] = (byte)heightMinus;
        bytes[28] = (byte)(heightMinus >> 8);
        bytes[29] = (byte)(heightMinus >> 16);
        return bytes;
    }

    private static void WriteBe(byte[] bytes, int offset, int value)
    {
        bytes[offset] = (byte)(value >> 24);
        bytes[offset + 1] = (byte)(value >> 16);
        bytes[offset + 2] = (byte)(value >> 8);
        bytes[offset + 3] = (byte)value;
    }

    private static void TestErase(string path)
    {
        if (!FileStorageRules.CanErase(path))
        {
            throw new InvalidOperationException("Refusing to erase file storage outside an approved test directory.");
        }
    }
}
