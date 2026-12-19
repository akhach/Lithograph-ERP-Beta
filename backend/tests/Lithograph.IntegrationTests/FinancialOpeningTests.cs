using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    private const string OpeningPath = "/api/finance/opening";

    private async Task<OpeningDraft> OpeningExample(HttpClient client)
    {
        var customer = await CreateCompanyAsync(client, "Poster client", true);
        var supplierResponse = await AuthClient.PostAsync(client, "/api/partners/companies",
            new { name = "Board supplier", isClient = false, isSupplier = true, stage = "established", isActive = true },
            headers: Key(Guid.NewGuid()));
        var supplier = (await supplierResponse.Content.ReadFromJsonAsync<CompanyBody>(TestContext.Current.CancellationToken))!;
        var type = await CreateOrderTypeAsync(client, "Brochure", true);
        var order = await CreateOrderAsync(client, StandaloneOrder(customer.Id, "company", type.Id, "Poster"));
        var project = await CreateProjectAsync(client, customer.Id, "Season launch", [], null);
        var day = new DateOnly(2026, 10, 10);
        return new OpeningDraft(day.AddDays(5),
            [new("Desk count", "Desk", "cash", 300000), new("Bank statement", "City", "bank", 1200000)],
            [
                new("Poster contract", day, order.Id, false, order.Version, "company", customer.Id, 150000,
                    AgreedPriceRules.IncludesTax, [new("Poster deposit", day, 100000)]),
                new("Season contract", day, project.Id, true, project.Version, "company", customer.Id, 800000,
                    AgreedPriceRules.IncludesTax, [new("Season deposit", day, 500000)]),
            ],
            [new("Board invoice", new PurchaseInput(supplier.Id, day, "confirmed", "40000",
                [new("Board", "sheet", "per sheet", "100", "2400", "240000", false, null)]),
                [new(null, "order", order.Id, null, null, "200000")], [new("Board paid", day, 150000)])],
            [
                new("Prior client invoice", day, "customerDebt", "company", customer.Id, 90000),
                new("Client deposit", day, "customerAdvance", "company", customer.Id, 40000),
                new("Prior supplier invoice", day, "supplierDebt", "company", supplier.Id, 60000),
                new("Supplier deposit", day, "supplierAdvance", "company", supplier.Id, 20000),
            ], [], []);
    }

    private static async Task<OpeningReview> OpeningResult(HttpResponseMessage response)
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(ct));
        return (await response.Content.ReadFromJsonAsync<OpeningReview>(ct))!;
    }

    private static Task<HttpResponseMessage> SaveDraft(HttpClient client, OpeningDraft draft, int expected) =>
        AuthClient.PostAsync(client, OpeningPath + "/draft", new SaveOpening(Guid.NewGuid(), expected, draft));

    private static Task<HttpResponseMessage> OpeningPayment(HttpClient client, Guid owner, Guid account, string amount) =>
        AuthClient.PostAsync(client, "/api/finance/supplier-payments", new
        {
            idempotencyKey = Guid.NewGuid(), purchaseId = owner, accountId = account, amount, businessOn = AllocationDay,
        });

    [Fact]
    public async Task FinancialOpening_ReviewConfirmAndSettleWithoutReplayingHistory()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await OpeningExample(client);
        var review = await OpeningResult(await SaveDraft(client, draft, 0));
        Assert.Equal(new OpeningTotals(300000, 1200000, 950000, 600000, 440000, 40000,
            240000, 200000, 200000, 150000, 150000, 20000), review.Totals);
        Assert.Equal(0, await FinanceCountAsync("finance.accounts"));
        var blocked = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(), name = "Other", kind = "cash", currency = "AMD",
            openingAmount = "0", openingOn = "2026-10-10",
        });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        await OpeningResult(await SaveDraft(client, draft, 1));
        var confirm = new ConfirmOpening(Guid.NewGuid(), 2, true);
        Task<HttpResponseMessage> Confirm(ConfirmOpening c) => AuthClient.PostAsync(client, OpeningPath + "/confirm", c);
        Assert.Equal(HttpStatusCode.Conflict, (await Confirm(confirm with { ExpectedRevision = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Confirm(confirm with { Confirm = false })).StatusCode);
        var posted = await OpeningResult(await Confirm(confirm));
        Assert.Equal("completed", posted.Stage);
        Assert.Equal(3, (await OpeningResult(await Confirm(confirm))).Revision);
        Assert.Equal(HttpStatusCode.Conflict, (await Confirm(confirm with { IdempotencyKey = Guid.NewGuid() })).StatusCode);
        Assert.Equal(0, await MovementCountAsync());
        Assert.Equal("300000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal("1200000", await AccountBalanceAsync(client, "City"));
        var bank = posted.Positions.Single(p => p.Reference == "Bank statement").SourceId;
        var project = posted.Documents.Single(p => p.Reference == "Season contract");
        Assert.Equal(300000, project.Remaining);
        var sale = draft.Sales[1];
        foreach (var amount in new[] { "100000", "200000" })
        {
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(client, bank, sale.CustomerId, amount,
                project.ObligationId, amount, Guid.NewGuid()));
            Assert.Equal(amount == "100000" ? SettlementStates.Outstanding : SettlementStates.Settled,
                (await GetProjectAsync(client, project.OwnerId)).SettlementState);
        }
        var credit = posted.Positions.Single(p => p.Kind == "customerAdvance");
        var debt = posted.Positions.Single(p => p.Kind == "customerDebt");
        await ReadReceiptAsync(await PostAllocateAsync(client, credit.SourceId, "allocate", debt.ObligationId!.Value, "40000", Guid.NewGuid()));
        var purchase = posted.Documents.Single(p => p.Reference == "Board invoice");
        Assert.Equal(90000, purchase.Remaining);
        var advance = posted.Positions.Single(p => p.Kind == "supplierAdvance");
        var applied = await AuthClient.PostAsync(client, "/api/finance/supplier-advance-applications",
            new { idempotencyKey = Guid.NewGuid(), advanceId = advance.SourceId, purchaseId = purchase.OwnerId, amount = "20000" });
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(2, await MovementCountAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await OpeningPayment(client, purchase.OwnerId, bank, "70001")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await OpeningPayment(client, purchase.OwnerId, bank, "70000")).StatusCode);
        var supplierDebt = posted.Positions.Single(p => p.Kind == "supplierDebt");
        Assert.Equal(HttpStatusCode.OK, (await OpeningPayment(client, supplierDebt.SourceId, bank, "30000")).StatusCode);
        var current = await OpeningResult(await client.GetAsync(OpeningPath, TestContext.Current.CancellationToken));
        Assert.Equal(50000m, current.Positions.Single(p => p.Kind == "customerDebt").Remaining);
        Assert.Equal(30000m, current.Positions.Single(p => p.Kind == "supplierDebt").Remaining);
        Assert.Equal(0, current.Documents.Single(p => p.OwnerId == purchase.OwnerId).Remaining);
        Assert.Equal("1400000", await AccountBalanceAsync(client, "City"));
        Assert.Equal(4, await MovementCountAsync());
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(200000, (await db.Purchases.SingleAsync(TestContext.Current.CancellationToken)).ActualCost);
        Assert.Equal(200000, (await db.CostAllocationVersions.SingleAsync(TestContext.Current.CancellationToken)).Amount);
        Assert.Equal(800000, (await db.AgreedPriceVersions.SingleAsync(v => v.ProjectId == project.OwnerId, TestContext.Current.CancellationToken)).Amount);
        foreach (var (entry, amount) in new[] { (credit, 1m), (supplierDebt, 29999m), (advance, 19000m),
            (posted.Positions.Single(p => p.Kind == "supplierPayment"), 150001m) })
            Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, OpeningPath + "/corrections",
                new CorrectOpening(Guid.NewGuid(), current.Revision, entry.FactId, amount, "Review source", true))).StatusCode);
    }

    [Fact]
    public async Task FinancialOpening_CorrectionAndCreditReleaseKeepHistory()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var d = await OpeningExample(client);
        await OpeningResult(await SaveDraft(client, d, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var payment = posted.Positions.Single(p => p.Reference == "Poster deposit");
        var request = new CorrectOpening(Guid.NewGuid(), 2, payment.FactId, 110000, "Rechecked payment reference", true);
        Task<HttpResponseMessage> Correct(CorrectOpening c) => AuthClient.PostAsync(client, OpeningPath + "/corrections", c);
        Assert.Equal(HttpStatusCode.BadRequest, (await Correct(request with { Reason = "" })).StatusCode);
        var updated = await OpeningResult(await Correct(request));
        Assert.Equal(3, (await OpeningResult(await Correct(request))).Revision);
        Assert.Equal(100000, updated.History[1].Entries.Single(f => f.FactId == payment.FactId).Amount);
        Assert.Equal(payment.FactId, updated.History[2].Entries.Single().PreviousId);
        Assert.Equal(HttpStatusCode.Conflict, (await Correct(request with { IdempotencyKey = Guid.NewGuid(), ExpectedRevision = 3 })).StatusCode);
        var order = await GetOrderAsync(client, d.Sales[0].OwnerId);
        var plan = await PreviewOrderAsync(client, order.Id, 1, order.Version, 90000, "Reduce poster price");
        Assert.Equal(20000, plan.ExcessAmount);
        Assert.Null(Assert.Single(plan.Releases).AccountName);
        await AgreeFromAsync(await PostPriceAsync(client, order.Id, 1, order.Version, 90000, "AMD",
            AgreedPriceRules.IncludesTax, "Reduce poster price", Guid.NewGuid(), plan.Confirmation));
        Assert.Equal(SettlementStates.Settled, (await GetOrderAsync(client, order.Id)).SettlementState);
        var cash = posted.Positions.Single(p => p.Reference == "Desk count");
        var correction = request with { IdempotencyKey = Guid.NewGuid(), ExpectedRevision = 3, FactId = cash.FactId, Amount = 299000 };
        var after = await OpeningResult(await Correct(correction));
        Assert.Equal(20000m, after.Positions.Single(p => p.SourceId == payment.SourceId).Remaining);
        Assert.Equal("299000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal(0, await MovementCountAsync());
    }

    [Fact]
    public async Task FinancialOpening_DirectorOnlyAndNoSecondStart()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var draft = await OpeningExample(director);
        var role = await CreateRoleAsync(director, "Account managers", [
            await PermissionIdAsync(director, PermissionCatalog.ViewAccountsCode),
            await PermissionIdAsync(director, PermissionCatalog.ManageAccountsCode)]);
        await CreateUserAsync(director, "cashmanager", [role]);
        using var manager = await SignedInAsync("cashmanager");
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveDraft(manager, draft, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(OpeningPath, TestContext.Current.CancellationToken)).StatusCode);
        var original = new SaveOpening(Guid.NewGuid(), 0, draft);
        await OpeningResult(await AuthClient.PostAsync(director, OpeningPath + "/draft", original));
        var changed = original with { Draft = draft with { Sales = [] } };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AuthClient.PostAsync(director, OpeningPath + "/draft", changed)).StatusCode);
        var confirmed = await OpeningResult(await AuthClient.PostAsync(director, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var source = confirmed.Positions.Single(p => p.Kind == "customerAdvance").SourceId;
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync($"/api/finance/receipts/{source}", ct)).StatusCode);
        Assert.DoesNotContain(source.ToString(), await manager.GetStringAsync("/api/finance/receipts", ct), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Conflict, (await SaveDraft(director, draft, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthClient.PostAsync(manager, OpeningPath + "/corrections",
            new CorrectOpening(Guid.NewGuid(), 2, confirmed.Positions[0].FactId, 0, "Wrong count", true))).StatusCode);
    }

    [Fact]
    public async Task FinancialOpening_SettlementChoicesRespectWorkAndPaymentAccess()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await OpeningExample(client);
        await OpeningResult(await SaveDraft(client, draft, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var credit = Source(posted, "Client deposit").SourceId;
        var independent = Source(posted, "Prior client invoice").ObligationId!.Value;
        await ReadReceiptAsync(await PostAllocateAsync(client, credit, "allocate", independent, "40000", Guid.NewGuid()));
        const string choices = "/api/finance/receipts/obligations?";
        var initial = choices + $"customerKind=company&customerId={draft.Sales[0].CustomerId}";
        var subsequent = choices + $"receiptId={credit}";
        var money = await PermissionIdAsync(client, PermissionCatalog.ViewCustomerMoneyCode);
        var accounts = await PermissionIdAsync(client, PermissionCatalog.ViewAccountsCode);
        var pay = await PermissionIdAsync(client, PermissionCatalog.RecordSupplierPaymentsCode);
        var read = await PermissionIdAsync(client, PermissionCatalog.ViewActualCostCode);
        await CreateUserAsync(client, "money", [await CreateRoleAsync(client, "Money", [money])]);
        await CreateUserAsync(client, "desk", [await CreateRoleAsync(client, "Desk", [accounts, pay])]);
        await CreateUserAsync(client, "payer", [await CreateRoleAsync(client, "Payer", [accounts, pay, read])]);
        using var finance = await SignedInAsync("money");
        using var desk = await SignedInAsync("desk");
        using var payer = await SignedInAsync("payer");
        foreach (var path in new[] { initial, subsequent })
        {
            var items = (await client.GetFromJsonAsync<EligibleObligationListResponse>(path, OpeningCt))!.Obligations;
            Assert.Equal(3, items.Count);
            var order = items.Single(i => i.Document?.Kind == "order");
            Assert.Equal("Poster", order.Document!.Title);
            Assert.Equal("50000", order.RemainingAmount);
            var project = items.Single(i => i.Document?.Kind == "project");
            Assert.Equal("Season launch", project.Document!.Title);
            Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Document?.Reference)));
            var debt = items.Single(i => i.ObligationId == independent);
            Assert.Equal(new ObligationDocument("customerDebt", "Prior client invoice", null), debt.Document);
            Assert.Equal("50000", debt.RemainingAmount);
            var limited = (await finance.GetFromJsonAsync<EligibleObligationListResponse>(path, OpeningCt))!.Obligations;
            Assert.All(limited.Where(i => i.ObligationId != independent), i => Assert.Null(i.Document));
            Assert.Equal(debt.Document, limited.Single(i => i.ObligationId == independent).Document);
            Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync(path, OpeningCt)).StatusCode);
        }

        const string debts = "/api/finance/supplier-payments/debts";
        var supplierDebt = Source(posted, "Prior supplier invoice").SourceId;
        var route = $"{debts}/{supplierDebt}";
        foreach (var path in new[] { debts, route })
            Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync(path, OpeningCt)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await payer.GetAsync(OpeningPath, OpeningCt)).StatusCode);
        var option = Assert.Single((await payer.GetFromJsonAsync<SupplierDebtOption[]>(debts, OpeningCt))!);
        Assert.Equal((supplierDebt, "Board supplier", "Prior supplier invoice"), (option.Id, option.SupplierName, option.Reference));
        Assert.Equal(HttpStatusCode.NotFound, (await payer.GetAsync($"{debts}/{credit}", OpeningCt)).StatusCode);
        var bank = Source(posted, "Bank statement").SourceId;
        var payment = await OpeningResponse<SupplierPaymentResponse>(OpeningPayment(payer, supplierDebt, bank, "60000"));
        var settled = (await payer.GetFromJsonAsync<SupplierDebtDetail>(route, OpeningCt))!;
        Assert.Equal("0", settled.RemainingAmount);
        Assert.Equal(payment.Id, Assert.Single(settled.Payments).PaymentId);
        (await AuthClient.PostAsync(client, "/api/finance/supplier-payment-corrections", new
        {
            idempotencyKey = Guid.NewGuid(), targetPaymentId = payment.Id, action = "replace",
            accountId = bank, amount = "30000", businessOn = AllocationDay, reason = "Verified figure", correctionDeclared = true,
        })).EnsureSuccessStatusCode();
        var corrected = (await client.GetFromJsonAsync<SupplierDebtDetail>(route, OpeningCt))!;
        Assert.Equal("30000", corrected.RemainingAmount);
        Assert.NotNull(Assert.Single(corrected.Payments).CorrectionId);
        Assert.Equal("1170000", await AccountBalanceAsync(client, "City"));
    }

    [Fact]
    public async Task FinancialOpening_CorrectedAdvanceIndependentPaymentAndHistoricalCashFloor()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var d = await OpeningExample(client);
        await OpeningResult(await SaveDraft(client, d, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var cash = posted.Positions.Single(p => p.Reference == "Desk count");
        var advance = posted.Positions.Single(p => p.Kind == "supplierAdvance");
        var debt = posted.Positions.Single(p => p.Kind == "supplierDebt");
        Task<HttpResponseMessage> Correct(int revision, OpeningPosition p, decimal amount) =>
            AuthClient.PostAsync(client, OpeningPath + "/corrections",
                new CorrectOpening(Guid.NewGuid(), revision, p.FactId, amount, "Verified original statement", true));
        await OpeningResult(await Correct(2, advance, 25000));
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/finance/supplier-advance-applications",
            new { idempotencyKey = Guid.NewGuid(), advanceId = advance.SourceId, purchaseId = debt.SourceId, amount = "25000" })).StatusCode);
        var ct = TestContext.Current.CancellationToken;
        var detail = await client.GetFromJsonAsync<SupplierAdvanceDetail>($"/api/finance/supplier-advances/{advance.SourceId}", ct);
        Assert.Equal("0", detail!.Available);
        Assert.Null(detail.AccountId);
        var competing = await Task.WhenAll(OpeningPayment(client, debt.SourceId, cash.SourceId, "30000"),
            OpeningPayment(client, debt.SourceId, cash.SourceId, "30000"));
        Assert.Single(competing, r => r.IsSuccessStatusCode);
        Assert.Single(competing, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.BadRequest, (await Correct(3, cash, 29999)).StatusCode);
        var revised = await OpeningResult(await Correct(3, debt, 55000));
        Assert.Equal(0m, revised.Positions.Single(p => p.Kind == "supplierDebt").Remaining);
        Assert.Equal("270000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal(1, await MovementCountAsync());
        var prior = posted.Positions.Single(p => p.Kind == "supplierPayment");
        var increased = await OpeningResult(await Correct(4, prior, 160000));
        Assert.Equal(80000, increased.Documents.Single(doc => doc.Reference == "Board invoice").Remaining);
        Assert.Equal(1, await MovementCountAsync());
    }

    [Fact]
    public async Task FinancialOpening_LaterPriceIncreaseDoesNotEnlargeHistoricalCapacity()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await OpeningExample(client);
        await OpeningResult(await SaveDraft(client, draft, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var order = await GetOrderAsync(client, draft.Sales[0].OwnerId);
        await AgreeAsync(client, order.Id, 1, order.Version, 200000, "AMD", AgreedPriceRules.IncludesTax, "Additional run");
        var prior = posted.Positions.Single(p => p.Reference == "Poster deposit");
        var request = new CorrectOpening(Guid.NewGuid(), 2, prior.FactId, 180000, "Rechecked deposit", true);
        var rejected = await AuthClient.PostAsync(client, OpeningPath + "/corrections", request);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(0, await IdempotencyCountAsync(request.IdempotencyKey));
        var unchanged = await OpeningResult(await client.GetAsync(OpeningPath, TestContext.Current.CancellationToken));
        Assert.Equal(2, unchanged.Revision);
        Assert.Equal(posted.Totals, unchanged.Totals);
        Assert.Equal(posted.Positions, unchanged.Positions);
        Assert.Equal(100000, unchanged.Documents.Single(d => d.OwnerId == order.Id).Remaining);
        Assert.Equal(0, await MovementCountAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinancialOpening_CorrectionsRespectBothDocumentLimitsAcrossPriorPayments(bool supplier)
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await OpeningExample(client);
        var sale = draft.Sales[0];
        var purchase = draft.Purchases[0];
        var second = new PriorPayment("Second installment", sale.BusinessOn, supplier ? 40000 : 20000);
        if (supplier) draft.Purchases[0] = purchase with { Payments = [.. purchase.Payments, second] };
        else draft.Sales[0] = sale with { Payments = [.. sale.Payments, second] };
        await OpeningResult(await SaveDraft(client, draft, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var owner = posted.Documents.Single(d => d.Reference == (supplier ? purchase.Reference : sale.Reference));
        var first = posted.Positions.Single(p => p.Reference == (supplier ? "Board paid" : "Poster deposit"));
        var other = posted.Positions.Single(p => p.Reference == second.Reference);
        if (supplier)
        {
            var raised = await AuthClient.PostAsync(client, $"/api/purchasing/purchases/{owner.OwnerId}/corrections", new
            {
                supplierTotal = "300000", taxState = "confirmed", recoverableAmount = "40000",
                reason = "Additional sheets", expectedSequence = 0, idempotencyKey = Guid.NewGuid(),
            });
            Assert.Equal(HttpStatusCode.OK, raised.StatusCode);
        }
        else
        {
            var order = await GetOrderAsync(client, owner.OwnerId);
            await AgreeAsync(client, order.Id, 1, order.Version, 200000, "AMD", AgreedPriceRules.IncludesTax, "Additional run");
        }

        Task<HttpResponseMessage> Correct(int revision, Guid factId, decimal amount) =>
            AuthClient.PostAsync(client, OpeningPath + "/corrections",
                new CorrectOpening(Guid.NewGuid(), revision, factId, amount, "Rechecked statement", true));
        var proposed = supplier ? 210000 : 140000;
        // Individually below both limits, but the second installment puts the aggregate 10,000 over opening.
        Assert.Equal(HttpStatusCode.BadRequest, (await Correct(2, first.FactId, proposed)).StatusCode);
        await RejectHistoricalOverpaymentInDatabase(first.FactId, proposed);
        var reduced = await OpeningResult(await Correct(2, other.FactId, second.Amount - 10000));
        var exact = await OpeningResult(await Correct(3, first.FactId, proposed));
        Assert.Equal(other.FactId, reduced.History.Last().Entries.Single().PreviousId);
        Assert.Equal(first.FactId, exact.History.Last().Entries.Single().PreviousId);
        Assert.Equal(supplier ? 60000 : 50000, exact.Documents.Single(d => d.OwnerId == owner.OwnerId).Remaining);
        Assert.Equal(supplier ? 60000 : 390000, supplier ? exact.Totals.Payable : exact.Totals.Receivable);
        Assert.Equal(posted.Totals.CustomerAdvances, exact.Totals.CustomerAdvances);
        Assert.Equal(posted.Totals.SupplierAdvances, exact.Totals.SupplierAdvances);
        Assert.Equal(0, await MovementCountAsync());

        // Reopen 10,000 of historical capacity, then consume the full live remainder.
        var latest = exact.History.Last().Entries.Single();
        var lower = await OpeningResult(await Correct(4, latest.FactId, proposed - 10000));
        var bank = posted.Positions.Single(p => p.Reference == "Bank statement").SourceId;
        if (supplier)
            Assert.Equal(HttpStatusCode.OK, (await OpeningPayment(client, owner.OwnerId, bank, "70000")).StatusCode);
        else
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(client, bank, sale.CustomerId, "60000", owner.ObligationId, "60000", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, (await Correct(5, lower.History.Last().Entries.Single().FactId, proposed)).StatusCode);
        var unchanged = await OpeningResult(await client.GetAsync(OpeningPath, TestContext.Current.CancellationToken));
        Assert.Equal(5, unchanged.Revision);
        Assert.Equal(lower.Totals, unchanged.Totals);
        Assert.Equal(0, unchanged.Documents.Single(d => d.OwnerId == owner.OwnerId).Remaining);
        Assert.Equal(supplier ? "1130000" : "1260000", await AccountBalanceAsync(client, "City"));
        Assert.Equal("300000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal(1, await MovementCountAsync());
    }

    private async Task RejectHistoricalOverpaymentInDatabase(Guid factId, decimal amount)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH correction AS (
                INSERT INTO finance.opening_revisions
                    (id,revision,previous_id,action,starting_on,draft,reason,actor_user_id,idempotency_key,recorded_at)
                SELECT gen_random_uuid(),revision+1,id,'correct',starting_on,draft,'Capacity probe',actor_user_id,gen_random_uuid(),now()
                FROM finance.opening_revisions WHERE revision=2 RETURNING id
            )
            INSERT INTO finance.opening_facts
                (id,revision_id,previous_id,source_id,kind,reference,business_on,amount,obligation_id,supplier_id)
            SELECT gen_random_uuid(),c.id,f.id,f.source_id,f.kind,f.reference,f.business_on,{amount},f.obligation_id,f.supplier_id
            FROM finance.opening_facts f CROSS JOIN correction c WHERE f.id={factId}
            """, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, rejected.SqlState);
        Assert.Equal("Historical payments exceed the original document total.", rejected.MessageText);
        Assert.Equal(2, await db.OpeningRevisions.CountAsync(ct));
        Assert.False(await db.OpeningFacts.AnyAsync(f => f.PreviousId == factId, ct));
    }

    [Fact]
    public async Task FinancialOpening_DatabaseRejectsUnbackedSourcesAndCapacityViolations()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await OpeningExample(client);
        await OpeningResult(await SaveDraft(client, draft, 0));
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true)));
        var credit = posted.Positions.Single(p => p.Kind == "customerAdvance");
        var correction = new CorrectOpening(Guid.NewGuid(), 2, credit.FactId, 10000, "Corrected deposit", true);
        await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/corrections", correction));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var ct = TestContext.Current.CancellationToken;
        async Task Reject(string message, FormattableString statement)
        {
            var rejected = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(statement, ct));
            Assert.True(message == rejected.MessageText, rejected.MessageText);
        }
        await Reject("Missing financial opening", $"""
            INSERT INTO finance.receipts(id,account_id,customer_company_id,amount,currency,business_on,declaration,actor_user_id,idempotency_key,recorded_at)
            SELECT gen_random_uuid(),NULL,customer_company_id,amount,currency,business_on,declaration,actor_user_id,gen_random_uuid(),recorded_at
            FROM finance.receipts WHERE id={credit.SourceId}
            """);
        await Reject("Missing financial opening", $"""
            INSERT INTO finance.supplier_advances(id,account_id,supplier_id,amount,currency,business_on,actor_user_id,idempotency_key,recorded_at)
            SELECT gen_random_uuid(),NULL,supplier_id,amount,currency,business_on,actor_user_id,gen_random_uuid(),recorded_at
            FROM finance.supplier_advances WHERE id={posted.Positions.Single(p => p.Kind == "supplierAdvance").SourceId}
            """);
        var debt = posted.Positions.Single(p => p.Kind == "customerDebt");
        await Reject("Receipt allocations exceed the receipt.", $"""
            INSERT INTO finance.receipt_allocations(id,receipt_id,obligation_id,kind,delta,actor_user_id,idempotency_key,recorded_at)
            VALUES(gen_random_uuid(),{credit.SourceId},{debt.ObligationId},'allocate',10001,{posted.History[0].ActorUserId},gen_random_uuid(),now())
            """);
        var purchase = posted.Documents.Single(d => d.Reference == "Board invoice");
        await Reject("Supplier payments exceed the payable.", $"""
            INSERT INTO finance.obligation_adjustments(id,obligation_id,delta,reason,actor_user_id,idempotency_key,adjusted_at)
            VALUES(gen_random_uuid(),{purchase.ObligationId},-90001,'Capacity probe',{posted.History[0].ActorUserId},gen_random_uuid(),now())
            """);
        Assert.Equal(0, await MovementCountAsync());
        Assert.Equal(3, await FinanceCountAsync("finance.receipts"));
    }

    [Fact]
    public async Task FinancialOpening_CompetingDraftsAndAtomicRollback()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var d = await OpeningExample(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveDraft(client, d with { Balances = [d.Balances[0], d.Balances[0]] }, 0)).StatusCode);
        var purchase = d.Purchases[0] with { Allocations = [new(null, "order", Guid.NewGuid(), null, null, "1")] };
        var invalid = d with { Purchases = [purchase] };
        var saves = await Task.WhenAll(SaveDraft(client, invalid, 0), SaveDraft(client, invalid, 0));
        Assert.Single(saves, r => r.IsSuccessStatusCode);
        Assert.Single(saves, r => r.StatusCode == HttpStatusCode.Conflict);
        var rejected = await AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 1, true));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(0, await FinanceCountAsync("finance.accounts"));
        Assert.Equal(0, await FinanceCountAsync("finance.obligations"));
        Assert.Equal(0, await VersionCountAsync(d.Sales[0].OwnerId));
        Assert.Equal(1, await FinanceCountAsync("finance.opening_revisions"));
        await OpeningResult(await SaveDraft(client, d, 1));
        Task<HttpResponseMessage> Confirm() => AuthClient.PostAsync(client, OpeningPath + "/confirm", new ConfirmOpening(Guid.NewGuid(), 2, true));
        var results = await Task.WhenAll(Confirm(), Confirm());
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(2, await FinanceCountAsync("finance.accounts"));
    }
}
