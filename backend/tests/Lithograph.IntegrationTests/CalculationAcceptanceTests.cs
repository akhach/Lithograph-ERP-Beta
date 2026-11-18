using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Calculation;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class CalculationAcceptanceTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";

    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task Accept_UsesTheSavedAmount_AndAdjustsOnlyWhenTheAmountChanges()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var preview = await AuthClient.PostAsync(director, $"/api/calculation/orders/{order.Id}/evaluations", Body(template, "150000"));
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.Equal(0, await ObligationCountAsync(order.Id));

        var saved = await SaveAsync(director, order, template, 0, "150000");
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.True(saved.Fields.Single(field => field.FieldId == template.PriceId).AgreedPriceEligible);
        var key = Guid.NewGuid();
        var priced = await AcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key, trustedAmount: 1m);
        Assert.Equal(order.Version, priced.Version);
        Assert.Equal(150_000m, priced.AgreedPrice!.Amount);
        Assert.Equal(AgreedPriceRules.Calculation, priced.AgreedPrice.History[0].SourceKind);
        Assert.Equal(saved.ResultId, priced.AgreedPrice.History[0].CalculationResultId);
        Assert.Equal(template.PriceId, priced.AgreedPrice.History[0].OutputFieldId);
        Assert.Equal(150_000m, priced.Receivable!.Amount);
        Assert.Equal([150_000m], priced.Receivable.Adjustments.Select(adjustment => adjustment.Delta));
        var replay = await AcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key, trustedAmount: 1m);
        Assert.Equal(priced.AgreedPrice.History[0].Id, replay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        Assert.Equal(1, await ObligationCountAsync(order.Id));

        var changed = await SaveAsync(director, priced, template, 1, "180000");
        var updated = await AcceptAsync(director, priced, changed, template.PriceId, 1, AgreedPriceRules.NoTax, "Quantity increased");
        Assert.Equal(180_000m, updated.AgreedPrice!.Amount);
        Assert.Equal(2, updated.AgreedPrice.History.Length);
        Assert.Equal(changed.ResultId, updated.AgreedPrice.History[1].CalculationResultId);
        Assert.Equal(180_000m, updated.Receivable!.Amount);
        Assert.Equal(2, updated.Receivable.Adjustments.Length);
        Assert.Equal(30_000m, updated.Receivable.Adjustments.Single(adjustment => adjustment.Delta == 30_000m).Delta);

        var taxOnly = await AcceptAsync(director, updated, changed, template.PriceId, 2, AgreedPriceRules.NotRecorded, "Tax treatment only");
        Assert.Equal(180_000m, taxOnly.AgreedPrice!.Amount);
        Assert.Equal(AgreedPriceRules.NotRecorded, taxOnly.AgreedPrice.TaxTreatment);
        Assert.Equal(3, taxOnly.AgreedPrice.History.Length);
        Assert.Equal(180_000m, taxOnly.Receivable!.Amount);
        Assert.Equal(2, taxOnly.Receivable.Adjustments.Length);

        var manualOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Manual");
        var manual = await AgreeManuallyAsync(director, manualOrder, 12_000m, AgreedPriceRules.IncludesTax, null);
        Assert.Equal(AgreedPriceRules.Manual, manual.AgreedPrice!.History[0].SourceKind);
        Assert.Null(manual.AgreedPrice.History[0].CalculationResultId);
        Assert.Null(manual.AgreedPrice.History[0].OutputFieldId);
        Assert.Equal(12_000m, manual.Receivable!.Amount);
        Assert.Equal(3, await VersionCountAsync(order.Id));
    }

    [Fact]
    public async Task Accept_RejectsACalculatedPriceBelowAllocatedReceipts()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var template = await PublishAsync(director, "price");
            var orderType = await CreateOrderTypeAsync(director, "Brochure");
            await LinkAsync(director, orderType, template.TemplateId);
            var company = await CreateCompanyAsync(director, "North client");
            var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
            var saved = await SaveAsync(director, order, template, 0, "150000");
            var priced = await AcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
            using var document = System.Text.Json.JsonDocument.Parse(await director.GetStringAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken));
            var obligationId = document.RootElement.GetProperty("receivable").GetProperty("obligationId").GetGuid();
            var account = await AuthClient.PostAsync(director, "/api/finance/accounts", new
            {
                idempotencyKey = Guid.NewGuid(),
                name = "Desk cash",
                kind = "cash",
                currency = "AMD",
                openingAmount = "0",
                openingOn = "2026-10-10",
                responsibleEmployeeId = (Guid?)null,
            });
            Assert.Equal(HttpStatusCode.OK, account.StatusCode);
            var accountId = (await account.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
            var allocated = await AuthClient.PostAsync(director, "/api/finance/receipts/with-allocations", new
            {
                idempotencyKey = Guid.NewGuid(),
                accountId,
                customerKind = "company",
                customerId = company.Id,
                amount = "120000",
                currency = "AMD",
                businessOn = "2026-10-16",
                note = (string?)null,
                receiptDeclared = true,
                allocations = new[] { new { obligationId, amount = "120000" } },
            });
            Assert.Equal(HttpStatusCode.OK, allocated.StatusCode);
            var receiptId = (await allocated.Content.ReadFromJsonAsync<IdRow>(TestContext.Current.CancellationToken))!.Id;
            var lower = await SaveAsync(director, priced, template, 1, "100000");
            var priceKey = Guid.NewGuid();
            var rejected = await PostAcceptAsync(director, priced, lower, template.PriceId, 1, AgreedPriceRules.IncludesTax, "Below the receipt", priceKey);
            var rejectedError = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.CreditRequiredMessage, rejectedError.Errors!["creditConfirmed"][0]);
            Assert.Equal(1, await VersionCountAsync(order.Id));
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                Assert.Equal(0, await db.IdempotencyRecords.CountAsync(record => record.IdempotencyKey == priceKey, TestContext.Current.CancellationToken));
            }

            var covered = await SaveAsync(director, priced, template, 2, "140000");
            var accepted = await AcceptAsync(director, priced, covered, template.PriceId, 1, AgreedPriceRules.IncludesTax, "Still covered", priceKey);
            Assert.Equal(140_000m, accepted.Receivable!.Amount);
            Assert.Equal(2, await VersionCountAsync(order.Id));

            var creditResult = await SaveAsync(director, accepted, template, 3, "100000");
            var preview = await AuthClient.PostAsync(
                director,
                $"/api/work/orders/{order.Id}/agreed-price/calculation/credit-preview",
                new
                {
                    expectedSequence = accepted.AgreedPrice!.Sequence,
                    expectedOrderVersion = accepted.Version,
                    calculationResultId = creditResult.ResultId,
                    outputFieldId = template.PriceId,
                    taxTreatment = AgreedPriceRules.IncludesTax,
                    reason = "Release the excess",
                });
            var previewJson = await preview.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(preview.StatusCode == HttpStatusCode.OK, previewJson);
            using var previewDocument = System.Text.Json.JsonDocument.Parse(previewJson);
            var previewBody = previewDocument.RootElement;
            Assert.Equal(140_000m, previewBody.GetProperty("currentAmount").GetDecimal());
            Assert.Equal(100_000m, previewBody.GetProperty("proposedAmount").GetDecimal());
            Assert.Equal(120_000m, previewBody.GetProperty("allocatedAmount").GetDecimal());
            Assert.Equal(20_000m, previewBody.GetProperty("excessAmount").GetDecimal());
            Assert.Equal(AllocationRules.CreditStatement, previewBody.GetProperty("statement").GetString());
            Assert.Equal(AllocationRules.CreditNoMovement, previewBody.GetProperty("noMovement").GetString());
            var reduced = await AcceptAsync(
                director,
                accepted,
                creditResult,
                template.PriceId,
                accepted.AgreedPrice.Sequence,
                AgreedPriceRules.IncludesTax,
                "Release the excess",
                creditConfirmation: previewBody.GetProperty("confirmation").GetString());
            Assert.Equal(100_000m, reduced.AgreedPrice!.Amount);
            Assert.Equal(100_000m, reduced.Receivable!.Amount);
            Assert.Equal(SettlementStates.Settled, reduced.SettlementState);
            var creditVersion = reduced.AgreedPrice.History.Single(version => version.Sequence == accepted.AgreedPrice.Sequence + 1);
            Assert.Equal(AgreedPriceRules.Calculation, creditVersion.SourceKind);
            Assert.Equal(creditResult.ResultId, creditVersion.CalculationResultId);
            Assert.Equal(template.PriceId, creditVersion.OutputFieldId);
            Assert.Equal(3, await VersionCountAsync(order.Id));
            await using (var creditScope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = creditScope.ServiceProvider.GetRequiredService<LithographDbContext>();
                var rows = await db.ReceiptAllocations.AsNoTracking()
                    .Where(row => row.ReceiptId == receiptId)
                    .ToListAsync(TestContext.Current.CancellationToken);
                Assert.Equal(-20_000m, Assert.Single(rows, row => row.Kind == AllocationRules.PriceChange).Delta);
                Assert.Equal(100_000m, rows.Sum(row => row.Delta));
                Assert.Equal(120_000m, await db.Movements.AsNoTracking()
                    .Where(row => row.AccountId == accountId)
                    .SumAsync(
                        row => row.Direction == AccountMovementDirection.In ? row.Amount : -row.Amount,
                        TestContext.Current.CancellationToken));
                Assert.Equal(company.Id, (await db.Receipts.AsNoTracking().SingleAsync(row => row.Id == receiptId, TestContext.Current.CancellationToken)).CustomerCompanyId);
            }
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task Accept_UsesOnlyTheSelectedOutput()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price", "other");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var saved = await SaveAsync(director, order, template, 0, "100", "200");
        var priced = await AcceptAsync(director, order, saved, template.OtherId!, 0, AgreedPriceRules.IncludesTax, null);
        Assert.Equal(200m, priced.AgreedPrice!.Amount);
        Assert.Equal(template.OtherId, priced.AgreedPrice.History[0].OutputFieldId);
        Assert.Equal(200m, priced.Receivable!.Amount);
    }

    [Fact]
    public async Task Accept_RejectsAnIneligibleOutput_WithoutRoundingOrPricing()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var unreleased = await PublishAsync(director, "price", release: false);
        var foreign = await PublishAsync(director, "price", unit: "USD");
        var broken = await PublishAsync(director, "price", formula: "1 / width", unit: null);
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        var foreignType = await CreateOrderTypeAsync(director, "Foreign");
        await LinkAsync(director, orderType, template.TemplateId);
        await LinkAsync(director, foreignType, foreign.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");

        await RejectAsync(director, company.Id, orderType.Id, template, "10.5", "amount", CalculationAcceptance.NotWholeAmount);
        await RejectAsync(director, company.Id, orderType.Id, template, "0", "amount", CalculationAcceptance.NotWholeAmount);
        await RejectAsync(director, company.Id, orderType.Id, template, "-5", "amount", CalculationAcceptance.NotWholeAmount);
        await RejectAsync(director, company.Id, orderType.Id, template, "1000000000000", "amount", CalculationAcceptance.NotWholeAmount);
        await RejectAsync(director, company.Id, foreignType.Id, foreign, "40", "currency", CalculationAcceptance.NotAmd);

        var missingOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Missing");
        var missing = await SaveAsync(director, missingOrder, template, 0, null);
        Assert.Equal("missing", missing.Fields.Single(field => field.FieldId == template.PriceId).State);
        await AssertRejectedAsync(director, missingOrder, missing, template.PriceId, "outputFieldId", CalculationAcceptance.NoValue);

        var errorType = await CreateOrderTypeAsync(director, "Broken");
        await LinkAsync(director, errorType, broken.TemplateId);
        var replaced = await CreateOrderAsync(director, company.Id, errorType.Id, "Divided");
        var failed = await SaveAsync(director, replaced, broken, 0, "0");
        Assert.Equal("error", failed.Fields.Single(field => field.FieldId == broken.PriceId).State);
        await AssertRejectedAsync(director, replaced, failed, broken.PriceId, "outputFieldId", CalculationAcceptance.NotCalculated);

        var hiddenType = await CreateOrderTypeAsync(director, "Hidden");
        await LinkAsync(director, hiddenType, unreleased.TemplateId);
        var hiddenOrder = await CreateOrderAsync(director, company.Id, hiddenType.Id, "Hidden");
        var hidden = await SaveAsync(director, hiddenOrder, unreleased, 0, "90");
        Assert.False(hidden.Fields.Single(field => field.FieldId == unreleased.PriceId).AgreedPriceEligible);
        await AssertRejectedAsync(director, hiddenOrder, hidden, unreleased.PriceId, "outputFieldId", CalculationAcceptance.NotReleased);
    }

    [Fact]
    public async Task Accept_DoesNotDecideAnEarlierOrPreviousTypeResult()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        var otherType = await CreateOrderTypeAsync(director, "Poster");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var earlier = await SaveAsync(director, order, template, 0, "150000");
        var current = await SaveAsync(director, order, template, 1, "160000");
        await AssertRejectedAsync(director, order, earlier, template.PriceId, "calculationResultId", CalculationAcceptance.EarlierResultNotDecided);
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.False((await ReadAsync(director, order.Id, earlier.Sequence)).Fields.Single(field => field.FieldId == template.PriceId).AgreedPriceEligible);
        Assert.True((await ReadAsync(director, order.Id, current.Sequence)).Fields.Single(field => field.FieldId == template.PriceId).AgreedPriceEligible);

        var moved = await UpdateTypeAsync(director, order, company.Id, otherType.Id);
        var previous = await ReadAsync(director, moved.Id, current.Sequence);
        Assert.True(previous.PreviousType);
        await AssertRejectedAsync(director, moved, previous, template.PriceId, "calculationResultId", CalculationAcceptance.EarlierResultNotDecided);
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.Equal(earlier.Fields.Single(field => field.FieldId == template.PriceId).Value, (await ReadAsync(director, order.Id, earlier.Sequence)).Fields.Single(field => field.FieldId == template.PriceId).Value);
    }

    [Fact]
    public async Task Accept_RejectsAnotherOrderAndAProjectChild()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var first = await CreateOrderAsync(director, company.Id, orderType.Id, "First");
        var second = await CreateOrderAsync(director, company.Id, orderType.Id, "Second");
        var saved = await SaveAsync(director, second, template, 0, "150000");
        var foreign = await PostAcceptAsync(director, first, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        var error = await AuthClient.AssertErrorAsync(foreign, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(CalculationAcceptance.WrongOrder, error.Errors!["calculationResultId"]);
        Assert.Equal(0, await VersionCountAsync(first.Id));
        Assert.Equal(0, await VersionCountAsync(second.Id));

        var project = await CreateProjectAsync(director, company.Id, "Campaign");
        var child = await CreateChildAsync(director, project.Id, orderType.Id, "Piece");
        var childResult = await SaveAsync(director, child, template, 0, "150000");
        var rejected = await PostAcceptAsync(director, child, childResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        var childError = await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains("A project order does not have its own agreed price.", childError.Errors!["orderId"]);
        Assert.Equal(0, await VersionCountAsync(child.Id));
        Assert.Equal(0, await ObligationCountAsync(child.Id));
        Assert.Null((await GetOrderAsync(director, project.Id, project: true)).AgreedPrice);
    }

    [Fact]
    public async Task Accept_StaysWithTheDirector_OnReplayAndRecovery()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var saved = await SaveAsync(director, order, template, 0, "150000");
        var permissions = (await director.GetFromJsonAsync<PermissionRow[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
        var view = permissions.Single(permission => permission.Code == PermissionCatalog.ViewWork.Code).Id;
        var calculator = permissions.Single(permission => permission.Code == PermissionCatalog.UseCalculatorCode).Id;
        var selling = permissions.Single(permission => permission.Code == PermissionCatalog.ViewSellingPrice.Code).Id;
        var clerkRole = await CreateRoleAsync(director, "Clerk", [view, calculator, selling]);
        await CreateUserAsync(director, "clerk", clerkRole);
        using var clerk = await SignedInAsync("clerk", ClerkPassword);
        var denied = await PostAcceptAsync(clerk, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.False((await ReadAsync(clerk, order.Id, saved.Sequence)).Fields.Single(field => field.FieldId == template.PriceId).AgreedPriceEligible);
        Assert.Equal(0, await VersionCountAsync(order.Id));

        var roles = await director.GetFromJsonAsync<RoleRow[]>("/api/access/roles", TestContext.Current.CancellationToken);
        var directorRole = roles!.Single(role => role.IsSystem).Id;
        await CreateUserAsync(director, "pricer", directorRole);
        using var pricer = await SignedInAsync("pricer", ClerkPassword);
        var key = Guid.NewGuid();
        var priced = await AcceptAsync(pricer, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
        var viewRole = await CreateRoleAsync(director, "Viewer", [view]);
        Guid pricerId;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            pricerId = await db.Users.Where(user => user.Username == "pricer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
        }

        var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{pricerId}", new { username = "pricer", isActive = true, roleIds = new[] { viewRole } });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        var replay = await PostAcceptAsync(pricer, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
        await AuthClient.AssertErrorAsync(replay, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var lookup = await pricer.GetAsync($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(lookup, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, (await GetOrderAsync(director, order.Id)).AgreedPrice!.History[0].Id);
    }

    [Fact]
    public async Task Accept_SerializesConflicts_RollsBack_AndKeepsTheCalculation()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInAsync("director", Password);
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var saved = await SaveAsync(director, order, template, 0, "150000");
        var staleVersion = await PostAcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, expectedVersion: order.Version + 1);
        await AuthClient.AssertErrorAsync(staleVersion, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(0, await VersionCountAsync(order.Id));

        var finished = await FinishAsync(director, order);
        var accepted = await AcceptAsync(director, finished, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        Assert.NotNull(accepted.WorkFinishedAt);
        Assert.Equal(150_000m, accepted.AgreedPrice!.Amount);
        var staleSequence = await PostAcceptAsync(director, accepted, saved, template.PriceId, 0, AgreedPriceRules.NoTax, "Again");
        await AuthClient.AssertErrorAsync(staleSequence, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(1, await VersionCountAsync(order.Id));

        var racedOrder = await CreateOrderAsync(director, company.Id, orderType.Id, "Race");
        var racedResult = await SaveAsync(director, racedOrder, template, 0, "150000");
        var raced = await Task.WhenAll(
            PostAcceptAsync(director, racedOrder, racedResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null),
            PostAcceptAsync(second, racedOrder, racedResult, template.PriceId, 0, AgreedPriceRules.NoTax, "Other tax"));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await VersionCountAsync(racedOrder.Id));
        Assert.Equal(1, await ObligationCountAsync(racedOrder.Id));

        var manualRace = await CreateOrderAsync(director, company.Id, orderType.Id, "Manual race");
        var manualResult = await SaveAsync(director, manualRace, template, 0, "150000");
        var mixed = await Task.WhenAll(
            PostAcceptAsync(director, manualRace, manualResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null),
            PostManualAsync(second, manualRace, 0, manualRace.Version, 80_000m, AgreedPriceRules.IncludesTax, null));
        Assert.Equal(1, mixed.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, mixed.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await VersionCountAsync(manualRace.Id));
        Assert.Single((await GetOrderAsync(director, manualRace.Id)).Receivable!.Adjustments);

        var cancelRace = await CreateOrderAsync(director, company.Id, orderType.Id, "Cancel race");
        var cancelResult = await SaveAsync(director, cancelRace, template, 0, "150000");
        var (entered, release) = ArmOrderLock();
        try
        {
            var accepting = PostAcceptAsync(director, cancelRace, cancelResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var cancelling = PostCancelAsync(second, cancelRace.Id, cancelRace.Version, "Stopped.");
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            await accepting;
            await cancelling;
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PriceFault.Clear();
        }

        var cancelled = await GetOrderAsync(director, cancelRace.Id);
        Assert.NotNull(cancelled.CancelledAt);
        if (cancelled.AgreedPrice is null)
        {
            Assert.Equal(0, await ObligationCountAsync(cancelRace.Id));
        }
        else
        {
            Assert.True(cancelled.AgreedPrice.CancellationTreatmentPending);
            Assert.Equal(cancelled.AgreedPrice.Amount, cancelled.Receivable!.Amount);
            Assert.Equal(FinanceRules.CancellationPending, cancelled.Receivable.CancellationTreatment);
            Assert.Equal(1, await VersionCountAsync(cancelRace.Id));
        }

        var plain = await CreateOrderAsync(director, company.Id, orderType.Id, "Plain");
        var plainResult = await SaveAsync(director, plain, template, 0, "150000");
        var stopped = await CancelAsync(director, plain);
        var blocked = await PostAcceptAsync(director, stopped, plainResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        var blockedError = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains("A cancelled order cannot be priced.", blockedError.Errors!["orderId"]);

        var rollback = await CreateOrderAsync(director, company.Id, orderType.Id, "Rollback");
        var rollbackResult = await SaveAsync(director, rollback, template, 0, "150000");
        fixture.Factory.PriceFault.AfterVersion = 1;
        var versionFault = await PostAcceptAsync(director, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(versionFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        fixture.Factory.PriceFault.AfterReceivable = 1;
        var receivableFault = await PostAcceptAsync(director, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(receivableFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        Assert.Equal(0, await VersionCountAsync(rollback.Id));
        Assert.Equal(0, await ObligationCountAsync(rollback.Id));
        Assert.Equal("150000", (await ReadAsync(director, rollback.Id, 1)).Fields.Single(field => field.FieldId == template.PriceId).Value);

        var key = Guid.NewGuid();
        var (held, letGo) = ArmOrderLock();
        HttpResponseMessage? waiting;
        try
        {
            var first = PostAcceptAsync(director, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
            await held.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            waiting = await PostAcceptAsync(second, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
            letGo.TrySetResult();
            var committed = await ReadOrderAsync(await first);
            Assert.Equal(HttpStatusCode.Conflict, waiting.StatusCode);
            await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
            var found = await director.GetFromJsonAsync<PriceCommit>($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
            Assert.Equal(committed.AgreedPrice!.History[0].Id, found!.VersionId);
            var recovered = await AcceptAsync(director, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
            Assert.Equal(committed.AgreedPrice.History[0].Id, recovered.AgreedPrice!.History[0].Id);
        }
        finally
        {
            letGo.TrySetResult();
            fixture.Factory.PriceFault.Clear();
        }

        Assert.Equal(1, await VersionCountAsync(rollback.Id));
        Assert.Equal(1, await AdjustmentCountAsync(rollback.Id));
        var changedKey = await PostAcceptAsync(director, rollback, rollbackResult, template.PriceId, 0, AgreedPriceRules.NoTax, "Different", key);
        await AuthClient.AssertErrorAsync(changedKey, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await VersionCountAsync(rollback.Id));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var failure = await Record.ExceptionAsync(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE calculation.result_outputs SET value_text = '1' WHERE result_id = {rollbackResult.ResultId}",
            TestContext.Current.CancellationToken));
        Assert.Contains("sealed calculation result", failure?.ToString(), StringComparison.Ordinal);
        Assert.Equal("150000", (await ReadAsync(director, rollback.Id, 1)).Fields.Single(field => field.FieldId == template.PriceId).Value);
    }

    [Fact]
    public async Task Accept_ReplaysALegacyFingerprint_AndRejectsAConfirmationOnThatKey()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var template = await PublishAsync(director, "price");
        var orderType = await CreateOrderTypeAsync(director, "Brochure");
        await LinkAsync(director, orderType, template.TemplateId);
        var company = await CreateCompanyAsync(director, "North client");
        var order = await CreateOrderAsync(director, company.Id, orderType.Id, "Poster");
        var saved = await SaveAsync(director, order, template, 0, "150000");
        var key = Guid.NewGuid();
        var priced = await AcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
        var command = AgreedPriceValidation.NormalizeCalculation(0, order.Version, saved.ResultId, template.PriceId, AgreedPriceRules.IncludesTax, null);
        var legacy = AgreedPriceValidation.LegacyCalculationFingerprint(order.Id, saved.ResultId, template.PriceId, command);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var stored = await db.IdempotencyRecords.AsNoTracking()
                .Where(record => record.IdempotencyKey == key)
                .Select(record => record.Fingerprint)
                .SingleAsync(TestContext.Current.CancellationToken);
            Assert.NotEqual(legacy, stored.Trim());
            var updated = await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.idempotency_records SET fingerprint = {legacy} WHERE idempotency_key = {key}",
                TestContext.Current.CancellationToken);
            Assert.Equal(1, updated);
        }

        var replay = await AcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, replay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        var confirmed = await PostAcceptAsync(director, order, saved, template.PriceId, 0, AgreedPriceRules.IncludesTax, null, key, creditConfirmation: "client-supplied-plan");
        await AuthClient.AssertErrorAsync(confirmed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        Assert.Equal(priced.AgreedPrice.History[0].Id, (await GetOrderAsync(director, order.Id)).AgreedPrice!.History[0].Id);
    }

    private (TaskCompletionSource Entered, TaskCompletionSource Release) ArmOrderLock()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.PriceFault.ArmLock(entered, release.Task);
        return (entered, release);
    }

    private async Task WaitForWaitingAdvisoryLockAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(4);
        while (DateTime.UtcNow < deadline)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var connection = db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted";
            var waiting = Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
            if (waiting > 0)
            {
                return;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("Timed out waiting for the order lock.");
    }

    private async Task RejectAsync(
        HttpClient director,
        Guid companyId,
        Guid orderTypeId,
        TemplateRow template,
        string width,
        string field,
        string message)
    {
        var order = await CreateOrderAsync(director, companyId, orderTypeId, width);
        var saved = await SaveAsync(director, order, template, 0, width);
        await AssertRejectedAsync(director, order, saved, template.PriceId, field, message);
    }

    private async Task AssertRejectedAsync(HttpClient director, OrderRow order, SavedRow saved, string fieldId, string field, string message)
    {
        var before = await VersionCountAsync(order.Id);
        var response = await PostAcceptAsync(director, order, saved, fieldId, order.AgreedPrice?.Sequence ?? 0, AgreedPriceRules.IncludesTax, null);
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(message, error.Errors![field]);
        Assert.Equal(before, await VersionCountAsync(order.Id));
        Assert.Equal(before == 0 ? 0 : 1, await ObligationCountAsync(order.Id));
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.True(setup.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.OK);
        if (setup.StatusCode == HttpStatusCode.NoContent)
        {
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        }

        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username, string password)
    {
        var client = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(client, "/api/auth/login", new { username, password })).StatusCode);
        return client;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdRow>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid roleId)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds = new[] { roleId } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<TemplateRow> PublishAsync(
        HttpClient client,
        string priceKey,
        string? otherKey = null,
        bool release = true,
        string? unit = "AMD",
        string? formula = null)
    {
        var elements = new List<object>
        {
            new { key = "width", label = "Width", role = "input", kind = "number", unit, inputDecimalPlaces = 4, sortOrder = 0 },
            new { key = priceKey, label = "Selling price", role = "calculated", kind = "number", unit, formula = formula ?? "width", sensitivityClass = "selling_price", sortOrder = 2 },
        };
        if (otherKey is not null)
        {
            elements.Insert(1, new { key = "extra", label = "Extra", role = "input", kind = "number", unit, inputDecimalPlaces = 4, sortOrder = 1 });
            elements.Add(new { key = otherKey, label = "Second price", role = "calculated", kind = "number", unit, formula = "extra", sensitivityClass = "selling_price", sortOrder = 3 });
        }

        var created = await ReadDraftAsync(await AuthClient.PostAsync(client, "/api/calculation/templates", new { name = priceKey + " " + unit + " calculator", elements }));
        var current = created;
        if (release)
        {
            foreach (var element in created.Elements.Where(element => element.Key is "price" or "other"))
            {
                current = await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/releases", new { token = current.Token, fieldId = element.FieldId }));
            }
        }

        var published = release
            ? await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/publish", new { token = current.Token }))
            : await ReadDraftAsync(await AuthClient.PostAsync(client, $"/api/calculation/templates/{created.Id}/publish", new { token = created.Token }));
        return new TemplateRow(
            created.Id,
            published.VersionId,
            published.Elements.Single(element => element.Key == "width").FieldId!,
            published.Elements.Single(element => element.Key == priceKey).FieldId!,
            otherKey is null ? null : published.Elements.Single(element => element.Key == otherKey).FieldId,
            published.Elements.SingleOrDefault(element => element.Key == "extra")?.FieldId);
    }

    private static async Task<SavedRow> SaveAsync(HttpClient client, OrderRow order, TemplateRow template, int sequence, string? width, string? extra = null)
    {
        var inputs = new List<object>();
        if (width is not null)
        {
            inputs.Add(new { fieldId = template.InputId, value = width });
        }

        if (extra is not null && template.ExtraId is not null)
        {
            inputs.Add(new { fieldId = template.ExtraId, value = extra });
        }

        var response = await AuthClient.PostAsync(
            client,
            $"/api/calculation/orders/{order.Id}/results",
            new { expectedSequence = sequence, expectedOrderVersion = order.Version, templateVersionId = template.VersionId, inputs, selections = Array.Empty<object>() },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<SavedRow>(TestContext.Current.CancellationToken))!;
    }

    private static object Body(TemplateRow template, string width) => new
    {
        templateVersionId = template.VersionId,
        inputs = new[] { new { fieldId = template.InputId, value = width } },
        selections = Array.Empty<object>(),
    };

    private static async Task<OrderRow> AcceptAsync(
        HttpClient client,
        OrderRow order,
        SavedRow saved,
        string fieldId,
        int expectedSequence,
        string taxTreatment,
        string? reason,
        Guid? key = null,
        decimal? trustedAmount = null,
        string? creditConfirmation = null)
    {
        var response = await PostAcceptAsync(client, order, saved, fieldId, expectedSequence, taxTreatment, reason, key, trustedAmount, creditConfirmation: creditConfirmation);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostAcceptAsync(
        HttpClient client,
        OrderRow order,
        SavedRow saved,
        string fieldId,
        int expectedSequence,
        string taxTreatment,
        string? reason,
        Guid? key = null,
        decimal? trustedAmount = null,
        int? expectedVersion = null,
        string? creditConfirmation = null) =>
        AuthClient.PostAsync(
            client,
            $"/api/work/orders/{order.Id}/agreed-price/calculation",
            new
            {
                expectedSequence,
                expectedOrderVersion = expectedVersion ?? order.Version,
                calculationResultId = saved.ResultId,
                outputFieldId = fieldId,
                taxTreatment,
                reason,
                amount = trustedAmount,
                currency = trustedAmount is null ? null : "USD",
                released = trustedAmount is null ? (bool?)null : true,
                creditConfirmation,
            },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = (key ?? Guid.NewGuid()).ToString() });

    private static async Task<OrderRow> AgreeManuallyAsync(HttpClient client, OrderRow order, decimal amount, string taxTreatment, string? reason)
    {
        var response = await PostManualAsync(client, order, 0, order.Version, amount, taxTreatment, reason);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostManualAsync(
        HttpClient client,
        OrderRow order,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string taxTreatment,
        string? reason) =>
        AuthClient.PostAsync(
            client,
            $"/api/work/orders/{order.Id}/agreed-price",
            new { expectedSequence, expectedOrderVersion, amount, currency = AgreedPriceRules.Amd, taxTreatment, reason },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });

    private static async Task<OrderRow> ReadOrderAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<SavedRow> ReadAsync(HttpClient client, Guid orderId, int sequence) =>
        (await client.GetFromJsonAsync<SavedRow>($"/api/calculation/orders/{orderId}/results/{sequence}", TestContext.Current.CancellationToken))!;

    private static async Task<OrderRow> GetOrderAsync(HttpClient client, Guid id, bool project = false) =>
        (await client.GetFromJsonAsync<OrderRow>(project ? $"/api/work/projects/{id}" : $"/api/work/orders/{id}", TestContext.Current.CancellationToken))!;

    private static async Task<OrderRow> FinishAsync(HttpClient client, OrderRow order)
    {
        var response = await AuthClient.PostAsync(client, $"/api/work/orders/{order.Id}/finish", new { reason = "Done.", version = order.Version });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderRow> CancelAsync(HttpClient client, OrderRow order)
    {
        var response = await PostCancelAsync(client, order.Id, order.Version, "Not wanted.");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostCancelAsync(HttpClient client, Guid orderId, int version, string reason) =>
        AuthClient.PostAsync(client, $"/api/work/orders/{orderId}/cancel", new { reason, version });

    private static async Task<OrderRow> UpdateTypeAsync(HttpClient client, OrderRow order, Guid companyId, Guid orderTypeId)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            kind = "standalone",
            customerKind = "company",
            customerId = companyId,
            orderTypeId,
            title = "Poster",
            quantity = 1,
            workState = "needs_clarification",
            version = order.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<DraftRow> ReadDraftAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, json);
        return (await response.Content.ReadFromJsonAsync<DraftRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderTypeRow> CreateOrderTypeAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task LinkAsync(HttpClient client, OrderTypeRow orderType, Guid templateId)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/order-types/{orderType.Id}/calculator-template", new { version = orderType.Version, templateId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<IdRow> CreateCompanyAsync(HttpClient client, string name)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, phone = (string?)null, email = (string?)null, isClient = true, isSupplier = false, stage = "established", isActive = true },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderRow> CreateOrderAsync(HttpClient client, Guid companyId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "standalone", customerKind = "company", customerId = companyId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderRow> CreateChildAsync(HttpClient client, Guid projectId, Guid orderTypeId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/orders",
            new { kind = "project", projectId, orderTypeId, title, quantity = 1, workState = "needs_clarification" },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderRow>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<IdRow> CreateProjectAsync(HttpClient client, Guid companyId, string title)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/projects",
            new { customerKind = "company", customerId = companyId, title },
            headers: new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdRow>(TestContext.Current.CancellationToken))!;
    }

    private async Task<int> VersionCountAsync(Guid orderId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.AgreedPriceVersions.CountAsync(version => version.OrderId == orderId, TestContext.Current.CancellationToken);
    }

    private async Task<int> ObligationCountAsync(Guid orderId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Obligations.CountAsync(
            obligation => obligation.OwnerId == orderId && obligation.Kind == FinanceRules.CustomerReceivable,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> AdjustmentCountAsync(Guid orderId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var obligationId = await db.Obligations
            .Where(obligation => obligation.OwnerId == orderId && obligation.Kind == FinanceRules.CustomerReceivable)
            .Select(obligation => obligation.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
        return await db.ObligationAdjustments.CountAsync(adjustment => adjustment.ObligationId == obligationId, TestContext.Current.CancellationToken);
    }

    private sealed record TemplateRow(Guid TemplateId, Guid VersionId, string InputId, string PriceId, string? OtherId, string? ExtraId);

    private sealed class DraftRow
    {
        public Guid Id { get; set; }

        public Guid VersionId { get; set; }

        public int? Token { get; set; }

        public ElementRow[] Elements { get; set; } = [];
    }

    private sealed class ElementRow
    {
        public string? FieldId { get; set; }

        public string? Key { get; set; }
    }

    private sealed record OrderTypeRow(Guid Id, int Version);

    private sealed record IdRow(Guid Id);

    private sealed class OrderRow
    {
        public Guid Id { get; set; }

        public int Version { get; set; }

        public DateTimeOffset? WorkFinishedAt { get; set; }

        public DateTimeOffset? CancelledAt { get; set; }

        public PriceRow? AgreedPrice { get; set; }

        public ReceivableRow? Receivable { get; set; }

        public string SettlementState { get; set; } = "";
    }

    private sealed class PriceRow
    {
        public int Sequence { get; set; }

        public decimal Amount { get; set; }

        public string TaxTreatment { get; set; } = "";

        public bool CancellationTreatmentPending { get; set; }

        public VersionRow[] History { get; set; } = [];
    }

    private sealed class VersionRow
    {
        public Guid Id { get; set; }

        public string SourceKind { get; set; } = "";

        public Guid? CalculationResultId { get; set; }

        public string? OutputFieldId { get; set; }

        public int Sequence { get; set; }
    }

    private sealed class ReceivableRow
    {
        public decimal Amount { get; set; }

        public string CancellationTreatment { get; set; } = "";

        public AdjustmentRow[] Adjustments { get; set; } = [];
    }

    private sealed record AdjustmentRow(decimal Delta);

    private sealed class SavedRow
    {
        public Guid ResultId { get; set; }

        public int Sequence { get; set; }

        public bool PreviousType { get; set; }

        public FieldRow[] Fields { get; set; } = [];
    }

    private sealed class FieldRow
    {
        public string FieldId { get; set; } = "";

        public string? State { get; set; }

        public string? Value { get; set; }

        public bool AgreedPriceEligible { get; set; }
    }

    private sealed record PermissionRow(Guid Id, string Code);

    private sealed record RoleRow(Guid Id, bool IsSystem);

    private sealed record PriceCommit(Guid VersionId, Guid? OrderId, int Sequence);
}
