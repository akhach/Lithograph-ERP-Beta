using System.Data;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task Settlement_CompletesTheHundredFiftyThousandOrderOnlyAfterTheFinalAllocation()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Catalog poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            Assert.Equal(SettlementStates.Outstanding, priced.SettlementState);
            Assert.Equal(150_000m, priced.AgreedPrice!.Amount);
            Assert.Equal(150_000m, priced.Receivable!.Amount);
            Assert.NotEqual(DerivedWorkStatus.Completed, priced.DerivedStatus);

            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var cashReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "30000", obligation, "30000", Guid.NewGuid()));
            var bankReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "50000", obligation, "50000", Guid.NewGuid()));
            Assert.Equal("30000", cashReceipt.AllocatedAmount);
            Assert.Equal("0", cashReceipt.UnappliedAmount);
            Assert.Equal("50000", bankReceipt.AllocatedAmount);
            Assert.Equal(80_000m, await AllocatedNetAsync(obligation));
            Assert.Equal(2, await FinanceCountAsync("finance.movements"));
            var partial = await ReadPricedOrderAsync(director, order.Id);
            Assert.Equal(SettlementStates.Outstanding, partial.SettlementState);
            Assert.Equal(150_000m, partial.AgreedPrice!.Amount);
            Assert.Equal(150_000m, partial.Receivable!.Amount);
            Assert.NotEqual(DerivedWorkStatus.Completed, partial.DerivedStatus);
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(director, order.Id, 1, priced.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Below the receipts", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(150_000m, (await ReadPricedOrderAsync(director, order.Id)).AgreedPrice!.Amount);

            var finished = await FinishOrderAsync(director, order.Id, priced.Version, "The print is done.");
            Assert.NotNull(finished.WorkFinishedAt);
            Assert.Equal(SettlementStates.Outstanding, finished.SettlementState);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, finished.DerivedStatus);
            var awaiting = await HistoryAsync(director, "company", company.Id, "company", "Catalog poster");
            Assert.Contains(awaiting.Items, item => item.Id == order.Id && item.DerivedStatus == DerivedWorkStatus.AwaitingPayment);

            var finalKey = Guid.NewGuid();
            var finalReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "70000", obligation, "70000", finalKey));
            var replay = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "70000", obligation, "70000", finalKey));
            Assert.Equal(finalReceipt.Id, replay.Id);
            Assert.Equal(3, await FinanceCountAsync("finance.movements"));
            Assert.Equal(150_000m, await AllocatedNetAsync(obligation));
            var completed = await ReadPricedOrderAsync(director, order.Id);
            Assert.NotNull(completed.WorkFinishedAt);
            Assert.Equal(SettlementStates.Settled, completed.SettlementState);
            Assert.Equal(DerivedWorkStatus.Completed, completed.DerivedStatus);
            Assert.Equal(150_000m, completed.AgreedPrice!.Amount);
            Assert.Equal(150_000m, completed.Receivable!.Amount);
            var paidHistory = await HistoryAsync(director, "company", company.Id, "company", "Catalog poster");
            Assert.Contains(paidHistory.Items, item => item.Id == order.Id && item.DerivedStatus == DerivedWorkStatus.Completed);

            var warningKey = Guid.NewGuid();
            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(director, finalReceipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", warningKey, false),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            var stillCompleted = await ReadPricedOrderAsync(director, order.Id);
            Assert.NotNull(stillCompleted.WorkFinishedAt);
            Assert.Equal(DerivedWorkStatus.Completed, stillCompleted.DerivedStatus);
            var voided = await PostCorrectionAsync(director, finalReceipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", warningKey, true);
            Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
            var outstandingAgain = await ReadPricedOrderAsync(director, order.Id);
            Assert.NotNull(outstandingAgain.WorkFinishedAt);
            Assert.Equal(SettlementStates.Outstanding, outstandingAgain.SettlementState);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, outstandingAgain.DerivedStatus);
            Assert.Equal(80_000m, await AllocatedNetAsync(obligation));

            var restored = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "70000", obligation, "70000", Guid.NewGuid()));
            Assert.Equal(DerivedWorkStatus.Completed, (await ReadPricedOrderAsync(director, order.Id)).DerivedStatus);
            var movements = await FinanceCountAsync("finance.movements");
            var released = await PostAllocateAsync(director, restored.Id, "release", obligation, "70000", Guid.NewGuid());
            Assert.Equal(HttpStatusCode.OK, released.StatusCode);
            Assert.Equal(movements, await FinanceCountAsync("finance.movements"));
            var afterRelease = await ReadPricedOrderAsync(director, order.Id);
            Assert.NotNull(afterRelease.WorkFinishedAt);
            Assert.Equal(SettlementStates.Outstanding, afterRelease.SettlementState);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, afterRelease.DerivedStatus);
            Assert.Equal(80_000m, await AllocatedNetAsync(obligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Settlement_LeavesUnappliedAndUnfinishedWorkUnsettled()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var advance = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Advance only"));
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var unapplied = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "5000", "Before the price"));
            Assert.Equal("0", unapplied.AllocatedAmount);
            Assert.Equal("5000", unapplied.UnappliedAmount);
            var unpriced = await ReadPricedOrderAsync(director, advance.Id);
            Assert.Null(unpriced.AgreedPrice);
            Assert.Null(unpriced.Receivable);
            Assert.Equal(SettlementStates.NotPriced, unpriced.SettlementState);
            Assert.NotEqual(DerivedWorkStatus.Completed, unpriced.DerivedStatus);

            var open = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Paid and open", workState: WorkStates.InProduction));
            var priced = await AgreeAsync(director, open.Id, 0, open.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{open.Id}");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", obligation, "10000", Guid.NewGuid()));
            var settledOpen = await ReadPricedOrderAsync(director, open.Id);
            Assert.Null(settledOpen.WorkFinishedAt);
            Assert.Equal(WorkStates.InProduction, open.WorkState);
            Assert.Equal(SettlementStates.Settled, settledOpen.SettlementState);
            Assert.Equal(WorkStates.InProduction, settledOpen.DerivedStatus);
            Assert.NotEqual(DerivedWorkStatus.Completed, settledOpen.DerivedStatus);
            Assert.Equal(priced.Version, settledOpen.Version);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Settlement_KeepsProjectReceiptsOffChildren_AndFinishesCancelledChildren()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var blocked = await CreateProjectAsync(director, company.Id, "Blocked catalog", null, null);
            var openChild = await CreateOrderAsync(director, ProjectOrder(blocked.Id, orderType.Id, "Still printing"));
            var doneChild = await CreateOrderAsync(director, ProjectOrder(blocked.Id, orderType.Id, "Cover"));
            await FinishOrderAsync(director, doneChild.Id, doneChild.Version, "Cover is printed.");
            var blockedCurrent = await GetProjectAsync(director, blocked.Id);
            var blockedFinish = await PostReasonAsync(director, $"/api/work/projects/{blocked.Id}/finish", "Too soon", blockedCurrent.Version);
            await AuthClient.AssertErrorAsync(blockedFinish, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Null((await GetProjectAsync(director, blocked.Id)).WorkFinishedAt);

            var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
            var cover = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
            var insert = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Insert"));
            var priced = await AgreeProjectAsync(director, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/projects/{project.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "40000", obligation, "40000", Guid.NewGuid()));
            var childJson = await director.GetStringAsync($"/api/work/orders/{cover.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("not_applicable", childJson, StringComparison.Ordinal);
            Assert.DoesNotContain("receivable", childJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("40000", childJson, StringComparison.Ordinal);
            var childList = await director.GetStringAsync($"/api/work/projects/{project.Id}/orders", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("settlement", childList, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("40000", childList, StringComparison.Ordinal);
            var paidProject = await ReadPricedProjectAsync(director, project.Id);
            Assert.Equal(SettlementStates.Settled, paidProject.SettlementState);
            Assert.Equal(DerivedWorkStatus.Open, paidProject.DerivedStatus);
            Assert.Equal(40_000m, paidProject.AgreedPrice!.Amount);
            var hidden = await ListOrdersAsync(director, "?inProgress=true&groupBy=status&page=1&pageSize=50");
            Assert.DoesNotContain(hidden.Groups!.SelectMany(group => group.Items), item => item.Id == project.Id);
            var listed = await director.GetFromJsonAsync<SettlementProjectPage>($"/api/work/projects?search={Uri.EscapeDataString("Spring catalog")}", TestContext.Current.CancellationToken);
            var listedProject = Assert.Single(listed!.Items, item => item.Id == project.Id);
            Assert.Equal(SettlementStates.Settled, listedProject.SettlementState);
            Assert.Equal(DerivedWorkStatus.Open, listedProject.DerivedStatus);

            await FinishOrderAsync(director, cover.Id, cover.Version, "Cover is printed.");
            var cancelledInsert = await CancelOrderAsync(director, insert.Id, insert.Version, "The client dropped the insert.");
            var finishVersion = (await GetProjectAsync(director, project.Id)).Version;
            var finishedProject = await FinishProjectAsync(director, project.Id, finishVersion, "The catalog is done.");
            Assert.NotNull(finishedProject.WorkFinishedAt);
            Assert.NotNull(cancelledInsert.CancelledAt);
            var unchanged = await ReadPricedProjectAsync(director, project.Id);
            Assert.Equal(40_000m, unchanged.AgreedPrice!.Amount);
            Assert.Equal(40_000m, unchanged.Receivable!.Amount);
            Assert.Equal(SettlementStates.Settled, unchanged.SettlementState);
            Assert.Equal(DerivedWorkStatus.Completed, unchanged.DerivedStatus);
            Assert.Equal(SettlementStates.NotApplicable, (await GetOrderAsync(director, cover.Id)).SettlementState);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Settlement_DoesNotTreatAPendingCancellationRemainderAsSettled()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var owing = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Still owed"));
            var owingPrice = await AgreeAsync(director, owing.Id, 0, owing.Version, 20_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var owingObligation = await ObligationIdAsync(director, $"/api/work/orders/{owing.Id}");
            await CancelOrderAsync(director, owing.Id, owingPrice.Version, "The client stopped this order.");
            var pendingDebt = await ReadPricedOrderAsync(director, owing.Id);
            Assert.Equal(DerivedWorkStatus.Cancelled, pendingDebt.DerivedStatus);
            Assert.Equal(SettlementStates.Outstanding, pendingDebt.SettlementState);
            Assert.Equal(20_000m, pendingDebt.Receivable!.Amount);
            Assert.Equal(FinanceRules.CancellationPending, pendingDebt.Receivable.CancellationTreatment);
            var parked = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "20000", "Held"));
            Assert.Equal("20000", parked.UnappliedAmount);
            await AuthClient.AssertErrorAsync(
                await PostAllocateAsync(director, parked.Id, "allocate", owingObligation, "20000", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(0m, await AllocatedNetAsync(owingObligation));

            var paid = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Paid then stopped"));
            var paidPrice = await AgreeAsync(director, paid.Id, 0, paid.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var paidObligation = await ObligationIdAsync(director, $"/api/work/orders/{paid.Id}");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "10000", paidObligation, "10000", Guid.NewGuid()));
            await CancelOrderAsync(director, paid.Id, paidPrice.Version, "The client stopped this order.");
            var undefined = await ReadPricedOrderAsync(director, paid.Id);
            Assert.Equal(DerivedWorkStatus.Cancelled, undefined.DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, undefined.SettlementState);
            Assert.NotEqual(SettlementStates.Settled, undefined.SettlementState);
            Assert.Equal(10_000m, undefined.Receivable!.Amount);
            Assert.Equal(10_000m, await AllocatedNetAsync(paidObligation));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Settlement_ClassifiesMixedStatesOnLaterPages()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "Batch Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var moment = new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero);
            fixture.Factory.Clock.SetUtc(moment);
            var settledOpen = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Paid and open"));
            var settledPrice = await AgreeAsync(director, settledOpen.Id, 0, settledOpen.Version, 8_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var settledObligation = await ObligationIdAsync(director, $"/api/work/orders/{settledOpen.Id}");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "8000", settledObligation, "8000", Guid.NewGuid()));
            for (var index = 1; index <= 50; index++)
            {
                fixture.Factory.Clock.SetUtc(moment.AddSeconds(index));
                await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, $"Open order {index:000}"));
            }
            fixture.Factory.Clock.SetUtc(moment.AddMinutes(2));

            var due = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Due poster"));
            var duePrice = await AgreeAsync(director, due.Id, 0, due.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await FinishOrderAsync(director, due.Id, duePrice.Version, "Printed.");
            var paid = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Paid poster"));
            var paidPrice = await AgreeAsync(director, paid.Id, 0, paid.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var paidObligation = await ObligationIdAsync(director, $"/api/work/orders/{paid.Id}");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "9000", paidObligation, "9000", Guid.NewGuid()));
            await FinishOrderAsync(director, paid.Id, paidPrice.Version, "Printed.");

            var first = await ListOrdersAsync(director, "?inProgress=true&groupBy=status&page=1&pageSize=50");
            var second = await ListOrdersAsync(director, "?inProgress=true&groupBy=status&page=2&pageSize=50");
            var firstNeeds = first.Groups!.Single(group => group.Id == WorkStates.NeedsClarification);
            var secondNeeds = second.Groups!.Single(group => group.Id == WorkStates.NeedsClarification);
            var awaiting = first.Groups!.Single(group => group.Id == DerivedWorkStatus.AwaitingPayment);
            Assert.Equal(51, firstNeeds.Total);
            Assert.Equal(51, secondNeeds.Total);
            Assert.Equal(50, firstNeeds.Items.Length);
            Assert.Single(secondNeeds.Items);
            Assert.All(firstNeeds.Items, item => Assert.Equal(SettlementStates.NotPriced, item.SettlementState));
            Assert.Equal(settledOpen.Id, secondNeeds.Items[0].Id);
            Assert.Equal(SettlementStates.Settled, secondNeeds.Items[0].SettlementState);
            Assert.Equal(WorkStates.NeedsClarification, secondNeeds.Items[0].DerivedStatus);
            Assert.Equal(1, awaiting.Total);
            Assert.Equal(due.Id, Assert.Single(awaiting.Items).Id);
            Assert.Equal(SettlementStates.Outstanding, awaiting.Items[0].SettlementState);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, awaiting.Items[0].DerivedStatus);
            Assert.DoesNotContain(first.Groups!.SelectMany(group => group.Items), item => item.Id == paid.Id);
            Assert.Equal(first.Total, second.Total);

            var foundPaid = await ListOrdersAsync(director, "?inProgress=false&pageSize=50&search=" + Uri.EscapeDataString("Paid poster"));
            var foundDue = await ListOrdersAsync(director, "?inProgress=false&pageSize=50&search=" + Uri.EscapeDataString("Due poster"));
            var foundOpen = await ListOrdersAsync(director, "?inProgress=true&groupBy=status&pageSize=50&search=" + Uri.EscapeDataString("Open order 001"));
            Assert.Equal(paid.Id, Assert.Single(foundPaid.Items).Id);
            Assert.Equal(SettlementStates.Settled, foundPaid.Items[0].SettlementState);
            Assert.Equal(DerivedWorkStatus.Completed, foundPaid.Items[0].DerivedStatus);
            Assert.Equal(1, foundDue.Total);
            Assert.Equal(SettlementStates.Outstanding, foundDue.Items[0].SettlementState);
            Assert.Equal(1, foundOpen.Total);
            Assert.Equal(SettlementStates.NotPriced, Shown(foundOpen)[0].SettlementState);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Settlement_OmitsAmountsByPermission()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Restricted poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Hidden drawer", "cash");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "30000", obligation, "30000", Guid.NewGuid()));
            await FinishOrderAsync(director, order.Id, priced.Version, "Printed.");

            var viewWork = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
            var viewMoney = await PermissionIdAsync(director, PermissionCatalog.ViewCustomerMoneyCode);
            var viewAccounts = await PermissionIdAsync(director, PermissionCatalog.ViewAccountsCode);
            await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Work viewer", [viewWork])]);
            await CreateUserAsync(director, "cashier", [await CreateRoleAsync(director, "Customer money", [viewMoney])]);
            await CreateUserAsync(director, "bookkeeper", [await CreateRoleAsync(director, "Account viewer", [viewAccounts])]);

            using var viewer = await SignedInAsync("viewer");
            var workJson = await viewer.GetStringAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("outstanding", workJson, StringComparison.Ordinal);
            Assert.Contains("awaiting_payment", workJson, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", workJson, StringComparison.Ordinal);
            Assert.DoesNotContain("30000", workJson, StringComparison.Ordinal);
            Assert.DoesNotContain("agreedPrice", workJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("receivable", workJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Hidden drawer", workJson, StringComparison.Ordinal);
            var listJson = await viewer.GetStringAsync("/api/work/orders?inProgress=true&groupBy=status&page=1&pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("outstanding", listJson, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", listJson, StringComparison.Ordinal);
            Assert.DoesNotContain("agreedTotal", listJson, StringComparison.OrdinalIgnoreCase);
            var hiddenReceipt = await viewer.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(hiddenReceipt, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

            using var cashier = await SignedInAsync("cashier");
            var noOrder = await cashier.GetAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(noOrder, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var moneyJson = await cashier.GetStringAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("30000", moneyJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Hidden drawer", moneyJson, StringComparison.Ordinal);
            Assert.DoesNotContain(cash.ToString(), moneyJson, StringComparison.OrdinalIgnoreCase);

            using var bookkeeper = await SignedInAsync("bookkeeper");
            var noWork = await bookkeeper.GetAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
            await AuthClient.AssertErrorAsync(noWork, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            var accountJson = await bookkeeper.GetStringAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("Hidden drawer", accountJson, StringComparison.Ordinal);
            Assert.Contains("30000", accountJson, StringComparison.Ordinal);
            Assert.Contains("\"effect\":\"Customer receipt\"", accountJson, StringComparison.Ordinal);
            Assert.Contains("\"unappliedAmount\":null", accountJson, StringComparison.Ordinal);
            Assert.Contains("\"allocatedAmount\":null", accountJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", accountJson, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", accountJson, StringComparison.Ordinal);
            Assert.DoesNotContain("Restricted poster", accountJson, StringComparison.Ordinal);
            var listed = await bookkeeper.GetStringAsync("/api/finance/receipts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.Contains("\"effect\":\"Customer receipt\"", listed, StringComparison.Ordinal);
            Assert.Contains("\"unappliedAmount\":null", listed, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", listed, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", listed, StringComparison.Ordinal);
            var history = await bookkeeper.GetStringAsync($"/api/finance/accounts/{cash}/history", TestContext.Current.CancellationToken);
            Assert.Contains("Customer receipt", history, StringComparison.Ordinal);
            Assert.DoesNotContain("Unapplied", history, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", history, StringComparison.Ordinal);
            Assert.DoesNotContain("Restricted poster", history, StringComparison.Ordinal);
            var recovery = await bookkeeper.GetAsync($"/api/finance/receipts/recoveries/{Guid.NewGuid()}", TestContext.Current.CancellationToken);
            var recoveryBody = await recovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, recovery.StatusCode);
            Assert.DoesNotContain("Unapplied", recoveryBody, StringComparison.Ordinal);
            Assert.DoesNotContain("30000", recoveryBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", recoveryBody, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task AllocationOverflow_RejectsCompetingDatabaseTransactions()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var wide = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Wide receivable"));
            await AgreeAsync(director, wide.Id, 0, wide.Version, 200m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var wideObligation = await ObligationIdAsync(director, $"/api/work/orders/{wide.Id}");
            var smallReceipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "Small receipt"));
            var narrow = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Narrow receivable"));
            await AgreeAsync(director, narrow.Id, 0, narrow.Version, 100m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var narrowObligation = await ObligationIdAsync(director, $"/api/work/orders/{narrow.Id}");
            var largeReceipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "200", "Large receipt"));

            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var actorId = await db.Users.AsNoTracking()
                .Where(user => user.Username == "director")
                .Select(user => user.Id)
                .SingleAsync(TestContext.Current.CancellationToken);

            var receiptRace = await CompeteAsync(actorId, smallReceipt.Id, wideObligation, 100m, lockFirst: true);
            Assert.Single(receiptRace, result => result is null);
            Assert.Contains(receiptRace, result => result is not null && result.Contains("Receipt allocations exceed the receipt.", StringComparison.Ordinal));
            Assert.Equal(100m, await AllocatedNetAsync(wideObligation));

            var obligationRace = await CompeteAsync(actorId, largeReceipt.Id, narrowObligation, 100m, lockFirst: true);
            Assert.Single(obligationRace, result => result is null);
            Assert.Contains(obligationRace, result => result is not null && result.Contains("Receivable allocations exceed the obligation.", StringComparison.Ordinal));
            Assert.Equal(100m, await AllocatedNetAsync(narrowObligation));

            var unlockedOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Unlocked race"));
            await AgreeAsync(director, unlockedOrder.Id, 0, unlockedOrder.Version, 100m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var unlockedObligation = await ObligationIdAsync(director, $"/api/work/orders/{unlockedOrder.Id}");
            var unlockedReceipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100", "Unlocked receipt"));
            var unlockedRace = await CompeteAsync(actorId, unlockedReceipt.Id, unlockedObligation, 100m, lockFirst: false);
            Assert.Single(unlockedRace, result => result is null);
            Assert.Contains(
                unlockedRace,
                result => result is not null && (result.Contains("exceed", StringComparison.Ordinal) || result.Contains("could not serialize access", StringComparison.Ordinal)));
            Assert.DoesNotContain(unlockedRace, result => result is not null && result.Contains("deadlock detected", StringComparison.Ordinal));
            Assert.Equal(100m, await AllocatedNetAsync(unlockedObligation));
            Assert.Equal(3, await FinanceCountAsync("finance.movements"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<string?[]> CompeteAsync(Guid actorId, Guid receiptId, Guid obligationId, decimal delta, bool lockFirst)
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        async Task<string?> InsertAsync()
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, TestContext.Current.CancellationToken);
            if (Interlocked.Increment(ref started) == 2)
            {
                ready.TrySetResult();
            }

            await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
            if (lockFirst)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE finance.allocation_serial SET epoch = epoch + 1 WHERE subject_kind = 'receipt' AND subject_id = {receiptId}",
                    TestContext.Current.CancellationToken);
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE finance.obligations SET allocation_epoch = allocation_epoch + 1 WHERE id = {obligationId}",
                    TestContext.Current.CancellationToken);
            }

            var id = Guid.NewGuid();
            var key = Guid.NewGuid();
            var recorded = DateTimeOffset.UtcNow;
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({id}, {receiptId}, {obligationId}, {"allocate"}, {delta}, {actorId}, {key}, {recorded})
                """,
                TestContext.Current.CancellationToken);
            try
            {
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
                return null;
            }
            catch (Exception exception)
            {
                return ExceptionText(exception);
            }
        }

        return await Task.WhenAll(InsertAsync(), InsertAsync());
    }

    private static string ExceptionText(Exception exception)
    {
        var text = exception.Message;
        for (var inner = exception.InnerException; inner is not null; inner = inner.InnerException)
        {
            text += " " + inner.Message;
        }

        return text;
    }

    private async Task<decimal> AllocatedNetAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligationId)
            .SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m;
    }

    private static async Task<PricedOrder> ReadPricedOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<PricedOrder>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<PricedProject> ReadPricedProjectAsync(HttpClient client, Guid projectId) =>
        (await client.GetFromJsonAsync<PricedProject>($"/api/work/projects/{projectId}", TestContext.Current.CancellationToken))!;

    private sealed record SettlementProjectPage(SettlementProjectItem[] Items);

    private sealed record SettlementProjectItem(Guid Id, string DerivedStatus, string SettlementState);
}
