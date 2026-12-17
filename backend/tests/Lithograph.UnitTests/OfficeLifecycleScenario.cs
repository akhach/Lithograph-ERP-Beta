using System.Collections.Concurrent;
using System.Threading.Channels;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;

namespace Lithograph.UnitTests;

internal sealed class OfficeLifecycleScenario : IOfficeStartupChecks, IOfficeHealthReader
{
    private const string A = "11111111-1111-4111-8111-11111111111a";
    internal const string Sentinel = "synthetic-sensitive-sentinel";
    internal const string Connection = "Host=127.0.0.1;Port=1;Database=lithograph_beta_office;"
        + $"Username=lithograph_beta_office_app;Password={Sentinel}";
    internal const string Digest = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    internal const string CertificateId = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    internal const string ChainPolicyId = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    internal const string Address = "192.168.20.12";
    internal static readonly DateTimeOffset Epoch = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static readonly OfficeEndpoint Endpoint = new("https://synthetic.invalid", Address, 443, CertificateId);
    internal static readonly ApprovedBinding Binding = new(Address, 443, true);
    internal static readonly OfficeCertificate Certificate = new(CertificateId, CertificateSource.Office, false, 1,
        "synthetic.invalid", Epoch.AddDays(-1), Epoch.AddDays(45), ServerUsage.ExplicitServerAuthentication,
        ChainPolicyId, ChainValid: true, TrustPolicySatisfied: true, RevocationPolicySatisfied: true, MatchingPrivateKey: true,
        RuntimeCanUseKey: true, KeyProtected: true);
    internal static OfficeHttpsFacts ValidHttps => new([Endpoint], Binding, [Certificate]);

    internal List<string> Trace { get; } = [];
    internal ManualClock Clock { get; } = new();
    internal OfficeLifecycle Lifecycle { get; }
    internal string[] Selections { get; set; } = ["Office"];
    internal string EnvironmentName { get; set; } = OfficeEnvironment.Name;
    internal static OfficeLifecycleScenario SinglePc()
    {
        var local = new OfficeLifecycleScenario
        {
            EnvironmentName = OfficeEnvironment.Local,
            Selections = [OfficeEnvironment.Local, OfficeEnvironment.Local],
            ActiveCertificate = Certificate with { DnsSan = OfficeEnvironment.LocalHost },
        };
        local.Target = local.Target with { Local = true };
        local.Https = _ => new(new OfficeHttpsFacts(
            [Endpoint with { Address = "127.0.0.1", Origin = OfficeEnvironment.LocalOrigin }],
            Binding with { Address = "127.0.0.1" }, [local.ActiveCertificate]));
        return local;
    }
    internal OfficeStartupTarget Target { get; set; } = new(Connection, @"E:\Persistent\Images", IdentityRead.FromValues(A), Digest);
    internal bool MissingConfiguration { get; set; }
    internal Func<CancellationToken, ValueTask<OfficeHttpsFacts?>> Https { get; set; } =
        _ => ValueTask.FromResult<OfficeHttpsFacts?>(ValidHttps);
    internal OfficeStorageBoundaries Boundaries { get; set; } = new(
        @"C:\Scratch", @"E:\Published\App", @"E:\Public", new(@"F:\Source"), new(@"E:\Copies"), @"E:\Restricted");
    internal Func<string, DirectoryFacts?> Storage { get; set; } = path => new DirectoryFacts.Existing(path, true, false, false);
    internal bool ReleaseValid { get; set; } = true;
    internal Func<CancellationToken, ValueTask<DependencyAvailability>> Availability { get; set; } =
        _ => ValueTask.FromResult(DependencyAvailability.Available);
    internal IdentityRead Database { get; set; } = IdentityRead.FromValues(A);
    internal IdentityRead Artwork { get; set; } = IdentityRead.FromValues(A);
    internal bool SchemaCompatible { get; set; } = true;
    internal Func<CancellationToken, ValueTask<OfficeInitializationFacts?>> Initialization { get; set; } =
        _ => ValueTask.FromResult<OfficeInitializationFacts?>(new(ProvisioningEvidence.Existing,
            AccessInitialization.Initialized, 1, 1, SetupCompletion.Committed));
    internal Func<CancellationToken, ValueTask<bool>> Gates { get; set; } = _ => ValueTask.FromResult(true);
    internal Action<string>? OnRead { get; set; }
    private readonly TaskCompletionSource pending = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task PendingAsync() => pending.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    private ValueTask<T> Track<T>(ValueTask<T> read)
    {
        if (!read.IsCompleted)
        {
            pending.TrySetResult();
        }

        return read;
    }

    private void Record(string name)
    {
        Trace.Add(name);
        OnRead?.Invoke(name);
    }

    internal OfficeLifecycleScenario() : this(new(200, 100)) { }
    internal OfficeLifecycleScenario(CapacityLimits? limits, IOfficeNotificationSink? sink = null) =>
        Lifecycle = new(this, Clock, this, limits, sink);

    internal sealed class Sink : IOfficeNotificationSink
    {
        internal ConcurrentQueue<IncidentNotice> Events { get; } = new();
        internal Func<CancellationToken, ValueTask<bool>> Send { get; set; } = _ => new(true);

        public ValueTask<bool> DeliverAsync(IncidentNotice notice, CancellationToken cancellationToken)
        {
            Events.Enqueue(notice);
            return Send(cancellationToken);
        }
    }

    internal ConcurrentDictionary<HealthDomain, int> Observations { get; } = new();
    internal Func<HealthRequest, CancellationToken, ValueTask<HealthObservation?>>? Observe { get; set; }
    internal DependencyAvailability DatabaseStatus { get; set; } = DependencyAvailability.Available;
    internal ArtworkStatus StorageStatus { get; set; } = ArtworkStatus.Accessible;
    internal long? FreeBytes { get; set; } = 500;
    internal long? TotalBytes { get; set; } = 1000;
    internal bool? StoragePermission { get; set; } = true;
    internal RenewalStatus Renewal { get; set; }
    internal OfficeCertificate ActiveCertificate { get; set; } = Certificate;

    public ValueTask<HealthObservation?> ObserveAsync(HealthRequest request, CancellationToken token)
    {
        Observations.AddOrUpdate(request.Domain, 1, (_, count) => count + 1);
        return Observe is null ? ObserveCurrentAsync(request, token) : Observe(request, token);
    }

    internal async ValueTask<HealthObservation?> ObserveCurrentAsync(HealthRequest request, CancellationToken token)
    {
        HealthFacts? facts = request.Domain switch
        {
            HealthDomain.Database => new HealthFacts.Database(DatabaseStatus),
            HealthDomain.Artwork => new HealthFacts.Artwork(StorageStatus, StoragePermission, Boundaries, Storage,
                StorageStatus == ArtworkStatus.TemporaryOutage ? null : FreeBytes,
                StorageStatus == ArtworkStatus.TemporaryOutage ? null : TotalBytes),
            HealthDomain.Integrity => new HealthFacts.Integrity(EnvironmentName, Selections, Database, Artwork,
                ReleaseValid, SchemaCompatible, await Initialization(token), await Gates(token)),
            HealthDomain.Https => new HealthFacts.Https(await Https(token)),
            HealthDomain.Expiration => new HealthFacts.Expiration(ActiveCertificate.Sha256, Renewal),
            _ => null,
        };
        return new(request, Clock.GetTimestamp(), Target, Boundaries.Release, facts);
    }

    public (string?, IReadOnlyCollection<string>?) ReadEnvironment(CancellationToken token)
    {
        Record("environment");
        return (EnvironmentName, Selections);
    }

    public OfficeStartupTarget? ReadConfiguration(CancellationToken token)
    {
        Record("configuration");
        return MissingConfiguration ? null : Target;
    }

    public ValueTask<OfficeHttpsFacts?> ReadHttpsAsync(CancellationToken token)
    {
        Record(Trace[^1] == "gates" ? "https-final" : "https");
        return Track(Https(token));
    }

    public OfficeStorageBoundaries ReadBoundaries(CancellationToken token)
    {
        Record("storage");
        return Boundaries;
    }

    public DirectoryFacts? Inspect(string path, CancellationToken token) => Storage(path);

    public ValueTask<bool> VerifyReleaseAsync(string releasePath, string expectedManifestSha256, CancellationToken token)
    {
        Record("release");
        return ValueTask.FromResult(ReleaseValid && releasePath == Boundaries.Release && expectedManifestSha256 == Target.ManifestSha256);
    }

    public ValueTask<DependencyAvailability> CheckAvailabilityAsync(string connectionString, CancellationToken token)
    {
        Record("availability");
        return Track(Availability(token));
    }

    public ValueTask<IdentityRead> ReadDatabaseIdentityAsync(string connectionString, CancellationToken token)
    {
        Record("database");
        return ValueTask.FromResult(Database);
    }

    public ValueTask<IdentityRead> ReadArtworkIdentityAsync(string artworkPath, CancellationToken token)
    {
        Record("artwork");
        return ValueTask.FromResult(Artwork);
    }

    public ValueTask<bool> IsSchemaCompatibleAsync(string connectionString, CancellationToken token)
    {
        Record("schema");
        return ValueTask.FromResult(SchemaCompatible);
    }

    public ValueTask<OfficeInitializationFacts?> ReadInitializationAsync(string connectionString, CancellationToken token)
    {
        Record("initialization");
        return Track(Initialization(token));
    }

    public ValueTask<bool> DeploymentGatesSatisfiedAsync(CancellationToken token)
    {
        Record("gates");
        return Track(Gates(token));
    }

    // Task.Delay uses the real TimeProvider contract. Only the test can fire a scheduled timer.
    internal sealed class ManualClock : TimeProvider
    {
        private readonly Channel<Alarm> scheduled = Channel.CreateUnbounded<Alarm>();
        internal List<TimeSpan> Delays { get; } = [];
        private long ticks;
        internal Alarm Watchdog { get; private set; } = null!;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref ticks);
        internal TimeSpan UtcOffset { get; set; }
        public override DateTimeOffset GetUtcNow() => Epoch.AddTicks(GetTimestamp()) + UtcOffset;
        internal void Advance(int seconds) => Interlocked.Add(ref ticks, TimeSpan.FromSeconds(seconds).Ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                return Watchdog = new Alarm(callback, state, null);
            }

            var timer = new Alarm(callback, state, () => Interlocked.Add(ref ticks, dueTime.Ticks));
            Delays.Add(dueTime);
            scheduled.Writer.TryWrite(timer);
            return timer;
        }

        internal Task<Alarm> NextAsync() => scheduled.Reader.ReadAsync(TestContext.Current.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        internal sealed class Alarm(TimerCallback callback, object? state, Action? advance) : ITimer
        {
            private int disposed;
            internal bool Disposed => Volatile.Read(ref disposed) != 0;
            internal TimeSpan Due { get; private set; }
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime;
                return !Disposed;
            }

            // A callback may already have been queued before a Change or Dispose.
            internal void Tick() => callback(state);
            public void Dispose() => Interlocked.Exchange(ref disposed, 1);
            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }

            internal void Fire()
            {
                if (Interlocked.Exchange(ref disposed, 1) == 0)
                {
                    advance?.Invoke();
                    callback(state);
                }
            }
        }
    }
}
