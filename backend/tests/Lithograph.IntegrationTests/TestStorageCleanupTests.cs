using Lithograph.IntegrationTests.Infrastructure;

namespace Lithograph.IntegrationTests;

public sealed class TestStorageCleanupTests
{
    [Fact]
    public void ArbitraryTemporaryDirectoryIsNotDisposable()
    {
        var directory = Directory.CreateTempSubdirectory();
        var sentinel = Path.Combine(directory.FullName, "write-probe");
        try
        {
            File.WriteAllText(sentinel, "synthetic");
            Assert.Throws<InvalidOperationException>(() => TestStorageCleanup.EraseManagedFiles(directory.FullName));
            TestStorageCleanup.DeleteTree(directory.FullName);
            Assert.Equal("synthetic", File.ReadAllText(sentinel));
        }
        finally
        {
            File.Delete(sentinel);
            directory.Delete();
        }
    }
}
