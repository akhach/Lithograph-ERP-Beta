using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Microsoft.AspNetCore.Builder;

namespace Lithograph.UnitTests.Access;

public sealed class OfficeInitializationTests
{
    private const InstallationPrerequisites Verified = InstallationPrerequisites.VerifiedThroughSchema;
    private const SetupContext Authorized = SetupContext.SeparatelyAuthorizedLocalSetup;
    private static readonly OfficeInitializationFacts Fresh = new(
        ProvisioningEvidence.ConfirmedNew, AccessInitialization.RowAbsent, 0, 0, SetupCompletion.NoOutstandingAttempt);
    private static readonly OfficeInitializationFacts Existing = new(
        ProvisioningEvidence.Existing, AccessInitialization.Initialized, 3, 1, SetupCompletion.Committed);

    [Theory]
    [InlineData(AccessInitialization.RowAbsent)]
    [InlineData(AccessInitialization.Uninitialized)]
    public void OnlyExplicitLocalAuthorityCanQualifyForFirstRunAndNeverForService(AccessInitialization state)
    {
        var facts = Fresh with { State = state };
        Assert.Equal(InitializationDecision.EligibleForProtectedSetupOnly, OfficeInitialization.Evaluate(Verified, facts, Authorized));
        Assert.Equal(InitializationDecision.ProtectedSetupRequired,
            OfficeInitialization.Evaluate(Verified, facts, SetupContext.LocalTechnicalPreparation));
        Assert.Equal(InitializationDecision.ProtectedSetupRequired,
            OfficeInitialization.Evaluate(Verified, facts, SetupContext.OrdinaryApplication));
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(Verified, facts));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void InitializedInstallationWithActiveProtectedDirectorsNeverQualifiesForSetup(int directors)
    {
        var facts = Existing with { ActiveProtectedDirectorCount = directors };
        Assert.True(OfficeInitialization.SatisfiesServicePrerequisite(Verified, facts));
        Assert.True(OfficeInitialization.SatisfiesServicePrerequisite(Verified, facts with { Completion = SetupCompletion.NoOutstandingAttempt }));
        Assert.Equal(InitializationDecision.Initialized, OfficeInitialization.Evaluate(Verified, facts, Authorized));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    public void InactiveDirectorsAndOtherAdministratorsCannotSubstituteForAnActiveProtectedDirector(
        int inactiveDirectors, int nonDirectorAdministrators)
    {
        // The future reader owns the membership query; these are its supplied aggregate facts.
        var facts = Existing with { UserCount = inactiveDirectors + nonDirectorAdministrators, ActiveProtectedDirectorCount = 0 };
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(Verified, facts));
        Assert.Equal(InitializationDecision.Blocked, OfficeInitialization.Evaluate(Verified, facts, Authorized));
    }

    [Fact]
    public void MissingContradictoryAndDamagedFactsGrantNeitherOutcome()
    {
        OfficeInitializationFacts?[] unsafeFacts =
        [
            null, new(default, default, null, null, default),
            Fresh with { Provisioning = ProvisioningEvidence.Unknown },
            Fresh with { Provisioning = ProvisioningEvidence.Existing },
            Fresh with { Provisioning = ProvisioningEvidence.Contradictory },
            Fresh with { Provisioning = (ProvisioningEvidence)99 },
            Fresh with { UserCount = null },
            Fresh with { UserCount = -1 },
            Fresh with { UserCount = 1 },
            Fresh with { ActiveProtectedDirectorCount = null },
            Fresh with { ActiveProtectedDirectorCount = 1 },
            Fresh with { State = AccessInitialization.Unknown },
            Fresh with { State = AccessInitialization.Partial },
            Fresh with { State = AccessInitialization.Initialized },
            Fresh with { Completion = SetupCompletion.Unknown },
            Existing with { Provisioning = ProvisioningEvidence.Unknown },
            Existing with { Provisioning = ProvisioningEvidence.ConfirmedNew },
            Existing with { State = AccessInitialization.RowAbsent },
            Existing with { State = AccessInitialization.Uninitialized },
            Existing with { State = AccessInitialization.Partial },
            Existing with { State = AccessInitialization.Unknown },
            Existing with { UserCount = 0, ActiveProtectedDirectorCount = 0 },
            Existing with { ActiveProtectedDirectorCount = 0 },
            Existing with { ActiveProtectedDirectorCount = 4 },
            Existing with { ActiveProtectedDirectorCount = -1 },
            Existing with { Completion = (SetupCompletion)99 },
        ];
        foreach (var facts in unsafeFacts)
        {
            Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(Verified, facts));
            Assert.True(OfficeInitialization.Evaluate(Verified, facts, Authorized)
                is InitializationDecision.Blocked or InitializationDecision.Unavailable);
        }

        Assert.Equal(InitializationDecision.Unavailable, OfficeInitialization.Evaluate(Verified, Fresh, default));
        Assert.Equal(InitializationDecision.Unavailable, OfficeInitialization.Evaluate(Verified, Existing, (SetupContext)99));
        Assert.Equal(nameof(OfficeInitializationFacts), Existing.ToString());
    }

    [Theory]
    [InlineData(InstallationPrerequisites.Unknown)]
    [InlineData(InstallationPrerequisites.Rejected)]
    [InlineData(InstallationPrerequisites.PairingFailed)]
    [InlineData((InstallationPrerequisites)99)]
    public void InvalidPrerequisitesBlockBothPaths(InstallationPrerequisites prerequisites)
    {
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(prerequisites, Existing));
        Assert.NotEqual(InitializationDecision.EligibleForProtectedSetupOnly,
            OfficeInitialization.Evaluate(prerequisites, Fresh, Authorized));
    }

    [Fact]
    public void PossibleSubmissionRequiresReconciliationAndNeverMeansRollbackOrRecovery()
    {
        // Cancellation after submission and a lost response are the same uncertainty.
        foreach (var observed in new[] { Fresh, Existing, Existing with { State = AccessInitialization.Partial } })
        {
            var uncertain = observed with { Completion = SetupCompletion.Uncertain };
            Assert.Equal(InitializationDecision.ReconciliationRequired, OfficeInitialization.Evaluate(Verified, uncertain, Authorized));
            Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(Verified, uncertain));
        }

        Assert.Equal(InitializationDecision.Blocked,
            OfficeInitialization.Evaluate(Verified, Fresh with { Completion = SetupCompletion.Committed }, Authorized));
        Assert.Equal(InitializationDecision.Initialized, OfficeInitialization.Evaluate(Verified, Existing, Authorized));
        Assert.Equal(InitializationDecision.Blocked,
            OfficeInitialization.Evaluate(Verified, Existing with { State = AccessInitialization.Partial }, Authorized));
        Assert.Equal(InitializationDecision.Blocked,
            OfficeInitialization.Evaluate(Verified, Existing with { ActiveProtectedDirectorCount = 0 }, Authorized));
    }

    [Fact]
    public async Task OnlyConsistentInitializationCanReachTheRemainingDeploymentGates()
    {
        OfficeInitializationFacts?[] blocked =
        [
            null, Fresh, Fresh with { UserCount = 1 },
            Existing with { State = AccessInitialization.Uninitialized },
            Existing with { State = AccessInitialization.Unknown },
            Existing with { ActiveProtectedDirectorCount = 0 },
            Existing with { Provisioning = ProvisioningEvidence.Contradictory },
            Existing with { Completion = SetupCompletion.Uncertain },
        ];
        foreach (var facts in blocked)
        {
            var scenario = Scenario(facts);
            var result = await scenario.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
            Assert.Equal(new LifecycleOutcome(LifecycleState.Blocked, LifecycleIssue.Initialization, 1), result);
            Assert.Equal("initialization", scenario.Trace[^1]);
            Assert.DoesNotContain("gates", scenario.Trace);
            Assert.Empty(scenario.Clock.Delays);
        }

        var valid = Scenario(Existing);
        var outcome = await valid.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(LifecycleState.PrerequisitesSatisfied, outcome.State);
        Assert.Equal(["initialization", "gates", "https-final"], valid.Trace.TakeLast(3));
        var builder = WebApplication.CreateEmptyBuilder(new() { EnvironmentName = "Office" });
        builder.Configuration["environment"] = "Office";
        var before = builder.Services.ToArray();
        var error = Assert.Throws<InvalidOperationException>(() => Program.BuildApplication(builder));
        Assert.Equal(OfficeEnvironment.Unavailable, error.Message);
        Assert.Equal(before, builder.Services.ToArray());
        Assert.False(builder.Services.IsReadOnly);
    }

    [Fact]
    public async Task PairingOrSchemaFailurePreventsInitializationReads()
    {
        var unpaired = Scenario(Existing);
        unpaired.Database = IdentityRead.FromValues(InstallationPairingTests.B);
        var incompatible = Scenario(Existing);
        incompatible.SchemaCompatible = false;
        foreach (var scenario in new[] { unpaired, incompatible })
        {
            var outcome = await scenario.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
            Assert.Equal(LifecycleState.Blocked, outcome.State);
            Assert.DoesNotContain("initialization", scenario.Trace);
            Assert.DoesNotContain("gates", scenario.Trace);
            Assert.Empty(scenario.Clock.Delays);
        }
    }

    [Fact]
    public async Task TemporaryOutageDoesNotMakeInitializationRetryable()
    {
        var scenario = Scenario(Fresh);
        scenario.Availability = _ => ValueTask.FromResult(DependencyAvailability.DatabaseStarting);
        var run = scenario.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
        var alarm = await scenario.Clock.NextAsync();
        scenario.Availability = _ => ValueTask.FromResult(DependencyAvailability.Available);
        alarm.Fire();
        Assert.Equal(new LifecycleOutcome(LifecycleState.Blocked, LifecycleIssue.Initialization, 2),
            await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal([TimeSpan.FromSeconds(5)], scenario.Clock.Delays);
        Assert.Single(scenario.Trace, item => item == "initialization");
        Assert.DoesNotContain("gates", scenario.Trace);
    }

    [Fact]
    public async Task StopDuringReadCannotPublishLateInitializationSuccess()
    {
        var release = new TaskCompletionSource<OfficeInitializationFacts?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scenario = new OfficeLifecycleScenario { Initialization = _ => new(release.Task) };
        var run = scenario.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
        await scenario.PendingAsync();
        Assert.Equal("initialization", scenario.Trace[^1]);
        var stop = scenario.Lifecycle.StopAsync();
        Assert.Equal(LifecycleState.Stopping, scenario.Lifecycle.Current.State);
        release.SetResult(Existing);
        Assert.Equal(LifecycleState.Stopped, (await stop.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).State);
        Assert.Equal(LifecycleState.Stopped, (await run).State);
        Assert.DoesNotContain("gates", scenario.Trace);
        Assert.Empty(scenario.Clock.Delays);
    }

    [Fact]
    public async Task ReaderExceptionIsTerminalWithoutEchoingProtectedDetails()
    {
        var scenario = new OfficeLifecycleScenario
        {
            Initialization = _ => throw new InvalidOperationException(OfficeLifecycleScenario.Sentinel),
        };
        var outcome = await scenario.Lifecycle.StartAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new LifecycleOutcome(LifecycleState.Failed, LifecycleIssue.Unclassified, 1), outcome);
        Assert.DoesNotContain(OfficeLifecycleScenario.Sentinel, outcome.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("gates", scenario.Trace);
        Assert.Empty(scenario.Clock.Delays);
    }

    private static OfficeLifecycleScenario Scenario(OfficeInitializationFacts? facts) => new()
    {
        Initialization = _ => ValueTask.FromResult(facts),
    };
}
