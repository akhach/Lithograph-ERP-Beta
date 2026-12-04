using System.Data;
using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class ExpenseAdvanceTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private static readonly DateOnly Today = new(2026, 11, 28);

    [Fact]
    public async Task ExampleOne_IssuesAppliesAndReturns_WithoutASecondCostOrReimbursement()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Paper mill");
            var orderType = await CreateOrderTypeAsync(director, "Cover");
            var order = await CreateOrderAsync(director, supplier.Id, orderType.Id, "Reception cover");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "45000");
            await AllocateAsync(director, purchase.Id, order.Id, "45000");
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var clerkRole = await CreateRoleAsync(director, "Expense clerk", [
                Code(PermissionCatalog.RecordExpenseAdvancesCode),
                Code(PermissionCatalog.ApplyExpenseAdvancesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewWorkCode),
            ]);
            var issuerRole = await CreateRoleAsync(director, "Expense issuer", [
                Code(PermissionCatalog.RecordExpenseAdvancesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
            ]);
            var readerRole = await CreateRoleAsync(director, "Purchase reader", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewWorkCode),
            ]);
            var accountRole = await CreateRoleAsync(director, "Account reader", [Code(PermissionCatalog.ViewAccountsCode)]);
            var employeeRole = await CreateRoleAsync(director, "Employee money", [Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            var applierRole = await CreateRoleAsync(director, "Expense applier", [
                Code(PermissionCatalog.ApplyExpenseAdvancesCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            await CreateUserAsync(director, "expense-clerk", [clerkRole]);
            await CreateUserAsync(director, "expense-issuer", [issuerRole]);
            await CreateUserAsync(director, "expense-applier", [applierRole]);
            await CreateUserAsync(director, "purchase-reader", [readerRole]);
            await CreateUserAsync(director, "account-reader", [accountRole]);
            await CreateUserAsync(director, "employee-reader", [employeeRole]);
            using var clerk = await SignedInAsync("expense-clerk");
            using var issuer = await SignedInAsync("expense-issuer");
            using var applier = await SignedInAsync("expense-applier");
            using var purchaseReader = await SignedInAsync("purchase-reader");
            using var accountReader = await SignedInAsync("account-reader");
            using var employeeReader = await SignedInAsync("employee-reader");

            var issueKey = Guid.NewGuid();
            var issued = await IssueAsync(clerk, employee.Id, cash.Id, "50000", issueKey);
            var replay = await IssueAsync(clerk, employee.Id, cash.Id, "50000", issueKey);
            Assert.Equal(issued.AdvanceId, replay.AdvanceId);
            Assert.Equal("50000", issued.Held);
            Assert.Equal(cash.Id, issued.AccountId);
            Assert.Equal("30000", (await ReadAccountAsync(clerk, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, ExpenseAdvanceRules.Purpose));
            Assert.Equal(1, await CountAdvancesAsync());
            await AuthClient.AssertErrorAsync(
                await PostIssueAsync(applier, employee.Id, cash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);

            var tooMuch = await PostApplyAsync(clerk, issued.AdvanceId, purchase.Id, "50001", Guid.NewGuid());
            var tooMuchError = await AuthClient.AssertErrorAsync(tooMuch, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(ExpenseAdvanceRules.OverHeldMessage, tooMuchError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("45000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal("50000", (await ReadBalanceAsync(clerk, issued.AdvanceId)).Held);

            await AuthClient.AssertErrorAsync(
                await PostApplyAsync(issuer, issued.AdvanceId, purchase.Id, "45000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            var applied = await ApplyAsync(clerk, issued.AdvanceId, purchase.Id, "45000");
            Assert.Equal("5000", applied.Held);
            Assert.Equal("0", applied.PayableRemaining);
            Assert.DoesNotContain(cash.Id.ToString(), applied.Raw, StringComparison.Ordinal);
            var afterApply = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("45000", afterApply.ActualCost);
            Assert.Equal("45000", afterApply.SupplierTotal);
            Assert.Equal("45000", afterApply.AppliedAmount);
            Assert.Equal("0", afterApply.RemainingAmount);
            Assert.Empty(afterApply.Payments);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(0, await CountPurposeAsync(cash.Id, ExpenseAdvanceReturnRules.Purpose));

            var correction = await PostCorrectionAsync(director, purchase.Id, "40000");
            Assert.Equal(HttpStatusCode.BadRequest, correction.StatusCode);
            Assert.Equal("45000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal("0", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);

            var cardJson = await director.GetStringAsync($"/api/purchasing/orders/{order.Id}/supplier-settlement", TestContext.Current.CancellationToken);
            Assert.Contains("\"remaining\":\"0\"", cardJson, StringComparison.Ordinal);
            Assert.Contains("\"directPayments\":\"0\"", cardJson, StringComparison.Ordinal);
            Assert.Contains("\"advanceApplied\":\"0\"", cardJson, StringComparison.Ordinal);
            Assert.Contains("\"payable\":\"45000\"", cardJson, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), cardJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", cardJson, StringComparison.Ordinal);

            var purchaseJson = await purchaseReader.GetStringAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"remainingAmount\":\"0\"", purchaseJson, StringComparison.Ordinal);
            Assert.Contains("\"actualCost\":\"45000\"", purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain(issued.AdvanceId.ToString(), purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", purchaseJson, StringComparison.Ordinal);

            var earlyReturn = await PostReturnAsync(clerk, issued.AdvanceId, cash.Id, "6000", Guid.NewGuid());
            var earlyError = await AuthClient.AssertErrorAsync(earlyReturn, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(ExpenseAdvanceRules.OverHeldMessage, earlyError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);

            var returned = await ReturnAsync(clerk, issued.AdvanceId, cash.Id, "5000");
            Assert.Equal("0", returned.Held);
            Assert.Equal("35000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, ExpenseAdvanceRules.Purpose));
            Assert.Equal(1, await CountPurposeAsync(cash.Id, ExpenseAdvanceReturnRules.Purpose));
            Assert.Equal(2, await CountMovementsAsync(cash.Id));
            Assert.Equal("45000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal("0", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);

            var balance = await ReadBalanceAsync(employeeReader, issued.AdvanceId);
            var balanceJson = await employeeReader.GetStringAsync($"/api/finance/expense-advances/{issued.AdvanceId}", TestContext.Current.CancellationToken);
            Assert.Equal("50000", balance.Issued);
            Assert.Equal("45000", balance.Applied);
            Assert.Equal("5000", balance.Returned);
            Assert.Equal("0", balance.Held);
            Assert.DoesNotContain(cash.Id.ToString(), balanceJson, StringComparison.Ordinal);
            Assert.DoesNotContain("35000", balanceJson, StringComparison.Ordinal);
            Assert.DoesNotContain("80000", balanceJson, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await employeeReader.GetAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken)).StatusCode);

            var history = await accountReader.GetStringAsync($"/api/finance/accounts/{cash.Id}/history?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains(ExpenseAdvanceRules.Label, history, StringComparison.Ordinal);
            Assert.Contains("Incoming payment", history, StringComparison.Ordinal);
            Assert.DoesNotContain(ExpenseAdvanceReturnRules.Label, history, StringComparison.Ordinal);
            Assert.Contains("35000", history, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), history, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", history, StringComparison.Ordinal);
            Assert.DoesNotContain(issued.AdvanceId.ToString(), history, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await accountReader.GetAsync($"/api/finance/expense-advances/{issued.AdvanceId}", TestContext.Current.CancellationToken)).StatusCode);

            var recovered = await clerk.GetFromJsonAsync<IssueBody>(
                $"/api/finance/expense-advances/recoveries/{issueKey}",
                TestContext.Current.CancellationToken);
            Assert.Equal(issued.AdvanceId, recovered!.AdvanceId);
            await RemoveGrantAsync(clerkRole, PermissionCatalog.RecordExpenseAdvancesCode);
            await AuthClient.AssertErrorAsync(
                await clerk.GetAsync($"/api/finance/expense-advances/recoveries/{issueKey}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostIssueAsync(clerk, employee.Id, cash.Id, "1000", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(1, await CountAdvancesAsync());
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Capacity_RejectsASecondSettlement_AndSerializesRaces()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Ink mill");
            var employee = await CreateEmployeeAsync(director, "Armen Buyer", "AB", "orange");
            var cash = await CreateAccountAsync(director, "Paid cash", "2000000");
            var paid = await CreatePurchaseAsync(director, supplier.Id, "45000");
            var advance = await IssueAsync(director, employee.Id, cash.Id, "50000", Guid.NewGuid());
            var paidResponse = await PayAsync(director, paid.Id, cash.Id, "45000");
            Assert.True(paidResponse.IsSuccessStatusCode, await paidResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            var again = await PostApplyAsync(director, advance.AdvanceId, paid.Id, "45000", Guid.NewGuid());
            var againError = await AuthClient.AssertErrorAsync(again, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(ExpenseAdvanceApplicationRules.OverPayableMessage, againError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("50000", (await ReadBalanceAsync(director, advance.AdvanceId)).Held);
            Assert.Equal("0", (await ReadPurchaseAsync(director, paid.Id)).RemainingAmount);
            Assert.Equal("45000", (await ReadPurchaseAsync(director, paid.Id)).ActualCost);

            var actorId = await ActorIdAsync("director");
            foreach (var level in new[] { IsolationLevel.ReadCommitted, IsolationLevel.RepeatableRead })
            {
                var paymentPurchase = await CreatePurchaseAsync(director, supplier.Id, "45000");
                var paymentAdvance = await IssueAsync(director, employee.Id, cash.Id, "50000", Guid.NewGuid());
                var paymentObligation = await ObligationIdAsync(paymentPurchase.Id);
                var paymentLoser = await RaceAsync(
                    level,
                    db => InsertApplicationAsync(db, paymentAdvance.AdvanceId, paymentPurchase.Id, paymentObligation, 30_000m, actorId),
                    db => InsertPaymentAsync(db, cash.Id, paymentPurchase.Id, paymentObligation, 30_000m, actorId));
                AssertLoser(level, paymentLoser, SupplierPaymentRules.ExceedsPayableMessage);
                Assert.Equal(30_000m, await AppliedOnPayableAsync(paymentObligation));

                var advancePurchase = await CreatePurchaseAsync(director, supplier.Id, "45000");
                var expenseAdvance = await IssueAsync(director, employee.Id, cash.Id, "50000", Guid.NewGuid());
                var supplierAdvance = await RecordSupplierAdvanceAsync(director, supplier.Id, cash.Id, "30000");
                var advanceObligation = await ObligationIdAsync(advancePurchase.Id);
                var advanceLoser = await RaceAsync(
                    level,
                    db => InsertApplicationAsync(db, expenseAdvance.AdvanceId, advancePurchase.Id, advanceObligation, 30_000m, actorId),
                    db => InsertSupplierApplicationAsync(db, supplierAdvance.Id, advancePurchase.Id, advanceObligation, 30_000m, actorId));
                AssertLoser(level, advanceLoser, SupplierPaymentRules.ExceedsPayableMessage);
                Assert.Equal(30_000m, await AppliedOnPayableAsync(advanceObligation));

                var returnPurchase = await CreatePurchaseAsync(director, supplier.Id, "45000");
                var returnAdvance = await IssueAsync(director, employee.Id, cash.Id, "50000", Guid.NewGuid());
                var returnObligation = await ObligationIdAsync(returnPurchase.Id);
                var returnLoser = await RaceAsync(
                    level,
                    db => InsertApplicationAsync(db, returnAdvance.AdvanceId, returnPurchase.Id, returnObligation, 30_000m, actorId),
                    db => InsertReturnAsync(db, returnAdvance.AdvanceId, cash.Id, 30_000m, actorId));
                AssertLoser(level, returnLoser, "still held");
                var figures = await ReadBalanceAsync(director, returnAdvance.AdvanceId);
                Assert.Equal(50_000m, decimal.Parse(figures.Issued, System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(decimal.Parse(figures.Applied, System.Globalization.CultureInfo.InvariantCulture)
                    + decimal.Parse(figures.Returned, System.Globalization.CultureInfo.InvariantCulture) <= 50_000m);
                Assert.Equal("30000", figures.Applied);
                Assert.Equal("0", figures.Returned);
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Lookup_PagesOutstandingAdvancesWithoutTheFundingAccount()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Board mill");
            var active = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var response = await AuthClient.PostAsync(director, "/api/people/employees", new { fullName = "Inactive Buyer", initials = "IB", avatarColor = "teal", isActive = false });
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var cash = await CreateAccountAsync(director, "Lookup cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "45000");
            var issued = await IssueAsync(director, active.Id, cash.Id, "50000", Guid.NewGuid());
            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var applierRole = await CreateRoleAsync(director, "Lookup applier", [
                Code(PermissionCatalog.ApplyExpenseAdvancesCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
                Code(PermissionCatalog.RecordPurchasesCode),
            ]);
            var readerRole = await CreateRoleAsync(director, "Lookup reader", [Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            var accountRole = await CreateRoleAsync(director, "Lookup accounts", [Code(PermissionCatalog.ViewAccountsCode)]);
            await CreateUserAsync(director, "lookup-applier", [applierRole]);
            await CreateUserAsync(director, "lookup-reader", [readerRole]);
            await CreateUserAsync(director, "lookup-accounts", [accountRole]);
            using var applier = await SignedInAsync("lookup-applier");
            using var reader = await SignedInAsync("lookup-reader");
            using var accounts = await SignedInAsync("lookup-accounts");

            var listed = await applier.GetStringAsync("/api/finance/expense-advances?outstandingOnly=true&search=Nareh&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("Nareh Buyer", listed, StringComparison.Ordinal);
            Assert.Contains("\"held\":\"50000\"", listed, StringComparison.Ordinal);
            Assert.Contains("\"issued\":\"50000\"", listed, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), listed, StringComparison.Ordinal);
            Assert.DoesNotContain("accountId", listed, StringComparison.Ordinal);
            Assert.DoesNotContain("Inactive Buyer", listed, StringComparison.Ordinal);
            Assert.DoesNotContain("80000", listed, StringComparison.Ordinal);
            var hidden = await applier.GetStringAsync("/api/finance/expense-advances?outstandingOnly=true&search=Nobody&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"total\":0", hidden, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await applier.GetAsync("/api/finance/expense-advances/employees?page=1&pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await accounts.GetAsync("/api/finance/expense-advances?page=1&pageSize=50", TestContext.Current.CancellationToken)).StatusCode);

            var choices = await director.GetStringAsync("/api/finance/expense-advances/employees?search=Buyer&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("Nareh Buyer", choices, StringComparison.Ordinal);
            Assert.DoesNotContain("Inactive Buyer", choices, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), choices, StringComparison.Ordinal);

            await ApplyAsync(applier, issued.AdvanceId, purchase.Id, "45000");
            var stillHeld = await reader.GetStringAsync("/api/finance/expense-advances?outstandingOnly=true&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"held\":\"5000\"", stillHeld, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), stillHeld, StringComparison.Ordinal);
            await ReturnAsync(director, issued.AdvanceId, cash.Id, "5000");
            var open = await reader.GetStringAsync("/api/finance/expense-advances?outstandingOnly=true&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"total\":0", open, StringComparison.Ordinal);
            var closed = await reader.GetStringAsync("/api/finance/expense-advances?page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"held\":\"0\"", closed, StringComparison.Ordinal);
            Assert.Contains("\"applied\":\"45000\"", closed, StringComparison.Ordinal);
            Assert.Contains("\"returned\":\"5000\"", closed, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), closed, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static void AssertLoser(IsolationLevel level, string loser, string committedMessage)
    {
        if (level == IsolationLevel.ReadCommitted)
        {
            Assert.Contains(committedMessage, loser, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.True(
                loser.Contains(committedMessage, StringComparison.OrdinalIgnoreCase)
                || loser.Contains("could not serialize access", StringComparison.OrdinalIgnoreCase),
                loser);
        }
    }

    private async Task<string> RaceAsync(
        IsolationLevel isolation,
        Func<LithographDbContext, Task> leadingWrite,
        Func<LithographDbContext, Task> trailingWrite)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var leading = Task.Run(async () =>
            {
                await using var scope = fixture.Factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
                await leadingWrite(db);
                entered.TrySetResult();
                await release.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }, TestContext.Current.CancellationToken);
            var started = await Task.WhenAny(entered.Task, leading).WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            if (started != entered.Task)
            {
                await leading;
            }

            var trailing = Task.Run(async () =>
            {
                await using var scope = fixture.Factory.Services.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(isolation, TestContext.Current.CancellationToken);
                try
                {
                    await trailingWrite(db);
                    await transaction.CommitAsync(TestContext.Current.CancellationToken);
                    return string.Empty;
                }
                catch (Exception exception)
                {
                    await SafeRollbackAsync(transaction);
                    return exception.GetBaseException().Message;
                }
            }, TestContext.Current.CancellationToken);
            await WaitForDatabaseWaiterAsync();
            release.TrySetResult();
            await leading;
            return await trailing;
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private static async Task InsertApplicationAsync(
        LithographDbContext db,
        Guid advanceId,
        Guid purchaseId,
        Guid obligationId,
        decimal amount,
        Guid actorId)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.expense_advance_applications
                (id, advance_id, purchase_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {advanceId}, {purchaseId}, {obligationId}, {amount}, {"AMD"}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task InsertReturnAsync(LithographDbContext db, Guid advanceId, Guid accountId, decimal amount, Guid actorId)
    {
        var returnId = Guid.NewGuid();
        var sequence = await db.Movements.Where(movement => movement.AccountId == accountId).MaxAsync(movement => movement.PostingSequence, TestContext.Current.CancellationToken) + 1;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.expense_advance_returns
                (id, advance_id, account_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({returnId}, {advanceId}, {accountId}, {amount}, {"AMD"}, {Today}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements
                (id, account_id, expense_advance_return_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {accountId}, {returnId}, {"in"}, {"expense_advance_return"}, {amount}, {"AMD"}, {Today}, {sequence}, {actorId}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task InsertPaymentAsync(
        LithographDbContext db,
        Guid accountId,
        Guid purchaseId,
        Guid obligationId,
        decimal amount,
        Guid actorId)
    {
        var paymentId = Guid.NewGuid();
        var key = Guid.NewGuid();
        var sequence = await db.Movements.Where(movement => movement.AccountId == accountId).MaxAsync(movement => (int?)movement.PostingSequence, TestContext.Current.CancellationToken) ?? 0;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.supplier_payments
                (id, account_id, purchase_id, obligation_id, amount, currency, business_on, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({paymentId}, {accountId}, {purchaseId}, {obligationId}, {amount}, {"AMD"}, {Today}, {actorId}, {key}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.supplier_payment_applications
                (id, payment_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {paymentId}, {obligationId}, {amount}, {"AMD"}, {actorId}, {key}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.movements
                (id, account_id, supplier_payment_id, direction, purpose, amount, currency, business_on, posting_sequence, actor_user_id, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {accountId}, {paymentId}, {"out"}, {"supplier_payment"}, {amount}, {"AMD"}, {Today}, {sequence + 1}, {actorId}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
    }

    private static async Task InsertSupplierApplicationAsync(
        LithographDbContext db,
        Guid advanceId,
        Guid purchaseId,
        Guid obligationId,
        decimal amount,
        Guid actorId)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.supplier_advance_applications
                (id, advance_id, purchase_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {advanceId}, {purchaseId}, {obligationId}, {amount}, {"AMD"}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
    }

    private async Task WaitForDatabaseWaiterAsync()
    {
        var timeout = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < timeout)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM pg_locks WHERE NOT granted";
            var waiting = Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The competing database transaction did not wait.");
    }

    private static async Task SafeRollbackAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }
        catch (Exception)
        {
            // The failed statement already aborted the transaction.
        }
    }

    private async Task<decimal> AppliedOnPayableAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT finance.effective_supplier_applied(@id)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = obligationId;
        command.Parameters.Add(parameter);
        return Convert.ToDecimal(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<Guid> ObligationIdAsync(Guid purchaseId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Obligations.Where(row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == purchaseId)
            .Select(row => row.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountPurposeAsync(Guid accountId, string purpose)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(
            movement => movement.AccountId == accountId && movement.Purpose == purpose,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> CountMovementsAsync(Guid accountId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(movement => movement.AccountId == accountId, TestContext.Current.CancellationToken);
    }

    private async Task<int> CountAdvancesAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ExpenseAdvances.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Guid> ActorIdAsync(string username)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Users.Where(user => user.Username == username).Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task RemoveGrantAsync(Guid roleId, string code)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM access.role_permissions AS assignment
            USING access.permissions AS permission
            WHERE assignment.permission_id = permission.id
              AND assignment.role_id = @role
              AND permission.code = @code
            """;
        var role = command.CreateParameter();
        role.ParameterName = "role";
        role.Value = roleId;
        command.Parameters.Add(role);
        var permission = command.CreateParameter();
        permission.ParameterName = "code";
        permission.Value = code;
        command.Parameters.Add(permission);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, (await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword })).StatusCode);
        return client;
    }

    private static async Task<CompanyRow> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = true, isSupplier = true, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        return await ReadAsync<CompanyRow>(response);
    }

    private static async Task<EmployeeRow> CreateEmployeeAsync(HttpClient client, string fullName, string initials, string color)
    {
        var response = await AuthClient.PostAsync(client, "/api/people/employees", new { fullName, initials, avatarColor = color, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EmployeeRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderTypeRow> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        return await ReadAsync<OrderTypeRow>(response);
    }

    private static async Task<WorkRow> CreateOrderAsync(HttpClient client, Guid companyId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "standalone", customerKind = "company", customerId = companyId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        return await ReadAsync<WorkRow>(response);
    }

    private static async Task<AccountRow> CreateAccountAsync(HttpClient client, string name, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind = "cash",
            currency = "AMD",
            openingAmount = amount,
            openingOn = "2026-10-01",
            responsibleEmployeeId = (Guid?)null,
        });
        return await ReadAsync<AccountRow>(response);
    }

    private static async Task<PurchaseRow> CreatePurchaseAsync(HttpClient client, Guid supplierId, string total)
    {
        var response = await AuthClient.PostAsync(client, "/api/purchasing/purchases", new
        {
            supplierId,
            purchasedOn = "2026-10-15",
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            idempotencyKey = Guid.NewGuid(),
            lines = new[]
            {
                new
                {
                    specifications = "Boards",
                    quantityUnit = "sheet",
                    priceBasis = "per sheet",
                    quantity = "1",
                    unitPrice = total,
                    lineTotal = total,
                    confirmDiscrepancy = false,
                    discrepancyReason = (string?)null,
                },
            },
        });
        return await ReadAsync<PurchaseRow>(response);
    }

    private static async Task AllocateAsync(HttpClient client, Guid purchaseId, Guid orderId, string amount)
    {
        var response = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/allocations", new
        {
            expectedSequence = 0,
            idempotencyKey = Guid.NewGuid(),
            lines = new[]
            {
                new { allocationId = (Guid?)null, targetKind = "order", orderId, projectId = (Guid?)null, purchaseLineId = (Guid?)null, amount },
            },
        });
        await ReadAsync<PurchaseRow>(response);
    }

    private static Task<HttpResponseMessage> PostIssueAsync(HttpClient client, Guid employeeId, Guid accountId, string amount, Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/expense-advances", new
        {
            idempotencyKey = key,
            employeeId,
            accountId,
            amount,
            businessOn = "2026-11-28",
        });

    private static async Task<IssueRow> IssueAsync(HttpClient client, Guid employeeId, Guid accountId, string amount, Guid key)
    {
        var response = await PostIssueAsync(client, employeeId, accountId, amount, key);
        return await ReadAsync<IssueRow>(response);
    }

    private static Task<HttpResponseMessage> PostApplyAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount, Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/expense-advances/applications", new
        {
            idempotencyKey = key,
            advanceId,
            purchaseId,
            amount,
        });

    private static async Task<ApplyRow> ApplyAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount)
    {
        var response = await PostApplyAsync(client, advanceId, purchaseId, amount, Guid.NewGuid());
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        var body = System.Text.Json.JsonSerializer.Deserialize<ApplyRow>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        return body with { Raw = json };
    }

    private static Task<HttpResponseMessage> PostReturnAsync(HttpClient client, Guid advanceId, Guid accountId, string amount, Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/expense-advances/returns", new
        {
            idempotencyKey = key,
            advanceId,
            accountId,
            amount,
            businessOn = "2026-11-28",
        });

    private static async Task<ReturnRow> ReturnAsync(HttpClient client, Guid advanceId, Guid accountId, string amount)
    {
        var response = await PostReturnAsync(client, advanceId, accountId, amount, Guid.NewGuid());
        return await ReadAsync<ReturnRow>(response);
    }

    private static Task<HttpResponseMessage> PostCorrectionAsync(HttpClient client, Guid purchaseId, string supplierTotal) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            reason = "Reduce below the employee application.",
            expectedSequence = 0,
            idempotencyKey = Guid.NewGuid(),
        });

    private static Task<HttpResponseMessage> PayAsync(HttpClient client, Guid purchaseId, Guid accountId, string amount) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-payments", new
        {
            idempotencyKey = Guid.NewGuid(),
            purchaseId,
            accountId,
            amount,
            businessOn = "2026-11-28",
        });

    private static async Task<AdvanceRow> RecordSupplierAdvanceAsync(HttpClient client, Guid supplierId, Guid accountId, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/supplier-advances", new
        {
            idempotencyKey = Guid.NewGuid(),
            supplierId,
            accountId,
            amount,
            businessOn = "2026-11-28",
        });
        return await ReadAsync<AdvanceRow>(response);
    }

    private static async Task<BalanceRow> ReadBalanceAsync(HttpClient client, Guid advanceId) =>
        (await client.GetFromJsonAsync<BalanceRow>($"/api/finance/expense-advances/{advanceId}", TestContext.Current.CancellationToken))!;

    private static async Task<PurchaseRow> ReadPurchaseAsync(HttpClient client, Guid purchaseId) =>
        (await client.GetFromJsonAsync<PurchaseRow>($"/api/purchasing/purchases/{purchaseId}", TestContext.Current.CancellationToken))!;

    private static async Task<AccountRow> ReadAccountAsync(HttpClient client, Guid accountId) =>
        (await client.GetFromJsonAsync<AccountRow>($"/api/finance/accounts/{accountId}", TestContext.Current.CancellationToken))!;

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        return (await ReadAsync<RoleRow>(response)).Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, json);
        return System.Text.Json.JsonSerializer.Deserialize<T>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    private sealed record CompanyRow(Guid Id);

    private sealed record EmployeeRow(Guid Id);

    private sealed record OrderTypeRow(Guid Id);

    private sealed record WorkRow(Guid Id);

    private sealed record AccountRow(Guid Id, string Balance);

    private sealed record PayableRow(string Amount);

    private sealed record PurchaseRow(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AppliedAmount,
        string RemainingAmount,
        PayableRow Payable,
        IReadOnlyList<PaymentLine> Payments);

    private sealed record PaymentLine(Guid Id);

    private sealed record IssueRow(Guid AdvanceId, Guid AccountId, string Held);

    private sealed record ApplyRow(Guid ApplicationId, string Held, string PayableRemaining)
    {
        public string Raw { get; init; } = string.Empty;
    }

    private sealed record ReturnRow(string Held);

    private sealed record BalanceRow(Guid AdvanceId, string Issued, string Applied, string Returned, string Held);

    private sealed record AdvanceRow(Guid Id);

    private sealed record IssueBody(Guid AdvanceId);

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);
}
