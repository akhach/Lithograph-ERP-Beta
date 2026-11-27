using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Npgsql;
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
    public async Task CancellationDecision_Underpaid_LeavesDebtAndCanStillBeCollected()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "30000");
            var before = await MovementCountAsync();
            var balance = await AccountBalanceAsync(director, "City bank");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");

            Assert.Equal("50000", decision.RetainedAmount);
            Assert.Equal("150000", decision.ReceivableBefore);
            Assert.Equal("30000", decision.AllocatedAmount);
            Assert.Equal("-100000", decision.Adjustment);
            Assert.Equal("0", decision.RefundDue);
            Assert.Empty(decision.Lines);
            var stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(50_000m, stored.Receivable);
            Assert.Equal(30_000m, stored.Allocated);
            Assert.Equal(20_000m, stored.Remaining);
            Assert.Equal(0m, stored.RefundDue);
            Assert.Equal(0m, stored.Commitment);
            Assert.Equal(FinanceRules.CancellationResolved, stored.Treatment);
            Assert.Equal(1, stored.PriceVersions);
            Assert.Equal(150_000m, stored.AgreedAmount);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
            Assert.Equal(SettlementStates.Outstanding, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            Assert.Equal(before, await MovementCountAsync());
            Assert.Equal(balance, await AccountBalanceAsync(director, "City bank"));

            var collected = await ReadReceiptAsync(await PostAllocateAsync(
                director, arranged.Receipt.Id, "allocate", arranged.ObligationId, "20000", Guid.NewGuid()));
            Assert.Equal("50000", collected.AllocatedAmount);
            Assert.Equal("100000", collected.UnappliedAmount);
            stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(0m, stored.Remaining);
            Assert.Equal(0m, stored.RefundDue);
            Assert.Equal(SettlementStates.Settled, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_ExactCharge_LeavesNeitherDebtNorRefund()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "50000");
            var before = await MovementCountAsync();
            var balance = await AccountBalanceAsync(director, "City bank");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");

            Assert.Equal("0", decision.RefundDue);
            Assert.Equal("-100000", decision.Adjustment);
            Assert.Empty(decision.Lines);
            var stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(50_000m, stored.Receivable);
            Assert.Equal(50_000m, stored.Allocated);
            Assert.Equal(0m, stored.Remaining);
            Assert.Equal(0m, stored.RefundDue);
            Assert.Equal(0m, stored.Commitment);
            Assert.Equal(1, stored.PriceVersions);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
            Assert.Equal(SettlementStates.Settled, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            Assert.Equal(before, await MovementCountAsync());
            Assert.Equal(balance, await AccountBalanceAsync(director, "City bank"));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_Overpaid_CommitsTheExcessAndDoesNotMoveMoney()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var other = await CreateOrderAsync(director, StandaloneOrder(arranged.CompanyId, "company", arranged.OrderTypeId, "Other poster"));
            await AgreeAsync(director, other.Id, 0, other.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var otherObligation = await ObligationIdAsync(director, $"/api/work/orders/{other.Id}");
            var unrelated = await ReadReceiptAsync(await PostReceiptAsync(director, arranged.AccountId, "company", arranged.CompanyId, "10000", null));
            var before = await MovementCountAsync();
            var balance = await AccountBalanceAsync(director, "City bank");
            var decision = await DecideAsync(director, "order", arranged.Order.Id, "50000");

            Assert.Equal("100000", decision.RefundDue);
            Assert.Equal("150000", decision.AllocatedAmount);
            Assert.Equal([(arranged.Receipt.Id, "100000")], decision.Lines.Select(line => (line.ReceiptId, line.Amount)).ToArray());
            var stored = await ReadStoredAsync(arranged.Order.Id);
            Assert.Equal(50_000m, stored.Receivable);
            Assert.Equal(50_000m, stored.Allocated);
            Assert.Equal(0m, stored.Remaining);
            Assert.Equal(100_000m, stored.RefundDue);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(1, stored.PriceVersions);
            Assert.Equal(150_000m, stored.AgreedAmount);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(director, arranged.Order.Id)).DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, (await GetOrderAsync(director, arranged.Order.Id)).SettlementState);
            var receipt = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("50000", receipt.AllocatedAmount);
            Assert.Equal("0", receipt.UnappliedAmount);
            Assert.Equal(ReceiptRules.RefundCommitment, receipt.Effect);
            Assert.Equal(before, await MovementCountAsync());
            Assert.Equal(balance, await AccountBalanceAsync(director, "City bank"));

            await AuthClient.AssertErrorAsync(
                await PostAllocateAsync(director, arranged.Receipt.Id, "allocate", otherObligation, "1", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            var refused = await AuthClient.AssertErrorAsync(
                await PostCorrectionAsync(director, arranged.Receipt.Id, "void", null, null, null, null, null, null, "Move the committed receipt", Guid.NewGuid(), false),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.CommittedReceiptMessage, refused.Errors!["targetReceiptId"][0]);
            Assert.Equal("50000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
            var reused = await ReadReceiptAsync(await PostAllocateAsync(director, unrelated.Id, "allocate", otherObligation, "10000", Guid.NewGuid()));
            Assert.Equal("10000", reused.AllocatedAmount);
            Assert.Equal("0", reused.UnappliedAmount);
            var voided = await PostCorrectionAsync(director, unrelated.Id, "void", null, null, null, null, null, null, "Unrelated receipt", Guid.NewGuid(), true);
            Assert.Equal(HttpStatusCode.OK, voided.StatusCode);
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
            Assert.Equal("50000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_SplitsTheNewestReceipts_AndKeepsAPartialLastAllocation()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Split poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var older = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "60000", obligation, "60000", Guid.NewGuid()));
            var newer = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "90000", obligation, "90000", Guid.NewGuid()));
            await CancelOrderAsync(director, order.Id, priced.Version, "The job was withdrawn.");
            var decision = await DecideAsync(director, "order", order.Id, "50000");

            Assert.Equal("100000", decision.RefundDue);
            Assert.Contains(decision.Lines, line => line.ReceiptId == newer.Id && line.Amount == "90000");
            Assert.Contains(decision.Lines, line => line.ReceiptId == older.Id && line.Amount == "10000");
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{newer.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{newer.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            var olderReceipt = await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{older.Id}", TestContext.Current.CancellationToken));
            Assert.Equal("50000", olderReceipt.AllocatedAmount);
            Assert.Equal("0", olderReceipt.UnappliedAmount);
            var stored = await ReadStoredAsync(order.Id);
            Assert.Equal(50_000m, stored.Allocated);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(100_000m, stored.RefundDue);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_RejectsAStalePreview()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var preview = await PreviewAsync(director, "order", arranged.Order.Id, "50000");
            await ReadReceiptAsync(await PostAllocateAsync(director, arranged.Receipt.Id, "release", arranged.ObligationId, "1000", Guid.NewGuid()));
            var missing = await AuthClient.AssertErrorAsync(
                await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", null, Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.ConfirmMessage, missing.Errors!["confirmation"][0]);
            var stale = await AuthClient.AssertErrorAsync(
                await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.StaleMessage, stale.Errors!["confirmation"][0]);
            Assert.Equal(0, await DecisionCountAsync(arranged.ObligationId));
            Assert.Equal(FinanceRules.CancellationPending, (await ReadStoredAsync(arranged.Order.Id)).Treatment);
            Assert.Equal(149_000m, (await ReadStoredAsync(arranged.Order.Id)).Allocated);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_OneCompetingReceiptOperation_DoesNotFreeTheCommitment()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var preview = await PreviewAsync(director, "order", arranged.Order.Id, "50000");
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.CancellationFault.ArmLock(entered, release.Task);
            var key = Guid.NewGuid();
            var deciding = PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, key);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            var competing = PostAllocateAsync(second, arranged.Receipt.Id, "release", arranged.ObligationId, "100000", Guid.NewGuid());
            await Task.Delay(300, TestContext.Current.CancellationToken);
            release.TrySetResult();
            var decision = await ReadDecisionAsync(await deciding);
            await AuthClient.AssertErrorAsync(await competing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal("100000", decision.RefundDue);
            Assert.Equal(1, await DecisionCountAsync(arranged.ObligationId));
            Assert.Equal(100_000m, (await ReadStoredAsync(arranged.Order.Id)).Commitment);
            Assert.Equal("50000", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken))).AllocatedAmount);
            Assert.Equal("0", (await ReadReceiptAsync(await director.GetAsync($"/api/finance/receipts/{arranged.Receipt.Id}", TestContext.Current.CancellationToken))).UnappliedAmount);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.CancellationFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_RollsBackThenRecoversTheSameKeyOnce()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var preview = await PreviewAsync(director, "order", arranged.Order.Id, "50000");
            var key = Guid.NewGuid();
            fixture.Factory.CancellationFault.FailBeforeCommit = 1;
            await AuthClient.AssertErrorAsync(
                await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, key),
                HttpStatusCode.InternalServerError,
                ErrorCodes.InternalError);
            Assert.Equal(0, await DecisionCountAsync(arranged.ObligationId));
            Assert.Equal(FinanceRules.CancellationPending, (await ReadStoredAsync(arranged.Order.Id)).Treatment);
            Assert.Equal(150_000m, (await ReadStoredAsync(arranged.Order.Id)).Allocated);
            fixture.Factory.CancellationFault.Clear();

            var decision = await ReadDecisionAsync(await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, key));
            var recovered = await director.GetFromJsonAsync<DecisionBody>($"/api/finance/cancellation-decisions/recoveries/{key}", TestContext.Current.CancellationToken);
            var replay = await ReadDecisionAsync(await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, key));
            Assert.Equal(decision.DecisionId, recovered!.DecisionId);
            Assert.Equal(decision.DecisionId, replay.DecisionId);
            Assert.Equal("100000", recovered.RefundDue);
            Assert.Equal(1, await DecisionCountAsync(arranged.ObligationId));
            var other = await AuthClient.AssertErrorAsync(
                await PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.AlreadyDecidedMessage, other.Errors!["ownerId"][0]);
            Assert.Equal(1, await DecisionCountAsync(arranged.ObligationId));
        }
        finally
        {
            fixture.Factory.CancellationFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_LeavesAnotherPendingCancellationUntouched()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var first = await ArrangeCancelledOrderAsync(director, "150000");
            var secondCompany = await CreateCompanyAsync(director, "South Press", clientRole: true);
            var secondOrder = await CreateOrderAsync(director, StandaloneOrder(secondCompany.Id, "company", first.OrderTypeId, "Legacy poster"));
            var secondPrice = await AgreeAsync(director, secondOrder.Id, 0, secondOrder.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await CancelOrderAsync(director, secondOrder.Id, secondPrice.Version, "Still waiting.");
            await DecideAsync(director, "order", first.Order.Id, "50000");

            var legacy = await ReadStoredAsync(secondOrder.Id);
            Assert.Equal(FinanceRules.CancellationPending, legacy.Treatment);
            Assert.Equal(150_000m, legacy.Receivable);
            Assert.Equal(0m, legacy.Allocated);
            Assert.Null(legacy.RefundDue);
            Assert.Equal(0, await DecisionCountAsync(legacy.ObligationId));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_DecidesTheProjectAndNotItsChild()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
            var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
            var priced = await AgreeProjectAsync(director, project.Id, 0, project.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/projects/{project.Id}");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            await PostAllocatedReceiptAsync(director, bank, company.Id, "150000", obligation, "150000", Guid.NewGuid());
            var cancelledChild = await CancelOrderAsync(director, child.Id, child.Version, "The cover stopped.");
            var childAttempt = await AuthClient.AssertErrorAsync(
                await PostDecisionAsync(director, "order", child.Id, "50000", "confirmed", Guid.NewGuid()),
                HttpStatusCode.BadRequest,
                ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.ChildMessage, childAttempt.Errors!["ownerId"][0]);
            Assert.DoesNotContain("150000", childAttempt.Message, StringComparison.Ordinal);
            Assert.Equal(150_000m, (await ReadStoredAsync(project.Id)).Receivable);
            var cancelledProject = await CancelProjectAsync(director, project.Id, priced.Version, "The catalog stopped.");
            var decision = await DecideAsync(director, "project", project.Id, "50000");

            Assert.Equal("project", decision.OwnerKind);
            Assert.Equal(project.Id, decision.OwnerId);
            Assert.Equal("100000", decision.RefundDue);
            Assert.Equal(1, await ProjectVersionCountAsync(project.Id));
            Assert.Equal(100_000m, (await ReadStoredAsync(project.Id)).RefundDue);
            Assert.Equal(50_000m, (await ReadStoredAsync(project.Id)).Allocated);
            Assert.Equal(DerivedWorkStatus.Cancelled, cancelledProject.DerivedStatus);
            Assert.Equal(SettlementStates.Unavailable, (await GetProjectAsync(director, project.Id)).SettlementState);
            Assert.Equal(cancelledChild.Version, (await GetOrderAsync(director, child.Id)).Version);
            Assert.Null((await ReadStoredAsync(child.Id)).ObligationId == Guid.Empty ? null : (await ReadStoredAsync(child.Id)).RefundDue);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_DeniesWithoutFinancialDisclosure()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "30000");
            var viewWork = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
            var money = await PermissionIdAsync(director, PermissionCatalog.ViewCustomerMoneyCode);
            await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Clerk", [viewWork, money])]);
            using var clerk = await SignedInAsync("clerk");
            var denied = await PostDecisionAsync(clerk, "order", arranged.Order.Id, "50000", "confirmed", Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
            var body = await denied.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("150000", body, StringComparison.Ordinal);
            Assert.DoesNotContain("100000", body, StringComparison.Ordinal);
            Assert.DoesNotContain("30000", body, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", body, StringComparison.Ordinal);
            Assert.DoesNotContain("City bank", body, StringComparison.Ordinal);
            var preview = await AuthClient.PostAsync(clerk, "/api/finance/cancellation-decisions/preview", new
            {
                ownerKind = "order",
                ownerId = arranged.Order.Id,
                retainedAmount = "50000",
            });
            Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);
            var previewBody = await preview.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("150000", previewBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", previewBody, StringComparison.Ordinal);
            Assert.Equal(0, await DecisionCountAsync(arranged.ObligationId));
            Assert.Equal(FinanceRules.CancellationPending, (await ReadStoredAsync(arranged.Order.Id)).Treatment);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_Read_ShowsTheSavedDecisionAndHidesItFromAWorkViewer()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var paid = await ArrangeCancelledOrderAsync(director, "150000");
            var balance = await AccountBalanceAsync(director, "City bank");
            await DecideAsync(director, "order", paid.Order.Id, "50000");
            using var fresh = await SignedInDirectorAsync();
            var saved = await fresh.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{paid.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("50000", saved!.RetainedAmount);
            Assert.Equal("150000", saved.ReceivableBefore);
            Assert.Equal("150000", saved.AllocatedBefore);
            Assert.Equal("100000", saved.RefundDue);
            Assert.Equal("0", saved.PaidAmount);
            Assert.Equal("100000", saved.RemainingAmount);
            Assert.Equal("0", saved.CurrentRemaining);
            Assert.Equal(AllocationRules.RefundNotPaidMessage, saved.NotPaid);
            Assert.Equal(DerivedWorkStatus.Cancelled, (await GetOrderAsync(fresh, paid.Order.Id)).DerivedStatus);
            Assert.Equal(balance, await AccountBalanceAsync(fresh, "City bank"));

            var underpaid = await ArrangeCancelledOrderAsync(director, "30000");
            await DecideAsync(director, "order", underpaid.Order.Id, "50000");
            var debt = await fresh.GetFromJsonAsync<DecisionRecord>(
                $"/api/finance/cancellation-decisions/orders/{underpaid.Order.Id}",
                TestContext.Current.CancellationToken);
            Assert.Equal("0", debt!.RefundDue);
            Assert.Equal("0", debt.PaidAmount);
            Assert.Equal("0", debt.RemainingAmount);
            Assert.Equal(AllocationRules.NoRefundAuthorizedMessage, debt.NotPaid);
            Assert.Equal("20000", debt.CurrentRemaining);
            Assert.Equal("50000", debt.RetainedAmount);
            Assert.Equal("30000", debt.AllocatedBefore);

            var pending = await ArrangeCancelledOrderAsync(director, "150000");
            var absent = await fresh.GetAsync($"/api/finance/cancellation-decisions/orders/{pending.Order.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
            var absentBody = await absent.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("150000", absentBody, StringComparison.Ordinal);
            Assert.DoesNotContain("100000", absentBody, StringComparison.Ordinal);

            var viewWork = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
            await CreateUserAsync(director, "workviewer", [await CreateRoleAsync(director, "Work only", [viewWork])]);
            using var viewer = await SignedInAsync("workviewer");
            var hidden = await viewer.GetAsync($"/api/finance/cancellation-decisions/orders/{paid.Order.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, hidden.StatusCode);
            var hiddenBody = await hidden.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.DoesNotContain("100000", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("50000", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain("City bank", hiddenBody, StringComparison.Ordinal);
            Assert.DoesNotContain(AllocationRules.RefundNotPaidMessage, hiddenBody, StringComparison.Ordinal);

            var company = paid.CompanyId;
            var project = await CreateProjectAsync(director, company, "Spring catalog", null, null);
            var child = await CreateOrderAsync(director, ProjectOrder(project.Id, paid.OrderTypeId, "Cover"));
            await AgreeProjectAsync(director, project.Id, 0, project.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await CancelOrderAsync(director, child.Id, child.Version, "The cover stopped.");
            var childRead = await fresh.GetAsync($"/api/finance/cancellation-decisions/orders/{child.Id}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.BadRequest, childRead.StatusCode);
            var childBody = await childRead.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains(AllocationRules.ChildMessage, childBody, StringComparison.Ordinal);
            Assert.DoesNotContain("150000", childBody, StringComparison.Ordinal);
            Assert.DoesNotContain("100000", childBody, StringComparison.Ordinal);
            Assert.DoesNotContain("50000", childBody, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_SealsTheAuthorization_AndRollsBackAnInconsistentReserve()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var decided = await ArrangeCancelledOrderAsync(director, "150000");
            var pending = await ArrangeCancelledOrderAsync(director, "150000");
            var movements = await MovementCountAsync();
            await DecideAsync(director, "order", decided.Order.Id, "50000");
            var stored = await ReadStoredAsync(decided.Order.Id);
            Assert.Equal(100_000m, stored.RefundDue);
            Assert.Equal(100_000m, stored.Commitment);
            Assert.Equal(movements, await MovementCountAsync());

            Guid actorId;
            Guid decisionKey;
            await using (var scope = fixture.Factory.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
                actorId = await db.Users.Where(user => user.Username == "director").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
                decisionKey = await db.CancellationDecisions.Where(row => row.ObligationId == decided.ObligationId).Select(row => row.IdempotencyKey).SingleAsync(TestContext.Current.CancellationToken);
            }

            var changed = await RejectSqlAsync(
                $"UPDATE finance.cancellation_decisions SET refund_due = 0 WHERE obligation_id = {decided.ObligationId}");
            Assert.Contains("cannot be changed", changed, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(100_000m, (await ReadStoredAsync(decided.Order.Id)).RefundDue);

            var appended = await RejectSqlAsync($"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.CreateVersion7()}, {decided.Receipt.Id}, {decided.ObligationId}, {"refund_commitment"}, {-1000m}, {actorId}, {decisionKey}, {DateTimeOffset.UnixEpoch})
                """);
            Assert.Contains("reserve exactly its refund due", appended, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(100_000m, (await ReadStoredAsync(decided.Order.Id)).Commitment);

            var orphan = await RejectSqlAsync($"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.CreateVersion7()}, {pending.Receipt.Id}, {pending.ObligationId}, {"refund_commitment"}, {-1000m}, {actorId}, {Guid.CreateVersion7()}, {DateTimeOffset.UnixEpoch})
                """);
            Assert.Contains("must belong to a cancellation decision", orphan, StringComparison.OrdinalIgnoreCase);

            var attached = await RejectSqlAsync($"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.CreateVersion7()}, {pending.Receipt.Id}, {pending.ObligationId}, {"refund_commitment"}, {-1000m}, {actorId}, {decisionKey}, {DateTimeOffset.UnixEpoch})
                """);
            Assert.Contains("cannot belong to another cancellation decision", attached, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0m, (await ReadStoredAsync(pending.Order.Id)).Commitment);
            Assert.Equal(FinanceRules.CancellationPending, (await ReadStoredAsync(pending.Order.Id)).Treatment);

            await RejectInconsistentDecisionAsync(pending, actorId, includeShortCommitment: false);
            await RejectInconsistentDecisionAsync(pending, actorId, includeShortCommitment: true);
            Assert.Equal(0, await DecisionCountAsync(pending.ObligationId));
            Assert.Equal(150_000m, (await ReadStoredAsync(pending.Order.Id)).Allocated);
            Assert.Equal(100_000m, (await ReadStoredAsync(decided.Order.Id)).Commitment);
            Assert.Equal(movements, await MovementCountAsync());
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_ShowsCommittedAndUnappliedMoneySeparately()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Split poster"));
            var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
            var bank = await OpenAccountAsync(director, "City bank", "bank");
            var olderKey = Guid.NewGuid();
            var newerKey = Guid.NewGuid();
            var older = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "60000", obligation, "60000", olderKey));
            var newer = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "90000", obligation, "90000", newerKey));
            await CancelOrderAsync(director, order.Id, priced.Version, "The job was withdrawn.");
            await DecideAsync(director, "order", order.Id, "50000");

            var listed = await director.GetFromJsonAsync<ShownReceiptPage>("/api/finance/receipts?pageSize=50", TestContext.Current.CancellationToken);
            var listedOlder = listed!.Receipts.Single(receipt => receipt.Id == older.Id);
            var listedNewer = listed.Receipts.Single(receipt => receipt.Id == newer.Id);
            AssertReceiptSplit(listedOlder, "50000", "10000", "0");
            AssertReceiptSplit(listedNewer, "0", "90000", "0");

            var olderDetail = await director.GetFromJsonAsync<ShownReceipt>($"/api/finance/receipts/{older.Id}", TestContext.Current.CancellationToken);
            var newerDetail = await director.GetFromJsonAsync<ShownReceipt>($"/api/finance/receipts/{newer.Id}", TestContext.Current.CancellationToken);
            AssertReceiptSplit(olderDetail!, "50000", "10000", "0");
            AssertReceiptSplit(newerDetail!, "0", "90000", "0");
            var olderRecovery = await director.GetFromJsonAsync<ShownReceipt>($"/api/finance/receipts/recoveries/{olderKey}", TestContext.Current.CancellationToken);
            var newerRecovery = await director.GetFromJsonAsync<ShownReceipt>($"/api/finance/receipts/recoveries/{newerKey}", TestContext.Current.CancellationToken);
            AssertReceiptSplit(olderRecovery!, "50000", "10000", "0");
            AssertReceiptSplit(newerRecovery!, "0", "90000", "0");

            var view = await PermissionIdAsync(director, PermissionCatalog.ViewAccountsCode);
            await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Account viewer", [view])]);
            using var viewer = await SignedInAsync("viewer");
            var hidden = await viewer.GetStringAsync($"/api/finance/receipts/{newer.Id}", TestContext.Current.CancellationToken);
            Assert.Contains("\"effect\":\"Customer receipt\"", hidden, StringComparison.Ordinal);
            Assert.Contains("\"commitmentAmount\":null", hidden, StringComparison.Ordinal);
            Assert.Contains("\"allocatedAmount\":null", hidden, StringComparison.Ordinal);
            Assert.Contains("\"unappliedAmount\":null", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("North Press", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("10000", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain(ReceiptRules.RefundCommitment, hidden, StringComparison.Ordinal);
            var hiddenList = await viewer.GetStringAsync("/api/finance/receipts?pageSize=50", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("North Press", hiddenList, StringComparison.Ordinal);
            Assert.DoesNotContain("\"commitmentAmount\":\"", hiddenList, StringComparison.Ordinal);
            Assert.DoesNotContain("10000", hiddenList, StringComparison.Ordinal);
            var hiddenRecovery = await viewer.GetAsync($"/api/finance/receipts/recoveries/{newerKey}", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Forbidden, hiddenRecovery.StatusCode);
            Assert.DoesNotContain("North Press", await hiddenRecovery.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task CancellationDecision_OverlappingConfirmsLeaveOneDecision()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 10, 16, 19, 0, 0, TimeSpan.Zero));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            using var director = await DirectorClientAsync();
            using var second = await SignedInDirectorAsync();
            var arranged = await ArrangeCancelledOrderAsync(director, "150000");
            var preview = await PreviewAsync(director, "order", arranged.Order.Id, "50000");
            var movements = await MovementCountAsync();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Factory.CancellationFault.ArmLock(entered, release.Task);
            var first = PostDecisionAsync(director, "order", arranged.Order.Id, "50000", preview.Confirmation, Guid.NewGuid());
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            var other = PostDecisionAsync(second, "order", arranged.Order.Id, "50000", preview.Confirmation, Guid.NewGuid());
            await Task.Delay(300, TestContext.Current.CancellationToken);
            release.TrySetResult();
            var winner = await ReadDecisionAsync(await first);
            var loser = await AuthClient.AssertErrorAsync(await other, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Equal(AllocationRules.AlreadyDecidedMessage, loser.Errors!["ownerId"][0]);
            Assert.Equal("100000", winner.RefundDue);
            Assert.Equal(1, await DecisionCountAsync(arranged.ObligationId));
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(1, await db.ObligationAdjustments.CountAsync(
                row => row.ObligationId == arranged.ObligationId && row.Reason == FinanceRules.CancellationDecisionReason,
                TestContext.Current.CancellationToken));
            var commitments = await db.ReceiptAllocations.AsNoTracking()
                .Where(row => row.ObligationId == arranged.ObligationId && row.Kind == AllocationRules.RefundCommitment)
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Single(commitments);
            Assert.Equal(-100_000m, commitments[0].Delta);
            Assert.Equal(movements, await MovementCountAsync());
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.CancellationFault.Clear();
            fixture.Factory.Clock.Reset();
        }
    }

    private async Task<string> RejectSqlAsync(FormattableString sql)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => db.Database.ExecuteSqlInterpolatedAsync(sql, TestContext.Current.CancellationToken));
        return FailureText(failure);
    }

    private async Task RejectInconsistentDecisionAsync(ArrangedCancellation pending, Guid actorId, bool includeShortCommitment)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var key = Guid.CreateVersion7();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.cancellation_decisions (
                id, obligation_id, retained_amount, receivable_before, allocated_before, refund_due, actor_user_id, idempotency_key, decided_at)
            VALUES (
                {Guid.CreateVersion7()}, {pending.ObligationId}, {50000m}, {150000m}, {150000m}, {100000m}, {actorId}, {key}, {DateTimeOffset.UnixEpoch})
            """,
            TestContext.Current.CancellationToken);
        if (includeShortCommitment)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO finance.receipt_allocations
                    (id, receipt_id, obligation_id, kind, delta, actor_user_id, idempotency_key, recorded_at)
                VALUES
                    ({Guid.CreateVersion7()}, {pending.Receipt.Id}, {pending.ObligationId}, {"refund_commitment"}, {-50000m}, {actorId}, {key}, {DateTimeOffset.UnixEpoch})
                """,
                TestContext.Current.CancellationToken);
        }

        var failure = await Assert.ThrowsAnyAsync<Exception>(() => transaction.CommitAsync(TestContext.Current.CancellationToken));
        Assert.Contains("reserve exactly its refund due", FailureText(failure), StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertReceiptSplit(ShownReceipt receipt, string allocated, string committed, string unapplied)
    {
        Assert.Equal(allocated, receipt.AllocatedAmount);
        Assert.Equal(committed, receipt.CommitmentAmount);
        Assert.Equal(unapplied, receipt.UnappliedAmount);
        Assert.Equal(ReceiptRules.RefundCommitment, receipt.Effect);
    }

    private static string FailureText(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres.MessageText;
            }
        }

        return exception.ToString();
    }

    private async Task<ArrangedCancellation> ArrangeCancelledOrderAsync(HttpClient director, string allocated)
    {
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        var obligation = await ObligationIdAsync(director, $"/api/work/orders/{order.Id}");
        var bank = await OpenAccountAsync(director, "City bank", "bank");
        var receipt = await ReadReceiptAsync(await PostAllocatedReceiptAsync(director, bank, company.Id, "150000", obligation, allocated, Guid.NewGuid()));
        var cancelled = await CancelOrderAsync(director, order.Id, priced.Version, "The job was withdrawn.");
        return new ArrangedCancellation(company.Id, orderType.Id, bank, cancelled, obligation, receipt);
    }

    private static async Task<DecisionBody> DecideAsync(HttpClient client, string ownerKind, Guid ownerId, string retained)
    {
        var preview = await PreviewAsync(client, ownerKind, ownerId, retained);
        return await ReadDecisionAsync(await PostDecisionAsync(client, ownerKind, ownerId, retained, preview.Confirmation, Guid.NewGuid()));
    }

    private static async Task<PreviewBody> PreviewAsync(HttpClient client, string ownerKind, Guid ownerId, string retained)
    {
        var response = await AuthClient.PostAsync(client, "/api/finance/cancellation-decisions/preview", new
        {
            ownerKind,
            ownerId,
            retainedAmount = retained,
        });
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<PreviewBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostDecisionAsync(
        HttpClient client,
        string ownerKind,
        Guid ownerId,
        string retained,
        string? confirmation,
        Guid key) =>
        AuthClient.PostAsync(client, "/api/finance/cancellation-decisions", new
        {
            ownerKind,
            ownerId,
            retainedAmount = retained,
            confirmation,
            idempotencyKey = key,
        });

    private static async Task<DecisionBody> ReadDecisionAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, json);
        return (await response.Content.ReadFromJsonAsync<DecisionBody>(TestContext.Current.CancellationToken))!;
    }

    private async Task<StoredCancellation> ReadStoredAsync(Guid ownerId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var obligation = await db.Obligations.AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.Kind == FinanceRules.CustomerReceivable && candidate.OwnerId == ownerId,
                TestContext.Current.CancellationToken);
        if (obligation is null)
        {
            return new StoredCancellation(Guid.Empty, null, 0, 0, 0, null, 0, 0, 0);
        }

        var receivable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m;
        var allocated = await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m;
        var commitment = -(await db.ReceiptAllocations.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id && row.Kind == AllocationRules.RefundCommitment)
            .SumAsync(row => (decimal?)row.Delta, TestContext.Current.CancellationToken) ?? 0m);
        var decision = await db.CancellationDecisions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ObligationId == obligation.Id, TestContext.Current.CancellationToken);
        var versions = await db.AgreedPriceVersions.CountAsync(
            version => version.OrderId == ownerId || version.ProjectId == ownerId,
            TestContext.Current.CancellationToken);
        var agreed = await db.AgreedPriceVersions.AsNoTracking()
            .Where(version => version.OrderId == ownerId || version.ProjectId == ownerId)
            .OrderByDescending(version => version.Sequence)
            .Select(version => (decimal?)version.Amount)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken) ?? 0m;
        return new StoredCancellation(
            obligation.Id,
            obligation.CancellationTreatment,
            receivable,
            allocated,
            receivable - allocated,
            decision?.RefundDue,
            commitment,
            versions,
            agreed);
    }

    private async Task<int> DecisionCountAsync(Guid obligationId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.CancellationDecisions.CountAsync(row => row.ObligationId == obligationId, TestContext.Current.CancellationToken);
    }

    private sealed record ArrangedCancellation(Guid CompanyId, Guid OrderTypeId, Guid AccountId, OrderBody Order, Guid ObligationId, AllocationReceipt Receipt);

    private sealed record StoredCancellation(
        Guid ObligationId,
        string? Treatment,
        decimal Receivable,
        decimal Allocated,
        decimal Remaining,
        decimal? RefundDue,
        decimal Commitment,
        int PriceVersions,
        decimal AgreedAmount);

    private sealed record PreviewBody(string Confirmation);

    private sealed record DecisionBody(
        Guid DecisionId,
        string OwnerKind,
        Guid OwnerId,
        string RetainedAmount,
        string ReceivableBefore,
        string AllocatedAmount,
        string Adjustment,
        string RefundDue,
        DecisionLine[] Lines);

    private sealed record DecisionLine(Guid ReceiptId, string Amount);

    private sealed record DecisionRecord(
        Guid DecisionId,
        string RetainedAmount,
        string ReceivableBefore,
        string AllocatedBefore,
        string RefundDue,
        string PaidAmount,
        string RemainingAmount,
        string CurrentRemaining,
        string NotPaid);

    private sealed record ShownReceiptPage(ShownReceipt[] Receipts);

    private sealed record ShownReceipt(
        Guid Id,
        string? Effect,
        string? AllocatedAmount,
        string? CommitmentAmount,
        string? UnappliedAmount);
}
