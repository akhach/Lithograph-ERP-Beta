using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class JobCostTests
{
    [Theory]
    [InlineData("void")]
    [InlineData("replace")]
    public async Task ConcurrentSupplierPaymentCorrections_OnlyFirstCanCorrectOriginal(string firstAction)
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Synthetic mill");
            var customer = await CreateCompanyAsync(director, "Synthetic customer");
            var type = await CreateOrderTypeAsync(director, "Print");
            var order = await CreateOrderAsync(director, customer.Id, type.Id, "Standalone posters");
            Assert.Equal("standalone", (await GetOrderAsync(director, order.Id)).Kind);
            var cash = await SupplierPaymentTests.CreateAccountAsync(director, "Synthetic cash", "cash", "100000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, ("100000", "Paper"));
            var saved = await SaveAsync(director, purchase.Id, purchase.AllocationSequence,
                Target(AllocationTargets.Order, order.Id, null, "100000"));
            var payment = await SupplierPaymentTests.PayAsync(director, purchase.Id, cash.Id, "60000", "2026-11-18");

            var path = $"/api/purchasing/purchases/{purchase.Id}";
            var historyPath = $"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50";
            var before = (await director.GetFromJsonAsync<PurchaseDetailResponse>(path, Ct))!;
            Assert.Equal(("100000", "60000", "40000"), (before.Payable.Amount, before.AppliedAmount, before.RemainingAmount));
            var original = Assert.Single(before.Payments);
            Assert.Equal((payment.Id, "current", "60000", "2026-11-18"),
                (original.Id, original.State, original.Amount, original.BusinessOn));
            Assert.Equal(cash.Id, original.AccountId);
            Assert.Empty(original.Corrections);
            var history = (await director.GetFromJsonAsync<AccountHistoryResponse>(historyPath, Ct))!;
            Assert.Equal(("AMD", "100000", "40000"), (history.Currency, history.OpeningAmount, history.Balance));
            var debit = Assert.Single(history.Entries);
            Assert.Equal((SupplierPaymentRules.Label, "out", "60000"), (debit.Label, debit.Direction, debit.Amount));
            var cost = await ReadStandaloneCostAsync(director, order.Id);
            Assert.Equal((purchase.Id, Assert.Single(saved.Allocations).Id), (cost.PurchaseId, cost.AllocationId));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var role = await db.Roles.Where(r => r.IsSystem && r.Name == DirectorRole.Name).Select(r => r.Id).SingleAsync(Ct);
            using var second = fixture.Factory.CreateClient();
            var password = Guid.NewGuid().ToString("N") + "aA9!";
            const string username = "synthetic-second";
            using var created = await AuthClient.PostAsync(director, "/api/access/users",
                new { username, password, isActive = true, roleIds = new[] { role } });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            using var login = await AuthClient.PostAsync(second, "/api/auth/login", new { username, password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
            var a = (await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!;
            var b = (await second.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!;
            Assert.Contains(DirectorRole.Name, a.Roles);
            Assert.Contains(DirectorRole.Name, b.Roles);
            Assert.NotEqual(a.Id, b.Id);

            var voidKey = Guid.NewGuid();
            var replaceKey = Guid.NewGuid();
            Assert.NotEqual(voidKey, replaceKey);
            const string voidReason = "The recorded payment was not made.";
            const string replaceReason = "The recorded amount should be 40000 AMD.";
            Task<HttpResponseMessage> Void() => SupplierPaymentCorrectionTests.PostCorrectionAsync(
                director, voidKey, "void", original.Id, null, null, null, null, voidReason);
            Task<HttpResponseMessage> Replace() => SupplierPaymentCorrectionTests.PostCorrectionAsync(
                second, replaceKey, "replace", original.Id, null, cash.Id, "40000", original.BusinessOn, replaceReason);

            var isVoid = firstAction == "void";
            Func<Task<HttpResponseMessage>> first = isVoid ? Void : Replace;
            Func<Task<HttpResponseMessage>> rival = isVoid ? Replace : Void;
            var runner = scope.ServiceProvider.GetRequiredService<ICommandRunner>();
            var results = await OverlapCorrectionsAsync(runner, db, purchase.Id, cash.Id, first, rival);
            using var success = results[0];
            using var rejected = results[1];
            Assert.Equal(HttpStatusCode.OK, success.StatusCode);
            var winner = (await success.Content.ReadFromJsonAsync<SupplierPaymentCorrectionResponse>(Ct))!;
            Assert.Equal((firstAction, original.Id, purchase.Id, isVoid ? voidReason : replaceReason),
                (winner.Action, winner.PaymentId, winner.PurchaseId, winner.Reason));
            Assert.Equal(original.Id, winner.TargetPaymentId);
            Assert.Null(winner.TargetCorrectionId);
            Assert.Equal(CorrectionRules.Declaration, winner.Declaration);
            Assert.Equal(fixture.Factory.Clock.GetUtcNow(), winner.RecordedAt);
            Assert.Equal(isVoid ? "voided" : "replaced", winner.Effect);
            Assert.Equal(isVoid ? null : cash.Id, winner.AccountId);
            Assert.Equal(isVoid ? null : "40000", winner.Amount);
            Assert.Equal(isVoid ? null : original.BusinessOn, winner.BusinessOn);

            async Task CheckResultAsync(HttpResponseMessage loser)
            {
                var error = await AuthClient.AssertErrorAsync(loser, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
                Assert.Equal(isVoid ? CorrectionRules.VoidTargetMessage : CorrectionRules.StaleTargetMessage,
                    Assert.Single(error.Errors!["targetPaymentId"]));

                var after = (await director.GetFromJsonAsync<PurchaseDetailResponse>(path, Ct))!;
                Assert.Equal((purchase.Id, supplier.Id, "AMD", "100000", "100000"),
                    (after.Id, after.SupplierId, after.Currency, after.SupplierTotal, after.ActualCost));
                Assert.Equal(before.Payable, after.Payable);
                Assert.Equal(Assert.Single(before.Allocations), Assert.Single(after.Allocations));
                Assert.Equal(cost, await ReadStandaloneCostAsync(director, order.Id));
                var remaining = isVoid ? "100000" : "60000";
                Assert.Equal((isVoid ? "0" : "40000", remaining), (after.AppliedAmount, after.RemainingAmount));
                var root = Assert.Single(after.Payments);
                Assert.Equal((original.Id, original.Amount, original.AccountId, original.BusinessOn),
                    (root.Id, root.Amount, root.AccountId, root.BusinessOn));
                Assert.Equal(isVoid ? "voided" : "superseded", root.State);
                var tip = Assert.Single(root.Corrections);
                Assert.True(tip.Current);
                Assert.Equal((winner.Id, winner.Action, winner.Reason, winner.AccountId, winner.Amount, winner.BusinessOn),
                    (tip.Id, tip.Action, tip.Reason, tip.AccountId, tip.Amount, tip.BusinessOn));

                var effective = (await director.GetFromJsonAsync<AccountHistoryResponse>(historyPath, Ct))!;
                Assert.Equal((cash.Id, "AMD", remaining, isVoid ? 0 : 1),
                    (effective.AccountId, effective.Currency, effective.Balance, effective.TotalCount));
                if (isVoid)
                {
                    Assert.Empty(effective.Entries);
                }
                else
                {
                    var entry = Assert.Single(effective.Entries);
                    Assert.Equal((SupplierPaymentRules.Label, "out", "40000", "60000", original.BusinessOn, debit.PostingSequence),
                        (entry.Label, entry.Direction, entry.Amount, entry.BalanceAfter, entry.BusinessOn, entry.PostingSequence));
                }

                await CheckCorrectionAuditAsync(db, winner, before.Payable.ObligationId, isVoid ? a.Id : b.Id,
                    isVoid ? voidKey : replaceKey, debit, effective);
            }

            await CheckResultAsync(rejected);
            using var replay = await first();
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal(winner, await replay.Content.ReadFromJsonAsync<SupplierPaymentCorrectionResponse>(Ct));
            using var retried = await rival();
            await CheckResultAsync(retried);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{firstAction} won: payment {original.Id}, correction {winner.Id}, allocation {cost.AllocationId}. " +
                "HTTP 200/400 and unchanged audit and effective results on retry.");
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static async Task<HttpResponseMessage[]> OverlapCorrectionsAsync(
        ICommandRunner runner, LithographDbContext db, Guid purchaseId, Guid accountId,
        Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> rival)
    {
        // Hold only the payable. The first HTTP transaction owns the account when it
        // reaches this barrier, so the other must wait behind it, not behind our test.
        var payable = FinanceAdvisoryLocks.Payable(purchaseId);
        var requests = new List<Task<HttpResponseMessage>>();
        try
        {
            await runner.RunAsync(async (ctx, ct) =>
            {
                await ctx.AcquireAsync(payable, ct);
                var holder = await db.Database.SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"").SingleAsync(ct);
                requests.Add(first());
                var firstPid = await WaitForBlockedCorrectionAsync(db, payable, holder);
                requests.Add(rival());
                var rivalPid = await WaitForBlockedCorrectionAsync(db, FinanceAdvisoryLocks.Account(accountId), firstPid);
                Assert.All(requests, request => Assert.False(request.IsCompleted));
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"PostgreSQL: rival {rivalPid} waits on account held by {firstPid}; first {firstPid} waits on payable held by {holder}.");
            }, Ct);
        }
        catch
        {
            // The runner released its lock. Do not leave a request racing the next fixture reset.
            foreach (var response in await Task.WhenAll(requests)) response.Dispose();
            throw;
        }

        return await Task.WhenAll(requests);
    }

    private static async Task<int> WaitForBlockedCorrectionAsync(LithographDbContext db, AdvisoryLock key, int blocker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < deadline)
        {
            var pid = await db.Database.SqlQuery<int>($"""
                SELECT pid AS "Value" FROM pg_locks
                WHERE locktype = 'advisory' AND NOT granted AND objsubid = 2
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                  AND classid::bigint = {(long)(uint)key.Key1} AND objid::bigint = {(long)(uint)key.Key2}
                  AND {blocker} = ANY(pg_blocking_pids(pid))
                """).SingleOrDefaultAsync(Ct);
            if (pid != 0) return pid;
            await Task.Delay(10, Ct);
        }

        throw new TimeoutException($"No PostgreSQL correction waiter behind {blocker} on {key}.");
    }

    private static async Task CheckCorrectionAuditAsync(
        LithographDbContext db, SupplierPaymentCorrectionResponse winner, Guid obligation, Guid actor, Guid key,
        AccountHistoryEntry debit, AccountHistoryResponse effective)
    {
        var original = await db.SupplierPayments.AsNoTracking().SingleAsync(Ct);
        var application = await db.SupplierPaymentApplications.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((winner.PaymentId, obligation, effective.AccountId, 60000m),
            (original.Id, original.ObligationId, original.AccountId, original.Amount));
        Assert.Equal(winner.PurchaseId, original.PurchaseId);
        var originalClaim = await db.IdempotencyRecords.AsNoTracking()
            .SingleAsync(r => r.CommandType == SupplierPaymentRules.Command, Ct);
        Assert.Equal((original.ActorUserId, original.IdempotencyKey, original.Id),
            (originalClaim.ActorUserId, originalClaim.IdempotencyKey, originalClaim.ResourceId));
        Assert.Equal((original.Id, obligation, 60000m), (application.PaymentId, application.ObligationId, application.Amount));
        var correction = await db.SupplierPaymentCorrections.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(original.Id, correction.TargetPaymentId);
        Assert.Null(correction.TargetCorrectionId);
        Assert.Equal((winner.Id, winner.PurchaseId, obligation, actor, key),
            (correction.Id, correction.PurchaseId, correction.ObligationId, correction.ActorUserId, correction.IdempotencyKey));
        Assert.Equal((winner.Action, winner.Reason, winner.Declaration, winner.RecordedAt),
            (correction.Action, correction.Reason, correction.Declaration, correction.RecordedAt));
        var claim = await db.IdempotencyRecords.AsNoTracking()
            .SingleAsync(r => r.CommandType == SupplierPaymentCorrectionRules.Command, Ct);
        Assert.Equal((actor, key, winner.Id), (claim.ActorUserId, claim.IdempotencyKey, claim.ResourceId));

        var legs = await db.Movements.AsNoTracking().OrderBy(m => m.PostingSequence).ToListAsync(Ct);
        Assert.Equal(winner.Action == "void" ? 2 : 3, legs.Count);
        Assert.All(legs, leg => Assert.Equal((effective.AccountId, "AMD", new DateOnly(2026, 11, 18)),
            (leg.AccountId, leg.Currency, leg.BusinessOn)));
        Assert.Equal(original.Id, legs[0].SupplierPaymentId);
        Assert.Equal((debit.Id, SupplierPaymentRules.Purpose, "out", 60000m),
            (legs[0].Id, legs[0].Purpose, legs[0].Direction, legs[0].Amount));
        Assert.All(legs.Skip(1), leg =>
        {
            Assert.Equal(winner.Id, leg.SupplierPaymentCorrectionId);
            Assert.Equal((SupplierPaymentCorrectionRules.Purpose, actor), (leg.Purpose, leg.ActorUserId));
        });
        Assert.Equal(("offset", "in", 60000m), (legs[1].LegRole, legs[1].Direction, legs[1].Amount));
        if (winner.Action == "replace")
        {
            Assert.Equal(("replacement", "out", 40000m), (legs[2].LegRole, legs[2].Direction, legs[2].Amount));
            Assert.Equal(legs[2].Id, Assert.Single(effective.Entries).Id);
        }
    }
}
