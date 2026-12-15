using System.Net;
using Lithograph.Infrastructure;
using static Lithograph.UnitTests.OfficeLifecycleScenario;

namespace Lithograph.UnitTests;

public sealed class OfficeHttpsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static OfficeHttpsFacts WithCertificate(OfficeCertificate certificate) => ValidHttps with { Matches = [certificate] };
    private static OfficeHttpsFacts WithEndpoint(OfficeEndpoint endpoint) => ValidHttps with { Endpoints = [endpoint] };

    private static void Reject(OfficeHttpsFacts? facts, LifecycleIssue expected)
    {
        Assert.Equal(expected, OfficeHttps.Evaluate(facts, Epoch, out var selection));
        Assert.Null(selection);
    }

    [Theory]
    [InlineData("https://synthetic.invalid", "SYNTHETIC.invalid:443", "10.3.2.9", 443)]
    [InlineData("HTTPS://SYNTHETIC.invalid:443", "synthetic.invalid", "172.16.1.2", 443)]
    [InlineData("https://synthetic.invalid:8443", "synthetic.invalid:8443", Address, 8443)]
    [InlineData("https://synthetic.invalid:65535", "synthetic.invalid:65535", "172.31.1.2", 65535)]
    public void OneCanonicalOriginAndExplicitAuthorizedBinding(string origin, string authority, string address, int port)
    {
        var facts = ValidHttps with
        {
            Endpoints = [new(origin, address, port, CertificateId)],
            Binding = new(address, port, true),
            Matches = [Certificate with { DnsSan = "Synthetic.INVALID" }],
        };
        Assert.Equal(LifecycleIssue.None, OfficeHttps.Evaluate(facts, Epoch, out var selected));
        Assert.NotNull(selected);
        Assert.Equal("synthetic.invalid", selected.Host);
        Assert.True(selected.Matches(authority, origin, IPAddress.Parse(address), port));
        Assert.False(selected.Matches(authority, origin, null, port));
        Assert.False(selected.Matches(authority, origin, IPAddress.Loopback, port));
        Assert.False(selected.Matches(authority, origin, IPAddress.Parse(address), 0));
        Assert.False(selected.Matches(authority, "https://other.invalid", IPAddress.Parse(address), port));
        Assert.DoesNotContain(CertificateId, selected.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SelectionMustBeUniqueConsistentAndIndependentlyAuthorized()
    {
        OfficeHttpsFacts?[] invalid =
        [
            null, ValidHttps with { Endpoints = null }, ValidHttps with { Endpoints = [] },
            ValidHttps with { Endpoints = [Endpoint, Endpoint] },
            ValidHttps with { Endpoints = [Endpoint, Endpoint with { Port = 8443 }] },
            ValidHttps with { Binding = null }, ValidHttps with { Binding = Binding with { Authorized = null } },
            ValidHttps with { Binding = Binding with { Authorized = false } },
            ValidHttps with { Binding = Binding with { Address = "192.168.20.13" } },
            ValidHttps with { Binding = Binding with { Port = 8443 } },
            WithEndpoint(Endpoint with { Port = 0 }), WithEndpoint(Endpoint with { Port = 65536 }),
            WithEndpoint(Endpoint with { Port = 8443 }), WithEndpoint(Endpoint with { Origin = "https://synthetic.invalid:8443" }),
        ];
        foreach (var facts in invalid)
        {
            Reject(facts, LifecycleIssue.HttpsEndpoint);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("http://synthetic.invalid")]
    [InlineData("https://")]
    [InlineData(" https://synthetic.invalid")]
    [InlineData("https://synthetic.invalid ")]
    [InlineData("https://synthetic.invalid.")]
    [InlineData("https://synthetic.invalid/")]
    [InlineData("https://synthetic.invalid?x")]
    [InlineData("https://synthetic.invalid#x")]
    [InlineData("https://synthetic.invalid\\path")]
    [InlineData("https://user@synthetic.invalid")]
    [InlineData("https://synthetic.invalid:")]
    [InlineData("https://synthetic.invalid:443:443")]
    [InlineData("https://synthetic.invalid:0443")]
    [InlineData("https://synthetic.invalid:+443")]
    [InlineData("https://synthetic.invalid:443\u0000")]
    [InlineData("https://synthetic.invalid:0")]
    [InlineData("https://synthetic.invalid:65536")]
    [InlineData("https://synthetic.invalid,other.invalid")]
    [InlineData("https://*.invalid")]
    [InlineData("https://localhost")]
    [InlineData("https://erp.localhost")]
    [InlineData("https://192.168.20.12")]
    [InlineData("https://[::1]")]
    [InlineData("https://-erp.invalid")]
    [InlineData("https://erp-.invalid")]
    [InlineData("https://erp..invalid")]
    [InlineData("https://a_b.invalid")]
    [InlineData("https://xn--example.invalid")]
    [InlineData("https://é.invalid")]
    [InlineData("https://erp。invalid")]
    [InlineData("https://erp%2einvalid")]
    public void OriginHasNoNormalizationOrAuthorityFallback(string? origin) =>
        Reject(WithEndpoint(Endpoint with { Origin = origin }), LifecycleIssue.HttpsEndpoint);

    [Fact]
    public void DnsLengthLimitsApplyToEachLabelAndToTheWholeName()
    {
        var label = new string('a', 63);
        var maximum = $"{label}.{label}.{label}.{new string('b', 53)}.invalid";
        Assert.Equal(253, maximum.Length);
        var facts = WithEndpoint(Endpoint with { Origin = "https://" + maximum }) with
        {
            Matches = [Certificate with { DnsSan = maximum }],
        };
        Assert.Equal(LifecycleIssue.None, OfficeHttps.Evaluate(facts, Epoch, out _));
        Reject(WithEndpoint(Endpoint with { Origin = "https://z." + maximum }), LifecycleIssue.HttpsEndpoint);
        Reject(WithEndpoint(Endpoint with { Origin = $"https://{label}b.invalid" }), LifecycleIssue.HttpsEndpoint);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*")]
    [InlineData("+")]
    [InlineData("synthetic.invalid")]
    [InlineData("0.0.0.0")]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.1.1")]
    [InlineData("172.15.255.254")]
    [InlineData("172.32.0.1")]
    [InlineData("203.0.113.2")]
    [InlineData("100.64.0.1")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("10.1")]
    [InlineData("10.0.0.012")]
    [InlineData("10.0.0.256")]
    [InlineData("10.0.0.1 ")]
    [InlineData("10.0.0.1;10.0.0.2")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fd00::1")]
    [InlineData("::ffff:192.168.20.12")]
    public void EvenMatchingApprovalCannotOverrideUnsafeAddressClassification(string? address) =>
        Reject(WithEndpoint(Endpoint with { Address = address }) with { Binding = Binding with { Address = address } },
            LifecycleIssue.HttpsEndpoint);

    [Fact]
    public void NoImplicitCertificateSelectionOrAlternateName()
    {
        foreach (var invalid in new[]
        {
            ValidHttps with { Matches = null }, ValidHttps with { Matches = [] },
            ValidHttps with { Matches = [Certificate, Certificate with { NotAfter = Epoch.AddYears(1) }] },
            WithEndpoint(Endpoint with { CertificateSha256 = null }),
            WithEndpoint(Endpoint with { CertificateSha256 = Digest }),
            WithEndpoint(Endpoint with { CertificateSha256 = Sentinel }) with { Matches = [Certificate with { Sha256 = Sentinel }] },
        })
        {
            Reject(invalid, LifecycleIssue.HttpsCertificate);
        }

        foreach (var name in new[] { null, "", "synthetic.invalid.", "alias.invalid", "*.invalid", "synthetic.invalid.other.invalid",
                     "https://synthetic.invalid", "SYNTHETIC.invalid:443", "synthetic.invalid ", Address })
        {
            Reject(WithCertificate(Certificate with { DnsSan = name }), LifecycleIssue.HttpsCertificate);
        }
    }

    [Fact]
    public void UnknownOrInappropriateEvidenceFailsIndependently()
    {
        OfficeCertificate[] invalid =
        [
            Certificate with { Sha256 = null }, Certificate with { Source = CertificateSource.Development },
            Certificate with { Source = CertificateSource.Rehearsal }, Certificate with { Source = CertificateSource.Unknown },
            Certificate with { IsCa = null }, Certificate with { IsCa = true },
            Certificate with { AlternativeNameCount = null }, Certificate with { AlternativeNameCount = 0 },
            Certificate with { AlternativeNameCount = 2 }, Certificate with { Usage = ServerUsage.Unknown },
            Certificate with { Usage = ServerUsage.Missing }, Certificate with { Usage = ServerUsage.Invalid },
            Certificate with { ChainPolicySha256 = null }, Certificate with { ChainPolicySha256 = Sentinel },
            Certificate with { ChainValid = null }, Certificate with { ChainValid = false },
            Certificate with { TrustPolicySatisfied = null }, Certificate with { TrustPolicySatisfied = false },
            Certificate with { RevocationPolicySatisfied = null }, Certificate with { RevocationPolicySatisfied = false },
            Certificate with { MatchingPrivateKey = null }, Certificate with { MatchingPrivateKey = false },
            Certificate with { RuntimeCanUseKey = null }, Certificate with { RuntimeCanUseKey = false },
            Certificate with { KeyProtected = null }, Certificate with { KeyProtected = false },
            Certificate with { NotBefore = null }, Certificate with { NotAfter = null },
            Certificate with { NotBefore = Epoch, NotAfter = Epoch },
        ];
        foreach (var certificate in invalid)
        {
            Reject(WithCertificate(certificate), LifecycleIssue.HttpsCertificate);
        }
    }

    [Fact]
    public void UtcValidityIsInclusiveAtStartAndExclusiveAtExpiry()
    {
        var from = Epoch.ToOffset(TimeSpan.FromHours(4));
        var facts = WithCertificate(Certificate with { NotBefore = from, NotAfter = from.AddSeconds(1) });
        Assert.Equal(LifecycleIssue.HttpsCertificate, OfficeHttps.Evaluate(facts, Epoch.AddTicks(-1), out _));
        Assert.Equal(LifecycleIssue.None, OfficeHttps.Evaluate(facts, Epoch, out _));
        Assert.Equal(LifecycleIssue.None, OfficeHttps.Evaluate(facts, Epoch.AddSeconds(1).AddTicks(-1), out _));
        Assert.Equal(LifecycleIssue.HttpsCertificate, OfficeHttps.Evaluate(facts, Epoch.AddSeconds(1), out _));
    }

    [Fact]
    public async Task RejectedOrUnreadableHttpsStopsBeforeStorageAndDatabaseWithoutDisclosure()
    {
        await Check(_ => default, LifecycleIssue.HttpsEndpoint);
        await Check(_ => new(WithCertificate(Certificate with { DnsSan = Sentinel })), LifecycleIssue.HttpsCertificate);
        await Check(_ => throw new IOException(Sentinel), LifecycleIssue.Unclassified);

        static async Task Check(Func<CancellationToken, ValueTask<OfficeHttpsFacts?>> read, LifecycleIssue issue)
        {
            var s = new OfficeLifecycleScenario { Https = read };
            var outcome = await s.Lifecycle.StartAsync(Token);
            Assert.Equal(issue, outcome.Issue);
            Assert.Equal(["environment", "configuration", "https"], s.Trace);
            Assert.Empty(s.Clock.Delays);
            Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
            Assert.Null(s.Lifecycle.TryAdmit());
            foreach (var value in new object[] { outcome, ValidHttps, Certificate with { DnsSan = Sentinel }, Endpoint, Binding })
            {
                foreach (var detail in new[] { Sentinel, Address, CertificateId, ChainPolicyId, "synthetic.invalid" })
                {
                    Assert.DoesNotContain(detail, value.ToString()!, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public async Task CanonicallyEquivalentRetrySucceedsOnlyAfterFreshEvidenceAndSeparateAuthorization()
    {
        var s = new OfficeLifecycleScenario { Availability = _ => new(DependencyAvailability.DatabaseStarting) };
        var run = s.Lifecycle.StartAsync(Token);
        var delay = await s.Clock.NextAsync();
        s.Https = _ => new(WithEndpoint(Endpoint with { Origin = "HTTPS://Synthetic.Invalid:443" }) with
        {
            Matches = [Certificate with { DnsSan = "SYNTHETIC.INVALID" }],
        });
        s.Availability = _ => new(DependencyAvailability.Available);
        delay.Fire();
        Assert.Equal(new LifecycleOutcome(LifecycleState.PrerequisitesSatisfied, LifecycleIssue.None, 2),
            await run.WaitAsync(TimeSpan.FromSeconds(5), Token));
        Assert.Equal(["https", "https", "https-final"], s.Trace.Where(item => item.StartsWith("https", StringComparison.Ordinal)));
        Assert.Null(s.Lifecycle.TryAdmit());
        await s.Lifecycle.PollAsync();
        Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
        using (var lease = s.Lifecycle.TryAdmit())
        {
            Assert.NotNull(lease);
            Assert.Equal("synthetic.invalid", lease.Endpoint.Host);
        }

        await s.Lifecycle.StopAsync();
    }

    [Fact]
    public async Task CancellationDuringFinalRecheckCannotPublishSuccess()
    {
        using var control = new CancellationTokenSource();
        var pending = new TaskCompletionSource<OfficeHttpsFacts?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        var s = new OfficeLifecycleScenario { Https = _ => ++reads == 1 ? new(ValidHttps) : new(pending.Task) };
        var run = s.Lifecycle.StartAsync(control.Token);
        try
        {
            await s.PendingAsync();
            Assert.Equal("https-final", s.Trace[^1]);
            await control.CancelAsync();
            Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        }
        finally
        {
            pending.TrySetResult(ValidHttps);
        }

        Assert.Equal(new LifecycleOutcome(LifecycleState.Stopped, LifecycleIssue.Cancelled, 1),
            await run.WaitAsync(TimeSpan.FromSeconds(5), Token));
        Assert.Null(s.Lifecycle.TryAdmit());
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
    }

    [Fact]
    public async Task RechecksPinnedValuesBeforeRetryAndBeforeFinalSuccess()
    {
        var changed = new[]
        {
            WithEndpoint(Endpoint with { Origin = "https://other.invalid" }) with { Matches = [Certificate with { DnsSan = "other.invalid" }] },
            WithEndpoint(Endpoint with { Origin = "https://synthetic.invalid:8443", Port = 8443 }) with { Binding = Binding with { Port = 8443 } },
            WithEndpoint(Endpoint with { Address = "10.3.1.4" }) with { Binding = Binding with { Address = "10.3.1.4" } },
            WithEndpoint(Endpoint with { CertificateSha256 = Digest }) with { Matches = [Certificate with { Sha256 = Digest }] },
            WithCertificate(Certificate with { NotAfter = Epoch.AddDays(2) }),
            WithCertificate(Certificate with { ChainPolicySha256 = Digest }),
            WithCertificate(Certificate with { RuntimeCanUseKey = false }),
            WithCertificate(Certificate with { ChainValid = false }),
            WithCertificate(Certificate with { TrustPolicySatisfied = null }),
            ValidHttps with { Binding = Binding with { Authorized = false } },
            ValidHttps with { Matches = [Certificate, Certificate] },
        };
        foreach (var replacement in changed)
        {
            foreach (var retry in new[] { true, false })
            {
                var reads = 0;
                var s = new OfficeLifecycleScenario { Https = _ => new(++reads == 1 ? ValidHttps : replacement) };
                if (retry)
                {
                    s.Availability = _ => new(DependencyAvailability.TemporaryConnectivityLoss);
                }

                var run = s.Lifecycle.StartAsync(Token);
                if (retry)
                {
                    (await s.Clock.NextAsync()).Fire();
                }

                var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5), Token);
                var reason = OfficeHttps.Evaluate(replacement, Epoch, out _);
                Assert.Equal(reason == LifecycleIssue.None ? LifecycleIssue.SelectionChanged : reason, outcome.Issue);
                Assert.Equal(LifecycleState.Blocked, outcome.State);
                Assert.Equal(retry ? 2 : 1, outcome.Attempts);
                Assert.Equal(retry ? 1 : 0, s.Clock.Delays.Count);
                Assert.Equal(2, reads);
                Assert.Single(s.Trace, stage => stage == "availability");
                Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
            }
        }
    }

    [Theory]
    [InlineData("availability")]
    [InlineData("retry")]
    [InlineData("gates")]
    [InlineData("admission")]
    public async Task ExpirationDoesNotAllowAStaleDecisionOrNewRetry(string stage)
    {
        var facts = WithCertificate(Certificate with { NotAfter = Epoch.AddSeconds(5) });
        var s = new OfficeLifecycleScenario { Https = _ => new(facts) };
        if (stage is "availability" or "retry")
        {
            s.Availability = _ => new(DependencyAvailability.DatabaseStarting);
        }

        s.OnRead = name => { if (stage == name) s.Clock.Advance(5); };
        var run = s.Lifecycle.StartAsync(Token);
        if (stage == "retry")
        {
            (await s.Clock.NextAsync()).Fire();
        }

        var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5), Token);
        if (stage == "admission")
        {
            Assert.Equal(LifecycleState.PrerequisitesSatisfied, outcome.State);
            Assert.Null(s.Lifecycle.TryAdmit());
            await s.Lifecycle.PollAsync();
            Assert.True(s.Lifecycle.AuthorizeOrdinaryWork());
            s.Clock.Advance(5);
        }
        else
        {
            Assert.Equal(LifecycleIssue.HttpsCertificate, outcome.Issue);
        }

        Assert.Equal(stage == "retry" ? 1 : 0, s.Clock.Delays.Count);
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
        Assert.Null(s.Lifecycle.TryAdmit());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NonCooperativeEvidenceCannotDefeatTimeoutOrStop(bool stop)
    {
        var pending = new TaskCompletionSource<OfficeHttpsFacts?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new OfficeLifecycleScenario { Https = _ => new(pending.Task) };
        var run = s.Lifecycle.StartAsync(Token);
        try
        {
            await s.PendingAsync();
            var joined = s.Lifecycle.StartAsync(Token);
            if (stop)
            {
                _ = s.Lifecycle.StopAsync();
            }

            s.Clock.Advance(stop ? 30 : 10);
            s.Clock.Watchdog.Tick();
            var outcome = await run.WaitAsync(TimeSpan.FromSeconds(5), Token);
            Assert.Equal(stop ? LifecycleIssue.ShutdownIncomplete : LifecycleIssue.CheckTimeout, outcome.Issue);
            Assert.Equal(outcome, await joined);
            Assert.False(s.Lifecycle.Drained.IsCompleted);
        }
        finally
        {
            pending.TrySetResult(ValidHttps);
            await s.Lifecycle.Drained.WaitAsync(TimeSpan.FromSeconds(5), Token);
        }

        Assert.Equal(await run, s.Lifecycle.Current);
        Assert.Equal(["environment", "configuration", "https"], s.Trace);
        Assert.Empty(s.Clock.Delays);
        Assert.False(s.Lifecycle.AuthorizeOrdinaryWork());
    }
}
