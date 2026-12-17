using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Lithograph.Infrastructure.Modules.Files;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

internal sealed record RecoveryDisk(uint Number, string UniqueId, int BusType);

// Windows cannot establish which directory the DBA assigned to this cluster,
// or whether a logical disk hides shared backing. Require independent evidence
// of both, then check the approved direct disks again at each vault guard.
internal sealed record DiskReview(string ReviewerSid, string ClusterId, string DatabaseDirectory,
    bool AllDatabaseStorageOnReviewedDisk, string DatabaseDisk, string ArtworkDisk, string BackupDisk)
{
    internal void Verify(OfficePlan plan, Func<string, bool> direct, Func<char, RecoveryDisk> resolve)
    {
        Require(!string.IsNullOrWhiteSpace(ReviewerSid) && ReviewerSid != plan.OperatorSid
            && ClusterId == plan.ClusterId && AllDatabaseStorageOnReviewedDisk
            && plan.Exclusions.Contains(DatabaseDirectory)
            && StoragePathGuard.TryDirectory(DatabaseDirectory, out var full) && full == DatabaseDirectory
            && char.IsAsciiLetterUpper(DatabaseDirectory[0]) && direct(DatabaseDirectory));

        RecoveryDisk Check(string path, string approved)
        {
            var disk = resolve(path[0]);
            // ATA, SAS, SATA or NVMe. No virtual, pooled, RAID or unknown bus.
            Require(disk.BusType is 3 or 10 or 11 or 17 && disk.Number != uint.MaxValue
                && !string.IsNullOrWhiteSpace(approved) && approved == approved.Trim()
                && string.Equals(approved, disk.UniqueId.Trim(), StringComparison.OrdinalIgnoreCase));
            return disk;
        }

        var database = Check(DatabaseDirectory, DatabaseDisk);
        var artwork = Check(plan.Artwork, ArtworkDisk);
        var backup = Check(plan.Backup, BackupDisk);
        // The sources may share a disk, but conflicting mappings are not evidence.
        static bool SameDisk(RecoveryDisk left, RecoveryDisk right)
        {
            var sameId = string.Equals(left.UniqueId.Trim(), right.UniqueId.Trim(), StringComparison.OrdinalIgnoreCase);
            Require(sameId == (left.Number == right.Number) && (!sameId || left.BusType == right.BusType));
            return sameId;
        }
        _ = SameDisk(database, artwork);
        Require(!SameDisk(database, backup) && !SameDisk(artwork, backup));
    }
}

internal sealed record RecoveryVolume(string Root, string Marker, uint Serial)
{
    internal static bool Eligible(bool usb, int protection, int conversion, int percentage) =>
        usb && protection == 1 && conversion == 1 && percentage == 100;

    // The installation administrator and SYSTEM are inside the maintenance
    // trust boundary. Not even the service may read the vault or backup secret.
    [SupportedOSPlatform("windows")]
    internal static void Private(string path)
    {
        var attributes = File.GetAttributes(path);
        Require(!attributes.HasFlag(FileAttributes.ReparsePoint));
        var directory = attributes.HasFlag(FileAttributes.Directory);
        FileSystemSecurity security = directory
            ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        var type = typeof(SecurityIdentifier);
        Require(security.GetOwner(type)?.Value is "S-1-5-18" or "S-1-5-32-544");
        var rules = security.GetAccessRules(true, true, type);
        Require(rules.Count > 0);
        foreach (FileSystemAccessRule rule in rules)
        {
            // D1 also resolves the reserved directory from the service. Permit
            // metadata on that directory alone, not listing or inheritance.
            if (directory && rule.InheritanceFlags == InheritanceFlags.None
                && (rule.FileSystemRights & ~(FileSystemRights.ReadAttributes | FileSystemRights.Synchronize)) == 0
                && rule.IdentityReference.Equals(new NTAccount(@"NT SERVICE\LithographOffice").Translate(type)))
            {
                continue;
            }
            Require(rule.IdentityReference.Value is "S-1-5-18" or "S-1-5-32-544");
        }
    }

    [SupportedOSPlatform("windows")]
    internal RecoveryStore Open(OfficeFiles files, RecoveryPlan policy, bool external)
    {
        var plan = files.Plan;
        var installation = policy.Installation;
        Require(Root.Length > 3 && char.IsAsciiLetterUpper(Root[0])
            && Root[1..] == @":\" + StoragePathGuard.RecoveryFolder
            && (external ? Root[0] != plan.Backup[0] && Root[0] != plan.Root[0] : Root == plan.Backup)
            && InstallationIdentity.Parse(Marker) is not null && Serial != 0);
        var boundaries = plan.Boundaries(files.Release) with { Backup = new(null, NotApplicable: true) };
        void CheckSerial()
        {
            Require(GetVolumeInformation(Root[..3], 0, 0, out var serial, out _, out _, 0, 0) && serial == Serial);
        }
        void Guard()
        {
            CheckSerial();
            Require(StoragePathGuard.AcceptsOffice(Root, boundaries, OfficeFiles.Inspect)
                && new DriveInfo(Root).DriveFormat == "NTFS");
            Private(Root);
            if (external)
            {
                RequireProtectedUsb(Root[0]);
            }
            else if (policy.ApprovedPoint is null) // A restore only reads its source vault.
            {
                var review = policy.DiskReview ?? throw new InvalidOperationException();
                var reviewer = new SecurityIdentifier(review.ReviewerSid);
                Require(reviewer.IsAccountSid() && reviewer.Value == review.ReviewerSid);
                review.Verify(plan, path => StoragePathGuard.IsDirect(path, OfficeFiles.Inspect, allowMissing: false),
                    ResolveDisk);
            }
        }

        Guard();
        var path = Path.Combine(Root, "vault.id");
        Private(path);
        Require(PackagedFrontendFiles.ReadFile(path).SequenceEqual(Encoding.ASCII.GetBytes($"{installation} {Marker}")));
        return new(Root, installation, Guard, Private, CheckSerial);
    }

    [SupportedOSPlatform("windows")]
    private static dynamic Disk(char drive)
    {
        Require(char.IsAsciiLetterUpper(drive));
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic storage = locator.ConnectServer(".", @"root\Microsoft\Windows\Storage");
        dynamic partition = One(storage.ExecQuery($"SELECT * FROM MSFT_Partition WHERE DriveLetter='{drive}'"));
        uint number = (uint)partition.DiskNumber;
        return One(storage.ExecQuery($"SELECT * FROM MSFT_Disk WHERE Number={number}"));
    }

    private static object One(object collection) => ((System.Collections.IEnumerable)collection).Cast<object>().Single();

    [SupportedOSPlatform("windows")]
    private static RecoveryDisk ResolveDisk(char drive)
    {
        dynamic disk = Disk(drive);
        return new((uint)disk.Number, (string)disk.UniqueId, (int)disk.BusType);
    }

    // Positive, live Windows evidence only. Never enable, unlock, suspend,
    // select another medium or handle an encryption key here.
    [SupportedOSPlatform("windows")]
    private static void RequireProtectedUsb(char drive)
    {
        dynamic disk = Disk(drive);
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic encryption = locator.ConnectServer(".", @"root\CIMV2\Security\MicrosoftVolumeEncryption");
        dynamic volume = One(encryption.ExecQuery($"SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter='{drive}:'"));
        dynamic protection = volume.ExecMethod_("GetProtectionStatus");
        dynamic conversion = volume.ExecMethod_("GetConversionStatus");
        Require(protection.ReturnValue == 0 && conversion.ReturnValue == 0
            && Eligible(disk.BusType == 7, (int)protection.ProtectionStatus,
                (int)conversion.ConversionStatus, (int)conversion.EncryptionPercentage));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetVolumeInformation(string root, nint volume, uint size, out uint serial,
        out uint componentLength, out uint flags, nint fileSystem, uint length);
}
