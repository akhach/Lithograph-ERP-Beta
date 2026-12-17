using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Lithograph.Infrastructure.Modules.Files;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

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
    internal RecoveryStore Open(OfficeFiles files, string installation, bool external)
    {
        var plan = files.Plan;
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
        }

        Guard();
        var path = Path.Combine(Root, "vault.id");
        Private(path);
        Require(PackagedFrontendFiles.ReadFile(path).SequenceEqual(Encoding.ASCII.GetBytes($"{installation} {Marker}")));
        return new(Root, installation, Guard, Private, CheckSerial);
    }

    // Positive, live Windows evidence only. Never enable, unlock, suspend,
    // select another medium or handle an encryption key here.
    [SupportedOSPlatform("windows")]
    private static void RequireProtectedUsb(char drive)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic storage = locator.ConnectServer(".", @"root\Microsoft\Windows\Storage");
        dynamic partition = One(storage.ExecQuery($"SELECT * FROM MSFT_Partition WHERE DriveLetter='{drive}'"));
        uint number = (uint)partition.DiskNumber;
        dynamic disk = One(storage.ExecQuery($"SELECT * FROM MSFT_Disk WHERE Number={number}"));
        dynamic encryption = locator.ConnectServer(".", @"root\CIMV2\Security\MicrosoftVolumeEncryption");
        dynamic volume = One(encryption.ExecQuery($"SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter='{drive}:'"));
        dynamic protection = volume.ExecMethod_("GetProtectionStatus");
        dynamic conversion = volume.ExecMethod_("GetConversionStatus");
        Require(protection.ReturnValue == 0 && conversion.ReturnValue == 0
            && Eligible(disk.BusType == 7, (int)protection.ProtectionStatus,
                (int)conversion.ConversionStatus, (int)conversion.EncryptionPercentage));

        static object One(object collection) => ((System.Collections.IEnumerable)collection).Cast<object>().Single();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetVolumeInformation(string root, nint volume, uint size, out uint serial,
        out uint componentLength, out uint flags, nint fileSystem, uint length);
}
