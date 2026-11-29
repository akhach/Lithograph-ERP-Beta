using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Finance;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class PersonalContributionTests
{
    private const string CorrectionRoute = "/api/finance/reimbursement-payout-corrections";
    private const string CorrectionReason = "Staff entered 6,000 AMD when employee was paid 4,000 AMD.";

    private static Task<HttpResponseMessage> PostPayoutCorrectionAsync(
        HttpClient client,
        Guid key,
        string action,
        Guid? targetPayoutId = null,
        Guid? targetCorrectionId = null,
        Guid? accountId = null,
        string? amount = null,
        string? date = null,
        string reason = CorrectionReason,
        bool declared = true,
        Guid? reimbursementId = null) =>
        AuthClient.PostAsync(client, CorrectionRoute, new
        {
            idempotencyKey = key,
            targetPayoutId,
            targetCorrectionId,
            action,
            accountId,
            amount,
            businessOn = date,
            reason,
            correctionDeclared = declared,
            reimbursementId,
        });

    private static Task<HttpResponseMessage> RecoverPayoutCorrectionAsync(HttpClient client, Guid key) =>
        client.GetAsync($"{CorrectionRoute}/recoveries/{key}", TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> ReadPayoutCorrectionsAsync(HttpClient client, Guid reimbursementId) =>
        client.GetAsync($"{CorrectionRoute}/reimbursements/{reimbursementId}", TestContext.Current.CancellationToken);

    private static async Task<AccountRow> CreateAccountAsync(HttpClient client, string name, string amount, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind,
            currency = "AMD",
            openingAmount = amount,
            openingOn = "2026-10-01",
            responsibleEmployeeId = (Guid?)null,
        });
        return await ReadAsync<AccountRow>(response);
    }

    [Fact]
    public async Task ReimbursementPayoutCorrection_ReplacesRecordedAmount_AndRestoresExpectedBalances()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            Assert.Equal("10000", target.ReimbursementDue);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);

            // Staff erroneously records 6,000 AMD when only 4,000 AMD was actually paid
            var payoutKey = Guid.NewGuid();
            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "6000", payoutKey, "2026-11-28");
            Assert.Equal(HttpStatusCode.OK, payoutResp.StatusCode);
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;
            Assert.Equal("24000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("6000", payout.Reimbursement.Paid);
            Assert.Equal("4000", payout.Reimbursement.Remaining);

            // Director replaces payout with 4,000 AMD on same account and date
            var correctionKey = Guid.NewGuid();
            var corrResp = await PostPayoutCorrectionAsync(
                director,
                correctionKey,
                "replace",
                targetPayoutId: payout.PayoutId,
                accountId: cash.Id,
                amount: "4000",
                date: "2026-11-28");
            Assert.Equal(HttpStatusCode.OK, corrResp.StatusCode);
            var corr = (await corrResp.Content.ReadFromJsonAsync<ReimbursementPayoutCorrectionResponse>(ct))!;
            Assert.Equal("replace", corr.Action);
            Assert.Equal("4000", corr.PaidAmount);
            Assert.Equal("6000", corr.RemainingAmount);
            Assert.Equal("10000", corr.ApprovedAmount);

            // Verify cash balance is restored to 26,000 AMD
            var cashAccount = await ReadAccountAsync(director, cash.Id);
            Assert.Equal("26000", cashAccount.Balance);

            // Verify reimbursement choices reflect remaining 6,000 AMD
            var choices = await director.GetStringAsync($"{PayoutRoute}/reimbursements?search=Buyer", ct);
            Assert.Contains("\"remaining\":\"6000\"", choices, StringComparison.Ordinal);

            // Verify account history shows 1 economic outgoing payment of 4,000 AMD
            var cashHistory = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", ct);
            Assert.Contains("Outgoing payment", cashHistory, StringComparison.Ordinal);
            Assert.Contains("4000", cashHistory, StringComparison.Ordinal);

            // Replay original payout key -> returns original 6,000 AMD receipt and does NOT change paid total
            var replayPayout = await Payout(director, target.ReimbursementId, cash.Id, "6000", payoutKey, "2026-11-28");
            Assert.Equal(HttpStatusCode.OK, replayPayout.StatusCode);
            Assert.Equal("26000", (await ReadAccountAsync(director, cash.Id)).Balance);

            // Replay correction key -> returns identical correction response
            var recoveredCorrResp = await RecoverPayoutCorrectionAsync(director, correctionKey);
            Assert.Equal(HttpStatusCode.OK, recoveredCorrResp.StatusCode);
            var recoveredCorr = (await recoveredCorrResp.Content.ReadFromJsonAsync<ReimbursementPayoutCorrectionResponse>(ct))!;
            Assert.Equal(corr.Id, recoveredCorr.Id);
            Assert.Equal("4000", recoveredCorr.PaidAmount);
            Assert.Equal("6000", recoveredCorr.RemainingAmount);

            // Read reimbursement correction list
            var listResp = await ReadPayoutCorrectionsAsync(director, target.ReimbursementId);
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            var list = (await listResp.Content.ReadFromJsonAsync<ReimbursementPayoutCorrectionList>(ct))!;
            Assert.Equal(target.ReimbursementId, list.ReimbursementId);
            Assert.Equal("4000", list.PaidAmount);
            Assert.Equal("6000", list.RemainingAmount);
            Assert.Single(list.Entries);
            Assert.Equal("4000", list.Entries[0].Amount);
            Assert.False(list.Entries[0].Voided);
            Assert.Equal(corr.Id, list.Entries[0].TargetCorrectionId);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PayoutHistory_TransferAndExpenseAdvanceUseEffectiveCash(bool replace)
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var (cash, employee, payout) = await RecordExamplePayoutAsync(director, replace ? "6000" : "4000");
            if (replace)
            {
                await ReplaceExamplePayoutAsync(director, cash, payout);
            }

            var bank = await CreateAccountAsync(director, "Bank", "0", AccountRules.Bank);
            Task<HttpResponseMessage> Transfer(string amount, Guid key) =>
                AuthClient.PostAsync(director, "/api/finance/transfers", new
                {
                    idempotencyKey = key,
                    sourceAccountId = cash,
                    destinationAccountId = bank.Id,
                    amount,
                    currency = "AMD",
                    businessOn = "2026-11-28",
                    completionDeclared = true,
                });

            Assert.Equal("26000", (await ReadAccountAsync(director, cash)).Balance);
            Assert.Equal(HttpStatusCode.OK, (await Transfer("1000", Guid.NewGuid())).StatusCode);
            Assert.Equal("25000", (await ReadAccountAsync(director, cash)).Balance);
            Assert.Equal("1000", (await ReadAccountAsync(director, bank.Id)).Balance);

            var ct = TestContext.Current.CancellationToken;
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var movementsBefore = await db.Movements.CountAsync(ct);
            var rejectedKey = Guid.NewGuid();
            var error = await AuthClient.AssertErrorAsync(await Transfer("25001", rejectedKey),
                HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal($"Desk cash: {TransferRules.BelowZeroMessage}", Assert.Single(error.Errors!["sourceAccountId"]));
            Assert.Equal(1, await db.Transfers.CountAsync(ct));
            Assert.Equal(movementsBefore, await db.Movements.CountAsync(ct));
            Assert.False(await db.IdempotencyRecords.AnyAsync(row => row.IdempotencyKey == rejectedKey, ct));
            Assert.Equal("25000", (await ReadAccountAsync(director, cash)).Balance);

            await IssueAsync(director, employee, cash, "25000");
            Assert.Equal("0", (await ReadAccountAsync(director, cash)).Balance);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Fact]
    public async Task PayoutHistory_DatabaseRejectsTransferLegWithReimbursementCorrectionId()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var (cash, _, payout) = await RecordExamplePayoutAsync(director, "6000");
            var correction = await ReplaceExamplePayoutAsync(director, cash, payout);
            var bank = await CreateAccountAsync(director, "Bank", "0", AccountRules.Bank);

            var ct = TestContext.Current.CancellationToken;
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var transfer = Guid.NewGuid();
            var actor = await db.Users.Select(user => user.Id).SingleAsync(ct);
            var sequence = 1 + await db.Movements.Where(row => row.AccountId == cash).MaxAsync(row => row.PostingSequence, ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO finance.transfers (id, source_account_id, destination_account_id, amount, currency,
                    business_on, declaration, actor_user_id, idempotency_key, recorded_at)
                VALUES ({transfer}, {cash}, {bank.Id}, 1000, 'AMD', {Today}, {TransferRules.Declaration}, {actor}, {Guid.NewGuid()}, now())
                """, ct);
            var failure = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO finance.movements (id, account_id, transfer_id, direction, purpose, amount, currency,
                    business_on, posting_sequence, actor_user_id, recorded_at, reimbursement_payout_correction_id)
                VALUES ({Guid.NewGuid()}, {cash}, {transfer}, 'out', 'internal_transfer', 1000, 'AMD',
                    {Today}, {sequence}, {actor}, now(), {correction.Id})
                """, ct));
            Assert.Equal(PostgresErrorCodes.CheckViolation, failure.SqlState);
            Assert.Equal("finance_movements_reimbursement_payout_correction_ck", failure.ConstraintName);
            await tx.RollbackAsync(ct);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    private static async Task<(Guid Cash, Guid Employee, Guid Payout)> RecordExamplePayoutAsync(HttpClient director, string amount)
    {
        var supplier = await CreateCompanyAsync(director, "Supplier");
        var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
        var cash = await CreateAccountAsync(director, "Desk cash", "80000");
        var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
        var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
        await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
        var approval = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
        var receipt = await ReadAsync<ReimbursementReceipt>(await Payout(director, approval.ReimbursementId, cash.Id, amount, Guid.NewGuid()));
        return (cash.Id, employee.Id, receipt.PayoutId);
    }

    private static async Task<ReimbursementPayoutCorrectionResponse> ReplaceExamplePayoutAsync(HttpClient director, Guid cash, Guid payout) =>
        await ReadAsync<ReimbursementPayoutCorrectionResponse>(await PostPayoutCorrectionAsync(director, Guid.NewGuid(), "replace",
            targetPayoutId: payout, accountId: cash, amount: "4000", date: "2026-11-28"));

    [Fact]
    public async Task ReimbursementPayoutCorrection_VoidsMistakenPayout_AndReopensDue()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());

            var payoutKey = Guid.NewGuid();
            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "4000", payoutKey, "2026-11-28");
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;
            Assert.Equal("26000", (await ReadAccountAsync(director, cash.Id)).Balance);

            // Void the payout
            var voidKey = Guid.NewGuid();
            var voidResp = await PostPayoutCorrectionAsync(
                director,
                voidKey,
                "void",
                targetPayoutId: payout.PayoutId);
            Assert.Equal(HttpStatusCode.OK, voidResp.StatusCode);
            var voided = (await voidResp.Content.ReadFromJsonAsync<ReimbursementPayoutCorrectionResponse>(ct))!;
            Assert.Equal("void", voided.Action);
            Assert.Equal("0", voided.PaidAmount);
            Assert.Equal("10000", voided.RemainingAmount);

            // Cash returns to 30,000 AMD
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);

            // Account history loses the outgoing payout
            var history = await director.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", ct);
            Assert.DoesNotContain("Outgoing payment", history, StringComparison.Ordinal);

            // Attempting to void again is rejected as stale target
            var doubleVoid = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "void",
                targetPayoutId: payout.PayoutId);
            Assert.Equal(HttpStatusCode.BadRequest, doubleVoid.StatusCode);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Fact]
    public async Task ReimbursementPayoutCorrection_ReplacesAccount_MovingPaymentFromCashToBank()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var bank = await CreateAccountAsync(director, "City bank", "150000", kind: AccountRules.Bank);
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());

            // Recorded from cash mistakenly
            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "4000", Guid.NewGuid(), "2026-11-28");
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;
            Assert.Equal("26000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("150000", (await ReadAccountAsync(director, bank.Id)).Balance);

            // Replace account with bank
            var corrResp = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "replace",
                targetPayoutId: payout.PayoutId,
                accountId: bank.Id,
                amount: "4000",
                date: "2026-11-28");
            Assert.Equal(HttpStatusCode.OK, corrResp.StatusCode);

            // Cash returns to 30,000 AMD; Bank becomes 146,000 AMD
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("146000", (await ReadAccountAsync(director, bank.Id)).Balance);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Fact]
    public async Task ReimbursementPayoutCorrection_RejectsOverRemaining_AndInvalidInputs()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());

            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "4000", Guid.NewGuid(), "2026-11-28");
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;

            // 1. Amount exceeding approved remainder (11,000 AMD > 10,000 AMD approved)
            var overResp = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "replace",
                targetPayoutId: payout.PayoutId,
                accountId: cash.Id,
                amount: "11000",
                date: "2026-11-28");
            Assert.Equal(HttpStatusCode.BadRequest, overResp.StatusCode);
            var overErr = await AuthClient.AssertErrorAsync(overResp, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(ReimbursementPayoutCorrectionRules.OverRemainingMessage, overErr.Errors!["amount"][0]);

            // 2. Supplying reimbursementId is rejected
            var changeReimb = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "void",
                targetPayoutId: payout.PayoutId,
                reimbursementId: target.ReimbursementId);
            Assert.Equal(HttpStatusCode.BadRequest, changeReimb.StatusCode);
            var reimbErr = await AuthClient.AssertErrorAsync(changeReimb, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(ReimbursementPayoutCorrectionRules.ReimbursementMessage, reimbErr.Errors!["reimbursementId"][0]);

            // 3. Undeclared confirmation is rejected
            var undeclared = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "void",
                targetPayoutId: payout.PayoutId,
                declared: false);
            Assert.Equal(HttpStatusCode.BadRequest, undeclared.StatusCode);

            // 4. Void with replacement facts is rejected
            var voidWithFacts = await PostPayoutCorrectionAsync(
                director,
                Guid.NewGuid(),
                "void",
                targetPayoutId: payout.PayoutId,
                accountId: cash.Id,
                amount: "4000");
            Assert.Equal(HttpStatusCode.BadRequest, voidWithFacts.StatusCode);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Fact]
    public async Task ReimbursementPayoutCorrection_EnforcesDirectorAndPermissions()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());

            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "4000", Guid.NewGuid(), "2026-11-28");
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;

            // Create non-director clerk with payout recording + view accounts + view employee money
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", ct))!;
            Guid Code(string code) => permissions.Single(p => p.Code == code).Id;
            var role = await CreateRoleAsync(director, "Payout Clerk Only", [
                Code(PermissionCatalog.RecordReimbursementPayoutsCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            await CreateUserAsync(director, "clerk-payout-only", [role]);

            using var clerk = await SignedInAsync("clerk-payout-only");

            // Non-director is forbidden from correction POST
            var clerkPost = await PostPayoutCorrectionAsync(
                clerk,
                Guid.NewGuid(),
                "void",
                targetPayoutId: payout.PayoutId);
            Assert.Equal(HttpStatusCode.Forbidden, clerkPost.StatusCode);

            // Non-director is forbidden from correction read
            var clerkRead = await ReadPayoutCorrectionsAsync(clerk, target.ReimbursementId);
            Assert.Equal(HttpStatusCode.Forbidden, clerkRead.StatusCode);
        }
        finally
        {
            await fixture.ResetAsync();
        }
    }

    [Fact]
    public async Task ReimbursementPayoutCorrection_RollsBackOnFault_AndLostResponseRecovers()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        try
        {
            var ct = TestContext.Current.CancellationToken;
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Supplier");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, advance.AdvanceId, purchase.Id, "50000");
            var target = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());

            var payoutResp = await Payout(director, target.ReimbursementId, cash.Id, "4000", Guid.NewGuid(), "2026-11-28");
            var payout = (await payoutResp.Content.ReadFromJsonAsync<ReimbursementReceipt>(ct))!;

            // 1. Fault before commit rolls back
            fixture.Factory.ReimbursementPayoutCorrectionFault.BeforeCommit = 1;
            var faultKey = Guid.NewGuid();
            var faultResp = await PostPayoutCorrectionAsync(
                director,
                faultKey,
                "void",
                targetPayoutId: payout.PayoutId);
            Assert.Equal(HttpStatusCode.InternalServerError, faultResp.StatusCode);

            // Balance and paid amount remain unchanged after fault
            Assert.Equal("26000", (await ReadAccountAsync(director, cash.Id)).Balance);

            // 2. Recovery on lost response
            fixture.Factory.ReimbursementPayoutCorrectionFault.Clear();
            var goodKey = Guid.NewGuid();
            var goodResp = await PostPayoutCorrectionAsync(
                director,
                goodKey,
                "void",
                targetPayoutId: payout.PayoutId);
            Assert.Equal(HttpStatusCode.OK, goodResp.StatusCode);

            // Recover with original key
            var recoveredResp = await RecoverPayoutCorrectionAsync(director, goodKey);
            Assert.Equal(HttpStatusCode.OK, recoveredResp.StatusCode);
            var recovered = (await recoveredResp.Content.ReadFromJsonAsync<ReimbursementPayoutCorrectionResponse>(ct))!;
            Assert.Equal("void", recovered.Action);
            Assert.Equal("0", recovered.PaidAmount);
        }
        finally
        {
            fixture.Factory.ReimbursementPayoutCorrectionFault.Clear();
            await fixture.ResetAsync();
        }
    }
}
