using System.Text.Json;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.UnitTests;

// Disposable bytes only. No PostgreSQL, credentials, Windows configuration or live volumes.
public sealed class OfficeRecoveryTests : IDisposable
{
    private const string Id = "11111111-1111-4111-8111-111111111111";
    private const string Image = "11111111111141118111111111111111.png";
    private readonly string root = Directory.CreateTempSubdirectory().FullName;
    private static readonly byte[] Pixels = "original"u8.ToArray();
    private static readonly byte[] Dump = "synthetic archive"u8.ToArray();
    private static readonly RecoveryPoint Point = new(1, new DateTimeOffset(2026, 1, 6, 10, 0, 0, TimeSpan.FromHours(4)),
        new(Id, Hash([1]), Hash([2]), "schema", InstallationStep.Director), "123", [2], Hash(Dump), Hash([3]),
        [new(Image, Pixels.Length, Hash(Pixels))]);

    public void Dispose() => Directory.Delete(root, true);

    private RecoveryStore Store(string name = "local", Action? guard = null)
    {
        var path = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        File.WriteAllBytes(Path.Combine(path, "vault.id"), [1]);
        return new(path, Id, guard ?? (() => { }), _ => { });
    }

    private static string Publish(RecoveryStore store, RecoveryPoint? point = null)
    {
        store.Capture(Point.Images, _ => new MemoryStream(Pixels));
        Assert.Equal(Point.Dump, store.Dump(s => s.Write(Dump)));
        return store.Publish(point ?? Point, _ => { }, () => { });
    }

    [Fact]
    public void SharedSnapshotBytesAreCopiedOnceAndRestoredWithoutSourceOrOverwrite()
    {
        var local = Store();
        using var exclusive = local.Acquire();
        Assert.Throws<IOException>(() => local.Acquire());
        var key = Publish(local);
        local.Capture(Point.Images, _ => throw new InvalidOperationException());
        var external = Store("external");
        Assert.Equal(key, local.CopyTo(key, external, path => Assert.Equal(Dump, File.ReadAllBytes(path))));
        Directory.Move(Path.Combine(root, "external"), Path.Combine(root, "moved"));
        var moved = new RecoveryStore(Path.Combine(root, "moved"), Id, () => { }, _ => { });
        var copy = moved.Verified(key);
        var target = Directory.CreateDirectory(Path.Combine(root, "isolated")).FullName;
        moved.Materialize(copy, target, path => Assert.Equal(Dump, File.ReadAllBytes(path)));
        Assert.Equal(Pixels, File.ReadAllBytes(Path.Combine(target, Image)));
        Assert.Throws<IOException>(() => moved.Materialize(copy, target, _ => Assert.Fail()));
        Assert.Equal(Point.Records, local.Verified(key).Records);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root, "local"), "*.blob").Length);
    }

    [Theory]
    [InlineData("archive")]
    [InlineData("recheck")]
    [InlineData("storage")]
    [InlineData("missing")]
    [InlineData("changed")]
    [InlineData("traversal")]
    [InlineData("duplicate")]
    [InlineData("identity")]
    [InlineData("release")]
    public void FailedWritesCannotCommit(string fault)
    {
        var store = Store(guard: () => Require(fault != "storage"));
        var point = fault switch
        {
            "traversal" => Point with { Images = [Point.Images[0] with { Name = "../" + Image }] },
            "duplicate" => Point with { Images = [Point.Images[0], Point.Images[0]] },
            "identity" => Point with { Receipt = Point.Receipt with { Installation = Guid.NewGuid().ToString() } },
            "release" => Point with { ReleaseManifest = [9] },
            _ => Point,
        };
        var failure = Record.Exception(() =>
        {
            if (fault != "missing")
            {
                store.Capture(point.Images, _ => new MemoryStream(fault == "changed" ? "modified"u8.ToArray() : Pixels));
            }
            store.Dump(s => s.Write(Dump));
            store.Publish(point, _ => Require(fault != "archive"), () => Require(fault != "recheck"));
        });
        Assert.True(failure is InvalidOperationException or FileNotFoundException);
        Assert.Empty(store.Inventory());
    }

    [Theory]
    [InlineData("dump")]
    [InlineData("image")]
    [InlineData("manifest")]
    public void CorruptionStopsRestoreCopyAndPruning(string fault)
    {
        var store = Store();
        var key = Publish(store);
        var file = fault switch
        {
            "dump" => Point.Dump + ".blob",
            "image" => Hash(Pixels) + ".blob",
            _ => key + ".point",
        };
        File.WriteAllBytes(Path.Combine(root, "local", file), [7]);
        Assert.Throws<InvalidOperationException>(() => store.Verified(key));
        var external = Store("ssd");
        Assert.Throws<InvalidOperationException>(() => store.CopyTo(key, external, _ => { }));
        Assert.Empty(external.Inventory());
        Assert.Throws<InvalidOperationException>(store.Retain);
        Assert.True(File.Exists(Path.Combine(root, "local", key + ".point")));
    }

    [Fact]
    public async Task FailedExternalVerificationPreservesLastSuccessAndSignalsIncomplete()
    {
        var store = Store();
        var key = Publish(store);
        var target = Store("ssd");
        await store.Track("External", () => Task.FromResult((store.CopyTo(key, target, _ => { }), Point.Snapshot)));
        Assert.True(store.Last("External")!.Completed);
        var second = Publish(store, Point with { Snapshot = Point.Snapshot.AddMinutes(30) });
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.Track("External", () =>
            Task.FromResult((store.CopyTo(second, target, _ => Require(false)), Point.Snapshot))));
        var status = store.Last("External")!;
        Assert.False(status.Completed);
        Assert.Equal(key, status.LastPoint);
        Assert.Equal(Point.Snapshot, status.LastSnapshot);
        Assert.Equal(key, Assert.Single(target.Inventory()).Key);
    }

    [Fact]
    public void PruneKeepsSharedBytesAndNeverDeletesTheOnlyPoint()
    {
        var store = Store();
        var last = Publish(store);
        store.Retain();
        Assert.Equal(last, Assert.Single(store.Inventory()).Key);
        for (var day = 1; day <= 4; day++)
        {
            Publish(store, Point with { Snapshot = Point.Snapshot.AddDays(-day) });
            Publish(store, Point with { Snapshot = Point.Snapshot.AddDays(-day).AddMinutes(-30) });
        }
        store.Retain();
        Assert.Equal(6, store.Inventory().Count);
        Assert.Equal(Point.Snapshot, store.Verified(last).Snapshot);
    }

    [Fact]
    public void RetentionSpansWeekendsAndCalendarBoundaries()
    {
        var points = new Dictionary<string, RecoveryPoint>();
        for (var i = 0; i < 360; i++)
        {
            var day = Point.Snapshot.AddDays(-i);
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            points.Add($"{i}am", Point with { Snapshot = day });
            points.Add($"{i}pm", Point with { Snapshot = day.AddHours(5) });
        }
        var keep = RecoveryStore.Survivors(points);
        Assert.Contains("1am", keep);
        Assert.DoesNotContain("4am", keep);
        Assert.Contains("14pm", keep);
        Assert.Contains("46pm", keep);
        Assert.Contains("130pm", keep); // 29 August
        Assert.DoesNotContain("300pm", keep);
        points.Remove("0am");
        points.Remove("0pm");
        Assert.Contains("4am", RecoveryStore.Survivors(points)); // Friday before Monday.
    }

    [Theory]
    [InlineData(true, 1, 1, 100, true)]
    [InlineData(false, 1, 1, 100, false)]
    [InlineData(true, 0, 1, 100, false)]
    [InlineData(true, 1, 2, 100, false)]
    [InlineData(true, 1, 1, 99, false)]
    public void OnlyProtectedCompleteUsbEvidenceQualifies(bool usb, int protection, int state, int percent, bool allowed) =>
        Assert.Equal(allowed, RecoveryVolume.Eligible(usb, protection, state, percent));

    [Fact]
    public void ReplacementNeedsDistinctClusterAndPlanAndCannotReopenSetup()
    {
        var key = Hash([9]);
        var newPlan = Hash([5]);
        var release = Point.Receipt.Release;
        Assert.Throws<InvalidOperationException>(() => Point.ForReplacement(key, newPlan, Point.Cluster, release));
        Assert.Throws<InvalidOperationException>(() => Point.ForReplacement(key, Point.Receipt.PlanHash, "234", release));
        Assert.Throws<InvalidOperationException>(() => Point.ForReplacement(key, newPlan, "234", Hash([8])));
        var receipt = Point.ForReplacement(key, newPlan, "234", release);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, Json);
        const string slot = "000001.json";
        var pending = InstallationReceipt.ReadHistory(newPlan, [slot], _ => bytes, null);
        Assert.True(pending.Pending);
        Assert.DoesNotContain(Enum.GetValues<InstallationStep>(), step => InstallationReceipt.Allows(receipt.Step, step, true));
        var ready = InstallationReceipt.ReadHistory(newPlan, [slot, slot + ".ready"],
            name => name == slot ? bytes : System.Text.Encoding.ASCII.GetBytes(Hash(bytes)), null);
        Assert.Equal(Id, ready.Last!.Installation);
        Assert.True(InstallationReceipt.Allows(ready.Last.Step, InstallationStep.Verify, ready.Pending));
        Assert.False(InstallationReceipt.Allows(ready.Last.Step, InstallationStep.Director, ready.Pending));
        Assert.True(StoragePathGuard.ReservedForOffice(@"E:\LithographRecovery\child"));
        Assert.NotEmpty(DatabaseOptionsValidator.GetFailures("Production", $"Host=localhost;Database=other;Username={DatabaseOptionsValidator.OfficeBackup}"));
    }

    [Fact]
    public void AmdExampleRequiresExactRecordsArtworkAllocationsLiabilityAndMovements()
    {
        var expected = new AmdEvidence(Hash([4]), "Synthetic print shop", "ORD-1", "Notebooks", "Completed",
            Hash(Pixels), "R-1", 150000, 150000, 0, 0, "P-1", 100000, 100000, 60000, 40000, 100000,
            "Cash", 60000, -60000, 150000, 150000);
        expected.Compare(JsonSerializer.Deserialize<AmdEvidence>(JsonSerializer.Serialize(expected, Json), Json)!, expected.Point, Pixels);
        Assert.Throws<InvalidOperationException>(() => expected.Compare(expected, expected.Point, [9]));
        foreach (var wrong in new[] { expected with { Customer = "other" }, expected with { Order = "ORD-2" },
            expected with { WorkStatus = "open" }, expected with { ArtworkSha256 = Hash([9]) },
            expected with { ReceiptAllocated = 0 }, expected with { CostAllocated = 60000 },
            expected with { Liability = 0 }, expected with { ActualCost = 160000 },
            expected with { PaymentMovement = 60000 }, expected with { Balance = 90000 } })
        {
            Assert.Throws<InvalidOperationException>(() => expected.Compare(wrong, expected.Point, Pixels));
        }
        var wrongBoth = expected with { Balance = 0 };
        Assert.Throws<InvalidOperationException>(() => wrongBoth.Compare(wrongBoth, expected.Point, Pixels));
    }
}
