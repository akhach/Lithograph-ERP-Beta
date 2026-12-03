using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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
using Npgsql;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class BalanceCheckTests(AccessDatabaseFixture fixture) : IAsyncLifetime
{
    private static readonly DateOnly Cutoff = new(2026, 11, 27);
    // Nov 28 in the company's zone, still Nov 27 UTC.
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 21, 0, 0, TimeSpan.Zero);
    private static readonly string[] All = [PermissionCatalog.ViewAccountsCode, BalanceCheckAccess.View, BalanceCheckAccess.Save];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private IServiceScope scope = null!;
    private LithographDbContext Db => scope.ServiceProvider.GetRequiredService<LithographDbContext>();
    private ICommandRunner Runner => scope.ServiceProvider.GetRequiredService<ICommandRunner>();
    private HttpClient director = null!, actor = null!;
    private Guid role, user, cash, bank;
    private string Route => Path(cash);
    private static string Path(Guid id) => $"/api/finance/accounts/{id}/balance-checks";

    [Fact]
    public async Task DeskCash_OriginalAndClaimPersist_NoMovement_AndDatabaseRejectsMutation()
    {
        var review = await Preview();
        Assert.Equal(("250000", "247000", "-3000", "AMD"), (review.ReviewedLedger, review.Observed, review.Difference, review.Currency));
        var input = SaveInput(review);
        var saved = await Ok<SavedObservation>(Save(input));
        await AssertOriginal(saved, input.IdempotencyKey);
        Assert.False(await Db.Movements.AnyAsync(Ct));
        Assert.Equal(250000m, await Db.Accounts.Where(a => a.Id == cash).Select(a => a.OpeningAmount).SingleAsync(Ct));
        var account = await actor.GetFromJsonAsync<JsonElement>($"/api/finance/accounts/{cash}", Ct);
        Assert.Equal("250000", account.GetProperty("balance").GetString());
        var change = await Assert.ThrowsAsync<PostgresException>(() => Db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE finance.balance_checks SET recorded_at=now() WHERE id={saved.Id}", Ct));
        var delete = await Assert.ThrowsAsync<PostgresException>(() => Db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM finance.balance_checks WHERE id={saved.Id}", Ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, change.SqlState);
        Assert.Equal(change.SqlState, delete.SqlState);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BackdatedPostingAndSave_AccountWaitersCommitInOrder(bool postingFirst)
    {
        var input = SaveInput(await Preview());
        Task<HttpResponseMessage> posting = null!, save = null!;
        await Runner.RunAsync(async (ctx, ct) =>
        {
            await ctx.AcquireAsync(FinanceAdvisoryLocks.Account(cash), ct);
            if (postingFirst) posting = Transfer(); else save = Save(input);
            await Waiters(1);
            if (postingFirst) save = Save(input); else posting = Transfer();
            await Waiters(2);
        }, Ct);
        (await posting).EnsureSuccessStatusCode();
        var leg = await Db.Movements.AsNoTracking().SingleAsync(m => m.AccountId == cash, Ct);
        Assert.Equal((AccountMovementDirection.Out, 3000m, Cutoff.AddDays(-1)), (leg.Direction, leg.Amount, leg.BusinessOn));
        Assert.Equal(2, await Db.Movements.CountAsync(Ct)); // the transfer pair only
        if (postingFirst)
        {
            Assert.Equal(HttpStatusCode.Conflict, (await save).StatusCode);
            Assert.False(await Db.BalanceChecks.AnyAsync(Ct));
            Assert.False(await Db.IdempotencyRecords.AnyAsync(r => r.IdempotencyKey == input.IdempotencyKey, Ct));
            var fresh = await Preview();
            Assert.Equal(("247000", "0"), (fresh.ReviewedLedger, fresh.Difference));
            Assert.Equal("0", (await Ok<SavedObservation>(Save(SaveInput(fresh)))).Difference);
            return;
        }

        // Treat the original success body as lost. The same request must replay despite the later debit.
        (await save).EnsureSuccessStatusCode();
        fixture.Factory.Clock.SetUtc(Now.AddMinutes(5));
        var replay = await Ok<SavedObservation>(Save(input));
        Assert.Equal(replay, await Ok<SavedObservation>(actor.GetAsync($"{Route}/recoveries/{input.IdempotencyKey}", Ct)));
        await AssertOriginal(replay, input.IdempotencyKey);
        var detail = await Ok<BalanceCheckDetail>(actor.GetAsync($"{Route}/{replay.Id}", Ct));
        Assert.Equal(replay, detail.Original);
        Assert.Equal(new LaterComparison("247000", "0", Now.AddMinutes(5)), detail.LaterComparison);
        Assert.Equal(1, await Db.BalanceChecks.CountAsync(Ct));
        var another = await Ok<SavedObservation>(Save(SaveInput(await Preview())));
        Assert.NotEqual(replay.Id, another.Id);
        Assert.Equal(2, await Db.BalanceChecks.CountAsync(Ct));
        Assert.Equal(2, await Db.Movements.CountAsync(Ct));
    }

    [Fact]
    public async Task CutoffUsesEffectiveDates_AndSameNetReviewSurvivesReplacement()
    {
        var opening = new DateOnly(2026, 11, 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await PreviewRequest(opening.AddDays(-1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PreviewRequest(Cutoff.AddDays(2))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(actor, $"{Route}/preview", new { observed = "0" })).StatusCode);
        var before = await Preview();
        var transfer = await Ok<Row>(Transfer(date: opening));
        Assert.Equal("247000", (await Ok<BalanceReview>(PreviewRequest(opening))).ReviewedLedger);
        Assert.Equal("247000", (await Preview()).ReviewedLedger);
        (await AuthClient.PostAsync(director, "/api/finance/transfer-corrections", new
        {
            idempotencyKey = Guid.NewGuid(), targetTransferId = transfer.Id, action = "replace",
            sourceAccountId = cash, destinationAccountId = bank, amount = "1000", businessOn = Cutoff.AddDays(1),
            correctionDeclared = true, reason = "Correct the recorded amount and business date.",
        })).EnsureSuccessStatusCode();
        Assert.Equal(6, await Db.Movements.CountAsync(Ct)); // two original, two offsets, two replacement
        Assert.Equal("250000", (await Ok<BalanceReview>(PreviewRequest(opening))).ReviewedLedger);
        // Two genuinely effective entries inside the reviewed date range, not just an audit offset.
        (await Transfer(date: Cutoff)).EnsureSuccessStatusCode();
        (await Transfer(date: Cutoff, reverse: true)).EnsureSuccessStatusCode();
        Assert.Equal(4, await Db.Movements.CountAsync(m => m.BusinessOn == Cutoff, Ct));
        Assert.Equal(before, await Preview());
        Assert.Equal("249000", (await Ok<BalanceReview>(PreviewRequest(Cutoff.AddDays(1)))).ReviewedLedger);
        var input = SaveInput(before);
        var saved = await Ok<SavedObservation>(Save(input));
        await AssertOriginal(saved, input.IdempotencyKey);
        Assert.Equal(10, await Db.Movements.CountAsync(Ct));
        var statement = await Ok<BalanceReview>(AuthClient.PostAsync(actor, $"{Path(bank)}/preview",
            new PreviewBalanceCheck(Cutoff.AddDays(1), "1250")));
        Assert.Equal(("1000", "250"), (statement.ReviewedLedger, statement.Difference));
    }

    [Fact]
    public async Task AccountAndCheckCapabilitiesGateEveryRouteAndRecovery()
    {
        var input = SaveInput(await Preview());
        var saved = await Ok<SavedObservation>(Save(input));
        var detail = $"{Route}/{saved.Id}";
        var recovery = $"{Route}/recoveries/{input.IdempotencyKey}";
        using var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(detail, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AuthClient.PostAsync(anonymous, Route, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await director.GetAsync(detail, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await actor.GetAsync($"{Route}/recoveries/{Guid.Empty}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await actor.GetAsync($"{Path(bank)}/{saved.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await actor.GetAsync($"{Path(bank)}/recoveries/{input.IdempotencyKey}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(input with { Observed = "240000" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(input with { Cutoff = Cutoff.AddDays(-1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Save(input with { ReviewedLedger = "247000" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(actor, Path(bank), input)).StatusCode);
        var different = SaveInput(await Ok<BalanceReview>(PreviewRequest(Cutoff, "249000")));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Save(different with { IdempotencyKey = input.IdempotencyKey })).StatusCode);

        for (var mask = 0; mask < 8; mask++)
        {
            await Grants(All.Where((_, i) => (mask & (1 << i)) != 0).ToArray());
            var readStatus = (mask & 3) == 3 ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
            var saveStatus = mask == 7 ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
            await Status(PreviewRequest(Cutoff), readStatus);
            await Status(actor.GetAsync(Route, Ct), readStatus);
            await Status(actor.GetAsync(detail, Ct), readStatus);
            await Status(Save(input), saveStatus);
            await Status(actor.GetAsync(recovery, Ct), saveStatus);
            if (mask != 7) await Status(Save(input with { IdempotencyKey = Guid.NewGuid() }), saveStatus);
        }
        Assert.Equal(saved, Assert.Single(await Ok<SavedObservation[]>(actor.GetAsync(Route, Ct))));
        using var other = fixture.Factory.CreateClient();
        var password = Guid.NewGuid().ToString("N") + "aA9!";
        // Provision the second login with an empty role; Director cannot delegate check grants.
        await Grants([]);
        (await AuthClient.PostAsync(director, "/api/access/users", new { username = "other-counter", password, isActive = true, roleIds = new[] { role } })).EnsureSuccessStatusCode();
        await Grants(All);
        (await AuthClient.PostAsync(other, "/api/auth/login", new { username = "other-counter", password })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync(detail, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(recovery, Ct)).StatusCode);
        var raw = await actor.GetFromJsonAsync<JsonElement>(detail, Ct);
        Assert.Equal(new[] { "original", "laterComparison" }.Order(), raw.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(new[] { "id", "accountId", "cutoff", "currency", "observed", "reviewedLedger", "difference", "actorUserId", "recordedAt" }.Order(),
            raw.GetProperty("original").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(new[] { "ledger", "differenceFromOriginalObservation", "comparedAt" }.Order(),
            raw.GetProperty("laterComparison").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(1, await Db.BalanceChecks.CountAsync(Ct));
    }

    [Fact]
    public async Task LosingSaveGrantWhileWaitingRollsBackClaim()
    {
        var input = SaveInput(await Preview());
        Task<HttpResponseMessage> save = null!;
        await Runner.RunAsync(async (ctx, ct) =>
        {
            await ctx.AcquireAsync(FinanceAdvisoryLocks.Account(cash), ct);
            save = Save(input);
            await Waiters(1);
            await Grants([PermissionCatalog.ViewAccountsCode, BalanceCheckAccess.View]);
        }, Ct);
        await Status(save, HttpStatusCode.Forbidden);
        Assert.False(await Db.BalanceChecks.AnyAsync(Ct));
        Assert.False(await Db.IdempotencyRecords.AnyAsync(r => r.IdempotencyKey == input.IdempotencyKey, Ct));
    }

    private async Task Waiters(int count)
    {
        var accountLock = FinanceAdvisoryLocks.Account(cash);
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (await Db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_locks
            WHERE locktype='advisory' AND NOT granted AND objsubid=2
              AND database=(SELECT oid FROM pg_database WHERE datname=current_database())
              AND classid::bigint={(long)(uint)accountLock.Key1} AND objid::bigint={(long)(uint)accountLock.Key2}
            """).SingleAsync(Ct) != count)
        {
            Assert.True(DateTime.UtcNow < deadline, $"Expected {count} PostgreSQL waiters on Desk cash.");
            await Task.Delay(10, Ct);
        }
    }

    private async Task AssertOriginal(SavedObservation saved, Guid key)
    {
        var row = await Db.BalanceChecks.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((cash, Cutoff, 247000m, 250000m, -3000m, user, Now, key),
            (row.AccountId, row.Cutoff, row.Observed, row.ReviewedLedger, row.Difference, row.ActorUserId, row.RecordedAt, row.IdempotencyKey));
        Assert.Equal(new SavedObservation(row.Id, cash, Cutoff, "AMD", "247000", "250000", "-3000", user, Now), saved);
        var claim = await Db.IdempotencyRecords.AsNoTracking().SingleAsync(r => r.IdempotencyKey == key, Ct);
        Assert.Equal((user, row.Id, "balance_check", "financial"), (claim.ActorUserId, claim.ResourceId, claim.ResourceType, claim.CommandClass));
        Assert.Null(claim.ExpiresAt);
    }

    private static async Task Status(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        var response = await request;
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
            Assert.DoesNotContain("247000", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
    }

    private static async Task<T> Ok<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private Task<HttpResponseMessage> Transfer(DateOnly? date = null, bool reverse = false) =>
        AuthClient.PostAsync(director, "/api/finance/transfers", new
        {
            idempotencyKey = Guid.NewGuid(), sourceAccountId = reverse ? bank : cash, destinationAccountId = reverse ? cash : bank, amount = "3000",
            currency = "AMD", businessOn = date ?? Cutoff.AddDays(-1), completionDeclared = true,
        });
    private Task<HttpResponseMessage> PreviewRequest(DateOnly date, string observed = "247000") =>
        AuthClient.PostAsync(actor, $"{Route}/preview", new PreviewBalanceCheck(date, observed));
    private Task<BalanceReview> Preview() => Ok<BalanceReview>(PreviewRequest(Cutoff));
    private static SaveBalanceCheck SaveInput(BalanceReview r) =>
        new(r.Cutoff, r.Observed, r.ReviewedLedger, r.ReviewToken, Guid.NewGuid());
    private Task<HttpResponseMessage> Save(SaveBalanceCheck input) => AuthClient.PostAsync(actor, Route, input);

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(Now);
        scope = fixture.Factory.Services.CreateScope();
        actor = fixture.Factory.CreateClient();
        director = fixture.Factory.CreateClient();
        var password = Guid.NewGuid().ToString("N") + "aA9!";
        (await AuthClient.PostAsync(director, "/api/auth/setup", new { password })).EnsureSuccessStatusCode();
        (await AuthClient.PostAsync(director, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        async Task<Guid> Add(string path, object body) => (await Ok<Row>(AuthClient.PostAsync(director, path, body))).Id;
        role = await Add("/api/access/roles", new { name = "Synthetic counter", permissionIds = Array.Empty<Guid>() });
        user = await Add("/api/access/users", new { username = "counter", password, isActive = true, roleIds = new[] { role } });
        (await AuthClient.PostAsync(actor, "/api/auth/login", new { username = "counter", password })).EnsureSuccessStatusCode();
        async Task<Guid> Account(string name, string kind, string amount) => await Add("/api/finance/accounts", new
        {
            name, kind, currency = "AMD", openingOn = "2026-11-01", openingAmount = amount, idempotencyKey = Guid.NewGuid(),
        });
        cash = await Account("Desk cash", "cash", "250000");
        bank = await Account("City bank", "bank", "0");
        await Runner.RunAsync(async (ctx, ct) =>
        {
            foreach (var code in new[] { BalanceCheckAccess.View, BalanceCheckAccess.Save })
                Db.Permissions.Add(new Permission { Id = Guid.NewGuid(), Code = code, Name = code, Module = "balance_check_test", Enforced = true, CreatedAt = ctx.UtcNow });
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, Ct);
        await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync(Ct);
        Assert.False(await Db.RolePermissions.AnyAsync(g => g.Permission.Module == "balance_check_test", Ct));
        await Grants(All);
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

    private sealed record Row(Guid Id);
}
