using System.Text;
using System.Text.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Installation;
using Lithograph.Infrastructure.Modules.Files;
using Lithograph.Infrastructure.Persistence;
using Npgsql;
using static Lithograph.Infrastructure.Installation.InstallationStep;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

// Pure inputs only. No Windows principals, secrets, connection opens or migrations.
public sealed class OfficeInstallationTests
{
    private const string Root = @"E:\LithographOffice";
    private const string Id = "11111111-1111-4111-8111-11111111111a";
    private static readonly OfficePlan Plan = new(Root, "operator", "holder", 1, "123", Sentinel, @"F:\Backup",
        [@"E:\Other"], new(1000, 500), Endpoint, Binding, Guid.Parse(Id), ChainPolicyId);
    private static readonly InstallationReceipt First = new(Id, ChainPolicyId, Digest, "0", Provision);
    private static readonly InstallationReceipt Migrated = First with { Migration = "two", Step = Migrate };
    private static readonly InstallationReceipt Created = Migrated with { Step = Director };
    private static readonly InstallationReceipt Updated = Created with { Step = Update, Release = CertificateId };
    private readonly Dictionary<string, byte[]> files = new();

    private void Add(InstallationReceipt receipt, bool ready = true)
    {
        var name = InstallationReceipt.Slot(files.Count / 2 + 1);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(receipt, OfficePlan.Json);
        files.Add(name, bytes);
        if (ready)
        {
            files.Add(name + ".ready", Encoding.ASCII.GetBytes(OfficePlan.Hash(bytes)));
        }
    }

    private (InstallationReceipt? Last, int Count, bool Pending) Read(string? candidate = null) =>
        InstallationReceipt.ReadHistory(ChainPolicyId, files.Keys.ToHashSet(), key => files[key], candidate);

    [Fact]
    public void OnlyReviewedForwardSequenceCanAdvanceAndOldReleasesCannotReturn()
    {
        Assert.Null(Read().Last);
        Add(First);
        Add(Migrated);
        Add(Created);
        Assert.Equal((Created, 3, false), Read(CertificateId));
        Add(Updated);
        Assert.Equal((Updated, 4, false), Read());
        Assert.Throws<InvalidOperationException>(() => Read(Digest));
        Assert.Throws<InvalidOperationException>(() => Read(CertificateId));
        Add(Updated with { Release = Digest });
        Assert.Throws<InvalidOperationException>(() => Read());
    }

    [Fact]
    public void EveryTransitionIncludingInterruptionAndReconciliationIsClosedByDefault()
    {
        InstallationStep?[] prior = [null, Provision, Migrate, Director, Update, Reconcile, Verify];
        foreach (var previous in prior)
        {
            foreach (var pending in new[] { true, false })
            {
                var allowed = Enum.GetValues<InstallationStep>().Where(step => InstallationReceipt.Allows(previous, step, pending));
                InstallationStep[] expected = pending ? previous == Director ? [Reconcile] : [] : previous switch
                {
                    null => [Provision],
                    Provision => [Migrate],
                    Migrate => [Director],
                    Director or Update => [Update, Verify],
                    _ => [],
                };
                Assert.Equal(expected, allowed);
            }
        }
    }

    [Theory]
    [InlineData("wrong-id")]
    [InlineData("new-plan")]
    [InlineData("wrong-release")]
    [InlineData("wrong-schema")]
    [InlineData("gap")]
    [InlineData("bad-proof")]
    [InlineData("lost-proof")]
    [InlineData("extra")]
    [InlineData("replayed")]
    [InlineData("skipped")]
    public void NeverFallBackToOlderReceipt(string fault)
    {
        Add(First);
        if (fault != "skipped")
        {
            Add(Migrated);
        }

        Add(fault switch
        {
            "wrong-id" => Created with { Installation = Id.Replace('a', 'b') },
            "new-plan" => Created with { PlanHash = Digest },
            "wrong-release" => Created with { Release = CertificateId },
            "wrong-schema" => Created with { Migration = "one" },
            "replayed" => Migrated,
            _ => Created,
        });
        switch (fault)
        {
            case "gap": files.Remove("000001.json"); break;
            case "bad-proof": files["000003.json.ready"] = [0]; break;
            case "lost-proof": files.Remove("000002.json.ready"); break;
            case "extra": files["other"] = [0]; break;
        }

        Assert.Throws<InvalidOperationException>(() => Read());
    }

    [Fact]
    public void OnlyAffirmativeFreshProofAllowsLocalSetupAndLostResponseNeverReopensIt()
    {
        const InstallationPrerequisites verified = InstallationPrerequisites.VerifiedThroughSchema;
        Add(First);
        Assert.False(OfficeInitialization.EligibleForLocalSetup(verified,
            First.Classify(AccessInitialization.RowAbsent, 0, 0, false)));
        Add(Migrated);
        var empty = Read().Last!.Classify(AccessInitialization.RowAbsent, 0, 0, false);
        Assert.True(OfficeInitialization.EligibleForLocalSetup(verified, empty));
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(verified, empty));
        Assert.False(OfficeInitialization.EligibleForLocalSetup(InstallationPrerequisites.PairingFailed, empty));
        Assert.False(OfficeInitialization.EligibleForLocalSetup(verified, empty with { UserCount = 1 }));
        Add(Created, ready: false);
        var (last, _, pending) = Read();
        Assert.True(pending);
        var uncertain = last!.Classify(AccessInitialization.Initialized, 1, 1, pending);
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(verified, uncertain));
        Assert.False(OfficeInitialization.EligibleForLocalSetup(verified, last.Classify(AccessInitialization.RowAbsent, 0, 0, pending)));
        var committed = last.Classify(AccessInitialization.Initialized, 1, 1, false);
        Assert.True(OfficeInitialization.SatisfiesServicePrerequisite(verified, committed));
        Assert.False(OfficeInitialization.SatisfiesServicePrerequisite(verified, committed with { ActiveProtectedDirectorCount = 0 }));
        Assert.False(OfficeInitialization.EligibleForLocalSetup(verified, last.Classify(AccessInitialization.RowAbsent, 0, 0, false)));
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("one", true, false)]
    [InlineData("two", true, false)]
    [InlineData("two,one", true, false)]
    [InlineData("one,one,two", true, false)]
    [InlineData("one,two", true, true)]
    [InlineData("one,two", false, false)]
    [InlineData("one,two,three", true, false)]
    [InlineData("one,two,new", false, false)]
    public void OnlyExplicitUpdateMayExtendExactlyReceiptedPrefix(string history, bool update, bool accepted) =>
        Assert.Equal(accepted, Created.MatchesHistory(["one", "two", "three"], history.Split(','), update));

    [Fact]
    public void StrictPlanAndConnectionsNeverTakeAnAmbientTargetOrExposeInputs()
    {
        var text = JsonSerializer.Serialize(Plan, OfficePlan.Json);
        var parsed = JsonSerializer.Deserialize<OfficePlan>(text, OfficePlan.Json)!;
        parsed.Validate(Root);
        foreach (var extra in new[] { "\"Root\":\"other\",", "\"Password\":\"ignored\",", "\"Activate\":true," })
        {
            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<OfficePlan>(text.Insert(1, extra), OfficePlan.Json));
        }

        Assert.DoesNotContain(Sentinel, parsed.ToString());
        Assert.DoesNotContain(Id, First.ToString());
        var runtime = new NpgsqlConnectionStringBuilder(parsed.Connection(Sentinel));
        Assert.Equal("127.0.0.1", runtime.Host);
        Assert.Equal(DatabaseOptionsValidator.OfficeDatabase, runtime.Database);
        Assert.Equal(DatabaseOptionsValidator.OfficeLogin, runtime.Username);
        Assert.Equal(SslMode.VerifyFull, runtime.SslMode);
        Assert.False(runtime.Pooling);
        Assert.Equal("ScramSHA256", runtime.RequireAuth);
        Assert.Throws<InvalidOperationException>(() => parsed.Connection(Sentinel, create: true));
        var admin = new NpgsqlConnectionStringBuilder(parsed.Connection(Sentinel, owner: true, create: true));
        Assert.Equal("postgres", admin.Database);
        Assert.NotEqual(runtime.Username, admin.Username);
        Assert.True(DatabaseOptionsValidator.UsesOfficeIdentity(admin));
        Assert.NotEmpty(DatabaseOptionsValidator.GetFailures("Production", admin.ConnectionString));
    }

    [Fact]
    public void BackupAndExclusionsMustAvoidEveryInstallationTree()
    {
        Assert.Throws<InvalidOperationException>(() => (Plan with { Backup = Root }).Validate(Root));
        Assert.Throws<InvalidOperationException>(() => (Plan with { Exclusions = [Root] }).Validate(Root));
        foreach (var location in new[] { Plan.Control, Plan.Releases, Plan.Artwork, Plan.Release(Digest) })
        {
            foreach (var conflict in new[] { location, location.ToLowerInvariant() + "/nested/" })
            {
                Assert.Throws<InvalidOperationException>(() => (Plan with { Backup = conflict }).Validate(Root));
                Assert.Throws<InvalidOperationException>(() => (Plan with { Exclusions = [@"F:\Safe", conflict] }).Validate(Root));
            }
        }

        (Plan with { Backup = Plan.Control + "-copies", Exclusions = [Plan.Releases + "-archive"] }).Validate(Root);
    }

    [Fact]
    public void LocalApprovalIsIndependentAndBoundToInstallationPlanAndRelease()
    {
        var approval = Encoding.ASCII.GetBytes($"LocalOperation {Id} {ChainPolicyId} {Digest}");
        Assert.True(Created.ApprovesLocal(approval));
        Assert.False(Migrated.ApprovesLocal(approval));
        Assert.False(Updated.ApprovesLocal(approval));
        Assert.False((Created with { PlanHash = Digest }).ApprovesLocal(approval));
        Assert.False((Created with { Installation = Id.Replace('a', 'b') }).ApprovesLocal(approval));
        Assert.False(Created.ApprovesLocal([.. approval, 0]));
        Assert.False(Created.ApprovesLocal([]));
    }

    [Fact]
    public void LocalProfileIsReceiptedAndCannotReuseANetworkPlanOrBinding()
    {
        var local = Plan with
        {
            Profile = OfficeEnvironment.Local,
            Endpoint = Endpoint with { Address = "127.0.0.1", Origin = OfficeEnvironment.LocalOrigin },
            Binding = Binding with { Address = "127.0.0.1" },
            InterfaceId = Guid.Empty,
        };
        local.Validate(Root);
        OfficePlan[] invalid =
        [
            Plan with { Profile = OfficeEnvironment.Local }, local with { Profile = "Office" },
            local with { Profile = "localoperation" }, local with { InterfaceId = Plan.InterfaceId },
            local with { Binding = Binding }, local with { Binding = local.Binding with { Authorized = false } },
            local with { DatabasePort = 443 }, local with { Endpoint = local.Endpoint with { Origin = "https://localhost" } },
            local with { Endpoint = local.Endpoint with { Origin = "http://lithograph.localhost" } },
            local with { Endpoint = local.Endpoint with { Address = "0.0.0.0" }, Binding = new("0.0.0.0", 443, true) },
        ];
        foreach (var bad in invalid)
        {
            Assert.Throws<InvalidOperationException>(() => bad.Validate(Root));
        }
        static string Hash(OfficePlan plan) => OfficePlan.Hash(JsonSerializer.SerializeToUtf8Bytes(plan, OfficePlan.Json));
        Add(First with { PlanHash = Hash(Plan) });
        Assert.Throws<InvalidOperationException>(() => InstallationReceipt.ReadHistory(
            Hash(local), files.Keys.ToHashSet(), key => files[key], null));
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.RequireNonOperational(OfficeEnvironment.Local));
        Assert.Throws<InvalidOperationException>(() => OfficeEnvironment.CheckArguments(["--environment=LocalOperation"]));
    }

    [Theory]
    [InlineData("office")]
    [InlineData("mixed")]
    [InlineData("missing")]
    [InlineData("network")]
    [InlineData("certificate")]
    [InlineData("incomplete")]
    public async Task LocalChecksNeverAdmitWithConflictingEvidence(string problem)
    {
        var scenario = SinglePc();
        switch (problem)
        {
            case "office": scenario.Target = scenario.Target with { Local = false }; break;
            case "mixed": scenario.Selections = ["Office", "LocalOperation"]; break;
            case "missing": scenario.Selections = ["LocalOperation"]; break;
            case "network": scenario.Https = _ => new(ValidHttps); break;
            case "certificate": scenario.ActiveCertificate = Certificate; break;
            case "incomplete": scenario.Initialization = _ => new((OfficeInitializationFacts?)null); break;
        }
        var lifecycle = scenario.Lifecycle;
        Assert.NotEqual(LifecycleState.PrerequisitesSatisfied, (await lifecycle.StartAsync(TestContext.Current.CancellationToken)).State);
        Assert.False(lifecycle.AuthorizeOrdinaryWork());
        await lifecycle.StopAsync();
    }

    [Fact]
    public async Task ChangingToNetworkEvidenceDuringLocalServiceBlocksWork()
    {
        var scenario = SinglePc();
        var lifecycle = scenario.Lifecycle;
        await lifecycle.StartAsync(TestContext.Current.CancellationToken);
        Assert.False(lifecycle.AuthorizeOrdinaryWork());
        await lifecycle.PollAsync();
        Assert.True(lifecycle.AuthorizeOrdinaryWork());
        scenario.Https = _ => new(ValidHttps);
        for (var i = 0; i < 10; i++)
        {
            scenario.Clock.Advance(30);
            await lifecycle.PollAsync();
        }
        Assert.False(lifecycle.Readiness.Ready);
        Assert.Null(lifecycle.TryAdmit());
        await lifecycle.StopAsync();
    }

    [Fact]
    public void InvalidInventoryCannotAuthorizeModification()
    {
        OfficePlan[] bad =
        [
            Plan with { Root = @"D:\Lithograph ERP" }, Plan with { Root = @"\\remote\share" },
            Plan with { DatabasePort = 0 }, Plan with { ClusterId = "0" }, Plan with { DirectorSid = "" },
            Plan with { Capacity = new(1, 1) }, Plan with { Binding = Binding with { Authorized = false } },
            Plan with { TrustAnchorSha256 = Sentinel }, Plan with { Endpoint = Endpoint with { Address = "127.0.0.1" } },
        ];
        foreach (var plan in bad)
        {
            var e = Assert.Throws<InvalidOperationException>(() => plan.Validate(Root));
            Assert.DoesNotContain(Sentinel, e.Message);
        }

        var temp = Root + @"\Artwork";
        Assert.True(StoragePathGuard.ReservedForOffice(temp.ToLowerInvariant()));
        Assert.False(FileStorageRules.CanErase(temp + @"\lithograph-beta-files\" + Guid.NewGuid().ToString("N"), temp,
            path => new DirectoryFacts.Existing(path, true, false, false)));
    }
}
