using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.IntegrationTests;

public sealed partial class SalaryPeriodTests
{
    private const string Advances = "/api/finance/salary-advances";
    private static readonly string[] IssueGrants = [SalaryAccess.View, SalaryAccess.RecordAdvance, PermissionCatalog.ViewAccountsCode];
    private static readonly string[] ApplyGrants = [SalaryAccess.View, SalaryAccess.ApplyAdvance];
    private static Task<HttpResponseMessage> Issue(HttpClient client, RecordSalaryAdvance input) => AuthClient.PostAsync(client, Advances, input);
    private static string Applications(Guid id) => $"{Advances}/{id}/applications";
    private static Task<HttpResponseMessage> Apply(HttpClient client, Guid id, ApplySalaryAdvance input) =>
        AuthClient.PostAsync(client, Applications(id), input);
    private static async Task<T> Success<T>(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string> AccountBalance(Scenario s, Guid account) =>
        (await s.Director.GetFromJsonAsync<JsonElement>($"/api/finance/accounts/{account}", Ct)).GetProperty("balance").GetString()!;

    [Fact]
    public async Task SalaryAdvance_RecordingBeforeApproval_ExplicitApplication_RecoveryAndRawProjection()
    {
        using var s = await Setup();
        var cash = await Account(s, "Private funding", "200000");
        await s.Grants(IssueGrants);
        var recipients = await s.Actor.GetFromJsonAsync<SalaryLookupPage<SalaryEmployeeOption>>($"{Advances}/recipients?search=Nareh", Ct);
        Assert.Equal(s.Subject, Assert.Single(recipients!.Items).EmployeeId);
        var input = new RecordSalaryAdvance(s.Subject, cash, "100000", "2026-11-28", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await Issue(s.Director, input)).StatusCode);
        var recover = $"{Advances}/recoveries/{input.IdempotencyKey}";
        (await Issue(s.Actor, input)).EnsureSuccessStatusCode(); // no receipt retained
        var receipt = (await s.Actor.GetFromJsonAsync<AdvanceReceipt>(recover, Ct))!;
        Assert.Equal(receipt, await Success<AdvanceReceipt>(Issue(s.Actor, input)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Issue(s.Actor, input with { Amount = "1" })).StatusCode);
        Assert.False(await s.Db.SalaryObligations.AnyAsync(Ct));
        Assert.Equal("100000", await AccountBalance(s, cash));
        Assert.Equal("100000", receipt.Advance.Unapplied);
        var id = receipt.Advance.AdvanceId;
        Assert.Equal(HttpStatusCode.NotFound, (await s.Peer.GetAsync(recover, Ct)).StatusCode);

        await s.Grants(PeriodGrants);
        var period = await ApproveAmount(s, "2026-11", "300000");
        var periods = $"{Advances}/employees/{s.Subject}/eligible-periods";
        await s.Grants(ApplyGrants); // same actor, independently authorized; no account grant
        var before = await s.Actor.GetFromJsonAsync<SalaryLookupPage<EligibleSalaryPeriod>>(periods, Ct);
        Assert.Equal((period, "300000"), (Assert.Single(before!.Items).PeriodId, before.Items[0].Remaining));
        var available = await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceBalance>>(Advances, Ct);
        Assert.Equal(receipt.Advance, Assert.Single(available!.Items));
        var apply = new ApplySalaryAdvance(period, "100000", Guid.NewGuid(), "100000", "300000");
        var recovery = $"{Advances}/application-recoveries/{apply.IdempotencyKey}";
        (await Apply(s.Actor, id, apply)).EnsureSuccessStatusCode(); // lost response
        var recovered = await s.Actor.GetStringAsync(recovery, Ct);
        Assert.Equal(recovered, await Body(Apply(s.Actor, id, apply)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Apply(s.Actor, id, apply with { Amount = "1" })).StatusCode);
        var application = JsonSerializer.Deserialize<ApplicationReceipt>(recovered, JsonSerializerOptions.Web)!;
        Assert.Equal(("0", "200000"), (application.Unapplied, application.RemainingDue));
        var fundingSecrets = new[] { "account", "Private funding", cash.ToString(), "movement", receipt.MovementId.ToString() };
        void NoFunding(string raw)
        {
            foreach (var secret in fundingSecrets) Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
        }
        NoFunding(recovered);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Peer.GetAsync(recovery, Ct)).StatusCode);
        await s.Grants([SalaryAccess.View]);
        foreach (var path in new[] { Advances, periods, Applications(id), Settlement(s.Subject) })
            NoFunding(await s.Actor.GetStringAsync(path, Ct));
        var after = await s.Actor.GetFromJsonAsync<SalarySettlement>(Settlement(s.Subject), Ct);
        var line = Assert.Single(after!.Periods);
        Assert.Equal(("300000", "200000"), (line.Approved, line.Remaining));
        Assert.Empty(line.Payments);
        Assert.Equal("0", Assert.Single((await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceBalance>>(Advances, Ct))!.Items).Unapplied);
        Assert.Equal(application.Application, Assert.Single((await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceApplicationLine>>(Applications(id), Ct))!.Items));
        Assert.Empty((await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceBalance>>(Advances + "?page=2", Ct))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Actor.GetAsync(Advances + "?pageSize=1000", Ct)).StatusCode);

        await s.Grants([PermissionCatalog.ViewAccountsCode]);
        var history = await s.Actor.GetStringAsync($"/api/finance/accounts/{cash}/history", Ct);
        Assert.Contains("Outgoing payment", history, StringComparison.Ordinal);
        foreach (var secret in new[] { "salary", "advance", "employee", "period", "application", "Nareh",
            id.ToString(), period.ToString(), s.Subject.ToString(), application.Application.ApplicationId.ToString() })
            Assert.DoesNotContain(secret, history, StringComparison.OrdinalIgnoreCase);
        foreach (var path in new[] { Advances, periods, Applications(id), Advances + "/recipients", recovery, recover })
            await ForbiddenBody(s.Actor.GetAsync(path, Ct), HttpStatusCode.Forbidden, [id.ToString(), "Nareh", "100000", period.ToString()]);

        foreach (var (grants, post, lookup, key) in new (string[], Func<Guid, Task<HttpResponseMessage>>, string, Guid)[]
        {
            (IssueGrants, k => Issue(s.Actor, input with { IdempotencyKey = k }), recover, input.IdempotencyKey),
            (ApplyGrants, k => Apply(s.Actor, id, apply with { IdempotencyKey = k }), recovery, apply.IdempotencyKey),
        })
        {
            foreach (var missing in grants)
            {
                await s.Grants(grants.Except([missing]).ToArray());
                await DenyCommandAndRecovery();
            }
            await s.Grants(grants);
            await s.Link(s.Subject);
            await DenyCommandAndRecovery();
            await s.Link(null);
            await DenyCommandAndRecovery();
            await s.Link(s.Other);
            await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=false WHERE id={s.Other}", Ct);
            await DenyCommandAndRecovery();
            await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=true WHERE id={s.Other}", Ct);

            async Task DenyCommandAndRecovery()
            {
                await ForbiddenBody(post(key), HttpStatusCode.Forbidden, fundingSecrets);
                var rejected = Guid.NewGuid();
                await ForbiddenBody(post(rejected), HttpStatusCode.Forbidden, fundingSecrets);
                Assert.False(await s.Db.IdempotencyRecords.AnyAsync(k => k.IdempotencyKey == rejected, Ct));
                await ForbiddenBody(s.Actor.GetAsync(lookup, Ct), HttpStatusCode.Forbidden, fundingSecrets);
            }
        }
        Assert.Equal(1, await s.Db.SalaryAdvances.CountAsync(Ct));
        Assert.Equal(1, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        var move = await s.Db.Movements.SingleAsync(Ct);
        Assert.Equal((receipt.MovementId, "out", 100000m), (move.Id, move.Direction, move.Amount));
        Assert.Equal("100000", await AccountBalance(s, cash));
        Assert.Equal(2, await s.Db.IdempotencyRecords.CountAsync(k => k.ExpiresAt == null &&
            (k.IdempotencyKey == apply.IdempotencyKey || k.IdempotencyKey == input.IdempotencyKey), Ct));
    }

    [Fact]
    public async Task SalaryAdvance_PartialApplication_BothCaps_ForeignPeriod_HistoricalFundingAndRollback()
    {
        using var s = await Setup();
        var old = await ApproveAmount(s, "2026-10", "50000");
        var current = await ApproveAmount(s, "2026-11", "200000");
        var foreign = await ApproveAmount(s, "2026-11", "100000",
            await s.Db.Employees.Where(e => e.FullName == "Second approver").Select(e => e.Id).SingleAsync(Ct));
        var bank = await Account(s, "Funded later", "0", "bank");
        var source = await Account(s, "Source", "300000");
        (await AuthClient.PostAsync(s.Director, "/api/finance/transfers", new
        {
            sourceAccountId = source, destinationAccountId = bank, amount = "300000", businessOn = "2026-11-20",
            currency = "AMD", completionDeclared = true, idempotencyKey = Guid.NewGuid(),
        })).EnsureSuccessStatusCode();
        await s.Grants([.. IssueGrants, SalaryAccess.ApplyAdvance, SalaryAccess.RecordPayment]);
        var issue = new RecordSalaryAdvance(s.Subject, bank, "100000", "2026-11-19", Guid.NewGuid());
        var breach = await Issue(s.Actor, issue);
        Assert.Equal(HttpStatusCode.BadRequest, breach.StatusCode);
        Assert.Contains(SupplierPaymentRules.BelowZeroMessage, await breach.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.False(await s.Db.SalaryAdvances.AnyAsync(Ct));
        Assert.Equal(2, await s.Db.Movements.CountAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == issue.IdempotencyKey, Ct));
        var advance = (await Success<AdvanceReceipt>(Issue(s.Actor, issue with { BusinessOn = "2026-11-20" }))).Advance.AdvanceId;
        var apply = new ApplySalaryAdvance(old, "30000", Guid.NewGuid(), "100000", "50000");
        // Fail the epoch write inside the application trigger, after inserting the application row.
        await s.Db.Database.ExecuteSqlRawAsync("ALTER TABLE finance.salary_advance_epochs ADD CONSTRAINT synthetic_epoch_failure CHECK (epoch <> 1)", Ct);
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await Apply(s.Actor, advance, apply)).StatusCode);
        }
        finally
        {
            await s.Db.Database.ExecuteSqlRawAsync("ALTER TABLE finance.salary_advance_epochs DROP CONSTRAINT synthetic_epoch_failure", Ct);
        }
        Assert.False(await s.Db.SalaryAdvanceApplications.AnyAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == apply.IdempotencyKey, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Actor.GetAsync($"{Advances}/application-recoveries/{apply.IdempotencyKey}", Ct)).StatusCode);
        var partial = await Success<ApplicationReceipt>(Apply(s.Actor, advance, apply));
        Assert.Equal(("70000", "20000"), (partial.Unapplied, partial.RemainingDue));
        var key = Guid.NewGuid();
        foreach (var (period, amount) in new[] { (old, "20001"), (current, "70001"), (foreign, "1"), (old, "0"), (old, "1.5") })
            Assert.Equal(HttpStatusCode.BadRequest, (await Apply(s.Actor, advance,
                new(period, amount, key, "70000", period == old ? "20000" : "200000"))).StatusCode);
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == key, Ct));
        Assert.Equal(1, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        Assert.Equal(3, await s.Db.Movements.CountAsync(Ct));
        var pay = new RecordSalaryPayment(s.Subject, bank, "100000", "2026-11-28", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await Pay(s.Actor, pay with { Allocations = [new(old, "50000"), new(current, "50000")] })).StatusCode);
        var receipt = await Success<SalaryPaymentReceipt>(Pay(s.Actor, pay));
        Assert.Equal([new(old, "20000", "0"), new(current, "80000", "120000")], receipt.Allocations.ToArray());
        Assert.Equal("100000", await AccountBalance(s, bank));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SalaryAdvance_PostgresWaiters_EnforceAdvanceAndSharedPeriodLimits(bool versusPayment)
    {
        using var s = await Setup();
        var period = await ApproveAmount(s, "2026-10", "100000");
        var secondPeriod = versusPayment ? period : await ApproveAmount(s, "2026-11", "100000");
        var cash = await Account(s, "Cash", "300000");
        await s.Grants([.. IssueGrants, SalaryAccess.ApplyAdvance, SalaryAccess.RecordPayment]);
        var issue = new RecordSalaryAdvance(s.Subject, cash, "100000", "2026-11-28", Guid.NewGuid());
        var id = (await Success<AdvanceReceipt>(Issue(s.Actor, issue))).Advance.AdvanceId;
        var a = new ApplySalaryAdvance(period, "75000", Guid.NewGuid(), "100000", "100000");
        var b = new ApplySalaryAdvance(secondPeriod, "75000", Guid.NewGuid(), "100000", "100000");
        var results = await Race(s, () => Apply(s.Actor, id, a), () => versusPayment
            ? Pay(s.Peer, new(s.Subject, cash, "75000", "2026-11-28", b.IdempotencyKey, [new(period, "75000")]))
            : Apply(s.Peer, id, b));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        var firstWon = results[0].IsSuccessStatusCode;
        Assert.Single(results, r => r.StatusCode == (versusPayment && firstWon ? HttpStatusCode.BadRequest : HttpStatusCode.Conflict));
        var paymentWon = versusPayment && !firstWon;
        var committedKey = firstWon ? a.IdempotencyKey : b.IdempotencyKey;
        var rejectedKey = firstWon ? b.IdempotencyKey : a.IdempotencyKey;
        Assert.True(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == committedKey, Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == rejectedKey, Ct));
        Assert.Equal(paymentWon ? 2 : 1, await s.Db.Movements.CountAsync(Ct));
        Assert.Equal(paymentWon ? 1 : 0, await s.Db.SalaryPayments.CountAsync(Ct));
        Assert.Equal(paymentWon ? 1 : 0, await s.Db.SalaryPaymentAllocations.CountAsync(Ct));
        Assert.Equal(paymentWon ? 0 : 1, await s.Db.SalaryAdvanceApplications.CountAsync(Ct));
        var balances = await s.Actor.GetFromJsonAsync<SalaryLookupPage<AdvanceBalance>>(Advances, Ct);
        Assert.Equal(paymentWon ? "100000" : "25000", Assert.Single(balances!.Items).Unapplied);
        var settlement = (await s.Actor.GetFromJsonAsync<SalarySettlement>(Settlement(s.Subject), Ct))!;
        Assert.All(settlement.Periods, p => Assert.Equal("100000", p.Approved));
        Assert.Equal(versusPayment ? ["25000"] : firstWon ? ["25000", "100000"] : ["100000", "25000"],
            settlement.Periods.Select(p => p.Remaining).ToArray());
        var cashBalance = await AccountBalance(s, cash);
        Assert.Equal(paymentWon ? "125000" : "200000", cashBalance);
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"Winner: {(paymentWon ? "payment" : "application")}; unapplied {balances.Items[0].Unapplied}; " +
            $"period dues {string.Join(", ", settlement.Periods.Select(p => p.Remaining))}; cash {cashBalance}; " +
            $"movements {await s.Db.Movements.CountAsync(Ct)}; rejected command has no claim.");
    }
}
