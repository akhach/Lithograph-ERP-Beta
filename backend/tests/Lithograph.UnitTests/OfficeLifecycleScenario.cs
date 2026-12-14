using System.Threading.Channels;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Files;
using static Lithograph.UnitTests.InstallationPairingTests;

namespace Lithograph.UnitTests;

internal sealed class OfficeLifecycleScenario : IOfficeStartupChecks
{
    internal const string Sentinel = "synthetic-sensitive-sentinel";
    internal const string Connection = "Host=127.0.0.1;Port=1;Database=lithograph_beta_office;"
        + $"Username=lithograph_beta_office_app;Password={Sentinel}";
    internal const string Digest = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    internal List<string> Trace { get; } = [];
    internal ManualClock Clock { get; } = new();
    internal OfficeLifecycle Lifecycle { get; }
    internal string[] Selections { get; set; } = ["Office"];
    internal OfficeStartupTarget Target { get; set; } = new(Connection, OfficeStorageTests.Artwork, IdentityRead.FromValues(A), Digest);
    internal bool MissingConfiguration { get; set; }
    internal OfficeStorageBoundaries Boundaries { get; set; } = OfficeStorageTests.Roots;
    internal Func<string, DirectoryFacts?> Storage { get; set; } = OfficeStorageTests.Direct;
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

    internal OfficeLifecycleScenario() => Lifecycle = new(this, Clock);

    public (string?, IReadOnlyCollection<string>?) ReadEnvironment(CancellationToken token)
    {
        Trace.Add("environment");
        return ("Office", Selections);
    }

    public OfficeStartupTarget? ReadConfiguration(CancellationToken token)
    {
        Trace.Add("configuration");
        return MissingConfiguration ? null : Target;
    }

    public OfficeStorageBoundaries ReadBoundaries(CancellationToken token)
    {
        Trace.Add("storage");
        return Boundaries;
    }

    public DirectoryFacts? Inspect(string path, CancellationToken token) => Storage(path);

    public ValueTask<bool> VerifyReleaseAsync(string releasePath, string expectedManifestSha256, CancellationToken token)
    {
        Trace.Add("release");
        return ValueTask.FromResult(ReleaseValid && releasePath == Boundaries.Release && expectedManifestSha256 == Target.ManifestSha256);
    }

    public ValueTask<DependencyAvailability> CheckAvailabilityAsync(string connectionString, CancellationToken token)
    {
        Trace.Add("availability");
        return Availability(token);
    }

    public ValueTask<IdentityRead> ReadDatabaseIdentityAsync(string connectionString, CancellationToken token)
    {
        Trace.Add("database");
        return ValueTask.FromResult(Database);
    }

    public ValueTask<IdentityRead> ReadArtworkIdentityAsync(string artworkPath, CancellationToken token)
    {
        Trace.Add("artwork");
        return ValueTask.FromResult(Artwork);
    }

    public ValueTask<bool> IsSchemaCompatibleAsync(string connectionString, CancellationToken token)
    {
        Trace.Add("schema");
        return ValueTask.FromResult(SchemaCompatible);
    }

    public ValueTask<OfficeInitializationFacts?> ReadInitializationAsync(string connectionString, CancellationToken token)
    {
        Trace.Add("initialization");
        return Initialization(token);
    }

    public ValueTask<bool> DeploymentGatesSatisfiedAsync(CancellationToken token)
    {
        Trace.Add("gates");
        return Gates(token);
    }

    // Task.Delay uses the real TimeProvider contract. Only the test can fire a scheduled timer.
    internal sealed class ManualClock : TimeProvider
    {
        private readonly Channel<Alarm> scheduled = Channel.CreateUnbounded<Alarm>();
        internal List<TimeSpan> Delays { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Alarm(callback, state);
            Delays.Add(dueTime);
            scheduled.Writer.TryWrite(timer);
            return timer;
        }

        internal Task<Alarm> NextAsync() => scheduled.Reader.ReadAsync(TestContext.Current.CancellationToken)
            .AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        internal sealed class Alarm(TimerCallback callback, object? state) : ITimer
        {
            private int disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();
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
                    callback(state);
                }
            }
        }
    }
}
