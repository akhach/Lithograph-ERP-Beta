using Lithograph.Domain.Modules.Files;
using Lithograph.Infrastructure.Modules.Files;

namespace Lithograph.IntegrationTests.Infrastructure;

internal static class TestStorageCleanup
{
    public static void EraseManagedFiles(string storagePath)
    {
        if (!FileStorageRules.CanErase(storagePath))
        {
            throw new InvalidOperationException("Refusing to erase file storage outside an approved test directory.");
        }

        if (!Directory.Exists(storagePath))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(storagePath))
        {
            var name = Path.GetFileName(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            if (name is "write-probe" || FileNames.IsManagedName(name))
            {
                File.Delete(path);
            }
        }
    }

    public static void DeleteTree(string storagePath)
    {
        if (!FileStorageRules.CanErase(storagePath) || !Directory.Exists(storagePath))
        {
            return;
        }

        Directory.Delete(storagePath, recursive: true);
    }
}
