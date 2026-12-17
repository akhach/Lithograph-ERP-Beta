using System.Net.Sockets;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;
using Npgsql;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

public sealed class OfficeReadinessTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static Task Guard(Task task) => task.WaitAsync(TimeSpan.FromSeconds(5), Token);
    private readonly OfficeLifecycleScenario s = new();
    private OfficeLifecycle Run => s.Lifecycle;

    private async Task StartAsync()
    {
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await Run.StartAsync(Token)).State);
        await Guard(Run.PollAsync());
        Assert.True(Run.AuthorizeOrdinaryWork());
    }

    private async Task TickAsync(int seconds = 30)
    {
        s.Clock.Advance(seconds);
        await Guard(Run.PollAsync());
    }

    private void Expect(BusinessAvailability availability)
    {
        Assert.Equal(availability, Run.Readiness.Availability);
        using var lease = Run.TryAdmit();
        Assert.Equal(availability is BusinessAvailability.Available or BusinessAvailability.Warning, lease is not null);
    }

    private void UseInstallationIntegrityReader()
    {
        s.Observe = async (request, token) =>
        {
            if (request.Domain != HealthDomain.Integrity)
            {
                return await s.ObserveCurrentAsync(request, token);
            }

            if (!OperatingSystem.IsWindows())
            {
                throw new PlatformNotSupportedException();
            }

            var facts = await OfficeResources.ObserveIntegrityAsync(s, s.Target, s.Boundaries.Release, token);
            return new(request, s.Clock.GetTimestamp(), s.Target, s.Boundaries.Release, facts);
        };
    }

    [Theory]
    [InlineData("database", SocketError.ConnectionRefused)]
    [InlineData("schema", SocketError.ConnectionReset)]
    [InlineData("initialization", SocketError.ConnectionRefused)]
    public async Task IntegrityOnlyConnectionLossPausesAndRestartsFullQualification(string stage, SocketError error)
    {
        await StartAsync();
        UseInstallationIntegrityReader();
        var interrupt = true;
        s.OnRead = name =>
        {
            if (interrupt && name == stage)
            {
                throw new NpgsqlException(Sentinel, new SocketException((int)error));
            }
        };

        // The independent database availability sample stays healthy throughout.
        for (var i = 0; i < 10; i++)
        {
            await TickAsync();
        }

        Expect(BusinessAvailability.TemporarilyUnavailable);
        var outage = Assert.Single(Run.IncidentSnapshot().Active);
        Assert.Equal("DatabaseAvailability", outage.Category);
        interrupt = false;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        interrupt = true;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        interrupt = false;
        await TickAsync();
        await TickAsync(29);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync(1);
        Expect(BusinessAvailability.Available);
        Assert.Equal(outage.OccurrenceId, Assert.Single(Run.IncidentSnapshot().Recent).OccurrenceId);
        Assert.Equal(6, s.Observations[HealthDomain.Integrity]);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("permission")]
    [InlineData("timeout")]
    [InlineData("security")]
    [InlineData("pairing")]
    [InlineData("schema")]
    [InlineData("release")]
    [InlineData("artwork")]
    public async Task IntegrityLossCannotHideUnsafeEvidenceOrBroadenRecovery(string fault)
    {
        await StartAsync();
        UseInstallationIntegrityReader();
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        await TickAsync();
        s.DatabaseStatus = DependencyAvailability.Available;
        var identity = s.Database;
        if (fault == "pairing") s.Database = IdentityRead.Ambiguous;
        if (fault == "artwork") s.Artwork = IdentityRead.Failed;
        if (fault == "schema") s.SchemaCompatible = false;
        if (fault == "release") s.ReleaseValid = false;
        s.OnRead = name =>
        {
            if (name == "initialization")
            {
                throw fault switch
                {
                    "unknown" => new NpgsqlException(Sentinel),
                    "permission" => new PostgresException(Sentinel, "ERROR", "ERROR", PostgresErrorCodes.InsufficientPrivilege),
                    "timeout" => new NpgsqlException(Sentinel, new SocketException((int)SocketError.TimedOut)),
                    "security" => new NpgsqlException(Sentinel, new System.Security.Authentication.AuthenticationException()),
                    _ => new NpgsqlException(Sentinel, new SocketException((int)SocketError.ConnectionReset)),
                };
            }
        };

        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        s.OnRead = null;
        s.Database = s.Artwork = identity;
        s.SchemaCompatible = s.ReleaseValid = true;
        await TickAsync();
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        Assert.Empty(Run.IncidentSnapshot().Recent);
    }

    [Fact]
    public async Task NoWindowBetweenStartupEvidenceAuthorizationAndActualAdmission()
    {
        await Run.PollAsync();
        Assert.Empty(s.Observations);
        Expect(BusinessAvailability.Blocked);
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, (await Run.StartAsync(Token)).State);
        Assert.Equal(ReadinessIssue.InitialEvidence, Run.Readiness.Issue);
        Assert.False(Run.AuthorizeOrdinaryWork());
        Expect(BusinessAvailability.Blocked);
        await Guard(Run.PollAsync());
        Assert.Equal(ReadinessIssue.Unauthorized, Run.Readiness.Issue);
        Expect(BusinessAvailability.Blocked);
        Assert.True(Run.AuthorizeOrdinaryWork());
        Expect(BusinessAvailability.Available);
        Run.RevokeOrdinaryWork();
        await TickAsync();
        Assert.False(Run.AuthorizeOrdinaryWork());
        Expect(BusinessAvailability.Blocked);
        await Run.StopAsync();
        await TickAsync();
        Assert.Equal(2, s.Observations[HealthDomain.Database]);
        Assert.Equal(ReadinessIssue.Lifecycle, Run.Readiness.Issue);
    }

    [Fact]
    public async Task IndependentDueTimesNoBurstOrRequestDrivenRefresh()
    {
        await StartAsync();
        var late = s.Clock.Watchdog;
        await TickAsync(29);
        Assert.All(s.Observations.Values, count => Assert.Equal(1, count));
        await TickAsync(1);
        Assert.Equal(2, s.Observations[HealthDomain.Database]);
        Assert.Equal(1, s.Observations[HealthDomain.Artwork]);
        for (var i = 2; i <= 120; i++)
        {
            await TickAsync();
            late.Tick();
            Expect(BusinessAvailability.Available);
            Assert.Equal(i + 1, s.Observations[HealthDomain.Database]);
            Assert.Equal(i / 2 + 1, s.Observations[HealthDomain.Artwork]);
            Assert.Equal(i / 10 + 1, s.Observations[HealthDomain.Integrity]);
            Assert.Equal(i / 10 + 1, s.Observations[HealthDomain.Https]);
            Assert.Equal(i / 120 + 1, s.Observations[HealthDomain.Expiration]);
        }

        await TickAsync(7200);
        await TickAsync(0);
        Assert.Equal(122, s.Observations[HealthDomain.Database]);
        Assert.Equal(3, s.Observations[HealthDomain.Expiration]);
        Expect(BusinessAvailability.Blocked);
    }

    [Theory]
    [InlineData("monotonic")]
    [InlineData("utc")]
    [InlineData("stale")]
    public async Task UnexpectedClockMovementAndAgeEqualityLatchWithoutTimerDelivery(string condition)
    {
        await StartAsync();
        s.Clock.Advance(59);
        for (var i = 0; i < 10; i++)
        {
            Expect(BusinessAvailability.Available);
        }

        if (condition == "utc")
        {
            s.Clock.UtcOffset = TimeSpan.FromSeconds(-1);
        }
        else
        {
            s.Clock.Advance(condition == "stale" ? 1 : -1);
        }

        Expect(BusinessAvailability.Blocked);
        Assert.Equal(condition == "stale" ? ReadinessIssue.Stale : ReadinessIssue.Clock, Run.Readiness.Issue);
        s.Clock.UtcOffset = TimeSpan.Zero;
        await TickAsync();
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
    }

    [Theory]
    [InlineData(201L, 1000L, "Available")]
    [InlineData(200L, 1000L, "Warning")]
    [InlineData(101L, 1000L, "Warning")]
    [InlineData(100L, 1000L, "Blocked")]
    [InlineData(0L, 1000L, "Blocked")]
    [InlineData(-1L, 1000L, "Blocked")]
    [InlineData(501L, 500L, "Blocked")]
    [InlineData(null, 500L, "Blocked")]
    [InlineData(500L, null, "Blocked")]
    [InlineData(500L, -1L, "Blocked")]
    [InlineData(long.MaxValue, long.MaxValue, "Available")]
    [InlineData(long.MinValue, long.MaxValue, "Blocked")]
    public async Task CapacityUsesAbsoluteBytesAndInclusiveThresholds(long? free, long? total, string expected)
    {
        s.FreeBytes = free;
        s.TotalBytes = total;
        await Run.StartAsync(Token);
        await Guard(Run.PollAsync());
        var status = Enum.Parse<BusinessAvailability>(expected);
        Assert.Equal(status != BusinessAvailability.Blocked, Run.AuthorizeOrdinaryWork());
        Expect(status);
        s.FreeBytes = 500;
        s.TotalBytes = 1000;
        await TickAsync();
        await TickAsync();
        Expect(status == BusinessAvailability.Blocked ? status : BusinessAvailability.Available);
    }

    [Fact]
    public async Task MissingContradictoryOrImpossibleThresholdsNeverGrantAvailability()
    {
        CapacityLimits?[] limits = [null, new(0, 0), new(1, -1), new(100, 100), new(99, 100), new(long.MaxValue, 100)];
        foreach (var setting in limits)
        {
            var scenario = new OfficeLifecycleScenario(setting);
            await scenario.Lifecycle.StartAsync(Token);
            await Guard(scenario.Lifecycle.PollAsync());
            Assert.False(scenario.Lifecycle.AuthorizeOrdinaryWork());
            Assert.Equal(ReadinessIssue.Capacity, scenario.Lifecycle.Readiness.Issue);
        }
    }

    [Fact]
    public async Task ExpirationWarningsAtAdjacentUtcTicksAndRenewalEvidenceAreIndependent()
    {
        foreach (var (days, level, above) in new[]
        {
            (21, CertificateWarning.Advance, CertificateWarning.None),
            (7, CertificateWarning.Urgent, CertificateWarning.Advance),
            (3, CertificateWarning.Critical, CertificateWarning.Urgent),
        })
        {
            foreach (var tick in new[] { -1, 0, 1 })
            {
                var scenario = new OfficeLifecycleScenario();
                scenario.Clock.UtcOffset = TimeSpan.FromDays(45 - days) - TimeSpan.FromTicks(tick);
                await scenario.Lifecycle.StartAsync(Token);
                await Guard(scenario.Lifecycle.PollAsync());
                Assert.True(scenario.Lifecycle.AuthorizeOrdinaryWork());
                var snapshot = scenario.Lifecycle.Readiness;
                Assert.Equal(tick > 0 ? above : level, snapshot.Expiration);
                Assert.Equal(RenewalStatus.Unknown, snapshot.Renewal);
                Assert.Equal(snapshot.Expiration == CertificateWarning.None
                    ? BusinessAvailability.Available : BusinessAvailability.Warning, snapshot.Availability);
            }
        }

        s.Renewal = RenewalStatus.Problem;
        await StartAsync();
        Expect(BusinessAvailability.Warning);
        Assert.Equal(RenewalStatus.Problem, Run.Readiness.Renewal);
        Assert.Equal(CertificateWarning.None, Run.Readiness.Expiration);
        s.Renewal = RenewalStatus.Confirmed;
        await TickAsync();
        Assert.Equal(RenewalStatus.Problem, Run.Readiness.Renewal);
        s.Clock.UtcOffset = TimeSpan.FromDays(45) - TimeSpan.FromSeconds(30);
        Expect(BusinessAvailability.Blocked);
        Assert.Equal(ReadinessIssue.Https, Run.Readiness.Issue);
        s.Clock.UtcOffset = TimeSpan.Zero;
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
    }

    [Theory]
    [InlineData("credentials")]
    [InlineData("permissions")]
    [InlineData("unknown")]
    [InlineData("denied")]
    [InlineData("redirect")]
    [InlineData("target")]
    [InlineData("release")]
    [InlineData("pairing")]
    [InlineData("schema")]
    [InlineData("director")]
    [InlineData("partial")]
    [InlineData("gates")]
    [InlineData("trust")]
    [InlineData("key")]
    [InlineData("replacement")]
    public async Task MandatoryFailureDuringRevalidationCannotBeUndoneByAnotherSuccess(string fault)
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        var healthy = new OfficeLifecycleScenario();
        var initialization = (await s.Initialization(Token))!;
        switch (fault)
        {
            case "credentials": s.DatabaseStatus = DependencyAvailability.InvalidCredentials; break;
            case "permissions": s.DatabaseStatus = DependencyAvailability.PermissionDenied; break;
            case "unknown": s.DatabaseStatus = (DependencyAvailability)999; break;
            case "denied": s.StoragePermission = false; break;
            case "redirect":
                s.Storage = path => OfficeStorageTests.Direct(path) with { IsRedirected = path == @"E:\Persistent" };
                break;
            case "target": s.Target = s.Target with { ConnectionString = Connection + ";Port=2" }; break;
            case "release": s.ReleaseValid = false; break;
            case "pairing": s.Database = IdentityRead.FromValues(InstallationPairingTests.B); break;
            case "schema": s.SchemaCompatible = false; break;
            case "director": s.Initialization = _ => new(initialization with { ActiveProtectedDirectorCount = 0 }); break;
            case "partial": s.Initialization = _ => new(initialization with { State = AccessInitialization.Partial }); break;
            case "gates": s.Gates = _ => new(false); break;
            case "trust": s.Https = _ => new(ValidHttps with { Matches = [Certificate with { ChainValid = false }] }); break;
            case "key": s.Https = _ => new(ValidHttps with { Matches = [Certificate with { RuntimeCanUseKey = false }] }); break;
            case "replacement":
                s.Https = _ => new(ValidHttps with
                {
                    Endpoints = [Endpoint with { CertificateSha256 = Digest }],
                    Matches = [Certificate with { Sha256 = Digest }],
                });
                break;
            default: throw new InvalidOperationException();
        }

        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        s.Observe = async (request, token) =>
        {
            var value = await healthy.ObserveCurrentAsync(request, token);
            return value! with { ObservedAt = s.Clock.GetTimestamp() };
        };
        for (var i = 0; i < 11; i++)
        {
            await TickAsync();
            Expect(BusinessAvailability.Blocked);
        }

        Assert.False(Run.AuthorizeOrdinaryWork());
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, Run.Current.State);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("wrong-domain")]
    [InlineData("old")]
    [InlineData("future")]
    [InlineData("other-run")]
    [InlineData("cancelled")]
    [InlineData("failure")]
    public async Task MissingUnreadableAndWrongGenerationCannotRefreshEvidence(string problem)
    {
        await StartAsync();
        s.Observe = async (request, token) =>
        {
            var valid = (await s.ObserveCurrentAsync(request, token))!;
            return problem switch
            {
                "null" => null,
                "wrong-domain" => valid with { Facts = new HealthFacts.Https(ValidHttps) },
                "old" => valid with { ObservedAt = request.Started - 1 },
                "future" => valid with { ObservedAt = request.Started + 1 },
                "other-run" => valid with { Request = new(request.Domain, request.Started) },
                "cancelled" => throw new OperationCanceledException(Sentinel),
                _ => throw new IOException(Connection),
            };
        };
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        s.Observe = null;
        await TickAsync();
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        Assert.DoesNotContain(Sentinel, Run.Readiness.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SimultaneousOutagesRequireTwoCompleteSpacedRoundsWithNoInterveningFault()
    {
        s.FreeBytes = 180;
        await StartAsync();
        Expect(BusinessAvailability.Warning);
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        s.StorageStatus = ArtworkStatus.TemporaryOutage;
        await TickAsync();
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.StorageStatus = ArtworkStatus.Accessible;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        var count = s.Observations.Values.Sum();
        await TickAsync(0);
        await TickAsync(29);
        Assert.Equal(count, s.Observations.Values.Sum());
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync(1);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync();
        Expect(BusinessAvailability.Warning);
        Assert.Equal(7, s.Observations[HealthDomain.Integrity]);
        Assert.Equal(7, s.Observations[HealthDomain.Https]);
        Assert.Equal(1, Run.Current.Attempts);
        Assert.Single(s.Trace, stage => stage == "environment");
        Assert.Empty(s.Clock.Delays);
    }

    [Fact]
    public async Task StoragePauseAndCriticalSpaceOverrideWarningsAndSuccessfulDatabase()
    {
        s.Renewal = RenewalStatus.Problem;
        await StartAsync();
        s.StorageStatus = ArtworkStatus.TemporaryOutage;
        await TickAsync();
        Expect(BusinessAvailability.Warning);
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.StorageStatus = ArtworkStatus.Accessible;
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync();
        Expect(BusinessAvailability.Warning);
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        s.FreeBytes = 100;
        await TickAsync();
        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        Assert.Equal(ReadinessIssue.Capacity, Run.Readiness.Issue);
    }

    [Fact]
    public async Task HealthyCompletionCannotExtendFreshnessByItsExecutionDuration()
    {
        await StartAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            var evidence = await s.ObserveCurrentAsync(request, token);
            entered.SetResult();
            await release.Task;
            return evidence;
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            s.Clock.Advance(9);
        }
        finally
        {
            release.SetResult();
            await Guard(poll);
        }

        s.Clock.Advance(50);
        Expect(BusinessAvailability.Available);
        s.Clock.Advance(1);
        Expect(BusinessAvailability.Blocked);
        Assert.Equal(ReadinessIssue.Stale, Run.Readiness.Issue);
    }

    [Fact]
    public async Task EvidenceAndInternalResultsDoNotPrintSelectionOrCapacity()
    {
        var limits = new CapacityLimits(23456789, 12345678);
        foreach (var domain in Enum.GetValues<HealthDomain>())
        {
            var observation = await s.ObserveCurrentAsync(new(domain, 0), Token);
            Assert.NotNull(observation);
            Assert.NotNull(observation.Facts);
            Assert.Equal(nameof(HealthObservation), observation.ToString());
            Assert.Equal(nameof(HealthFacts), observation.Facts.ToString());
        }

        Assert.Equal(nameof(CapacityLimits), limits.ToString());
        await StartAsync();
        foreach (var detail in new[] { Connection, Sentinel, CertificateId, ChainPolicyId, Address, s.Target.ArtworkPath })
        {
            Assert.DoesNotContain(detail, Run.Readiness.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task LateResultIsDiscardedEvenBeforeWatchdogFiresAndCannotRefreshAge()
    {
        await StartAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            var observation = await s.ObserveCurrentAsync(request, token);
            entered.SetResult();
            await release.Task;
            return observation;
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            Assert.Same(poll, Run.PollAsync());
            s.Clock.Advance(10);
            Expect(BusinessAvailability.Blocked);
            Assert.Equal(ReadinessIssue.Timeout, Run.Readiness.Issue);
            await Guard(poll);
            Assert.True(s.Clock.Watchdog.Disposed);
            s.Clock.Watchdog.Tick();
            Assert.Equal(2, s.Observations[HealthDomain.Database]);
        }
        finally
        {
            release.SetResult();
            await Guard(Run.StopAsync());
            await Guard(Run.Drained);
        }

        Expect(BusinessAvailability.Blocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WedgedReadDoesNotPreventOtherCategoriesAndOwnsResourcesUntilItFinishes(bool synchronous)
    {
        await StartAsync();
        using var unblock = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            if (request.Domain == HealthDomain.Database)
            {
                entered.SetResult();
                if (synchronous)
                {
                    unblock.Wait(TimeSpan.FromSeconds(10), Token);
                }
                else
                {
                    await release.Task;
                    throw new IOException(Sentinel);
                }
            }

            return await s.ObserveCurrentAsync(request, token);
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            var alarm = s.Clock.Watchdog;
            s.Clock.Advance(9);
            alarm.Tick();
            Assert.Equal(TimeSpan.FromSeconds(1), alarm.Due);
            Assert.False(poll.IsCompleted);
            s.Clock.Advance(1);
            alarm.Tick();
            await Guard(poll);
            Assert.Equal(ReadinessIssue.Timeout, Run.Readiness.Issue);
            s.FreeBytes = 1;
            await TickAsync(20);
            Assert.Equal(2, s.Observations[HealthDomain.Artwork]);
            Assert.Equal(2, s.Observations[HealthDomain.Database]);
            Assert.Equal(ReadinessIssue.Capacity, Run.Readiness.Issue);
            Expect(BusinessAvailability.Blocked);
            var stop = Run.StopAsync();
            s.Clock.Advance(29);
            var again = Run.StopAsync();
            Assert.False(again.IsCompleted);
            s.Clock.Advance(1);
            s.Clock.Watchdog.Tick();
            await Guard(stop);
            Assert.Equal(LifecycleIssue.ShutdownIncomplete, (await again).Issue);
            Assert.False(Run.Drained.IsCompleted);
        }
        finally
        {
            release.SetResult();
            unblock.Set();
            await Guard(Run.Drained);
        }

        Assert.Equal(LifecycleIssue.ShutdownIncomplete, Run.Current.Issue);
        Assert.False(Run.AuthorizeOrdinaryWork());
        Assert.DoesNotContain(Sentinel, Run.Current.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BlockingOrThrowingMonitorCancellationIsSupervisedByExistingStop(bool blocks)
    {
        await StartAsync();
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            token.Register(() =>
            {
                cancelled.SetResult();
                if (blocks)
                {
                    release.Wait(TimeSpan.FromSeconds(10), Token);
                }

                throw new IOException(Sentinel);
            });
            entered.SetResult();
            await cancelled.Task;
            return await s.ObserveCurrentAsync(request, token);
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            var stop = Run.StopAsync();
            await Guard(poll);
            await Guard(cancelled.Task);
            if (blocks)
            {
                Assert.False(stop.IsCompleted);
                s.Clock.Advance(30);
                s.Clock.Watchdog.Tick();
            }

            await Guard(stop);
            Assert.Equal(blocks ? LifecycleIssue.ShutdownIncomplete : LifecycleIssue.Unclassified, (await stop).Issue);
            if (blocks)
            {
                Assert.False(Run.Drained.IsCompleted);
            }
        }
        finally
        {
            release.Set();
            await Guard(Run.Drained);
        }

        Assert.Equal(LifecycleState.Failed, Run.Current.State);
        Assert.DoesNotContain(Sentinel, Run.Current.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("revoke")]
    [InlineData("stop")]
    [InlineData("timeout")]
    [InlineData("superseded")]
    public async Task OutstandingFinalRecoveryObservationCannotReverseClosure(string interruption)
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync();
        s.DatabaseStatus = DependencyAvailability.Available;
        HealthObservation? previous = null;
        s.Observe = async (request, token) =>
        {
            var healthy = await s.ObserveCurrentAsync(request, token);
            if (request.Domain == HealthDomain.Integrity)
            {
                previous = healthy;
            }

            return healthy;
        };
        await TickAsync();
        Expect(BusinessAvailability.TemporarilyUnavailable);
        Assert.NotNull(previous);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            if (request.Domain == HealthDomain.Integrity)
            {
                entered.SetResult();
                await release.Task;
                if (interruption == "superseded")
                {
                    return previous with { ObservedAt = request.Started };
                }
            }

            return await s.ObserveCurrentAsync(request, token);
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            Assert.Same(poll, Run.PollAsync());
            Expect(BusinessAvailability.TemporarilyUnavailable);
            switch (interruption)
            {
                case "revoke": Run.RevokeOrdinaryWork(); break;
                case "stop": _ = Run.StopAsync(); break;
                case "timeout": s.Clock.Advance(10); break;
            }

            Assert.Null(Run.TryAdmit());
        }
        finally
        {
            release.SetResult();
            await Guard(poll);
        }

        Expect(BusinessAvailability.Blocked);
        Assert.False(Run.AuthorizeOrdinaryWork());
        await Guard(Run.StopAsync());
        await Guard(Run.Drained);
    }

    [Fact]
    public async Task PauseAndAdmissionAreAtomicAndUncertainSubmissionIsNotCancelledOrReplayed()
    {
        await StartAsync();
        var submitted = 0;
        var response = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var existing = Run.TryAdmit();
        Assert.NotNull(existing);
        async Task SubmitAsync()
        {
            using (existing)
            {
                submitted++;
                await response.Task;
            }
        }

        var operation = SubmitAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var race = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        s.Observe = async (request, token) =>
        {
            entered.SetResult();
            await race.Task;
            return await s.ObserveCurrentAsync(request, token);
        };
        s.Clock.Advance(30);
        var poll = Run.PollAsync();
        try
        {
            await Guard(entered.Task);
            var admission = Task.Run(async () => { await race.Task; return Run.TryAdmit(); }, Token);
            race.SetResult();
            await Guard(poll);
            using var concurrent = await admission.WaitAsync(TimeSpan.FromSeconds(5), Token);
            Expect(BusinessAvailability.TemporarilyUnavailable);
            Assert.False(existing.Stopping.IsCancellationRequested);
            Assert.False(operation.IsCompleted);
            if (concurrent is not null)
            {
                Assert.False(concurrent.Stopping.IsCancellationRequested);
                concurrent.Dispose();
                concurrent.Dispose();
            }

            s.Observe = null;
            s.DatabaseStatus = DependencyAvailability.Available;
            await TickAsync();
            await TickAsync();
            Expect(BusinessAvailability.Available);
            var resolved = Assert.Single(Run.IncidentSnapshot().Recent);
            Assert.Equal("DatabaseAvailability", resolved.Category);
            Assert.Equal(IncidentEvidence.Recovered, resolved.Evidence);
            Assert.False(operation.IsCompleted);
            Assert.Equal(1, submitted);
            var stop = Run.StopAsync();
            Assert.True(existing.Stopping.IsCancellationRequested);
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            race.TrySetResult();
            response.SetException(new IOException(Sentinel));
            await Assert.ThrowsAsync<IOException>(() => Guard(operation));
            await Guard(Run.StopAsync());
        }

        Assert.Equal(1, submitted);
        Assert.Equal(LifecycleState.Stopped, Run.Current.State);
    }

    [Fact]
    public async Task OffsetArtworkOutageDoesNotStarveHealthyDatabaseWhileWaitingForRecovery()
    {
        await StartAsync();
        await TickAsync(31);
        s.StorageStatus = ArtworkStatus.TemporaryOutage;
        await DelayedTickAsync(29, HealthDomain.Artwork); // artwork only at 60, finishes at 62
        Assert.Equal(2, s.Observations[HealthDomain.Database]);
        Assert.Equal(2, s.Observations[HealthDomain.Artwork]);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.StorageStatus = ArtworkStatus.Accessible;
        for (var second = 63; second <= 91; second++)
        {
            await TickAsync(1);
        }

        // Without the due refresh at 63, the observation from 31 expires at exactly 91.
        Assert.NotEqual(ReadinessIssue.Stale, Run.Readiness.Issue);
        Assert.Equal(3, s.Observations[HealthDomain.Database]);
        Assert.Equal(1, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync(1); // 92: the refresh did not move the recovery boundary to 93
        Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync(29);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        await TickAsync(1); // 122: second complete observation
        Assert.Equal(3, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.Available);
    }

    [Theory]
    [InlineData("missed")]
    [InlineData("revoked")]
    [InlineData("stopped")]
    public async Task MaintenanceCannotOverrideStalenessRevocationOrStop(string interruption)
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await DelayedTickAsync(30, HealthDomain.Database);
        s.DatabaseStatus = DependencyAvailability.Available;
        await DelayedTickAsync(28, HealthDomain.Database); // maintenance at 60
        await DelayedTickAsync(28, HealthDomain.Integrity); // first success at 90–92
        Expect(BusinessAvailability.TemporarilyUnavailable);
        if (interruption == "missed")
        {
            // No call at 120. The dispatch at 90 is stale at 150, despite finishing at 92.
            await TickAsync(58);
            Assert.Equal(ReadinessIssue.Stale, Run.Readiness.Issue);
        }
        else
        {
            await DelayedTickAsync(28, HealthDomain.Database);
            if (interruption == "revoked")
            {
                Run.RevokeOrdinaryWork();
            }
            else
            {
                await Guard(Run.StopAsync());
            }

            await TickAsync(28);
        }

        await TickAsync();
        Expect(BusinessAvailability.Blocked);
        Assert.False(Run.AuthorizeOrdinaryWork());
        Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FixedCadenceMaintainsEvidenceWithoutCountingPartialRecovery(bool interveningFault)
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.TemporaryConnectivityLoss;
        await DelayedTickAsync(30, HealthDomain.Database); // 30–32
        s.DatabaseStatus = DependencyAvailability.Available;
        await DelayedTickAsync(28, HealthDomain.Database); // 60–62: database and artwork only
        Expect(BusinessAvailability.TemporarilyUnavailable);
        Assert.Equal(1, s.Observations[HealthDomain.Integrity]);
        await DelayedTickAsync(28, HealthDomain.Integrity); // 90–92: first full success
        Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.TemporarilyUnavailable);

        if (interveningFault)
        {
            s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        }

        await DelayedTickAsync(28, HealthDomain.Database); // 120–122: database maintenance only
        Assert.Equal(5, s.Observations[HealthDomain.Database]);
        Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.TemporarilyUnavailable);
        s.DatabaseStatus = DependencyAvailability.Available;
        if (interveningFault)
        {
            await DelayedTickAsync(28, HealthDomain.Database); // 150–152: too soon after the new fault
            Assert.Equal(2, s.Observations[HealthDomain.Integrity]);
            await DelayedTickAsync(28, HealthDomain.Integrity); // 180–182: first success again
            Expect(BusinessAvailability.TemporarilyUnavailable);
            await DelayedTickAsync(28, HealthDomain.Database); // 210–212: maintenance
            Expect(BusinessAvailability.TemporarilyUnavailable);
        }

        await DelayedTickAsync(28, HealthDomain.Integrity); // 150 or 240: second full success
        Assert.Equal(interveningFault ? 4 : 3, s.Observations[HealthDomain.Integrity]);
        Expect(BusinessAvailability.Available);
    }

    private async Task DelayedTickAsync(int advance, HealthDomain delayed)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        s.Observe = async (request, token) =>
        {
            if (request.Domain == delayed)
            {
                entered.SetResult();
                await release.Task;
            }

            return await s.ObserveCurrentAsync(request, token);
        };
        s.Clock.Advance(advance);
        var poll = Run.PollAsync();
        try
        {
            await Guard(Task.WhenAny(entered.Task, poll));
            Assert.True(entered.Task.IsCompleted, $"Expected a due {delayed} check.");
            Assert.Same(poll, Run.PollAsync());
            s.Clock.Advance(2);
        }
        finally
        {
            release.SetResult();
            await Guard(poll);
            s.Observe = null;
        }
    }

    [Fact]
    public async Task AStaleGapDuringRecoveryIsNotAnotherTemporaryOutage()
    {
        await StartAsync();
        s.DatabaseStatus = DependencyAvailability.DatabaseStarting;
        await TickAsync();
        s.DatabaseStatus = DependencyAvailability.Available;
        await TickAsync();
        await TickAsync(60);
        await TickAsync();
        Assert.Equal(ReadinessIssue.Stale, Run.Readiness.Issue);
        Expect(BusinessAvailability.Blocked);
    }
}
