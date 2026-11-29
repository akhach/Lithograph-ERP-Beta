using System.Data;
using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.IntegrationTests;

public sealed partial class PersonalContributionTests
{
    private const string PayoutRoute = "/api/finance/reimbursement-payouts";

    private static Task<HttpResponseMessage> Payout(HttpClient client, Guid reimbursementId, Guid accountId, string amount, Guid key,
        string date = "2026-11-28") =>
        AuthClient.PostAsync(client, PayoutRoute, new { reimbursementId, accountId, amount, businessOn = date, idempotencyKey = key });

    [Theory]
    [InlineData("10000", "20000", "0")]
    [InlineData("4000", "26000", "6000")]
    public async Task Payout_ExampleTwo_OnlyConsumesSelectedApproval(string amount, string expectedCash, string remaining)
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Employee Buyer", "EB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            Assert.Equal("10000", target.ReimbursementDue);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", ct))!;
            Guid Code(string code) => permissions.Single(p => p.Code == code).Id;
            var role = await CreateRoleAsync(director, "Payout clerk", [Code(PermissionCatalog.RecordReimbursementPayoutsCode),
                Code(PermissionCatalog.ViewAccountsCode), Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            await CreateUserAsync(director, "payout-clerk", [role]);
            using var clerk = await SignedInAsync("payout-clerk");
            var key = Guid.NewGuid();
            var choices = await clerk.GetStringAsync($"{PayoutRoute}/reimbursements?search=Buyer", ct);
            Assert.Contains(target.ReimbursementId.ToString(), choices, StringComparison.Ordinal);
            Assert.DoesNotContain(purchase.Id.ToString(), choices, StringComparison.Ordinal);
            Assert.DoesNotContain("supplier", choices, StringComparison.OrdinalIgnoreCase);
            var substitute = await AuthClient.PostAsync(clerk, PayoutRoute, new
            {
                idempotencyKey = key, reimbursementId = target.ReimbursementId, accountId = cash.Id,
                amount, businessOn = "2026-11-28", employeeId = Guid.NewGuid(), approved = true, remaining = "20000",
            });
            Assert.Equal(HttpStatusCode.BadRequest, substitute.StatusCode);
            foreach (var invalid in new[] { "0", "-1", "1.50" })
            {
                Assert.Equal(HttpStatusCode.BadRequest, (await Payout(clerk, target.ReimbursementId, cash.Id, invalid, key)).StatusCode);
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Payout(clerk, target.ReimbursementId, cash.Id, amount, key, "")).StatusCode);
            var receipt = await ReadAsync<ReimbursementReceipt>(await Payout(clerk, target.ReimbursementId, cash.Id, amount, key));
            Assert.Equal(remaining, receipt.Reimbursement.Remaining);
            Assert.Equal(employee.Id, receipt.Reimbursement.EmployeeId);
            Assert.Equal("10000", receipt.Reimbursement.Approved);
            Assert.Equal(receipt, await clerk.GetFromJsonAsync<ReimbursementReceipt>($"{PayoutRoute}/recoveries/{key}", ct));
            Assert.Equal(receipt, await ReadAsync<ReimbursementReceipt>(await Payout(clerk, target.ReimbursementId, cash.Id, amount, key)));
            await AuthClient.AssertErrorAsync(await Payout(clerk, target.ReimbursementId, cash.Id, "1", key),
                HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            await AuthClient.AssertErrorAsync(await Payout(clerk, target.ReimbursementId, cash.Id, "7000", Guid.NewGuid()),
                HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(expectedCash, (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(2, await CountMovementsAsync(cash.Id));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, ReimbursementPayoutRules.Purpose));
            var current = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("60000", current.ActualCost);
            Assert.Equal("0", current.RemainingAmount);
            Assert.Equal("0", (await ReadBalanceAsync(director, advance.AdvanceId)).Held);
            var contributionUrl = $"/api/finance/personal-contributions/{target.ContributionId}";
            Assert.Equal(remaining, (await director.GetFromJsonAsync<ContributionRow>(contributionUrl, ct))!.ReimbursementDue);

            var accountRole = await CreateRoleAsync(director, "Account reader", [Code(PermissionCatalog.ViewAccountsCode)]);
            await CreateUserAsync(director, "account-reader", [accountRole]);
            using var accountReader = await SignedInAsync("account-reader");
            var history = await accountReader.GetStringAsync($"/api/finance/accounts/{cash.Id}/history", ct);
            Assert.Contains("Outgoing payment", history, StringComparison.Ordinal);
            Assert.DoesNotContain("reimbursement", history, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(employee.Id.ToString(), history, StringComparison.Ordinal);
            Assert.DoesNotContain("Employee Buyer", history, StringComparison.Ordinal);
            Assert.DoesNotContain(target.ReimbursementId.ToString(), history, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await accountReader.GetAsync($"{PayoutRoute}/reimbursements", ct)).StatusCode);

            var employeeRole = await CreateRoleAsync(director, "Employee money", [Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            await CreateUserAsync(director, "employee-reader", [employeeRole]);
            using var reader = await SignedInAsync("employee-reader");
            var listUrl = $"{PayoutRoute}/reimbursements?search=Buyer&employeeId={employee.Id}&outstandingOnly=false";
            var figures = await reader.GetStringAsync(listUrl, ct);
            Assert.Contains($"\"remaining\":\"{remaining}\"", figures, StringComparison.Ordinal);
            Assert.DoesNotContain("account", figures, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(cash.Id.ToString(), figures, StringComparison.Ordinal);
            Assert.DoesNotContain("purchase", figures, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(purchase.Id.ToString(), figures, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await Payout(reader, target.ReimbursementId, cash.Id, "1", Guid.NewGuid())).StatusCode);
            await RemoveGrantAsync(role, PermissionCatalog.ViewAccountsCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await clerk.GetAsync($"{PayoutRoute}/recoveries/{key}", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Payout(clerk, target.ReimbursementId, cash.Id, amount, key)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Payout(clerk, target.ReimbursementId, cash.Id, "1", Guid.NewGuid())).StatusCode);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Payout_TwoApprovalsAndHistoricalFunds_RollbackThenRecover()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var client = await DirectorClientAsync();
            var ct = TestContext.Current.CancellationToken;
            var supplier = await CreateCompanyAsync(client, "Supplier");
            var employee = await CreateEmployeeAsync(client, "Employee Buyer", "EB", "teal");
            var funded = await CreateAccountAsync(client, "Funded", "10000");
            var empty = await CreateAccountAsync(client, "Empty until November", "0");
            var first = await ConfirmAsync(client, employee.Id, (await CreatePurchaseAsync(client, supplier.Id, "7000")).Id, "7000", Guid.NewGuid());
            var second = await ConfirmAsync(client, employee.Id, (await CreatePurchaseAsync(client, supplier.Id, "10000")).Id, "10000", Guid.NewGuid());
            var list = $"{PayoutRoute}/reimbursements?employeeId={employee.Id}";
            Assert.Equal(2, (await client.GetFromJsonAsync<ReimbursementPage>(list, ct))!.Total);
            var transfer = await AuthClient.PostAsync(client, "/api/finance/transfers", new
            {
                idempotencyKey = Guid.NewGuid(), sourceAccountId = funded.Id, destinationAccountId = empty.Id,
                amount = "10000", currency = "AMD", businessOn = "2026-11-18", completionDeclared = true,
            });
            Assert.True(transfer.IsSuccessStatusCode);
            var key = Guid.NewGuid();
            var rejected = await Payout(client, second.ReimbursementId, empty.Id, "10000", key, "2026-11-17");
            var error = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(SupplierPaymentRules.BelowZeroMessage, error.Errors!["accountId"][0], StringComparison.Ordinal);
            Assert.Equal(0, await CountPurposeAsync(empty.Id, ReimbursementPayoutRules.Purpose));
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{PayoutRoute}/recoveries/{key}", ct)).StatusCode);

            // The first claim and movement rolled back together; this key can now commit.
            var receipt = await ReadAsync<ReimbursementReceipt>(await Payout(client, second.ReimbursementId, empty.Id, "10000", key));
            Assert.Equal(receipt, await client.GetFromJsonAsync<ReimbursementReceipt>($"{PayoutRoute}/recoveries/{key}", ct));
            var all = (await client.GetFromJsonAsync<ReimbursementPage>(list + "&outstandingOnly=false", ct))!.Items;
            Assert.Equal("7000", all.Single(r => r.ReimbursementId == first.ReimbursementId).Remaining);
            Assert.Equal("0", all.Single(r => r.ReimbursementId == second.ReimbursementId).Remaining);
            Assert.Equal(first.ReimbursementId, Assert.Single((await client.GetFromJsonAsync<ReimbursementPage>(list, ct))!.Items).ReimbursementId);
            var reread = (await client.GetFromJsonAsync<ContributionRow>($"/api/finance/personal-contributions/{second.ContributionId}", ct))!;
            Assert.Equal("10000", reread.Amount);
            Assert.Equal("7000", reread.ReimbursementDue);
            Assert.Equal(1, await CountPurposeAsync(empty.Id, ReimbursementPayoutRules.Purpose));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Theory]
    [InlineData(IsolationLevel.ReadCommitted)]
    [InlineData(IsolationLevel.RepeatableRead)]
    public async Task Payout_PostgresCapAcrossFundedAccounts(IsolationLevel level)
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var client = await DirectorClientAsync();
            var employee = await CreateEmployeeAsync(client, "Employee Buyer", "EB", "teal");
            var supplier = await CreateCompanyAsync(client, "Supplier");
            var purchase = await CreatePurchaseAsync(client, supplier.Id, "10000");
            var approval = await ConfirmAsync(client, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            var a = await CreateAccountAsync(client, "A cash", "10000");
            var b = await CreateAccountAsync(client, "B cash", "10000");
            var actor = await ActorIdAsync("director");
            Task Insert(LithographDbContext db, Guid account) => db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO finance.movements
                  (id,account_id,reimbursement_id,direction,purpose,amount,currency,business_on,posting_sequence,actor_user_id,recorded_at)
                VALUES ({Guid.NewGuid()},{account},{approval.ReimbursementId},'out','reimbursement_payout',7000,'AMD',{Today},1,{actor},{DateTimeOffset.UtcNow})
                """, TestContext.Current.CancellationToken);
            var loser = await RaceAsync(level, db => Insert(db, a.Id), db => Insert(db, b.Id));
            AssertLoser(level, loser, ReimbursementPayoutRules.OverRemaining);
            Assert.Equal(1, await CountMovementsAsync(a.Id));
            Assert.Equal(0, await CountMovementsAsync(b.Id));
            Assert.Equal(3000m, await CashPositionAsync(a.Id));
            Assert.Equal("3000", (await client.GetFromJsonAsync<ContributionRow>(
                $"/api/finance/personal-contributions/{approval.ContributionId}", TestContext.Current.CancellationToken))!.ReimbursementDue);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }
}
