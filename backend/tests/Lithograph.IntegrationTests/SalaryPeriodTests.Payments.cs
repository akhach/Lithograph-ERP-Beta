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
    private const string Payments = "/api/finance/salary-payments";
    private static readonly string[] PaymentGrants = [SalaryAccess.View, SalaryAccess.RecordPayment, PermissionCatalog.ViewAccountsCode];
    private static string Settlement(Guid employee) => $"{Payments}/employees/{employee}/settlement";
    private static string Recovery(Guid key) => $"{Payments}/recoveries/{key}";
    private static Task<HttpResponseMessage> Pay(HttpClient client, RecordSalaryPayment payment) =>
        AuthClient.PostAsync(client, Payments, payment);

    private static async Task<Guid> ApproveAmount(Scenario s, string month, string amount, Guid? employee = null)
    {
        var draft = await Ok(AuthClient.PostAsync(s.Actor, Route, new CreateSalary(employee ?? s.Subject, month,
            new SalaryComponents(amount, "0", "0", "0", "0", "0"), Guid.NewGuid())));
        return (await Ok(AuthClient.PostAsync(s.Actor, $"{Route}/{draft.Id}/approval", new ApproveSalary(1, Guid.NewGuid())))).Id;
    }

    private static async Task<Guid> Account(Scenario s, string name, string opening, string kind = "cash")
    {
        var response = await AuthClient.PostAsync(s.Director, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(), name, kind, currency = "AMD", openingAmount = opening, openingOn = "2026-10-01",
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<Row>(Ct))!.Id;
    }

    [Theory]
    [InlineData(false, "50000", "100000", "0", "100000")]
    [InlineData(true, "30000", "120000", "20000", "80000")]
    public async Task SalaryPayment_AllocationsRecoverOnceAndExposeOnlyAuthorizedFields(bool manual,
        string firstPaid, string secondPaid, string firstDue, string secondDue)
    {
        using var s = await Setup();
        var later = await ApproveAmount(s, "2026-11", "200000");
        var earlier = await ApproveAmount(s, "2026-10", "50000");
        var cash = await Account(s, "Private account", "300000", manual ? "bank" : "cash");
        await s.Grants(PaymentGrants);
        var input = new RecordSalaryPayment(s.Subject, cash, "150000", "2026-11-28", Guid.NewGuid(),
            manual ? [new(later, secondPaid), new(earlier, firstPaid)] : null);
        using (var posted = await Pay(s.Actor, input)) // Deliberately discard the successful body.
            posted.EnsureSuccessStatusCode();
        var raw = await s.Actor.GetStringAsync(Recovery(input.IdempotencyKey), Ct);
        Assert.Equal(raw, await Body(Pay(s.Actor, input)));
        var receipt = JsonSerializer.Deserialize<SalaryPaymentReceipt>(raw, JsonSerializerOptions.Web)!;
        Assert.Equal((cash, s.Subject, "150000"), (receipt.AccountId, receipt.EmployeeId, receipt.Amount));
        Assert.Equal([new(earlier, firstPaid, firstDue), new(later, secondPaid, secondDue)], receipt.Allocations.ToArray());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Pay(s.Actor, input with { Allocations =
            [new(earlier, "40000"), new(later, "110000")] })).StatusCode);
        var movement = await s.Db.Movements.SingleAsync(Ct);
        Assert.Equal((receipt.PaymentId, "out", 150000m), (movement.Id, movement.Direction, movement.Amount));
        Assert.Equal(2, await s.Db.SalaryPaymentAllocations.CountAsync(Ct));
        Assert.Equal(new[] { 50000m, 200000m }, await s.Db.SalaryObligations.OrderBy(o => o.Amount).Select(o => o.Amount).ToArrayAsync(Ct));
        var claim = await s.Db.IdempotencyRecords.SingleAsync(i => i.IdempotencyKey == input.IdempotencyKey, Ct);
        Assert.Equal(movement.Id, claim.ResourceId);
        Assert.Null(claim.ExpiresAt);
        await ForbiddenBody(s.Peer.GetAsync(Recovery(input.IdempotencyKey), Ct), HttpStatusCode.NotFound, rawSecrets());

        foreach (var link in new Guid?[] { s.Subject, null })
        {
            await s.Link(link);
            await ForbiddenBody(s.Actor.GetAsync(Recovery(input.IdempotencyKey), Ct), HttpStatusCode.Forbidden, rawSecrets());
            await ForbiddenBody(Pay(s.Actor, input), HttpStatusCode.Forbidden, rawSecrets());
            await ForbiddenBody(Pay(s.Actor, input with { IdempotencyKey = Guid.NewGuid() }), HttpStatusCode.Forbidden, rawSecrets());
        }
        await s.Link(s.Other);
        await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=false WHERE id={s.Other}", Ct);
        await ForbiddenBody(s.Actor.GetAsync(Recovery(input.IdempotencyKey), Ct), HttpStatusCode.Forbidden, rawSecrets());
        await ForbiddenBody(Pay(s.Actor, input), HttpStatusCode.Forbidden, rawSecrets());
        await s.Db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET is_active=true WHERE id={s.Other}", Ct);
        foreach (var missing in PaymentGrants)
        {
            await s.Grants(PaymentGrants.Except([missing]).ToArray());
            await ForbiddenBody(s.Actor.GetAsync(Recovery(input.IdempotencyKey), Ct), HttpStatusCode.Forbidden, rawSecrets());
            await ForbiddenBody(Pay(s.Actor, input), HttpStatusCode.Forbidden, rawSecrets());
            await ForbiddenBody(Pay(s.Actor, input with { Amount = "not money", IdempotencyKey = Guid.NewGuid() }),
                HttpStatusCode.Forbidden, rawSecrets());
        }

        await s.Grants([SalaryAccess.View]);
        var settlement = await s.Actor.GetStringAsync(Settlement(s.Subject), Ct);
        foreach (var secret in new[] { "account", "Private account", cash.ToString(), "balance", "movement" })
            Assert.DoesNotContain(secret, settlement, StringComparison.OrdinalIgnoreCase);
        var periods = JsonSerializer.Deserialize<SalarySettlement>(settlement, JsonSerializerOptions.Web)!.Periods;
        Assert.Equal([earlier, later], periods.Select(p => p.PeriodId).ToArray());
        Assert.Equal([firstDue, secondDue], periods.Select(p => p.Remaining).ToArray());
        Assert.Equal([firstPaid, secondPaid], periods.Select(p => Assert.Single(p.Payments).Allocated).ToArray());
        Assert.All(periods, p => Assert.Equal(("150000", new DateOnly(2026, 11, 28)), (p.Payments[0].PaymentAmount, p.Payments[0].BusinessOn)));
        await ForbiddenBody(s.Actor.GetAsync($"/api/finance/accounts/{cash}/history", Ct), HttpStatusCode.Forbidden, rawSecrets());

        await s.Grants([PermissionCatalog.ViewAccountsCode]);
        var history = await s.Actor.GetStringAsync($"/api/finance/accounts/{cash}/history", Ct);
        Assert.Contains("Outgoing payment", history, StringComparison.Ordinal);
        foreach (var secret in new[] { "salary", "employee", "allocation", "period", "Nareh", earlier.ToString(), later.ToString(), s.Subject.ToString() })
            Assert.DoesNotContain(secret, history, StringComparison.OrdinalIgnoreCase);
        foreach (var (existing, absent) in new[] { (Settlement(s.Subject), Settlement(Guid.NewGuid())),
            (Recovery(input.IdempotencyKey), Recovery(Guid.NewGuid())), (Route + "?search=Nareh", Route + "?search=absent") })
        {
            var denied = await ForbiddenBody(s.Actor.GetAsync(existing, Ct), HttpStatusCode.Forbidden, rawSecrets());
            Assert.Equal(denied, await ForbiddenBody(s.Actor.GetAsync(absent, Ct), HttpStatusCode.Forbidden, rawSecrets()));
        }
        Assert.Equal(1, await s.Db.SalaryPayments.CountAsync(Ct));

        string[] rawSecrets() => ["salary", "allocation", "accountId", cash.ToString(), "Private account", "Nareh",
            s.Subject.ToString(), earlier.ToString(), later.ToString(), "150000", receipt.PaymentId.ToString()];
    }

    private static async Task<string> ForbiddenBody(Task<HttpResponseMessage> request, HttpStatusCode expected, string[] secrets)
    {
        using var response = await request;
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(expected, response.StatusCode);
        foreach (var value in secrets) Assert.DoesNotContain(value, body, StringComparison.OrdinalIgnoreCase);
        return body;
    }

    [Fact]
    public async Task SalaryPayment_InvalidSplitsExcessAndHistoricalBreachRollBackIncludingClaim()
    {
        using var s = await Setup();
        var earlier = await ApproveAmount(s, "2026-10", "50000");
        var later = await ApproveAmount(s, "2026-11", "200000");
        var peer = await s.Db.Employees.Where(e => e.FullName == "Second approver").Select(e => e.Id).SingleAsync(Ct);
        var foreign = await ApproveAmount(s, "2026-11", "150000", peer);
        var draft = await Ok(AuthClient.PostAsync(s.Actor, Route, s.Input("2026-09")));
        var funded = await Account(s, "Funded", "550000");
        var empty = await Account(s, "Funded later", "0");
        await s.Grants(PaymentGrants);
        Task<HttpResponseMessage> Transfer(Guid source, Guid destination, string amount, string date) =>
            AuthClient.PostAsync(s.Director, "/api/finance/transfers", new
            {
                sourceAccountId = source, destinationAccountId = destination, amount, businessOn = date,
                currency = "AMD", completionDeclared = true, idempotencyKey = Guid.NewGuid(),
            });
        (await Transfer(funded, empty, "250000", "2026-11-20")).EnsureSuccessStatusCode();
        var input = new RecordSalaryPayment(s.Subject, empty, "150000", "2026-11-28", Guid.NewGuid());
        using var excess = await Pay(s.Actor, input with { Amount = "260000", AccountId = funded });
        Assert.Equal(HttpStatusCode.BadRequest, excess.StatusCode);
        Assert.Contains("exceeds unpaid approved salary", await excess.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.Equal(2, await s.Db.Movements.CountAsync(Ct));
        Assert.False(await s.Db.SalaryPaymentAllocations.AnyAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == input.IdempotencyKey, Ct));
        foreach (var invalid in new[] { input with { Amount = "0" }, input with { Amount = "1.5" }, input with { BusinessOn = "" },
            input with { BusinessOn = "2026-11-29" }, input with { BusinessOn = "2026-09-30" },
            input with { Allocations = [] }, input with { Allocations = [new(later, "120000")] },
            input with { Allocations = [new(earlier, "60000"), new(later, "90000")] },
            input with { Allocations = [new(later, "30000"), new(later, "120000")] },
            input with { Allocations = [new(foreign, "150000")] }, input with { Allocations = [new(draft.Id, "150000")] } })
            Assert.Equal(HttpStatusCode.BadRequest, (await Pay(s.Actor, invalid)).StatusCode);
        using var breach = await Pay(s.Actor, input with { BusinessOn = "2026-11-19" });
        Assert.Equal(HttpStatusCode.BadRequest, breach.StatusCode);
        Assert.Contains(SupplierPaymentRules.BelowZeroMessage, await breach.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        Assert.False(await s.Db.SalaryPaymentAllocations.AnyAsync(Ct));
        Assert.False(await s.Db.SalaryPayments.AnyAsync(Ct));
        Assert.Equal(2, await s.Db.Movements.CountAsync(Ct)); // just the funding transfer
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == input.IdempotencyKey, Ct));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Actor.GetAsync(Recovery(input.IdempotencyKey), Ct)).StatusCode);
        // A database failure on the second allocation cannot leave a partial posting.
        await s.Db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE finance.salary_payment_allocations ADD CONSTRAINT synthetic_reject CHECK (amount <> 100000) NOT VALID
            """, Ct);
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await Pay(s.Actor, input)).StatusCode);
        }
        finally
        {
            await s.Db.Database.ExecuteSqlRawAsync("ALTER TABLE finance.salary_payment_allocations DROP CONSTRAINT synthetic_reject", Ct);
        }
        Assert.Equal(2, await s.Db.Movements.CountAsync(Ct));
        Assert.False(await s.Db.SalaryPayments.AnyAsync(Ct));
        Assert.False(await s.Db.SalaryPaymentAllocations.AnyAsync(Ct));
        Assert.False(await s.Db.IdempotencyRecords.AnyAsync(i => i.IdempotencyKey == input.IdempotencyKey, Ct));
        (await Pay(s.Actor, input)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Transfer(empty, funded, "100001", "2026-11-28")).StatusCode);
        (await Transfer(empty, funded, "100000", "2026-11-28")).EnsureSuccessStatusCode();
        var balance = await s.Director.GetFromJsonAsync<JsonElement>($"/api/finance/accounts/{empty}", Ct);
        Assert.Equal("0", balance.GetProperty("balance").GetString());
    }

    [Fact]
    public async Task SalaryPayment_PostgresWaitersCompeteAcrossTwoFundedAccounts()
    {
        using var s = await Setup();
        var period = await ApproveAmount(s, "2026-11", "200000");
        var a = await Account(s, "Cash A", "200000");
        var b = await Account(s, "Bank B", "200000", "bank");
        await s.Grants(PaymentGrants);
        var first = new RecordSalaryPayment(s.Subject, a, "150000", "2026-11-28", Guid.NewGuid(), [new(period, "150000")]);
        var second = first with { AccountId = b, IdempotencyKey = Guid.NewGuid() };
        var responses = await Race(s, () => Pay(s.Actor, first), () => Pay(s.Peer, second));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(1, await s.Db.Movements.CountAsync(Ct));
        Assert.Equal(1, await s.Db.SalaryPayments.CountAsync(Ct));
        Assert.Equal(150000m, (await s.Db.SalaryPaymentAllocations.SingleAsync(Ct)).Amount);
        Assert.Equal(1, await s.Db.IdempotencyRecords.CountAsync(i => i.CommandType == SalaryAccess.RecordPayment, Ct));
        var settlement = await s.Actor.GetFromJsonAsync<SalarySettlement>(Settlement(s.Subject), Ct);
        Assert.Equal("50000", Assert.Single(settlement!.Periods).Remaining);
    }
}
