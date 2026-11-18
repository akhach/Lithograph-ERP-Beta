using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task CreditRelease_FreesTheNewestAllocation_WithoutMovingTheAccount()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var cashReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "30000", obligation, "30000", Guid.NewGuid()));
            var bankReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "90000", obligation, "90000", Guid.NewGuid()));
            var movements = await MovementCountAsync();
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("90000", await AccountBalanceAsync(director, "City bank"));

            var preview = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "Reduce the agreed price");
            Assert.Equal(150_000m, preview.CurrentAmount);
            Assert.Equal(100_000m, preview.ProposedAmount);
            Assert.Equal(120_000m, preview.AllocatedAmount);
            Assert.Equal(20_000m, preview.ExcessAmount);
            Assert.Equal("North Press", preview.CustomerName);
            Assert.Equal(AllocationRules.CreditStatement, preview.Statement);
            Assert.Equal(AllocationRules.CreditNoMovement, preview.NoMovement);
            var line = Assert.Single(preview.Releases);
            Assert.Equal(bankReceipt.Id, line.ReceiptId);
            Assert.Equal("City bank", line.AccountName);
            Assert.Equal(20_000m, line.Amount);
            Assert.False(string.IsNullOrWhiteSpace(preview.Confirmation));

            var priceKey = Guid.NewGuid();
            var missing = await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", priceKey);
            var missingError = await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.CreditRequiredMessage, missingError.Errors!["creditConfirmed"][0]);
            var invented = await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", priceKey, "client-supplied-plan");
            var inventedError = await AuthClient.AssertErrorAsync(invented, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.CreditStaleMessage, inventedError.Errors!["creditConfirmed"][0]);
            Assert.Equal(1, await VersionCountAsync(order.Id));
            Assert.Equal(0, await IdempotencyCountAsync(priceKey));
            Assert.Equal("90000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{bankReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            var reduced = await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", priceKey, preview.Confirmation);
            Assert.Equal(100_000m, reduced.AgreedPrice!.Amount);
            Assert.Equal(100_000m, reduced.Receivable!.Amount);
            Assert.Equal([-50_000m, 150_000m], reduced.Receivable.Adjustments.Select(adjustment => adjustment.Delta).Order());
            Assert.Equal(SettlementStates.Settled, reduced.SettlementState);
            Assert.Equal(priced.AgreedPrice!.History[0].Id, reduced.AgreedPrice.History.Single(version => version.Sequence == 1).Id);
            var bankAfter = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{bankReceipt.Id}", TestContext.Current.CancellationToken));
            var cashAfter = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{cashReceipt.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("70000", bankAfter.AllocatedAmount);
            Assert.Equal("20000", bankAfter.UnappliedAmount);
            Assert.Equal("30000", cashAfter.AllocatedAmount);
            Assert.Equal("0", cashAfter.UnappliedAmount);
            Assert.Equal("30000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("90000", await AccountBalanceAsync(director, "City bank"));
            Assert.Equal(movements, await MovementCountAsync());
            Assert.Equal(1, await ObligationCountAsync(order.Id));
            var changes = await PriceChangeRowsAsync(obligation);
            var change = Assert.Single(changes);
            Assert.Equal(bankReceipt.Id, change.ReceiptId);
            Assert.Equal(-20_000m, change.Delta);
            Assert.Equal(2, await AllocationKindCountAsync(obligation, AllocationRules.Allocate));
            Assert.Equal(company.Id, await ReceiptCustomerAsync(bankReceipt.Id));

            var replay = await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", priceKey, preview.Confirmation);
            Assert.Equal(reduced.AgreedPrice.History.Single(version => version.Sequence == 2).Id, replay.AgreedPrice!.History.Single(version => version.Sequence == 2).Id);
            Assert.Equal(1, await PriceChangeCountAsync(obligation));
            var changed = await PostPriceAsync(director, order.Id, 1, priced.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", priceKey, preview.Confirmation);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
            var recovered = await director.GetFromJsonAsync<PriceCommit>($"/api/work/price-approvals/{priceKey}", TestContext.Current.CancellationToken);
            Assert.Equal(replay.AgreedPrice.History.Single(version => version.Sequence == 2).Id, recovered!.VersionId);
            Assert.Equal("70000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{bankReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CreditRelease_SkipsEarlierReceipts_AndOrdinaryReductionsNeedNoCredit()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var card = await OpenAccountAsync(director, "Card account", "bank");
            var cashReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "30000", obligation, "30000", Guid.NewGuid()));
            var bankReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "90000", obligation, "90000", Guid.NewGuid()));
            Assert.Equal(HttpStatusCode.OK, (await PostAllocateAsync(director, cashReceipt.Id, "release", obligation, "10000", Guid.NewGuid())).StatusCode);
            var partial = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "Release the later bank allocation");
            Assert.Equal(110_000m, partial.AllocatedAmount);
            Assert.Equal(10_000m, partial.ExcessAmount);
            var partialLine = Assert.Single(partial.Releases);
            Assert.Equal(bankReceipt.Id, partialLine.ReceiptId);
            Assert.Equal(10_000m, partialLine.Amount);
            var released = await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Release the later bank allocation", Guid.NewGuid(), partial.Confirmation);
            Assert.Equal(100_000m, released.Receivable!.Amount);
            Assert.Equal("80000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{bankReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("20000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{cashReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal(1, await AllocationKindCountAsync(obligation, AllocationRules.Release));
            Assert.Equal(1, await AllocationKindCountAsync(obligation, AllocationRules.PriceChange));

            var spanned = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Spanned"));
            var spannedPrice = await AgreeAsync(director, spanned.Id, 0, spanned.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var spannedObligation = await ObligationIdAsync(director, $"/api/work/orders/{spanned.Id}");
            var oldCash = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "30000", spannedObligation, "30000", Guid.NewGuid()));
            var middle = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "50000", spannedObligation, "50000", Guid.NewGuid()));
            var newest = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, card, company.Id, "40000", spannedObligation, "40000", Guid.NewGuid()));
            var span = await PreviewOrderAsync(director, spanned.Id, 1, spannedPrice.Version, 50_000m, "Release across the newest receipts");
            Assert.Equal(70_000m, span.ExcessAmount);
            Assert.Equal([newest.Id, middle.Id], span.Releases.Select(release => release.ReceiptId));
            Assert.Equal([40_000m, 30_000m], span.Releases.Select(release => release.Amount));
            await AgreeAsync(director, spanned.Id, 1, spannedPrice.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Release across the newest receipts", Guid.NewGuid(), span.Confirmation);
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{newest.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("20000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{middle.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("30000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{oldCash.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            var covered = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Covered"));
            var coveredPrice = await AgreeAsync(director, covered.Id, 0, covered.Version, 80_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var coveredObligation = await ObligationIdAsync(director, $"/api/work/orders/{covered.Id}");
            var coveredReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "50000", coveredObligation, "50000", Guid.NewGuid()));
            var exact = await PreviewOrderAsync(director, covered.Id, 1, coveredPrice.Version, 50_000m, "Match the allocation");
            Assert.Equal(0m, exact.ExcessAmount);
            Assert.Empty(exact.Releases);
            Assert.Null(exact.Confirmation);
            var matched = await AgreeAsync(director, covered.Id, 1, coveredPrice.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Match the allocation");
            Assert.Equal(50_000m, matched.Receivable!.Amount);
            Assert.Equal(0, await AllocationKindCountAsync(coveredObligation, AllocationRules.PriceChange));
            Assert.Equal("50000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{coveredReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            var above = await PreviewOrderAsync(director, covered.Id, 2, matched.Version, 60_000m, "Raise it above the allocation");
            Assert.Equal(0m, above.ExcessAmount);
            var raised = await AgreeAsync(director, covered.Id, 2, matched.Version, 60_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Raise it above the allocation");
            Assert.Equal(60_000m, raised.Receivable!.Amount);
            Assert.Equal(0, await AllocationKindCountAsync(coveredObligation, AllocationRules.PriceChange));
            var tax = await PreviewOrderAsync(director, covered.Id, 3, raised.Version, 60_000m, "Tax treatment only");
            Assert.Equal(0m, tax.ExcessAmount);
            var taxOnly = await AgreeAsync(director, covered.Id, 3, raised.Version, 60_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "Tax treatment only");
            Assert.Equal(60_000m, taxOnly.Receivable!.Amount);
            Assert.Equal(3, taxOnly.Receivable.Adjustments.Length);
            Assert.Equal(0, await AllocationKindCountAsync(coveredObligation, AllocationRules.PriceChange));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CreditRelease_RejectsAStalePlan_UntilThePreviewIsRepeated()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var original = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", Guid.NewGuid()));
            var preview = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "First plan");

            var added = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "10000", obligation, "10000", Guid.NewGuid()));
            await AssertStaleAsync(director, order.Id, 1, priced.Version, 100_000m, "First plan", preview.Confirmation!);
            Assert.Equal(1, await VersionCountAsync(order.Id));
            Assert.Equal("120000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{original.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            Assert.Equal(HttpStatusCode.OK, (await PostAllocateAsync(director, original.Id, "release", obligation, "5000", Guid.NewGuid())).StatusCode);
            await AssertStaleAsync(director, order.Id, 1, priced.Version, 100_000m, "First plan", preview.Confirmation!);
            Assert.Equal("115000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{original.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            var replaced = await PostCorrectionAsync(director, original.Id, "replace", cash, "company", company.Id, "120000", AllocationDay, null, "Same customer", Guid.NewGuid(), false);
            Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
            var replacementId = (await ReadCorrectionAsync(replaced)).ReplacementReceiptId!.Value;
            await AssertStaleAsync(director, order.Id, 1, priced.Version, 100_000m, "First plan", preview.Confirmation!);
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{original.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            var current = await ReadPriceAsync(director, order.Id);
            var raised = await AgreeAsync(second, order.Id, 1, current.Version, 140_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Still above the receipts");
            await AssertStaleAsync(director, order.Id, 2, raised.Version, 100_000m, "First plan", preview.Confirmation!);
            Assert.Equal(140_000m, (await ReadPriceAsync(director, order.Id)).AgreedPrice!.Amount);

            var fresh = await PreviewOrderAsync(director, order.Id, 2, raised.Version, 100_000m, "Reviewed again");
            Assert.Equal(25_000m, fresh.ExcessAmount);
            Assert.NotEqual(preview.Confirmation, fresh.Confirmation);
            var confirmed = await AgreeAsync(director, order.Id, 2, raised.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reviewed again", Guid.NewGuid(), fresh.Confirmation);
            Assert.Equal(100_000m, confirmed.Receivable!.Amount);
            Assert.Equal(SettlementStates.Settled, confirmed.SettlementState);
            Assert.Equal("10000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{added.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("90000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{replacementId}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("120000", await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal("10000", await AccountBalanceAsync(director, "City bank"));
            Assert.Equal(company.Id, await ReceiptCustomerAsync(replacementId));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CreditRelease_RollsBackEachWrite_AndRecoversTheOriginalKey()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", Guid.NewGuid()));
            var preview = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "Confirmed plan");
            var key = Guid.NewGuid();

            fixture.Factory.PriceFault.AfterVersion = 1;
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            fixture.Factory.PriceFault.Clear();
            fixture.Factory.PriceFault.AfterAdjustment = 1;
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            fixture.Factory.PriceFault.Clear();
            fixture.Factory.PriceFault.AfterReceivable = 1;
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            fixture.Factory.PriceFault.Clear();
            Assert.Equal(1, await VersionCountAsync(order.Id));
            Assert.Equal(0, await IdempotencyCountAsync(key));
            Assert.Equal(0, await PriceChangeCountAsync(obligation));
            Assert.Equal("120000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);

            var (entered, release) = ArmOrderLock();
            try
            {
                var first = PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
                var waiting = await PostPriceAsync(second, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation);
                await AuthClient.AssertErrorAsync(waiting, HttpStatusCode.Conflict, ErrorCodes.IdempotencyInProgress);
                release.TrySetResult();
                var committed = await AgreeFromAsync(await first);
                Assert.Equal(100_000m, committed.Receivable!.Amount);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.PriceFault.Clear();
            }

            var replay = await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation);
            Assert.Equal(2, replay.AgreedPrice!.History.Length);
            Assert.Single(await PriceChangeRowsAsync(obligation));
            var changed = await PostPriceAsync(director, order.Id, 1, priced.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Confirmed plan", key, preview.Confirmation);
            await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.PriceFault.Clear();
        }
    }

    [Fact]
    public async Task CreditRelease_LosesToAConcurrentAllocation_AndKeepsTheTriggers()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "120000", obligation, "120000", Guid.NewGuid()));
            var preview = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "During another allocation");
            var unallocated = await ReadReceiptAsync(await PostReceiptAsync(director, bank, "company", company.Id, "10000", "Competing"));
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.ReceiptFault.ArmLock(entered, release.Task);
            try
            {
                var allocating = PostAllocateAsync(director, unallocated.Id, "allocate", obligation, "10000", Guid.NewGuid());
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
                var reducing = PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "During another allocation", Guid.NewGuid(), preview.Confirmation);
                await Task.Delay(300, TestContext.Current.CancellationToken);
                release.TrySetResult();
                Assert.Equal(HttpStatusCode.OK, (await allocating).StatusCode);
                await AuthClient.AssertErrorAsync(await reducing, HttpStatusCode.Conflict, ErrorCodes.ConflictRetry);
            }
            finally
            {
                release.TrySetResult();
                fixture.Factory.ReceiptFault.Clear();
            }

            Assert.Equal(1, await VersionCountAsync(order.Id));
            Assert.Equal("120000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal(0, await PriceChangeCountAsync(obligation));
            var fresh = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "During another allocation");
            Assert.NotEqual(preview.Confirmation, fresh.Confirmation);
            await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "During another allocation", Guid.NewGuid(), fresh.Confirmation);

            var left = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Left"));
            var right = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Right"));
            await AgreeAsync(director, left.Id, 0, left.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await AgreeAsync(director, right.Id, 0, right.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var leftObligation = await ObligationIdAsync(director, $"/api/work/orders/{left.Id}");
            var rightObligation = await ObligationIdAsync(director, $"/api/work/orders/{right.Id}");
            var shared = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "80000", leftObligation, "40000", Guid.NewGuid()));
            Assert.Equal(HttpStatusCode.OK, (await PostAllocateAsync(director, shared.Id, "allocate", rightObligation, "40000", Guid.NewGuid())).StatusCode);
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var sample = await db.ReceiptAllocations.AsNoTracking().FirstAsync(row => row.ObligationId == leftObligation, TestContext.Current.CancellationToken);
            var pair = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.CreateVersion7()}, {shared.Id}, {leftObligation}, {"price_change"}, {-50000}, {sample.ActorUserId}, {Guid.CreateVersion7()}, {DateTimeOffset.UtcNow})
                """,
                TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.RaiseException, pair.SqlState);
            Assert.Contains("cannot release more than it allocated", pair.MessageText, StringComparison.Ordinal);
            var floor = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.obligation_adjustments
                    (id, obligation_id, delta, reason, price_version_id, actor_user_id, adjusted_at, idempotency_key)
                VALUES
                    ({Guid.CreateVersion7()}, {obligation}, {-1}, {"too low"}, {(Guid?)null}, {sample.ActorUserId}, {DateTimeOffset.UtcNow}, {Guid.CreateVersion7()})
                """,
                TestContext.Current.CancellationToken));
            Assert.Equal(PostgresErrorCodes.RaiseException, floor.SqlState);
            Assert.Contains("cannot fall below its allocations", floor.MessageText, StringComparison.Ordinal);
            Assert.Equal(100_000m, (await ReadPriceAsync(director, order.Id)).Receivable!.Amount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
            fixture.Factory.ReceiptFault.Clear();
        }
    }

    [Fact]
    public async Task CreditRelease_StaysOnTheProject_AndDoesNotBypassCancellation()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var project = await CreateProjectAsync(director, company.Id, "Install", null, null);
            var priced = await AgreeProjectAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/projects/{project.Id}");
            var cash = await OpenAccountAsync(director, "Desk cash", "cash");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "80000", obligation, "80000", Guid.NewGuid()));
            var before = await AccountBalanceAsync(director, "Desk cash");
            var preview = await PreviewProjectAsync(director, project.Id, 1, priced.Version, 70_000m, "Smaller project");
            Assert.Equal(10_000m, preview.ExcessAmount);
            Assert.Equal(receipt.Id, Assert.Single(preview.Releases).ReceiptId);
            var reduced = await AgreeProjectAsync(director, project.Id, 1, priced.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Smaller project", Guid.NewGuid(), preview.Confirmation);
            Assert.Equal(70_000m, reduced.Receivable!.Amount);
            Assert.Equal(SettlementStates.Settled, reduced.SettlementState);
            Assert.Equal("70000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("10000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
            Assert.Equal(before, await AccountBalanceAsync(director, "Desk cash"));
            Assert.Equal(company.Id, await ReceiptCustomerAsync(receipt.Id));

            var permissions = (await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            var viewWork = permissions.Single(permission => permission.Code == PermissionCatalog.ViewWork.Code).Id;
            var viewPartners = permissions.Single(permission => permission.Code == PermissionCatalog.ViewPartners.Code).Id;
            var selling = permissions.Single(permission => permission.Code == PermissionCatalog.ViewSellingPrice.Code).Id;
            var money = permissions.Single(permission => permission.Code == PermissionCatalog.ViewCustomerMoney.Code).Id;
            await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Clerk", [viewWork, viewPartners, selling, money])]);
            using var clerk = await SignedInAsync("clerk");
            var deniedPreview = await AuthClient.PostAsync(clerk, $"/api/work/projects/{project.Id}/agreed-price/credit-preview", new
            {
                expectedSequence = 2,
                expectedProjectVersion = reduced.Version,
                amount = 60_000m,
                currency = AgreedPriceRules.Amd,
                taxTreatment = AgreedPriceRules.IncludesTax,
                reason = "Not a director",
            });
            await AuthClient.AssertErrorAsync(deniedPreview, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostProjectPriceAsync(clerk, project.Id, 2, reduced.Version, 60_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Not a director", Guid.NewGuid(), preview.Confirmation),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);

            var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
            var childPreview = await AuthClient.PostAsync(director, $"/api/work/orders/{child.Id}/agreed-price/credit-preview", new
            {
                expectedSequence = 0,
                expectedOrderVersion = child.Version,
                amount = 10_000m,
                currency = AgreedPriceRules.Amd,
                taxTreatment = AgreedPriceRules.IncludesTax,
            });
            var childError = await AuthClient.AssertErrorAsync(childPreview, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("does not have its own agreed price", childError.Errors!["orderId"][0], StringComparison.Ordinal);

            var standalone = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Plain"));
            var standalonePrice = await AgreeAsync(director, standalone.Id, 0, standalone.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var standaloneObligation = await ObligationIdAsync(director, $"/api/work/orders/{standalone.Id}");
            await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, cash, company.Id, "20000", standaloneObligation, "20000", Guid.NewGuid()));
            var cancelled = await CancelOrderAsync(director, standalone.Id, standalonePrice.Version, "Stopped.");
            var cancelledPreview = await AuthClient.PostAsync(director, $"/api/work/orders/{standalone.Id}/agreed-price/credit-preview", new
            {
                expectedSequence = 1,
                expectedOrderVersion = cancelled.Version,
                amount = 10_000m,
                currency = AgreedPriceRules.Amd,
                taxTreatment = AgreedPriceRules.IncludesTax,
                reason = "After cancellation",
            });
            var cancelledError = await AuthClient.AssertErrorAsync(cancelledPreview, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("A cancelled order cannot be priced.", cancelledError.Errors!["orderId"]);
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(director, standalone.Id, 1, cancelled.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "After cancellation", Guid.NewGuid(), "confirmed"),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(1, await VersionCountAsync(standalone.Id));
            var pendingAllocation = await PostAllocateAsync(director, receipt.Id, "allocate", standaloneObligation, "1000", Guid.NewGuid());
            var pendingError = await AuthClient.AssertErrorAsync(pendingAllocation, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains(AllocationRules.PendingMessage, pendingError.Errors!.Values.SelectMany(messages => messages));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task LegacyPriceFingerprint_ReplaysTheSameRequest_AndRejectsADifferentPayload()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var key = Guid.NewGuid();
        var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var command = AgreedPriceValidation.Normalize(0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        var legacy = AgreedPriceValidation.LegacyFingerprint(order.Id, command);
        await ReplaceFingerprintAsync(key, legacy);
        var replay = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, replay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        Assert.Equal(1, await IdempotencyCountAsync(key));

        var confirmed = await PostPriceAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key, "client-supplied-plan");
        await AuthClient.AssertErrorAsync(confirmed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        var changed = await PostPriceAsync(director, order.Id, 0, order.Version, 140_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        var recovered = await director.GetFromJsonAsync<PriceCommit>($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        Assert.Equal(priced.AgreedPrice.History[0].Id, recovered!.VersionId);
        Assert.Equal(order.Id, recovered.OrderId);

        var project = await CreateProjectAsync(director, company.Id, "Install", null, null);
        var projectKey = Guid.NewGuid();
        var projectPrice = await AgreeProjectAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, projectKey);
        var projectCommand = AgreedPriceValidation.NormalizeProject(0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await ReplaceFingerprintAsync(projectKey, AgreedPriceValidation.LegacyProjectFingerprint(project.Id, projectCommand));
        var projectReplay = await AgreeProjectAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, projectKey);
        Assert.Equal(projectPrice.AgreedPrice!.History[0].Id, projectReplay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await ProjectVersionCountAsync(project.Id));
        var projectConfirmed = await PostProjectPriceAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, projectKey, "client-supplied-plan");
        await AuthClient.AssertErrorAsync(projectConfirmed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await ProjectVersionCountAsync(project.Id));
        var projectFound = await director.GetFromJsonAsync<ProjectPriceCommit>($"/api/work/price-approvals/{projectKey}", TestContext.Current.CancellationToken);
        Assert.Equal(projectPrice.AgreedPrice.History[0].Id, projectFound!.VersionId);
        Assert.Equal(project.Id, projectFound.ProjectId);
    }

    [Fact]
    public async Task CreditRelease_RecoversAfterTheCommittedResponseIsDropped()
    {
        await fixture.ResetAsync();
        UseCreditClock();
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "120000", obligation, "120000", Guid.NewGuid()));
            var movements = await MovementCountAsync();
            var balance = await AccountBalanceAsync(director, "City bank");
            var preview = await PreviewOrderAsync(director, order.Id, 1, priced.Version, 100_000m, "Reduce the agreed price");
            Assert.Equal(20_000m, preview.ExcessAmount);
            Assert.False(string.IsNullOrWhiteSpace(preview.Confirmation));
            var key = Guid.NewGuid();
            fixture.Factory.PriceFault.Clear();
            fixture.Factory.PriceFault.AfterCommitted = 1;
            var dropped = await PostPriceAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", key, preview.Confirmation);
            await AuthClient.AssertErrorAsync(dropped, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.Equal(2, await VersionCountAsync(order.Id));
            Assert.Equal(1, await PriceChangeCountAsync(obligation));
            Assert.Equal(1, await IdempotencyCountAsync(key));
            Assert.Equal(movements, await MovementCountAsync());
            Assert.Equal(balance, await AccountBalanceAsync(director, "City bank"));
            Assert.Equal("100000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("20000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{receipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
            var recovered = await director.GetFromJsonAsync<PriceCommit>($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
            Assert.Equal(order.Id, recovered!.OrderId);
            Assert.Equal(2, recovered.Sequence);

            var permissions = (await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken))!;
            var viewWork = permissions.Single(permission => permission.Code == PermissionCatalog.ViewWork.Code).Id;
            await CreateUserAsync(director, "reader", [await CreateRoleAsync(director, "Reader", [viewWork])]);
            using var reader = await SignedInAsync("reader");
            await AuthClient.AssertErrorAsync(
                await reader.GetAsync($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            await AuthClient.AssertErrorAsync(
                await PostPriceAsync(reader, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", key, preview.Confirmation),
                HttpStatusCode.Forbidden,
                ErrorCodes.Forbidden);
            Assert.Equal(2, await VersionCountAsync(order.Id));
            Assert.Equal(1, await PriceChangeCountAsync(obligation));

            var replay = await AgreeAsync(director, order.Id, 1, priced.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Reduce the agreed price", key, preview.Confirmation);
            Assert.Equal(recovered.VersionId, replay.AgreedPrice!.History.Single(version => version.Sequence == 2).Id);
            Assert.Equal(2, await VersionCountAsync(order.Id));
            Assert.Equal(1, await PriceChangeCountAsync(obligation));
            Assert.Equal(movements, await MovementCountAsync());
            Assert.Equal(balance, await AccountBalanceAsync(director, "City bank"));

            var project = await CreateProjectAsync(director, company.Id, "Install", null, null);
            var projectPrice = await AgreeProjectAsync(director, project.Id, 0, project.Version, 90_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var projectObligation = await ObligationIdAsync(director, $"/api/work/projects/{project.Id}");
            var projectReceipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "80000", projectObligation, "80000", Guid.NewGuid()));
            var projectPreview = await PreviewProjectAsync(director, project.Id, 1, projectPrice.Version, 70_000m, "Smaller project");
            Assert.Equal(10_000m, projectPreview.ExcessAmount);
            Assert.False(string.IsNullOrWhiteSpace(projectPreview.Confirmation));
            var projectBalance = await AccountBalanceAsync(director, "City bank");
            var projectMovements = await MovementCountAsync();
            var projectKey = Guid.NewGuid();
            fixture.Factory.PriceFault.AfterCommitted = 1;
            var projectDropped = await PostProjectPriceAsync(director, project.Id, 1, projectPrice.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Smaller project", projectKey, projectPreview.Confirmation);
            await AuthClient.AssertErrorAsync(projectDropped, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.Equal(2, await ProjectVersionCountAsync(project.Id));
            Assert.Equal(1, await PriceChangeCountAsync(projectObligation));
            Assert.Equal(projectMovements, await MovementCountAsync());
            Assert.Equal(projectBalance, await AccountBalanceAsync(director, "City bank"));
            var projectFound = await director.GetFromJsonAsync<ProjectPriceCommit>($"/api/work/price-approvals/{projectKey}", TestContext.Current.CancellationToken);
            Assert.Equal(project.Id, projectFound!.ProjectId);
            var projectReplay = await AgreeProjectAsync(director, project.Id, 1, projectPrice.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Smaller project", projectKey, projectPreview.Confirmation);
            Assert.Equal(projectFound.VersionId, projectReplay.AgreedPrice!.History.Single(version => version.Sequence == 2).Id);
            Assert.Equal(2, await ProjectVersionCountAsync(project.Id));
            Assert.Equal(1, await PriceChangeCountAsync(projectObligation));
            Assert.Equal("70000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{projectReceipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("10000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{projectReceipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
            Assert.Equal(projectBalance, await AccountBalanceAsync(director, "City bank"));
        }
        finally
        {
            fixture.Factory.PriceFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task ReplaceFingerprintAsync(Guid key, string fingerprint)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var stored = await db.IdempotencyRecords.AsNoTracking()
            .Where(record => record.IdempotencyKey == key)
            .Select(record => record.Fingerprint)
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(fingerprint, stored.Trim());
        var updated = await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE platform.idempotency_records SET fingerprint = {fingerprint} WHERE idempotency_key = {key}",
            TestContext.Current.CancellationToken);
        Assert.Equal(1, updated);
    }

    private void UseCreditClock() =>
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));

    private static async Task<CreditPlanView> PreviewOrderAsync(
        HttpClient client,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string reason)
    {
        var response = await AuthClient.PostAsync(client, $"/api/work/orders/{orderId}/agreed-price/credit-preview", new
        {
            expectedSequence,
            expectedOrderVersion,
            amount,
            currency = AgreedPriceRules.Amd,
            taxTreatment = AgreedPriceRules.IncludesTax,
            reason,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CreditPlanView>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<CreditPlanView> PreviewProjectAsync(
        HttpClient client,
        Guid projectId,
        int expectedSequence,
        int expectedProjectVersion,
        decimal amount,
        string reason)
    {
        var response = await AuthClient.PostAsync(client, $"/api/work/projects/{projectId}/agreed-price/credit-preview", new
        {
            expectedSequence,
            expectedProjectVersion,
            amount,
            currency = AgreedPriceRules.Amd,
            taxTreatment = AgreedPriceRules.IncludesTax,
            reason,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<CreditPlanView>(TestContext.Current.CancellationToken))!;
    }

    private static async Task AssertStaleAsync(
        HttpClient client,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string reason,
        string confirmation)
    {
        var response = await PostPriceAsync(client, orderId, expectedSequence, expectedOrderVersion, amount, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, reason, Guid.NewGuid(), confirmation);
        var error = await AuthClient.AssertErrorAsync(response, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(AllocationRules.CreditStaleMessage, error.Errors!["creditConfirmed"][0]);
    }

    private static async Task<PricedOrder> AgreeFromAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PricedOrder>(TestContext.Current.CancellationToken))!;
    }

    private async Task<int> MovementCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Movements.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> PriceChangeCountAsync(Guid obligationId) =>
        (await PriceChangeRowsAsync(obligationId)).Count;

    private async Task<List<PriceChangeRow>> PriceChangeRowsAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligationId && row.Kind == AllocationRules.PriceChange)
            .Select(row => new PriceChangeRow(row.ReceiptId, row.Delta))
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> AllocationKindCountAsync(Guid obligationId, string kind)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ReceiptAllocations.CountAsync(
            row => row.ObligationId == obligationId && row.Kind == kind,
            TestContext.Current.CancellationToken);
    }

    private async Task<Guid?> ReceiptCustomerAsync(Guid receiptId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Receipts.AsNoTracking()
            .Where(receipt => receipt.Id == receiptId)
            .Select(receipt => receipt.CustomerCompanyId)
            .SingleAsync(TestContext.Current.CancellationToken);
    }

    private sealed record CreditPlanView(
        decimal CurrentAmount,
        decimal ProposedAmount,
        decimal AllocatedAmount,
        decimal ExcessAmount,
        string CustomerName,
        string Statement,
        string NoMovement,
        CreditPlanLine[] Releases,
        string? Confirmation);

    private sealed record CreditPlanLine(Guid ReceiptId, string? AccountName, decimal Amount, long PostingSequence);

    private sealed record PriceChangeRow(Guid ReceiptId, decimal Delta);
}
