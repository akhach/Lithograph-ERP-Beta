using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Lithograph.Infrastructure.Rehearsal;

/// <summary>Resolves junctions and other reparse points to the final directory.</summary>
internal static class WindowsFinalPath
{
    private const uint FileReadAttributes = 0x80;

    private const uint FileFlagBackupSemantics = 0x02000000;

    public static string? Resolve(string path)
    {
        var full = Path.GetFullPath(path);
        var existing = full;
        var missing = new List<string>();
        while (!Directory.Exists(existing) && !File.Exists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, existing, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            missing.Insert(0, Path.GetFileName(existing));
            existing = parent;
        }

        var finalExisting = FinalOfExisting(existing);
        if (finalExisting is null)
        {
            return null;
        }

        var combined = finalExisting;
        foreach (var segment in missing)
        {
            combined = Path.Combine(combined, segment);
        }

        return Path.GetFullPath(combined);
    }

    internal static string? FinalOfExisting(string existing)
    {
        using var handle = CreateFile(
            existing,
            FileReadAttributes,
            FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero,
            FileMode.Open,
            FileFlagBackupSemantics,
            IntPtr.Zero);
        return FinalOfHandle(handle);
    }

    internal static string? FinalOfHandle(SafeFileHandle handle)
    {
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new StringBuilder(4096);
        var length = GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0);
        if (length <= 0)
        {
            return null;
        }

        if (length >= buffer.Capacity)
        {
            buffer.EnsureCapacity(length);
            length = GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0);
            if (length <= 0 || length >= buffer.Capacity)
            {
                return null;
            }
        }

        var value = buffer.ToString(0, Math.Min(length, buffer.Length));
        const string prefix = @"\\?\";
        const string unc = @"\\?\UNC\";
        if (value.StartsWith(unc, StringComparison.OrdinalIgnoreCase))
        {
            value = @"\\" + value[unc.Length..];
        }
        else if (value.StartsWith(prefix, StringComparison.Ordinal))
        {
            value = value[prefix.Length..];
        }

        return value;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(
        string fileName,
        uint desiredAccess,
        FileShare shareMode,
        IntPtr securityAttributes,
        FileMode creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandle(
        SafeFileHandle handle,
        StringBuilder buffer,
        int length,
        int flags);
}
