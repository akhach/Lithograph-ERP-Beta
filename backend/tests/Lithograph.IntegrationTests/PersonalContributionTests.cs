using System.Data;
using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Finance;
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
public sealed partial class PersonalContributionTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private static readonly DateOnly Today = new(2026, 11, 28);

    [Fact]
    public async Task ExampleTwo_ConfirmsThePersonalRemainder_WithoutMovingCompanyMoney()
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
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            await AllocateAsync(director, purchase.Id, order.Id, "60000");
            var issued = await IssueAsync(director, employee.Id, cash.Id, "50000");
            var applied = await ApplyAsync(director, issued.AdvanceId, purchase.Id, "50000");
            Assert.Equal("0", applied.Held);
            Assert.Equal("10000", applied.PayableRemaining);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("60000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(0, await CountReimbursementsAsync());

            var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
            var advanceRole = await CreateRoleAsync(director, "Advance clerk", [
                Code(PermissionCatalog.RecordExpenseAdvancesCode),
                Code(PermissionCatalog.ApplyExpenseAdvancesCode),
                Code(PermissionCatalog.ViewAccountsCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewWorkCode),
            ]);
            var grantedRole = await CreateRoleAsync(director, "Contribution grant", [
                Code(PermissionCatalog.ConfirmPersonalContributionsCode),
                Code(PermissionCatalog.ViewEmployeeMoneyCode),
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewWorkCode),
            ]);
            var readerRole = await CreateRoleAsync(director, "Purchase reader", [
                Code(PermissionCatalog.RecordPurchasesCode),
                Code(PermissionCatalog.ViewWorkCode),
            ]);
            var employeeRole = await CreateRoleAsync(director, "Employee money", [Code(PermissionCatalog.ViewEmployeeMoneyCode)]);
            await CreateUserAsync(director, "advance-clerk", [advanceRole]);
            await CreateUserAsync(director, "contribution-grant", [grantedRole]);
            await CreateUserAsync(director, "purchase-reader", [readerRole]);
            await CreateUserAsync(director, "employee-reader", [employeeRole]);
            using var clerk = await SignedInAsync("advance-clerk");
            using var granted = await SignedInAsync("contribution-grant");
            using var purchaseReader = await SignedInAsync("purchase-reader");
            using var employeeReader = await SignedInAsync("employee-reader");

            var clerkDenied = await PostConfirmAsync(clerk, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            var clerkBody = await clerkDenied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, clerkDenied.StatusCode);
            Assert.DoesNotContain(employee.Id.ToString(), clerkBody, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", clerkBody, StringComparison.Ordinal);
            var grantedDenied = await PostConfirmAsync(granted, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            var grantedError = await AuthClient.AssertErrorAsync(grantedDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(PersonalContributionRules.PermissionMessage, grantedError.Message);
            Assert.DoesNotContain(employee.Id.ToString(), grantedError.Message, StringComparison.Ordinal);
            Assert.Equal(0, await CountContributionsAsync());

            var tooMuch = await PostConfirmAsync(director, employee.Id, purchase.Id, "10001", Guid.NewGuid());
            var tooMuchError = await AuthClient.AssertErrorAsync(tooMuch, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(PersonalContributionRules.OverPayableMessage, tooMuchError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("10000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal(0, await CountReimbursementsAsync());

            var key = Guid.NewGuid();
            var confirmed = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", key);
            var replay = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", key);
            var recovered = await director.GetFromJsonAsync<ContributionRow>(
                $"/api/finance/personal-contributions/recoveries/{key}",
                TestContext.Current.CancellationToken);
            Assert.Equal(confirmed.ContributionId, replay.ContributionId);
            Assert.Equal(confirmed.ReimbursementId, replay.ReimbursementId);
            Assert.Equal(confirmed.ContributionId, recovered!.ContributionId);
            Assert.Equal(confirmed.ReimbursementId, recovered.ReimbursementId);
            Assert.Equal(employee.Id, confirmed.EmployeeId);
            Assert.Equal("10000", confirmed.Amount);
            Assert.Equal("0", confirmed.PayableRemaining);
            Assert.Equal("10000", confirmed.ReimbursementDue);
            Assert.DoesNotContain(cash.Id.ToString(), confirmed.Raw, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(
                await PostConfirmAsync(director, employee.Id, purchase.Id, "9000", key),
                HttpStatusCode.UnprocessableEntity,
                ErrorCodes.IdempotencyKeyReused);

            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal("0", (await ReadBalanceAsync(director, issued.AdvanceId)).Held);
            var detail = await ReadPurchaseAsync(director, purchase.Id);
            Assert.Equal("60000", detail.ActualCost);
            Assert.Equal("60000", detail.SupplierTotal);
            Assert.Equal("60000", detail.AppliedAmount);
            Assert.Equal("0", detail.RemainingAmount);
            Assert.Empty(detail.Payments);
            Assert.Empty(detail.AdvanceApplications);
            Assert.Equal(1, await CountPurposeAsync(cash.Id, ExpenseAdvanceRules.Purpose));
            Assert.Equal(0, await CountPurposeAsync(cash.Id, ExpenseAdvanceReturnRules.Purpose));
            Assert.Equal(1, await CountMovementsAsync(cash.Id));
            Assert.Equal(1, await CountContributionsAsync());
            Assert.Equal(1, await CountReimbursementsAsync());
            Assert.Equal("60000", await AppliedTextAsync(purchase.Id));

            var correction = await PostCorrectionAsync(director, purchase.Id, "50000");
            Assert.Equal(HttpStatusCode.BadRequest, correction.StatusCode);
            Assert.Equal("60000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);

            var card = await purchaseReader.GetStringAsync($"/api/purchasing/orders/{order.Id}/supplier-settlement", TestContext.Current.CancellationToken);
            Assert.Contains("\"payable\":\"60000\"", card, StringComparison.Ordinal);
            Assert.Contains("\"directPayments\":\"0\"", card, StringComparison.Ordinal);
            Assert.Contains("\"advanceApplied\":\"0\"", card, StringComparison.Ordinal);
            Assert.Contains("\"remaining\":\"0\"", card, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), card, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", card, StringComparison.Ordinal);
            Assert.DoesNotContain("reimbursement", card, StringComparison.OrdinalIgnoreCase);

            var purchaseJson = await purchaseReader.GetStringAsync($"/api/purchasing/purchases/{purchase.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"appliedAmount\":\"60000\"", purchaseJson, StringComparison.Ordinal);
            Assert.Contains("\"remainingAmount\":\"0\"", purchaseJson, StringComparison.Ordinal);
            Assert.Contains("\"actualCost\":\"60000\"", purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain(confirmed.ReimbursementId.ToString(), purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Nareh Buyer", purchaseJson, StringComparison.Ordinal);
            Assert.DoesNotContain("reimbursement", purchaseJson, StringComparison.OrdinalIgnoreCase);
            var hidden = await purchaseReader.GetAsync($"/api/finance/personal-contributions/{confirmed.ContributionId}", TestContext.Current.CancellationToken);
            var hiddenBody = await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
            Assert.DoesNotContain(employee.Id.ToString(), hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain(confirmed.ReimbursementId.ToString(), hiddenBody, StringComparison.Ordinal);

            var visible = await employeeReader.GetStringAsync($"/api/finance/personal-contributions/{confirmed.ContributionId}", TestContext.Current.CancellationToken);
            Assert.Contains(employee.Id.ToString(), visible, StringComparison.Ordinal);
            Assert.Contains("\"reimbursementDue\":\"10000\"", visible, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.Id.ToString(), visible, StringComparison.Ordinal);
            Assert.DoesNotContain("30000", visible, StringComparison.Ordinal);
            Assert.DoesNotContain("80000", visible, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await employeeReader.GetAsync($"/api/finance/accounts/{cash.Id}", TestContext.Current.CancellationToken)).StatusCode);

            var again = await PostConfirmAsync(director, employee.Id, purchase.Id, "1", Guid.NewGuid());
            var againError = await AuthClient.AssertErrorAsync(again, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(PersonalContributionRules.OverPayableMessage, againError.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal(1, await CountContributionsAsync());

            await AssignRoleAsync(await ActorIdAsync("director"), grantedRole);
            await RemoveRoleAsync(await ActorIdAsync("director"), await DirectorRoleIdAsync());
            var lost = await director.GetAsync($"/api/finance/personal-contributions/recoveries/{key}", TestContext.Current.CancellationToken);
            var lostBody = await lost.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, lost.StatusCode);
            Assert.Contains(PersonalContributionRules.PermissionMessage, lostBody, StringComparison.Ordinal);
            Assert.DoesNotContain(employee.Id.ToString(), lostBody, StringComparison.Ordinal);
            Assert.DoesNotContain(confirmed.ReimbursementId.ToString(), lostBody, StringComparison.Ordinal);
            await AuthClient.AssertErrorAsync(
                await PostConfirmAsync(director, employee.Id, purchase.Id, "1", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(1, await CountContributionsAsync());
            Assert.Equal(1, await CountReimbursementsAsync());
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Confirmation_DoesNotRequireAccountVisibility()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Ink mill");
            var employee = await CreateEmployeeAsync(director, "Armen Buyer", "AB", "orange");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var issued = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, issued.AdvanceId, purchase.Id, "50000");
            await RemoveGrantAsync(await DirectorRoleIdAsync(), PermissionCatalog.ViewAccountsCode);

            var confirmed = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            Assert.Equal("0", confirmed.PayableRemaining);
            Assert.Equal("10000", confirmed.ReimbursementDue);
            Assert.Equal(1, await CountMovementsAsync(cash.Id));
            Assert.Equal(80_000m - 50_000m, await CashPositionAsync(cash.Id));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task AlreadySettledPurchase_RejectsTheContribution_AndKeepsTheAdvance()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Board mill");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Paid cash", "200000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var issued = await IssueAsync(director, employee.Id, cash.Id, "50000");
            var paid = await PayAsync(director, purchase.Id, cash.Id, "60000");
            Assert.True(paid.IsSuccessStatusCode, await paid.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            var denied = await PostConfirmAsync(director, employee.Id, purchase.Id, "10000", Guid.NewGuid());
            var error = await AuthClient.AssertErrorAsync(denied, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(PersonalContributionRules.OverPayableMessage, error.Errors!["amount"][0], StringComparison.Ordinal);
            Assert.Equal("50000", (await ReadBalanceAsync(director, issued.AdvanceId)).Held);
            Assert.Equal("0", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal("60000", (await ReadPurchaseAsync(director, purchase.Id)).ActualCost);
            Assert.Equal(0, await CountContributionsAsync());
            Assert.Equal(0, await CountReimbursementsAsync());
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Capacity_RejectsASecondSettlementOfThePersonalRemainder()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Ink mill");
            var employee = await CreateEmployeeAsync(director, "Armen Buyer", "AB", "orange");
            var cash = await CreateAccountAsync(director, "Race cash", "2000000");
            var actorId = await ActorIdAsync("director");
            foreach (var level in new[] { IsolationLevel.ReadCommitted, IsolationLevel.RepeatableRead })
            {
                var paymentPurchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
                var paymentAdvance = await IssueAsync(director, employee.Id, cash.Id, "50000");
                await ApplyAsync(director, paymentAdvance.AdvanceId, paymentPurchase.Id, "50000");
                var paymentObligation = await ObligationIdAsync(paymentPurchase.Id);
                var paymentLoser = await RaceAsync(
                    level,
                    db => InsertContributionAsync(db, employee.Id, paymentPurchase.Id, paymentObligation, 10_000m, actorId),
                    db => InsertPaymentAsync(db, cash.Id, paymentPurchase.Id, paymentObligation, 10_000m, actorId));
                AssertLoser(level, paymentLoser, SupplierPaymentRules.ExceedsPayableMessage);
                Assert.Equal(60_000m, await AppliedOnPayableAsync(paymentObligation));

                var advancePurchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
                var expenseAdvance = await IssueAsync(director, employee.Id, cash.Id, "50000");
                await ApplyAsync(director, expenseAdvance.AdvanceId, advancePurchase.Id, "50000");
                var supplierAdvance = await RecordSupplierAdvanceAsync(director, supplier.Id, cash.Id, "10000");
                var advanceObligation = await ObligationIdAsync(advancePurchase.Id);
                var advanceLoser = await RaceAsync(
                    level,
                    db => InsertContributionAsync(db, employee.Id, advancePurchase.Id, advanceObligation, 10_000m, actorId),
                    db => InsertSupplierApplicationAsync(db, supplierAdvance.Id, advancePurchase.Id, advanceObligation, 10_000m, actorId));
                AssertLoser(level, advanceLoser, SupplierPaymentRules.ExceedsPayableMessage);
                Assert.Equal(60_000m, await AppliedOnPayableAsync(advanceObligation));
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task FaultBetweenTheWrites_LeavesNeither_ThenTheSameKeyRecovers()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 11, 28, 8, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var supplier = await CreateCompanyAsync(director, "Cloth mill");
            var employee = await CreateEmployeeAsync(director, "Nareh Buyer", "NB", "teal");
            var cash = await CreateAccountAsync(director, "Desk cash", "80000");
            var purchase = await CreatePurchaseAsync(director, supplier.Id, "60000");
            var issued = await IssueAsync(director, employee.Id, cash.Id, "50000");
            await ApplyAsync(director, issued.AdvanceId, purchase.Id, "50000");
            var key = Guid.NewGuid();
            fixture.Factory.PersonalContributionFault.FailAfterContribution = 1;
            await AuthClient.AssertErrorAsync(
                await PostConfirmAsync(director, employee.Id, purchase.Id, "10000", key),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            Assert.Equal(0, await CountContributionsAsync());
            Assert.Equal(0, await CountReimbursementsAsync());
            Assert.Equal("10000", (await ReadPurchaseAsync(director, purchase.Id)).RemainingAmount);
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
            Assert.Equal(1, await CountMovementsAsync(cash.Id));
            await AssertUnmatchedContributionCannotCommitAsync(employee.Id, purchase.Id, await ObligationIdAsync(purchase.Id), await ActorIdAsync("director"));

            fixture.Factory.PersonalContributionFault.Clear();
            var confirmed = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", key);
            var recovered = await director.GetFromJsonAsync<ContributionRow>(
                $"/api/finance/personal-contributions/recoveries/{key}",
                TestContext.Current.CancellationToken);
            var replay = await ConfirmAsync(director, employee.Id, purchase.Id, "10000", key);
            Assert.Equal(confirmed.ContributionId, recovered!.ContributionId);
            Assert.Equal(confirmed.ReimbursementId, recovered.ReimbursementId);
            Assert.Equal(confirmed.ContributionId, replay.ContributionId);
            Assert.Equal(confirmed.ReimbursementId, replay.ReimbursementId);
            Assert.Equal("0", recovered.PayableRemaining);
            Assert.Equal("10000", recovered.ReimbursementDue);
            Assert.Equal(1, await CountContributionsAsync());
            Assert.Equal(1, await CountReimbursementsAsync());
            Assert.Equal("30000", (await ReadAccountAsync(director, cash.Id)).Balance);
        }
        finally
        {
            fixture.Factory.PersonalContributionFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task EmployeeLookup_UsesConfirmationAuthority_AndReturnsOnlyTheName()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var active = await CreateEmployeeAsync(director, "Nareh Buyer", "ZZ", "teal");
        var inactive = await AuthClient.PostAsync(director, "/api/people/employees", new { fullName = "Inactive Buyer", initials = "IB", avatarColor = "teal", isActive = false });
        Assert.Equal(HttpStatusCode.Created, inactive.StatusCode);
        var other = await CreateEmployeeAsync(director, "Other Buyer", "OB", "teal");
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        Guid Code(string code) => permissions.Single(permission => permission.Code == code).Id;
        var advanceRole = await CreateRoleAsync(director, "Lookup advance", [
            Code(PermissionCatalog.RecordExpenseAdvancesCode),
            Code(PermissionCatalog.ApplyExpenseAdvancesCode),
            Code(PermissionCatalog.ViewAccountsCode),
            Code(PermissionCatalog.ViewEmployeeMoneyCode),
            Code(PermissionCatalog.RecordPurchasesCode),
        ]);
        var grantedRole = await CreateRoleAsync(director, "Lookup grant", [
            Code(PermissionCatalog.ConfirmPersonalContributionsCode),
            Code(PermissionCatalog.ViewEmployeeMoneyCode),
            Code(PermissionCatalog.RecordPurchasesCode),
        ]);
        var readerRole = await CreateRoleAsync(director, "Lookup reader", [
            Code(PermissionCatalog.RecordPurchasesCode),
            Code(PermissionCatalog.ViewWorkCode),
        ]);
        await CreateUserAsync(director, "lookup-advance", [advanceRole]);
        await CreateUserAsync(director, "lookup-grant", [grantedRole]);
        await CreateUserAsync(director, "lookup-reader", [readerRole]);
        using var advance = await SignedInAsync("lookup-advance");
        using var granted = await SignedInAsync("lookup-grant");
        using var reader = await SignedInAsync("lookup-reader");

        var advanceDenied = await advance.GetAsync("/api/finance/personal-contributions/employees?page=1&pageSize=50", TestContext.Current.CancellationToken);
        var advanceBody = await advanceDenied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, advanceDenied.StatusCode);
        Assert.DoesNotContain("Nareh Buyer", advanceBody, StringComparison.Ordinal);
        var grantedDenied = await granted.GetAsync("/api/finance/personal-contributions/employees?search=Nareh&page=1&pageSize=50", TestContext.Current.CancellationToken);
        var grantedBody = await grantedDenied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, grantedDenied.StatusCode);
        Assert.DoesNotContain(active.Id.ToString(), grantedBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Nareh Buyer", grantedBody, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/finance/personal-contributions/employees?page=1&pageSize=50", TestContext.Current.CancellationToken)).StatusCode);

        await RemoveGrantAsync(await DirectorRoleIdAsync(), PermissionCatalog.ViewAccountsCode);
        var choices = await director.GetStringAsync("/api/finance/personal-contributions/employees?search=Buyer&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains(active.Id.ToString(), choices, StringComparison.Ordinal);
        Assert.Contains("Nareh Buyer", choices, StringComparison.Ordinal);
        Assert.Contains(other.Id.ToString(), choices, StringComparison.Ordinal);
        Assert.Contains("\"total\":2", choices, StringComparison.Ordinal);
        Assert.DoesNotContain("Inactive Buyer", choices, StringComparison.Ordinal);
        Assert.DoesNotContain("initials", choices, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("avatarColor", choices, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"ZZ\"", choices, StringComparison.Ordinal);
        Assert.DoesNotContain("accountId", choices, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("userId", choices, StringComparison.OrdinalIgnoreCase);
        var second = await director.GetStringAsync("/api/finance/personal-contributions/employees?search=Buyer&page=2&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("\"total\":2", second, StringComparison.Ordinal);
        Assert.Contains("\"items\":[]", second, StringComparison.Ordinal);
        var named = await director.GetStringAsync("/api/finance/personal-contributions/employees?search=Nareh&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("Nareh Buyer", named, StringComparison.Ordinal);
        Assert.DoesNotContain("Other Buyer", named, StringComparison.Ordinal);
        Assert.Equal(0, await CountContributionsAsync());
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

    private static async Task InsertContributionAsync(
        LithographDbContext db,
        Guid employeeId,
        Guid purchaseId,
        Guid obligationId,
        decimal amount,
        Guid actorId)
    {
        var contributionId = Guid.NewGuid();
        var recordedAt = DateTimeOffset.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.personal_contributions
                (id, employee_id, purchase_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({contributionId}, {employeeId}, {purchaseId}, {obligationId}, {amount}, {"AMD"}, {actorId}, {Guid.NewGuid()}, {recordedAt})
            """,
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.approved_reimbursements
                (id, contribution_id, employee_id, amount, currency, actor_user_id, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {contributionId}, {employeeId}, {amount}, {"AMD"}, {actorId}, {recordedAt})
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

    private async Task AssertUnmatchedContributionCannotCommitAsync(Guid employeeId, Guid purchaseId, Guid obligationId, Guid actorId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.personal_contributions
                (id, employee_id, purchase_id, obligation_id, amount, currency, actor_user_id, idempotency_key, recorded_at)
            VALUES
                ({Guid.NewGuid()}, {employeeId}, {purchaseId}, {obligationId}, {10000m}, {"AMD"}, {actorId}, {Guid.NewGuid()}, {DateTimeOffset.UtcNow})
            """,
            TestContext.Current.CancellationToken);
        var failed = await Assert.ThrowsAnyAsync<Exception>(() => transaction.CommitAsync(TestContext.Current.CancellationToken));
        Assert.Contains(PersonalContributionRules.AgreementMessage, failed.GetBaseException().Message, StringComparison.Ordinal);
        Assert.Equal(0, await CountContributionsAsync());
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

    private async Task<string> AppliedTextAsync(Guid purchaseId)
    {
        var applied = await AppliedOnPayableAsync(await ObligationIdAsync(purchaseId));
        return AccountValidation.FormatWhole(applied);
    }

    private async Task<decimal> CashPositionAsync(Guid accountId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var opening = await db.Accounts.Where(account => account.Id == accountId).Select(account => account.OpeningAmount).SingleAsync(TestContext.Current.CancellationToken);
        var movements = await db.Movements.Where(movement => movement.AccountId == accountId).ToListAsync(TestContext.Current.CancellationToken);
        return opening + movements.Sum(movement => movement.Direction == AccountMovementDirection.In ? movement.Amount : -movement.Amount);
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

    private async Task<int> CountContributionsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.PersonalContributions.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountReimbursementsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ApprovedReimbursements.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Guid> ActorIdAsync(string username)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Users.Where(user => user.Username == username).Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Guid> DirectorRoleIdAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Roles.Where(role => role.IsSystem && role.NormalizedName == DirectorRole.NormalizedName)
            .Select(role => role.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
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

    private async Task AssignRoleAsync(Guid userId, Guid roleId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO access.user_roles (user_id, role_id, assigned_at) VALUES ({userId}, {roleId}, {DateTimeOffset.UtcNow})",
            TestContext.Current.CancellationToken);
    }

    private async Task RemoveRoleAsync(Guid userId, Guid roleId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM access.user_roles WHERE user_id = {userId} AND role_id = {roleId}",
            TestContext.Current.CancellationToken);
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
            null,
            new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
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
            null,
            new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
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

    private static async Task<IssueRow> IssueAsync(
        HttpClient client, Guid employeeId, Guid accountId, string amount, string businessOn = "2026-11-28")
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/expense-advances", new
        {
            idempotencyKey = Guid.NewGuid(),
            employeeId,
            accountId,
            amount,
            businessOn,
        });
        return await ReadAsync<IssueRow>(response);
    }

    private static async Task<ApplyRow> ApplyAsync(HttpClient client, Guid advanceId, Guid purchaseId, string amount)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/expense-advances/applications", new
        {
            idempotencyKey = Guid.NewGuid(),
            advanceId,
            purchaseId,
            amount,
        });
        return await ReadAsync<ApplyRow>(response);
    }

    private static Task<HttpResponseMessage> PostConfirmAsync(HttpClient client, Guid employeeId, Guid purchaseId, string amount, Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/personal-contributions", new
        {
            idempotencyKey = key,
            employeeId,
            purchaseId,
            amount,
        });

    private static async Task<ContributionRow> ConfirmAsync(HttpClient client, Guid employeeId, Guid purchaseId, string amount, Guid key)
    {
        var response = await PostConfirmAsync(client, employeeId, purchaseId, amount, key);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, json);
        var body = System.Text.Json.JsonSerializer.Deserialize<ContributionRow>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        return body with { Raw = json };
    }

    private static Task<HttpResponseMessage> PostCorrectionAsync(HttpClient client, Guid purchaseId, string supplierTotal) =>
        AuthClient.PostAsync(client, $"/api/purchasing/purchases/{purchaseId}/corrections", new
        {
            supplierTotal,
            taxState = PurchaseRules.Unconfirmed,
            recoverableAmount = (string?)null,
            reason = "Reduce below the personal contribution.",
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

    private sealed record PurchaseRow(
        Guid Id,
        string SupplierTotal,
        string ActualCost,
        string AppliedAmount,
        string RemainingAmount,
        IReadOnlyList<PaymentLine> Payments,
        IReadOnlyList<AdvanceLine> AdvanceApplications);

    private sealed record PaymentLine(Guid Id);

    private sealed record AdvanceLine(Guid Id);

    private sealed record IssueRow(Guid AdvanceId);

    private sealed record ApplyRow(string Held, string PayableRemaining);

    private sealed record BalanceRow(string Held);

    private sealed record AdvanceRow(Guid Id);

    private sealed record ContributionRow(
        Guid ContributionId,
        Guid ReimbursementId,
        Guid EmployeeId,
        string Amount,
        string PayableRemaining,
        string ReimbursementDue)
    {
        public string Raw { get; init; } = string.Empty;
    }

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id);
}
