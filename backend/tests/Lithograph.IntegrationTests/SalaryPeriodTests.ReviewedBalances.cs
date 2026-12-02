using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class SalaryPeriodTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SalaryAdvance_ReviewedBalancesComparedAfterInterveningCommit(bool payment)
    {
        using var s = await Setup();
        var period = await ApproveAmount(s, "2026-11", "300000");
        var other = await ApproveAmount(s, "2026-10", "20000");
        var cash = await Account(s, "Synthetic funding", "300000");
        await s.Grants([.. IssueGrants, SalaryAccess.ApplyAdvance, SalaryAccess.RecordPayment]);
        var id = (await Success<AdvanceReceipt>(Issue(s.Actor, new(s.Subject, cash, "100000", "2026-11-28", Guid.NewGuid())))).Advance.AdvanceId;
        var request = new ApplySalaryAdvance(period, "60000", Guid.NewGuid(), "100000", "300000");
        // Queue both requests on the same subject lock before releasing it. Only the
        // first transaction changes a balance, and 60,000 still fits after it commits.
        var pair = await Race(s, () => payment
                ? Pay(s.Peer, new(s.Subject, cash, "10000", "2026-11-28", Guid.NewGuid(), [new(period, "10000")]))
                : Apply(s.Peer, id, new(other, "10000", Guid.NewGuid(), "100000", "20000")),
            () => Apply(s.Actor, id, request), queueFirst: true);
        pair[0].EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, pair[1].StatusCode);
        Assert.Contains("Review", await pair[1].Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(r => r.IdempotencyKey == request.IdempotencyKey, Ct));
        var recover = $"{Advances}/application-recoveries/{request.IdempotencyKey}";
        Assert.Equal(HttpStatusCode.NotFound, (await s.Actor.GetAsync(recover, Ct)).StatusCode);
        Assert.Equal(payment ? 0 : 1, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        Assert.Equal(payment ? 2 : 1, await s.Db.Movements.CountAsync(Ct));

        var advances = await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceBalance>>(Advances, Ct);
        var periods = await s.Actor.GetFromJsonAsync<SalaryLookupPage<EligibleSalaryPeriod>>($"{Advances}/employees/{s.Subject}/eligible-periods", Ct);
        var unapplied = Assert.Single(advances!.Items).Unapplied;
        var due = Assert.Single(periods!.Items, p => p.PeriodId == period).Remaining;
        Assert.Equal(payment ? ("100000", "290000") : ("90000", "300000"), (unapplied, due));
        var reviewed = request with { ExpectedUnapplied = unapplied, ExpectedRemainingDue = due };
        var posted = await Success<ApplicationReceipt>(Apply(s.Actor, id, reviewed));
        Assert.Equal(payment ? ("40000", "230000") : ("30000", "240000"), (posted.Unapplied, posted.RemainingDue));
        Assert.Equal(posted, await Success<ApplicationReceipt>(Apply(s.Actor, id, reviewed)));
        Assert.Equal(posted, await s.Actor.GetFromJsonAsync<ApplicationReceipt>(recover, Ct));
        foreach (var changed in new[] { reviewed with { ExpectedUnapplied = "0" }, reviewed with { ExpectedRemainingDue = "1" } })
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Apply(s.Actor, id, changed)).StatusCode);
        Assert.Equal(payment ? 1 : 2, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        Assert.Equal(payment ? 2 : 1, await s.Db.Movements.CountAsync(Ct));
        Assert.Equal(1, await s.Db.IdempotencyRecords.CountAsync(r => r.IdempotencyKey == request.IdempotencyKey && r.ExpiresAt == null, Ct));
    }

    [Fact]
    public async Task SalaryAdvance_LegacyReplayAndRecoveryButNoFreshUnreviewedCommand()
    {
        using var s = await Setup();
        var period = await ApproveAmount(s, "2026-11", "300000");
        var cash = await Account(s, "Synthetic funding", "200000");
        await s.Grants([.. IssueGrants, SalaryAccess.ApplyAdvance]);
        var id = (await Success<AdvanceReceipt>(Issue(s.Actor, new(s.Subject, cash, "100000", "2026-11-28", Guid.NewGuid())))).Advance.AdvanceId;
        var key = Guid.NewGuid();
        var original = new { periodId = period, amount = "60000", idempotencyKey = key };
        Task<HttpResponseMessage> LegacyPost() => AuthClient.PostAsync(s.Actor, Applications(id), original);
        Assert.Equal(HttpStatusCode.BadRequest, (await LegacyPost()).StatusCode);
        foreach (var (unapplied, due) in new (string?, string?)[] { (null, "300000"), ("100000", null), ("100000", "1.5"), ("-1", "300000") })
            Assert.Equal(HttpStatusCode.BadRequest, (await Apply(s.Actor, id, new(period, "60000", key, unapplied, due))).StatusCode);
        Assert.False(await s.Db.SalaryAdvanceApplications.AnyAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(r => r.IdempotencyKey == key, Ct));

        // Install exactly the durable state written by the old binary, using the
        // original fingerprint and the runner, without a legacy write path in the API.
        var oldHash = RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["advanceId"] = id.ToString("D"), ["periodId"] = period.ToString("D"), ["amount"] = "60000",
        });
        var applicationId = await s.Services.GetRequiredService<ICommandRunner>().RunIdempotentAsync(
            new(s.User, SalaryAccess.ApplyAdvance, key, oldHash, IdempotencyRecord.Financial), async (ctx, ct) =>
            {
                foreach (var item in new[] { s.Other, s.Subject }.Select(PeopleAdvisoryLocks.Employee).Distinct().OrderBy(l => l.Key2))
                    await ctx.AcquireAsync(item, ct);
                var application = new SalaryAdvanceApplication
                {
                    Id = Guid.NewGuid(), AdvanceId = id, PeriodId = period, Amount = 60000,
                    ActorUserId = s.User, ApplicatorEmployeeId = s.Other, AppliedAt = ctx.UtcNow,
                };
                s.Db.SalaryAdvanceApplications.Add(application);
                await ctx.FlushAsync(ModuleNames.Finance, ct);
                return new IdempotencyOutcome("salary_advance_application", application.Id);
            }, (saved, _) => Task.FromResult(saved), Ct);
        var recover = $"{Advances}/application-recoveries/{key}";
        var receipt = await Success<ApplicationReceipt>(LegacyPost());
        Assert.Equal((applicationId, "40000", "240000"), (receipt.Application.ApplicationId, receipt.Unapplied, receipt.RemainingDue));
        Assert.Equal(receipt, await s.Actor.GetFromJsonAsync<ApplicationReceipt>(recover, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Peer.GetAsync(recover, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Apply(s.Actor, id, new(period, "60000", key, "100000", "300000"))).StatusCode);
        await s.Grants([SalaryAccess.View]);
        Assert.Equal(HttpStatusCode.Forbidden, (await LegacyPost()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Actor.GetAsync(recover, Ct)).StatusCode);
        Assert.Equal(1, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        Assert.Equal(1, await s.Db.Movements.CountAsync(Ct));
    }
}
