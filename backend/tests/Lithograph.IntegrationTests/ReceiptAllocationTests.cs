using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    private const string AllocationDay = "2026-10-16";

    [Fact]
    public async Task Allocation_UsesTheStoredCustomer_AndDoesNotMoveAccountMoney()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var linked = await CreateContactAsync(director, "Ani Client", company.Id, clientRole: true);
            var representative = await CreateContactAsync(director, "Office Ani", company.Id, clientRole: false);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var companyOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Company poster"));
            var personalOrder = await CreateOrderAsync(director, StandaloneOrder(linked.Id, "contact", orderType.Id, "Personal card"));
            var companyPrice = await AgreeAsync(director, companyOrder.Id, 0, companyOrder.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await AgreeAsync(director, personalOrder.Id, 0, personalOrder.Version, 80_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var companyObligation = await ObligationIdAsync(director, $"/api/work/orders/{companyOrder.Id}");
            var personalObligation = await ObligationIdAsync(director, $"/api/work/orders/{personalOrder.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            await DeactivateCompanyAsync(director, company);

            var inactive = await PostReceiptAsync(director, cash, "company", company.Id, "250", null);
            Assert.Equal(HttpStatusCode.OK, inactive.StatusCode);
            var personalReceipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "contact", linked.Id, "80", null));
            var refused = await PostAllocateAsync(director, personalReceipt.Id, "allocate", companyObligation, "10", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(refused, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            var representativeReceipt = await PostReceiptAsync(director, cash, "contact", representative.Id, "10", null);
            await AuthClient.AssertErrorAsync(representativeReceipt, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

            var partial = await ReadReceiptAsync(await PostAllocateAsync(director, (await ReadReceiptAsync(inactive)).Id, "allocate", companyObligation, "40", Guid.NewGuid()));
            Assert.Equal("40", partial.AllocatedAmount);
            Assert.Equal("210", partial.UnappliedAmount);
            Assert.Equal("Unapplied", partial.Effect);
            Assert.True(partial.AllocationVersion > 0);
            var second = await ReadReceiptAsync(await PostAllocateAsync(director, partial.Id, "allocate", companyObligation, "20", Guid.NewGuid()));
            Assert.Equal("60", second.AllocatedAmount);
            Assert.Equal("190", second.UnappliedAmount);
            var released = await ReadReceiptAsync(await PostAllocateAsync(director, partial.Id, "release", companyObligation, "10", Guid.NewGuid()));
            Assert.Equal("50", released.AllocatedAmount);
            Assert.Equal("200", released.UnappliedAmount);
            Assert.Equal("330", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal(2, await FinanceCountAsync("finance.movements"));
            Assert.Equal(SettlementStates.Outstanding, companyPrice.SettlementState);
            var after = await director.GetStringAsync($"/api/work/orders/{companyOrder.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"settlementState\":\"outstanding\"", after, StringComparison.Ordinal);
            Assert.DoesNotContain("\"derivedStatus\":\"completed\"", after, StringComparison.Ordinal);
            Assert.Equal(0, await FinanceCountAsync("purchasing.purchases"));
            Assert.NotEqual(personalObligation, companyObligation);

            var pendingOrder = await CreateOrderAsync(director, StandaloneOrder(linked.Id, "contact", orderType.Id, "Pending card"));
            var pendingPrice = await AgreeAsync(director, pendingOrder.Id, 0, pendingOrder.Version, 30_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var pendingObligation = await ObligationIdAsync(director, $"/api/work/orders/{pendingOrder.Id}");
            var pendingReceipt = await ReadReceiptAsync(await PostReceiptAsync(director, bank, "contact", linked.Id, "30", null));
            var cancelled = await CancelOrderAsync(director, pendingOrder.Id, pendingPrice.Version, "The job was withdrawn.");
            Assert.Equal(FinanceRules.CancellationPending, (await director.GetFromJsonAsync<JsonElement>($"/api/work/orders/{cancelled.Id}", TestContext.Current.CancellationToken)).GetProperty("receivable").GetProperty("cancellationTreatment").GetString());
            await AuthClient.AssertErrorAsync(
                await PostAllocateAsync(director, pendingReceipt.Id, "allocate", pendingObligation, "30", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal("30", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{pendingReceipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task Allocation_RollsBackWithTheReceipt_AndRejectsAPriceBelowIt()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var project = await CreateProjectAsync(director, company.Id, "Install", null, null);
            var projectPrice = await AgreeProjectAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var projectObligation = await ObligationIdAsync(director, $"/api/work/projects/{project.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var key = Guid.NewGuid();
            fixture.Factory.ReceiptFault.AfterAllocation = 1;
            await AuthClient.AssertErrorAsync(
                await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", key),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            fixture.Factory.ReceiptFault.Clear();
            Assert.Equal(0, await FinanceCountAsync("finance.receipts"));
            Assert.Equal(0, await FinanceCountAsync("finance.movements"));
            Assert.Equal(0, await FinanceCountAsync("finance.receipt_allocations"));
            Assert.Equal(0, await IdempotencyCountAsync(key));

            var saved = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", key));
            Assert.Equal("120000", saved.AllocatedAmount);
            Assert.Equal("0", saved.UnappliedAmount);
            Assert.Equal("Allocated", saved.Effect);
            Assert.Equal(1, await FinanceCountAsync("finance.movements"));
            var replay = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", key));
            Assert.Equal(saved.Id, replay.Id);
            Assert.Equal(1, await FinanceCountAsync("finance.receipts"));

            var priceKey = Guid.NewGuid();
            var rejected = await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Too small", priceKey);
            await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(1, await VersionCountAsync(order.Id));
            Assert.Equal(0, await IdempotencyCountAsync(priceKey));
            Assert.Equal("120000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{saved.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            var still = await AgreeAsync(director, order.Id, 1, priced.Version, 130_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Still covered", priceKey);
            Assert.Equal(130_000m, still.Receivable!.Amount);

            var projectReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "80000", projectObligation, "80000", Guid.NewGuid()));
            var projectRejected = await PostProjectPriceAsync(director, project.Id, 1, projectPrice.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Below the receipt", Guid.NewGuid());
            await AuthClient.AssertErrorAsync(projectRejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("80000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{projectReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            using (var projectDocument = JsonDocument.Parse(await director.GetStringAsync($"/api/work/projects/{project.Id}", TestContext.Current.CancellationToken)))
            {
                Assert.Equal(90_000m, projectDocument.RootElement.GetProperty("agreedPrice").GetProperty("amount").GetDecimal());
            }

            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
                var actorId = await db.Users.Where(user => user.Username == "director").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
                var inserted = db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO finance.receipt_allocations (
                        id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                    VALUES (
                        {Guid.CreateVersion7()}, {saved.Id}, {obligation}, {"allocate"}, {1m}, {actorId}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
                    """,
                    TestContext.Current.CancellationToken);
                Exception? error = null;
                try
                {
                    await inserted;
                    await transaction.CommitAsync(TestContext.Current.CancellationToken);
                }
                catch (Exception exception)
                {
                    error = exception;
                    try
                    {
                        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
                    }
                    catch (Exception)
                    {
                    }
                }

                Assert.NotNull(error);
                Assert.Contains("exceed", error.ToString(), StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal("120000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{saved.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task Allocation_SerializesCompetitors_AndCorrectsTheAllocatedReceipt()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var other = await CreateCompanyAsync(director, "South Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var receipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "100000", "Race"));
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.ReceiptFault.ArmLock(entered, release.Task);
            var firstKey = Guid.NewGuid();
            var first = PostAllocateAsync(director, receipt.Id, "allocate", obligation, "60000", firstKey);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            var during = await ReadReceiptAsync(await second.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("0", during.AllocatedAmount);
            Assert.Equal(during.AllocationVersion, receipt.AllocationVersion);
            var competing = PostAllocateAsync(second, receipt.Id, "allocate", obligation, "60000", Guid.NewGuid());
            var reducing = PostPriceAsync(second, order.Id, 1, priced.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "During allocation", Guid.NewGuid());
            await Task.Delay(300, TestContext.Current.CancellationToken);
            release.TrySetResult();
            var committed = await ReadReceiptAsync(await first);
            await AuthClient.AssertErrorAsync(await competing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            await AuthClient.AssertErrorAsync(await reducing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("60000", committed.AllocatedAmount);
            Assert.Equal(1, await VersionCountAsync(order.Id));
            var recovered = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipt-allocations/recoveries/{firstKey}", TestContext.Current.CancellationToken));
            Assert.Equal(committed.Id, recovered.Id);
            Assert.Equal(committed.AllocatedAmount, recovered.AllocatedAmount);
            Assert.Equal(committed.AllocationVersion, recovered.AllocationVersion);

            var finished = await FinishOrderAsync(director, order.Id, priced.Version, "The print is done.");
            Assert.NotNull(finished.WorkFinishedAt);
            var voidKey = Guid.NewGuid();
            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(director, receipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", voidKey, false),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.NotNull((await GetOrderAsync(director, order.Id)).WorkFinishedAt);
            Assert.Equal("60000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            var voided = await PostCorrectionAsync(director, receipt.Id, "void", null, null, null, null, null, null, "Wrong drawer", voidKey, true);
            Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
            var voidedReceipt = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("Voided", voidedReceipt.Effect);
            Assert.Equal("0", voidedReceipt.AllocatedAmount);
            Assert.NotNull((await GetOrderAsync(director, order.Id)).WorkFinishedAt);
            Assert.Equal(SettlementStates.Outstanding, (await GetOrderAsync(director, order.Id)).SettlementState);

            var replacementOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Second poster"));
            await AgreeAsync(director, replacementOrder.Id, 0, replacementOrder.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var replacementObligation = await ObligationIdAsync(director, $"/api/work/orders/{replacementOrder.Id}");
            var allocated = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "40000", replacementObligation, "40000", Guid.NewGuid()));
            await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(director, allocated.Id, "replace", cash, "company", company.Id, "10000", AllocationDay, null, "Too small", Guid.NewGuid(), false),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            var moved = await PostCorrectionAsync(director, allocated.Id, "replace", cash, "company", company.Id, "40000", AllocationDay, null, "Same customer", Guid.NewGuid(), false);
            Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{allocated.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            var changed = await PostCorrectionAsync(
                director,
                (await ReadCorrectionAsync(moved)).ReplacementReceiptId!.Value,
                "replace",
                cash,
                "company",
                other.Id,
                "40000",
                AllocationDay,
                null,
                "Wrong customer",
                Guid.NewGuid(),
                false);
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            var correction = await ReadCorrectionAsync(changed);
            var replacement = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{correction.ReplacementReceiptId}", TestContext.Current.CancellationToken));
            Assert.Equal("0", replacement.AllocatedAmount);
            Assert.Equal("40000", replacement.UnappliedAmount);
            Assert.Equal("40000", await AccountBalanceAsync(director, "Desk cash"));
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task Allocation_HidesAccountsFromAnAllocator_AndRechecksAuthority()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            await AgreeAsync(director, order.Id, 0, order.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var receipt = await ReadReceiptAsync(await PostReceiptAsync(director, cash, "company", company.Id, "20000", "Visible note"));
            var allocate = await PermissionIdAsync(director, PermissionCatalog.AllocateCustomerReceiptsCode);
            var money = await PermissionIdAsync(director, PermissionCatalog.ViewCustomerMoneyCode);
            var record = await PermissionIdAsync(director, PermissionCatalog.RecordCustomerReceiptsCode);
            var view = await PermissionIdAsync(director, PermissionCatalog.ViewAccountsCode);
            var transfer = await PermissionIdAsync(director, PermissionCatalog.TransferBetweenAccountsCode);
            await CreateUserAsync(director, "allocator", [await CreateRoleAsync(director, "Allocator", [allocate, money])]);
            await CreateUserAsync(director, "other", [await CreateRoleAsync(director, "Other allocator", [allocate, money])]);
            await CreateUserAsync(director, "recorder", [await CreateRoleAsync(director, "Recorder", [view, money, record])]);
            await CreateUserAsync(director, "mover", [await CreateRoleAsync(director, "Mover", [view, money, transfer])]);
            using var allocator = await SignedInAsync("allocator");
            using var other = await SignedInAsync("other");
            using var recorder = await SignedInAsync("recorder");
            using var mover = await SignedInAsync("mover");
            var key = Guid.NewGuid();
            var allocated = await ReadReceiptAsync(await PostAllocateAsync(allocator, receipt.Id, "allocate", obligation, "5000", key));
            Assert.Equal("5000", allocated.AllocatedAmount);
            Assert.Null(allocated.AccountId);
            var body = await allocator.GetStringAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("Desk cash", body, StringComparison.Ordinal);
            Assert.Contains("North Press", body, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await allocator.GetAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken)).StatusCode);
            await AuthClient.AssertErrorAsync(await PostAllocateAsync(recorder, receipt.Id, "allocate", obligation, "1", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(await PostAllocateAsync(mover, receipt.Id, "allocate", obligation, "1", Guid.NewGuid()), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostAllocatedReceiptAsync(recorder, cash, company.Id, "10", obligation, "10", Guid.NewGuid()),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            var foreign = await other.GetAsync($"/api/finance/receipt-allocations/recoveries/{key}", TestContext.Current.CancellationToken);
            var foreignBody = await foreign.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.DoesNotContain("North Press", foreignBody, StringComparison.Ordinal);
            Assert.DoesNotContain("5000", foreignBody, StringComparison.Ordinal);
            var role = await director.GetFromJsonAsync<RoleBody[]>("/api/access/roles", TestContext.Current.CancellationToken);
            var allocatorRole = role!.Single(candidate => candidate.Name == "Allocator");
            var cleared = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/roles/{allocatorRole.Id}", new { name = "Allocator", permissionIds = new[] { money } });
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
            await AuthClient.AssertErrorAsync(
                await allocator.GetAsync($"/api/finance/receipt-allocations/recoveries/{key}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    private async Task<int> FinanceCountAsync(string table)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task<int> IdempotencyCountAsync(Guid key)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.IdempotencyRecords.CountAsync(record => record.IdempotencyKey == key, TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> ObligationIdAsync(HttpClient client, string path)
    {
        using var document = JsonDocument.Parse(await client.GetStringAsync(path, TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("receivable").GetProperty("obligationId").GetGuid();
    }

    private static async Task<string> AccountBalanceAsync(HttpClient client, string name)
    {
        using var document = JsonDocument.Parse(await client.GetStringAsync("/api/finance/accounts?pageSize=50", TestContext.Current.CancellationToken));
        foreach (var account in document.RootElement.GetProperty("accounts").EnumerateArray())
        {
            if (account.GetProperty("name").GetString() == name)
            {
                return account.GetProperty("balance").GetString()!;
            }
        }

        throw new InvalidOperationException("The account was not listed.");
    }

    private static async Task<Guid> OpenAccountAsync(HttpClient client, string name, string kind)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/accounts", new
        {
            idempotencyKey = Guid.NewGuid(),
            name,
            kind,
            currency = "AMD",
            openingAmount = "0",
            openingOn = "2026-10-10",
            responsibleEmployeeId = (Guid?)null,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static Task<HttpResponseMessage> PostReceiptAsync(HttpClient client, Guid accountId, string kind, Guid customerId, string amount, string? note) =>
        AuthClient.PostAsync(client, "/api/finance/receipts", new
        {
            idempotencyKey = Guid.NewGuid(),
            accountId,
            customerKind = kind,
            customerId,
            amount,
            currency = "AMD",
            businessOn = AllocationDay,
            note,
            receiptDeclared = true,
        });

    private static Task<HttpResponseMessage> PostAllocatedReceiptAsync(
        HttpClient client,
        Guid accountId,
        Guid customerId,
        string amount,
        Guid obligationId,
        string allocated,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/receipts/with-allocations", new
        {
            idempotencyKey = key,
            accountId,
            customerKind = "company",
            customerId,
            amount,
            currency = "AMD",
            businessOn = AllocationDay,
            note = (string?)null,
            receiptDeclared = true,
            allocations = new[] { new { obligationId, amount = allocated } },
        });

    private static Task<HttpResponseMessage> PostAllocateAsync(
        HttpClient client,
        Guid receiptId,
        string action,
        Guid obligationId,
        string amount,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/receipt-allocations", new
        {
            idempotencyKey = key,
            receiptId,
            action,
            lines = new[] { new { obligationId, amount } },
        });

    private static Task<HttpResponseMessage> PostCorrectionAsync(
        HttpClient client,
        Guid targetId,
        string action,
        Guid? accountId,
        string? kind,
        Guid? customerId,
        string? amount,
        string? businessOn,
        string? note,
        string reason,
        Guid key,
        bool outstandingConfirmed) =>
        AuthClient.PostAsync(client, "/api/finance/receipt-corrections", new
        {
            idempotencyKey = key,
            targetReceiptId = targetId,
            action,
            accountId,
            customerKind = kind,
            customerId,
            amount,
            businessOn,
            note,
            reason,
            correctionDeclared = true,
            outstandingConfirmed,
        });

    private static async Task<AllocationReceipt> ReadReceiptAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<AllocationReceipt>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<AllocationCorrection> ReadCorrectionAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<AllocationCorrection>(TestContext.Current.CancellationToken))!;
    }

    private sealed record AllocationReceipt(
        Guid Id,
        Guid? AccountId,
        string? AllocatedAmount,
        string? UnappliedAmount,
        string? Effect,
        long? AllocationVersion);

    private sealed record AllocationCorrection(Guid Id, Guid? ReplacementReceiptId);

    private sealed record RoleBody(Guid Id, string Name);
}
