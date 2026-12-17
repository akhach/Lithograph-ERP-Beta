using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Lithograph.Infrastructure.Modules.Files;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

[SupportedOSPlatform("windows")]
internal sealed class OfficeFiles
{
    private readonly SecurityIdentifier service = (SecurityIdentifier)new NTAccount(@"NT SERVICE\LithographOffice")
        .Translate(typeof(SecurityIdentifier));
    private readonly string planFile;
    internal OfficePlan Plan { get; }
    internal string PlanHash { get; }
    internal string Release { get; }
    internal string DigestValue { get; }
    private string Marker => Path.Combine(Plan.Artwork, ".lithograph-id");

    internal OfficeFiles(string root, string digest)
    {
        Require(ValidRoot(root) && Digest(digest));
        Direct(root);
        CheckAcl(root);
        var control = Path.Combine(root, "Control");
        Direct(control);
        CheckAcl(control);
        planFile = Path.Combine(control, "plan.json");
        var bytes = Read(planFile);
        Plan = JsonSerializer.Deserialize<OfficePlan>(bytes, Json)!;
        Plan.Validate(root);
        foreach (var sid in new[] { Plan.OperatorSid, Plan.DirectorSid })
        {
            var account = new SecurityIdentifier(sid);
            Require(account.IsAccountSid() && account.Value == sid && account != service);
        }
        PlanHash = Hash(bytes);
        DigestValue = digest;
        Release = Plan.Release(digest);
    }

    internal static DirectoryFacts? Inspect(string path)
    {
        var facts = StoragePathGuard.Inspect(path);
        if (facts is not DirectoryFacts.Existing { IsRedirected: false, IsFixed: true } directory)
        {
            return facts;
        }

        try
        {
            _ = File.GetAttributes(Path.Combine(path, ".git"));
            return directory with { HasGitEntry = true };
        }
        catch (FileNotFoundException)
        {
            return directory with { HasGitEntry = false };
        }
    }

    private static void Direct(string path) =>
        Require(StoragePathGuard.IsDirect(path, Inspect, allowMissing: false, rejectCheckout: true));

    internal void Validate(bool runtime)
    {
        Direct(Plan.Root);
        Direct(Plan.Control);
        CheckAcl(Plan.Root);
        CheckAcl(Plan.Control);
        Require(PlanHash == Hash(Read(planFile)));
        using var identity = WindowsIdentity.GetCurrent();
        var admin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        Require(identity.User is { } user && (runtime ? !admin && service.Equals(user) : admin && !service.Equals(user)));
        Require(StoragePathGuard.AcceptsOffice(Plan.Artwork, Plan.Boundaries(Release), Inspect));
        CheckAcl(Plan.Artwork, artwork: true);
    }

    // Only SYSTEM and elevated administrators own/control installation inputs.
    // Artwork permits create-file on the directory and Modify on inherited files,
    // never DELETE_CHILD (which would let the service replace the protected marker).
    private void CheckAcl(string path, bool artwork = false)
    {
        var file = (File.GetAttributes(path) & FileAttributes.Directory) == 0;
        FileSystemSecurity acl = file ? new FileInfo(path).GetAccessControl() : new DirectoryInfo(path).GetAccessControl();
        Require(acl.GetOwner(typeof(SecurityIdentifier))?.Value is "S-1-5-18" or "S-1-5-32-544");
        var rights = (FileSystemRights)0;
        var children = false;
        foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            Require(rule.AccessControlType == AccessControlType.Allow);
            if (rule.IdentityReference.Value is "S-1-5-18" or "S-1-5-32-544")
            {
                continue;
            }

            Require(rule.IdentityReference.Equals(service));
            if (rule.PropagationFlags.HasFlag(PropagationFlags.InheritOnly))
            {
                Require(artwork && rule.InheritanceFlags == InheritanceFlags.ObjectInherit
                    && (rule.FileSystemRights & ~FileSystemRights.Synchronize) == FileSystemRights.Modify);
                children = true;
            }
            else
            {
                rights |= rule.FileSystemRights;
            }
        }

        var expected = FileSystemRights.ReadAndExecute | (artwork ? FileSystemRights.CreateFiles : 0);
        Require((rights & ~FileSystemRights.Synchronize) == expected && (!artwork || children));
    }

    internal byte[] Read(string path)
    {
        Require((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0);
        CheckAcl(path);
        return PackagedFrontendFiles.ReadFile(path);
    }

    private void Create(string path, byte[] bytes)
    {
        // Supply the protected DACL at creation, including for the artwork marker.
        var security = new FileSecurity();
        security.SetAccessRuleProtection(true, false);
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        foreach (var sid in new[] { "S-1-5-18", "S-1-5-32-544", service.Value })
        {
            security.AddAccessRule(new(new SecurityIdentifier(sid), sid == service.Value
                ? FileSystemRights.ReadAndExecute : FileSystemRights.FullControl, AccessControlType.Allow));
        }

        using (var file = new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None,
            4096, FileOptions.WriteThrough, security))
        {
            file.Write(bytes);
            file.Flush(true);
        }

        Require(Read(path).SequenceEqual(bytes));
    }

    internal void RequireEmptyArtwork() => Require(!Directory.EnumerateFileSystemEntries(Plan.Artwork).Any());
    internal void RequireMarkerOnly() => Require(Directory.GetFileSystemEntries(Plan.Artwork) is [var path] && path == Marker);
    internal void Pair(string installation) => Create(Marker, Encoding.ASCII.GetBytes(installation));
    internal IdentityRead ReadArtwork() => IdentityRead.FromValues(Encoding.ASCII.GetString(Read(Marker)));

    // Independent of installation completion and the service start type. Only
    // administrators can stage this separate, release-specific owner approval.
    internal bool HasLocalApproval(InstallationReceipt receipt) =>
        Plan.Local && receipt.ApprovesLocal(Read(Path.Combine(Plan.Root, "local-approval.txt")));

    internal (InstallationReceipt? Last, int Count, bool Pending) History(bool newRelease = false)
    {
        var names = Directory.GetFileSystemEntries(Plan.Control).Select(path => Path.GetFileName(path)).ToHashSet(StringComparer.Ordinal);
        Require(names.Remove("plan.json"));
        return InstallationReceipt.ReadHistory(PlanHash, names, name => Read(Path.Combine(Plan.Control, name)),
            newRelease ? DigestValue : null);
    }

    private string Slot(int number) => Path.Combine(Plan.Control, InstallationReceipt.Slot(number));
    internal void Begin(int number, InstallationReceipt receipt) =>
        Create(Slot(number), JsonSerializer.SerializeToUtf8Bytes(receipt, Json));
    internal void Complete(int number, InstallationReceipt receipt)
    {
        Require(History() == (receipt, number, true));
        Create(Slot(number) + ".ready", Encoding.ASCII.GetBytes(Hash(Read(Slot(number)))));
    }

    internal void VerifyRelease()
    {
        Direct(Release);
        CheckAcl(Path.GetDirectoryName(Release)!);
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(Release);
        Require(files.Remove("release-manifest.json", out var manifest) && files.ContainsKey("SHA256SUMS"));
        var bytes = Read(manifest!);
        Require(Hash(bytes) == DigestValue);
        using var json = JsonDocument.Parse(bytes);
        var sums = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["release-manifest.json"] = DigestValue };
        foreach (var entry in json.RootElement.GetProperty("files").EnumerateArray())
        {
            var path = entry.GetProperty("path").GetString()!;
            Require(files.Remove(path, out var full));
            var content = Read(full!);
            var hash = Hash(content);
            Require(content.LongLength == entry.GetProperty("bytes").GetInt64() && hash == entry.GetProperty("sha256").GetString());
            sums.Add(path, hash);
        }

        Require(files.Count == 1 && Encoding.UTF8.GetString(Read(files["SHA256SUMS"])) ==
            string.Concat(sums.Select(pair => $"{pair.Value}  {pair.Key}\n")));
        _ = PackagedFrontendFiles.Load(Path.Combine(Release, "app"));

        void Walk(string directory)
        {
            CheckAcl(directory);
            var entries = Directory.GetFileSystemEntries(directory);
            Require(entries.Length != 0);
            foreach (var path in entries)
            {
                var attributes = File.GetAttributes(path);
                Require(!attributes.HasFlag(FileAttributes.ReparsePoint));
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    Walk(path);
                }
                else
                {
                    files.Add(Path.GetRelativePath(Release, path).Replace('\\', '/'), path);
                }
            }
        }
    }

    internal string RuntimeConnection() => Plan.Connection(Unprotect(Plan.RuntimeDpapi));

    internal static string Unprotect(string ciphertext)
    {
        var input = Convert.FromBase64String(ciphertext);
        var pinned = GCHandle.Alloc(input, GCHandleType.Pinned);
        try
        {
            var blob = new Blob { Size = input.Length, Data = pinned.AddrOfPinnedObject() };
            Require(CryptUnprotectData(ref blob, 0, 0, 0, 0, 1, out var output));
            var clear = new byte[output.Size];
            try
            {
                Marshal.Copy(output.Data, clear, 0, clear.Length);
                return new UTF8Encoding(false, true).GetString(clear);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clear);
                Marshal.Copy(clear, 0, output.Data, clear.Length);
                LocalFree(output.Data);
            }
        }
        finally
        {
            pinned.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob { internal int Size; internal nint Data; }

    [DllImport("crypt32.dll")]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy,
        nint reserved, nint prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
