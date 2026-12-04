using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class LoanEventTests(AccessDatabaseFixture fixture) : IAsyncLifetime
{
    private const string Route = "/api/finance/loan-events";
    private const string Lender = "Synthetic test lender";
    private static readonly DateOnly Day = new(2026, 11, 22);
    private static readonly string[] Required = [PermissionCatalog.ViewAccountsCode, LoanAccess.View, LoanAccess.Record];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private IServiceScope scope = null!;
    private LithographDbContext Db => scope.ServiceProvider.GetRequiredService<LithographDbContext>();
    private HttpClient director = null!, actor = null!;
    private Guid role, bank, cash;

    [Fact]
    public async Task WorkedExample_RawPostingsAndCutoffs_CountCashOnlyOnce()
    {
        var received = Receipt();
        var paid = Payment();
        await Ok<LoanReceipt>(Post(received));
        await Ok<LoanReceipt>(Post(paid));

        // Read independently of the HTTP projections, on the P-18 fixture connection.
        var movements = await Db.Movements.AsNoTracking().OrderBy(m => m.PostingSequence).ToListAsync(Ct);
        Assert.Equal(new[] { ("in", 1000000m, Day), ("out", 110000m, Day.AddDays(1)) },
            movements.Select(m => (m.Direction, m.Amount, m.BusinessOn)));
        Assert.All(movements, m => Assert.Equal((bank, LoanEvent.Purpose, "AMD"), (m.AccountId, m.Purpose, m.Currency)));
        var facts = await Db.LoanEvents.AsNoTracking().ToDictionaryAsync(f => f.MovementId, Ct);
        Assert.Equal(2, facts.Count);
        Assert.Null(facts[movements[0].Id].PrincipalPaid);
        Assert.Null(facts[movements[0].Id].InterestPaid);
        Assert.Equal((100000m, 10000m), (facts[movements[1].Id].PrincipalPaid, facts[movements[1].Id].InterestPaid));
        var net = await Db.Database.SqlQuery<decimal>($"""
            SELECT sum(CASE direction WHEN 'in' THEN amount ELSE -amount END) AS "Value"
            FROM finance.movements WHERE account_id={bank}
            """).SingleAsync(Ct);
        Assert.Equal(890000m, net);
        var claims = await Db.IdempotencyRecords.AsNoTracking().Where(r => r.CommandType == LoanAccess.Record).ToListAsync(Ct);
        Assert.Equal(2, claims.Count);
        Assert.All(claims, r =>
        {
            Assert.Equal("financial", r.CommandClass);
            Assert.Null(r.ExpiresAt);
            Assert.Contains(r.ResourceId, facts.Values.Select(f => f.Id));
        });
        async Task<string> Ledger(DateOnly cutoff) => (await Ok<BalanceReview>(AuthClient.PostAsync(actor,
            $"/api/finance/accounts/{bank}/balance-checks/preview", new PreviewBalanceCheck(cutoff, "0")))).ReviewedLedger;
        Assert.Equal("0", await Ledger(Day.AddDays(-1)));
        Assert.Equal("1000000", await Ledger(Day));
        Assert.Equal("890000", await Ledger(Day.AddDays(1)));
        // Ordinary posting must preserve the later loan payment even with enough cash on its own day.
        Assert.Equal(HttpStatusCode.BadRequest, (await Transfer("900000")).StatusCode);
        (await Transfer("890000")).EnsureSuccessStatusCode();
        Assert.Equal("0", await Ledger(Day.AddDays(1)));
    }

    [Fact]
    public async Task InvalidOrUnconfirmedEvents_LeaveNoFactsMovementsOrClaims()
    {
        var receipt = Receipt();
        var payment = Payment();
        await Ok<LoanReceipt>(Post(receipt));
        foreach (var bad in new[]
        {
            payment with { PrincipalPaid = null, InterestPaid = null }, payment with { PrincipalPaid = null },
            payment with { InterestPaid = "unknown" }, payment with { InterestPaid = "0" },
            payment with { PrincipalPaid = "-100" }, payment with { PrincipalPaid = "100000.5" },
            payment with { InterestPaid = "11000" }, payment with { RecordedElsewhere = true },
            payment with { Completed = false }, payment with { BusinessOn = Day.AddDays(-1) },
            payment with { Amount = "0" }, payment with { Amount = "110000.1" },
            receipt with { PrincipalPaid = "1000000" }, receipt with { AccountId = Guid.NewGuid() },
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(bad with { IdempotencyKey = Guid.NewGuid() })).StatusCode);
        foreach (var field in new[] { "businessOn", "recordedElsewhere" })
        {
            var json = JsonSerializer.SerializeToNode(payment, JsonSerializerOptions.Web)!.AsObject();
            Assert.True(json.Remove(field));
            Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(actor, Route, json)).StatusCode);
        }
        var linked = JsonSerializer.SerializeToNode(payment, JsonSerializerOptions.Web)!.AsObject();
        linked["supplierPaymentId"] = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(actor, Route, linked)).StatusCode);
        Assert.Equal((1, 1, 1), await Counts());

        // Distinct confirmed events can share a date, account and total.
        await Ok<LoanReceipt>(Post(payment with { PrincipalPaid = payment.Amount, InterestPaid = null }));
        await Ok<LoanReceipt>(Post(payment with { IdempotencyKey = Guid.NewGuid(), PrincipalPaid = null, InterestPaid = payment.Amount }));
        Assert.Equal((3, 3, 3), await Counts());
        Assert.Single(await Db.LoanEvents.Where(f => f.PrincipalPaid == 110000m && f.InterestPaid == null).ToListAsync(Ct));
        Assert.Single(await Db.LoanEvents.Where(f => f.InterestPaid == 110000m && f.PrincipalPaid == null).ToListAsync(Ct));
    }

    [Fact]
    public async Task LostResponse_ConcurrentRetry_RecoveryAndChangedPayload()
    {
        var receipt = Receipt();
        var responses = await Task.WhenAll(Post(receipt), Post(receipt));
        foreach (var response in responses) { response.EnsureSuccessStatusCode(); response.Dispose(); }
        var recovered = await Ok<LoanReceipt>(actor.GetAsync($"{Route}/recoveries/{receipt.IdempotencyKey}", Ct));
        Assert.Equal(recovered, await Ok<LoanReceipt>(Post(receipt)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Post(receipt with { Lender = "Different" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await actor.GetAsync($"{Route}/recoveries/{Guid.NewGuid()}", Ct)).StatusCode);
        // The key is not discoverable by a different, fully authorized recorder.
        using var second = fixture.Factory.CreateClient();
        var password = Guid.NewGuid().ToString("N") + "aA9!";
        await Grants([]);
        (await AuthClient.PostAsync(director, "/api/access/users", new { username = "second-recorder", password, isActive = true, roleIds = new[] { role } })).EnsureSuccessStatusCode();
        await Grants(Required);
        (await AuthClient.PostAsync(second, "/api/auth/login", new { username = "second-recorder", password })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await second.GetAsync($"{Route}/recoveries/{receipt.IdempotencyKey}", Ct)).StatusCode);

        var payment = Payment() with { Amount = "600000", PrincipalPaid = "600000", InterestPaid = null };
        var competing = await Task.WhenAll(Post(payment), Post(payment with { IdempotencyKey = Guid.NewGuid() }));
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal((2, 2, 2), await Counts());
    }

    [Fact]
    public async Task LosingPurposeWhileQueuedAtAccount_RollsBackPendingClaim()
    {
        var input = Receipt();
        var accountLock = FinanceAdvisoryLocks.Account(bank);
        Task<HttpResponseMessage> waiting = null!;
        await scope.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            await ctx.AcquireAsync(accountLock, ct);
            waiting = Post(input);
            var deadline = DateTime.UtcNow.AddSeconds(4);
            while (!await Db.Database.SqlQuery<bool>($"""
                SELECT EXISTS (SELECT FROM pg_locks WHERE locktype='advisory' AND NOT granted AND objsubid=2
                  AND database=(SELECT oid FROM pg_database WHERE datname=current_database())
                  AND classid::bigint={(long)(uint)accountLock.Key1} AND objid::bigint={(long)(uint)accountLock.Key2}) AS "Value"
                """).SingleAsync(ct))
            {
                Assert.True(DateTime.UtcNow < deadline, "Expected a PostgreSQL waiter on the funding account.");
                await Task.Delay(10, ct);
            }
            await Grants([PermissionCatalog.ViewAccountsCode, LoanAccess.Record]);
        }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, (await waiting).StatusCode);
        Assert.Equal((0, 0, 0), await Counts());
    }

    [Fact]
    public async Task ReceiptAndExpenseReturn_HaveTheSamePublicClassification()
    {
        var receipt = Receipt();
        var loan = await Ok<LoanReceipt>(Post(receipt));
        var payment = await Ok<LoanReceipt>(Post(Payment()));

        // Same date, amount, zero opening and first slot on each receiving account.
        // Fund the actual advance from a third account, not from an injected movement.
        var fund = await Ok<AccountResponse>(AuthClient.PostAsync(director, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(), name = "Office float", kind = "cash", currency = "AMD",
            openingOn = "2026-11-01", openingAmount = receipt.Amount,
        }));
        var employee = await Ok<JsonElement>(AuthClient.PostAsync(director, "/api/people/employees", new
        {
            fullName = "Synthetic Buyer", initials = "SB", avatarColor = "teal", isActive = true,
        }));
        var issue = await Ok<ExpenseAdvanceResponse>(AuthClient.PostAsync(director, "/api/finance/expense-advances", new
        {
            idempotencyKey = Guid.NewGuid(), employeeId = employee.GetProperty("id").GetGuid(), accountId = fund.Id,
            receipt.Amount, businessOn = Day.AddDays(-1),
        }));
        var returned = await Ok<ExpenseAdvanceReturnResponse>(AuthClient.PostAsync(director, "/api/finance/expense-advances/returns", new
        {
            idempotencyKey = Guid.NewGuid(), issue.AdvanceId, accountId = cash, receipt.Amount, businessOn = Day,
        }));
        async Task<JsonObject> Incoming(Guid account)
        {
            var raw = await actor.GetStringAsync($"/api/finance/accounts/{account}/history", Ct);
            return JsonNode.Parse(raw)!["entries"]!.AsArray().Single(e => (string?)e!["direction"] == "in")!.AsObject();
        }
        foreach (var codes in new string[][] {
            [PermissionCatalog.ViewAccountsCode],
            [PermissionCatalog.ViewAccountsCode, PermissionCatalog.ViewEmployeeMoneyCode],
            [PermissionCatalog.ViewAccountsCode, LoanAccess.View],
        })
        {
            await Grants(codes);
            var a = await Incoming(bank);
            var b = await Incoming(cash);
            Assert.Equal("Incoming payment", (string?)a["label"]);
            Assert.Equal(("1000000", "1000000", "2026-11-22", "AMD", 1), ((string?)a["amount"], (string?)a["balanceAfter"],
                (string?)a["businessOn"], (string?)a["currency"], (int)a["postingSequence"]!));
            // Only the ordinary movement identity may differ, never the private fact IDs.
            Assert.NotEqual(loan.Id.ToString(), (string?)a["id"]);
            Assert.NotEqual(returned.ReturnId.ToString(), (string?)b["id"]);
            Assert.NotEqual((string?)a["id"], (string?)b["id"]);
            Assert.True(a.Remove("id") && b.Remove("id"));
            Assert.True(JsonNode.DeepEquals(a, b), $"Different account-history projections: {a} vs {b}");
        }
        await Grants([PermissionCatalog.ViewAccountsCode, PermissionCatalog.ViewEmployeeMoneyCode, LoanAccess.View]);
        Assert.Equal(ExpenseAdvanceReturnRules.Label, (string?)(await Incoming(cash))["label"]);
        await Grants([LoanAccess.View]);
        var received = await Ok<LoanDetail>(actor.GetAsync($"{Route}/{loan.Id}", Ct));
        Assert.Equal(("receipt", Lender, "1000000"), (received.Kind, received.Lender, received.Amount));
        var paid = await Ok<LoanDetail>(actor.GetAsync($"{Route}/{payment.Id}", Ct));
        Assert.Equal(("payment", Lender, "100000", "10000"), (paid.Kind, paid.Lender, paid.PrincipalPaid, paid.InterestPaid));
    }

    [Fact]
    public async Task PartialAuthorities_DoNotLeakOrReplay()
    {
        var receipt = Receipt();
        var payment = Payment();
        var r = await Ok<LoanReceipt>(Post(receipt));
        var p = await Ok<LoanReceipt>(Post(payment));
        var path = $"{Route}/{p.Id}";
        var history = $"/api/finance/accounts/{bank}/history";
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthClient.PostAsync(director, Route, payment)).StatusCode);
        for (var mask = 0; mask < 7; mask++)
        {
            await Grants(Required.Where((_, i) => (mask & (1 << i)) != 0).ToArray());
            foreach (var denied in new[] { await Post(payment), await Post(payment with { IdempotencyKey = Guid.NewGuid() }),
                         await actor.GetAsync($"{Route}/recoveries/{payment.IdempotencyKey}", Ct) })
            {
                Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
                var raw = await denied.Content.ReadAsStringAsync(Ct);
                foreach (var secret in new[] { Lender, bank.ToString(), p.Id.ToString(), "110000" }) Assert.DoesNotContain(secret, raw);
            }
            if (mask == 1)
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(path, Ct)).StatusCode);
                var raw = await actor.GetStringAsync(history, Ct);
                foreach (var secret in new[] { "loan", "lender", Lender, "principal", "interest", r.Id.ToString(), p.Id.ToString() })
                    Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
                var entries = JsonNode.Parse(raw)!["entries"]!.AsArray();
                Assert.Equal(new[] { "Incoming payment", "Outgoing payment" }, entries.Select(e => (string?)e!["label"]));
                Assert.Equal(new[] { "1000000", "110000" }, entries.Select(e => (string?)e!["amount"]));
                Assert.All(entries, e =>
                {
                    Assert.Equal(new[] { "id", "transferId", "direction", "label", "amount", "currency", "businessOn",
                        "postingSequence", "counterpartyAccountId", "counterpartyAccountName", "balanceAfter" }.Order(),
                        e!.AsObject().Select(x => x.Key).Order());
                    Assert.Null(e!["transferId"]); Assert.Null(e["counterpartyAccountId"]); Assert.Null(e["counterpartyAccountName"]);
                });
            }
            if (mask == 2)
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(history, Ct)).StatusCode);
                var raw = await actor.GetStringAsync(path, Ct);
                foreach (var secret in new[] { bank.ToString(), "Synthetic bank", "account", "movement", "postingSequence" })
                    Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
                var fields = JsonNode.Parse(raw)!.AsObject();
                Assert.Equal(new[] { "id", "kind", "lender", "businessOn", "currency", "amount", "principalPaid", "interestPaid" }.Order(),
                    fields.Select(x => x.Key).Order());
                Assert.Equal((Lender, "100000", "10000"), ((string?)fields["lender"], (string?)fields["principalPaid"], (string?)fields["interestPaid"]));
            }
        }
        Assert.Equal((2, 2, 2), await Counts());
    }

    private async Task<(int, int, int)> Counts() => (await Db.Movements.CountAsync(Ct), await Db.LoanEvents.CountAsync(Ct),
        await Db.IdempotencyRecords.CountAsync(r => r.CommandType == LoanAccess.Record, Ct));
    private RecordLoanEvent Receipt() => new(Guid.NewGuid(), bank, "receipt", Lender, "1000000", Day, true, false);
    private RecordLoanEvent Payment() => new(Guid.NewGuid(), bank, "payment", Lender, "110000", Day.AddDays(1), true, false, "100000", "10000");
    private Task<HttpResponseMessage> Post(RecordLoanEvent input) => AuthClient.PostAsync(actor, Route, input);
    private Task<HttpResponseMessage> Transfer(string amount) => AuthClient.PostAsync(director, "/api/finance/transfers", new
    {
        idempotencyKey = Guid.NewGuid(), sourceAccountId = bank, destinationAccountId = cash, businessOn = Day,
        currency = "AMD", amount, completionDeclared = true,
    });
    private static async Task<T> Ok<T>(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero));
        scope = fixture.Factory.Services.CreateScope();
        director = fixture.Factory.CreateClient();
        actor = fixture.Factory.CreateClient();
        var password = Guid.NewGuid().ToString("N") + "aA9!";
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        async Task<Guid> Create(string path, object body) => (await Ok<JsonElement>(AuthClient.PostAsync(director, path, body))).GetProperty("id").GetGuid();
        role = await Create("/api/access/roles", new { name = "Synthetic recorder", permissionIds = Array.Empty<Guid>() });
        await Create("/api/access/users", new { username = "recorder", password, isActive = true, roleIds = new[] { role } });
        (await AuthClient.PostAsync(actor, "/api/auth/login", new { username = "recorder", password })).EnsureSuccessStatusCode();
        async Task<Guid> Account(string kind) => await Create("/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(), name = $"Synthetic {kind}", kind, openingAmount = "0", currency = "AMD", openingOn = "2026-11-01",
        });
        bank = await Account("bank");
        cash = await Account("cash");
        await scope.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            foreach (var code in new[] { LoanAccess.View, LoanAccess.Record, BalanceCheckAccess.View })
                Db.Permissions.Add(new Permission { Id = Guid.NewGuid(), Code = code, Name = code, Module = "loan_test", Enforced = true, CreatedAt = ctx.UtcNow });
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, Ct);
        await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync(Ct);
        Assert.False(await Db.RolePermissions.AnyAsync(g => g.Permission.Module == "loan_test", Ct));
        await Grants([.. Required, BalanceCheckAccess.View]);
    }

    private async Task Grants(string[] codes)
    {
        using var separate = fixture.Factory.Services.CreateScope();
        var db = separate.ServiceProvider.GetRequiredService<LithographDbContext>();
        await separate.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.Where(g => g.RoleId == role).ToListAsync(ct));
            await ctx.FlushAsync(ModuleNames.Access, ct);
            foreach (var id in await db.Permissions.Where(p => codes.Contains(p.Code)).Select(p => p.Id).ToListAsync(ct))
                db.RolePermissions.Add(new RolePermission { RoleId = role, PermissionId = id, AssignedAt = ctx.UtcNow });
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, Ct);
    }

    public ValueTask DisposeAsync()
    {
        director.Dispose();
        actor.Dispose();
        scope.Dispose();
        return ValueTask.CompletedTask;
    }
}
