using System.Security.Cryptography;
using System.Text.Json;
using Lithograph.Domain.Modules.Files;
using static Lithograph.Infrastructure.Installation.OfficePlan;

namespace Lithograph.Infrastructure.Installation;

internal sealed record RecoveryImage(string Name, long Bytes, string Sha256);

// Same-day shifts in the approved scheduler time zone. Outside working hours
// the closing snapshot stays due, not a rolling 30-minute overnight interval.
internal sealed record RecoverySchedule(string TimeZoneId, int[] WorkingDays, TimeOnly Open, TimeOnly Close,
    TimeOnly ExternalDue)
{
    internal void Validate(TimeZoneInfo zone) =>
        Require(zone.Id == TimeZoneId && WorkingDays.Length is >= 1 and <= 7
            && WorkingDays.All(day => day is >= 1 and <= 7) && WorkingDays.Distinct().Count() == WorkingDays.Length
            && Open < Close && Close <= ExternalDue);

    internal DateTimeOffset RequiredSince(bool external, DateTimeOffset now, TimeZoneInfo zone)
    {
        Validate(zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        for (var back = 0; back <= 7; back++)
        {
            var date = today.AddDays(-back);
            var isoDay = ((int)date.DayOfWeek + 6) % 7 + 1;
            if (!WorkingDays.Contains(isoDay)) continue;

            DateTimeOffset At(TimeOnly time)
            {
                var local = date.ToDateTime(time);
                Require(!zone.IsAmbiguousTime(local) && !zone.IsInvalidTime(local));
                return new(local, zone.GetUtcOffset(local));
            }

            var due = At(external ? ExternalDue : Open);
            if (now < due) continue;
            var closing = At(Close);
            if (external || now >= closing) return closing;
            var cutoff = now.AddMinutes(-30);
            return cutoff > due ? cutoff : due;
        }
        throw new InvalidOperationException("No working day established.");
    }
}

internal sealed record RecoveryPoint(int Format, DateTimeOffset Snapshot, InstallationReceipt Receipt,
    string Cluster, byte[] ReleaseManifest, string Dump, string Records, RecoveryImage[] Images)
{
    internal void Validate(string installation)
    {
        Require(Format == 1 && Snapshot > DateTimeOffset.UnixEpoch && Snapshot <= DateTimeOffset.UtcNow
            && InstallationIdentity.Parse(installation) is not null && Receipt.Installation == installation
            && InstallationReceipt.Allows(Receipt.Step, InstallationStep.Verify, false)
            && Digest(Receipt.PlanHash) && Hash(ReleaseManifest) == Receipt.Release
            && !string.IsNullOrWhiteSpace(Receipt.Migration) && Receipt.Migration != "0"
            && ulong.TryParse(Cluster, out var id) && id > 0 && id.ToString() == Cluster
            && Digest(Dump) && Digest(Records));
        var names = new HashSet<string>();
        foreach (var image in Images)
        {
            Require(FileNames.IsFinalName(image.Name) && !image.Name.Contains('\n') && names.Add(image.Name)
                && image.Bytes is > 0 and <= FileLimits.MaxBytes && Digest(image.Sha256));
        }
    }

    internal IEnumerable<string> Objects => Images.Select(i => i.Sha256).Append(Dump).Distinct();

    internal InstallationReceipt ForReplacement(string point, string targetPlan, string targetCluster, string release)
    {
        Require(Digest(point) && Digest(targetPlan) && targetPlan != Receipt.PlanHash
            && Cluster != targetCluster && release == Receipt.Release);
        return Receipt with { PlanHash = targetPlan, Step = InstallationStep.Recovery, SourcePoint = point };
    }
}

// A pre-authorized, exclusively locked, flat store. A .point appears by same-volume
// rename only after read-back. A partial or unreferenced object is never a point.
internal sealed class RecoveryStore(string directory, string installation, Action guard, Action<string> checkFile,
    Action? checkVolume = null)
{
    private string PathOf(string name) => Path.Combine(directory, name);

    internal FileStream Acquire()
    {
        guard();
        var path = PathOf("vault.id");
        checkFile(path);
        return File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
    }

    private FileStream Open(string name)
    {
        var path = PathOf(name);
        checkFile(path);
        return PackagedFrontendFiles.OpenSingleFile(path);
    }

    private byte[] Read(string name)
    {
        using var stream = Open(name);
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static string Fingerprint(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    private string Stage(Action<Stream> write)
    {
        checkVolume?.Invoke();
        var name = $"{Guid.NewGuid():N}.partial";
        using var stream = File.Open(PathOf(name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        write(stream);
        stream.Flush(true);
        return name;
    }

    private string Put(Action<Stream> write, string? expected = null)
    {
        Require(expected is null || Digest(expected));
        if (expected is not null && File.Exists(PathOf(expected + ".blob")))
        {
            return expected; // Revalidated together with every reference before publication.
        }

        var name = Stage(write);
        string hash;
        using (var stream = Open(name))
        {
            hash = Fingerprint(stream);
        }
        Require(expected is null || expected == hash);
        checkVolume?.Invoke();
        var target = PathOf(hash + ".blob");
        if (!File.Exists(target))
        {
            File.Move(PathOf(name), target);
        }
        else
        {
            File.Delete(PathOf(name));
        }

        return hash;
    }

    internal string Dump(Action<Stream> write) => Put(write);

    internal void Capture(IEnumerable<RecoveryImage> images, Func<string, Stream> openSource)
    {
        foreach (var image in images)
        {
            Require(FileNames.IsFinalName(image.Name) && !image.Name.Contains('\n') && Digest(image.Sha256));
            Put(output =>
            {
                using var input = openSource(image.Name);
                Require(input.Length == image.Bytes && image.Bytes is > 0 and <= FileLimits.MaxBytes);
                input.CopyTo(output);
            }, image.Sha256);
        }
    }

    private RecoveryPoint Parse(string name, string key)
    {
        Require(Digest(key));
        var bytes = Read(name);
        Require(Hash(bytes) == key);
        var point = JsonSerializer.Deserialize<RecoveryPoint>(bytes, Json)!;
        point.Validate(installation);
        return point;
    }

    private void Verify(RecoveryPoint point, HashSet<string> checkedObjects)
    {
        foreach (var hash in point.Objects)
        {
            if (checkedObjects.Add(hash))
            {
                using var stream = Open(hash + ".blob");
                Require(Fingerprint(stream) == hash);
            }
        }

        foreach (var image in point.Images)
        {
            Require(new FileInfo(PathOf(image.Sha256 + ".blob")).Length == image.Bytes);
        }
    }

    internal string Publish(RecoveryPoint point, Action<string> verifyArchive, Action revalidate)
    {
        point.Validate(installation);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(point, Json);
        var key = Hash(bytes);
        var name = Stage(s => s.Write(bytes));
        var staged = Parse(name, key);
        Verify(staged, []);
        verifyArchive(PathOf(staged.Dump + ".blob"));
        revalidate();
        guard();
        File.Move(PathOf(name), PathOf(key + ".point"));
        return key;
    }

    internal RecoveryPoint Verified(string key)
    {
        var point = Parse(key + ".point", key);
        Verify(point, []);
        return point;
    }

    internal string CopyTo(string key, RecoveryStore other, Action<string> verifyArchive, Action<RecoveryPoint>? approve = null)
    {
        var point = Verified(key);
        approve?.Invoke(point);
        foreach (var hash in point.Objects)
        {
            other.Put(output =>
            {
                using var source = Open(hash + ".blob");
                source.CopyTo(output);
            }, hash);
        }

        return other.Publish(point, verifyArchive, () => guard());
    }

    internal void Materialize(RecoveryPoint point, string artwork, Action<string> loadDatabase)
    {
        foreach (var image in point.Images)
        {
            var path = Path.Combine(artwork, image.Name);
            using (var input = Open(image.Sha256 + ".blob"))
            using (var output = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);
            }
            using var restored = PackagedFrontendFiles.OpenSingleFile(path);
            Require(restored.Length == image.Bytes && Fingerprint(restored) == image.Sha256);
        }

        guard();
        using var dump = Open(point.Dump + ".blob");
        Require(Fingerprint(dump) == point.Dump);
        loadDatabase(PathOf(point.Dump + ".blob"));
    }

    internal Dictionary<string, RecoveryPoint> Inventory() =>
        Directory.EnumerateFiles(directory, "*.point").ToDictionary(
            path => Path.GetFileNameWithoutExtension(path),
            path => Parse(Path.GetFileName(path), Path.GetFileNameWithoutExtension(path)));

    // Use populated local dates, not elapsed 48h across a weekend. Count
    // the current bucket; sparse histories err toward keeping older points.
    internal static HashSet<string> Survivors(Dictionary<string, RecoveryPoint> points)
    {
        var ordered = points.OrderByDescending(pair => pair.Value.Snapshot).ToArray();
        var keep = new HashSet<string>();
        void Tier(Func<DateTime, DateTime> bucket, int count, bool all = false)
        {
            foreach (var group in ordered.GroupBy(p => bucket(p.Value.Snapshot.Date)).Take(count))
            {
                keep.UnionWith((all ? group.AsEnumerable() : group.Take(1)).Select(p => p.Key));
            }
        }

        Tier(day => day, 2, all: true);
        Tier(day => day, 14);
        Tier(day => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), 8);
        Tier(day => day.AddDays(1 - day.Day), 6);
        return keep;
    }

    internal void Retain()
    {
        var points = Inventory();
        var keep = Survivors(points);
        Require(keep.Count > 0);
        var verified = new HashSet<string>();
        foreach (var point in points.Values)
        {
            Verify(point, verified);
        }

        verified.ExceptWith(keep.SelectMany(key => points[key].Objects));
        guard();
        foreach (var key in points.Keys.Except(keep))
        {
            checkVolume?.Invoke();
            File.Delete(PathOf(key + ".point"));
        }
        foreach (var hash in verified)
        {
            checkVolume?.Invoke();
            File.Delete(PathOf(hash + ".blob"));
        }
    }

    internal sealed record Status(DateTimeOffset Attempt, bool Completed, DateTimeOffset? LastSnapshot, string? LastPoint,
        DateTimeOffset? LastSuccess = null, string? LastPolicy = null);

    internal Status? Last(string step)
    {
        var name = step + ".status";
        if (!File.Exists(PathOf(name))) return null;
        var result = JsonSerializer.Deserialize<Status>(Read(name), Json)!;
        Require(result.Attempt > DateTimeOffset.UnixEpoch && result.Attempt <= DateTimeOffset.UtcNow
            && (result.LastPolicy is null || Digest(result.LastPolicy))
            && (result.LastSuccess is null || result.LastSuccess <= DateTimeOffset.UtcNow
                && result.LastSuccess >= result.LastSnapshot
                && (result.Completed ? result.LastSuccess >= result.Attempt : result.LastSuccess <= result.Attempt))
            && (result.LastSnapshot is { } time ? Digest(result.LastPoint) && time <= DateTimeOffset.UtcNow
                : !result.Completed && result.LastPoint is null));
        return result;
    }

    internal int Report(RecoveryPlan policy, string policyHash, DateTimeOffset now, TimeZoneInfo zone, Action<string> write)
    {
        var schedule = policy.Schedule ?? throw new InvalidOperationException();
        schedule.Validate(zone);
        Require(Digest(policyHash) && policy.Installation == installation);
        var healthy = true;
        foreach (var step in new[] { "Backup", "External", "Retain", "RetainExternal" })
        {
            var status = Last(step);
            var required = step is "Backup" or "External";
            var outcome = status switch
            {
                null => required ? "missing" : "not recorded",
                { Completed: false } => "failed or interrupted",
                _ when required && (status.LastSuccess is null || status.LastPolicy != policyHash) => "unconfirmed policy",
                _ when required && status.LastSnapshot < schedule.RequiredSince(step == "External", now, zone) => "stale",
                _ => "completed",
            };
            if (step == "External" && policy.External is null) outcome = "not configured";
            if (step == "Backup" && outcome == "completed")
            {
                // A status receipt alone is not proof the internal point still exists.
                try
                {
                    var point = Verified(status!.LastPoint!);
                    Require(point.Snapshot == status.LastSnapshot && point.Receipt.PlanHash == policy.PlanHash);
                }
                catch (Exception)
                {
                    outcome = "point unavailable or invalid";
                }
            }
            if (outcome != "completed" && outcome != "not recorded") healthy = false;
            write($"{step} ({outcome}): {JsonSerializer.Serialize(status, Json)}");
        }
        return healthy ? 0 : 2;
    }

    internal async Task Track(string step, string policyHash, Func<Task<(string Key, DateTimeOffset Snapshot)>> run)
    {
        Require(Digest(policyHash));
        var previous = Last(step);
        var attempt = DateTimeOffset.UtcNow;
        Save(new(attempt, false, previous?.LastSnapshot, previous?.LastPoint, previous?.LastSuccess, previous?.LastPolicy));
        var result = await run();
        Save(new(attempt, true, result.Snapshot, result.Key, DateTimeOffset.UtcNow, policyHash));

        void Save(Status status)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(status, Json);
            var name = Stage(stream => stream.Write(bytes));
            Require(Read(name).SequenceEqual(bytes));
            File.Move(PathOf(name), PathOf(step + ".status"), overwrite: true);
        }
    }
}
