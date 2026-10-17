using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task ProjectPrice_ApprovesOneTotal_AndLeavesChildrenUnpriced()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var project = await CreateProjectAsync(director, company.Id, "Lobby refresh", null, null);
        var opened = project.Version;

        var priced = await AgreeProjectAsync(director, project.Id, 0, opened, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        Assert.Equal(opened, priced.Version);
        Assert.True(priced.CanApprovePrice);
        Assert.Equal(SettlementStates.Outstanding, priced.SettlementState);
        Assert.NotEqual(DerivedWorkStatus.Completed, priced.DerivedStatus);
        Assert.Equal(1, priced.AgreedPrice!.Sequence);
        Assert.Equal(100_000m, priced.AgreedPrice.Amount);
        Assert.Equal(100_000m, priced.Receivable!.Amount);
        Assert.Equal(FinanceRules.CancellationNone, priced.Receivable.CancellationTreatment);
        var opening = Assert.Single(priced.Receivable.Adjustments);
        Assert.Equal(100_000m, opening.Delta);
        Assert.Equal(priced.AgreedPrice.History[0].Id, opening.PriceVersionId);
        Assert.Contains(priced.Activity, entry => entry.Action == WorkActions.PriceApproved && entry.Summary == "Approved the agreed price.");
        Assert.DoesNotContain(priced.Activity, entry => entry.Summary.Contains("100", StringComparison.Ordinal));

        var noReason = await PostProjectPriceAsync(director, project.Id, 1, opened, 180_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, " ");
        await AuthClient.AssertErrorAsync(noReason, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var same = await PostProjectPriceAsync(director, project.Id, 1, opened, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Again");
        await AuthClient.AssertErrorAsync(same, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var fraction = await PostProjectPriceAsync(director, project.Id, 1, opened, 1.5m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Fraction");
        await AuthClient.AssertErrorAsync(fraction, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var raised = await AgreeProjectAsync(director, project.Id, 1, opened, 180_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Added the install");
        Assert.Equal(opened, raised.Version);
        Assert.Equal(180_000m, raised.Receivable!.Amount);
        Assert.Equal(80_000m, raised.Receivable.Adjustments.Single(adjustment => adjustment.PriceVersionId == raised.AgreedPrice!.History[^1].Id).Delta);

        var taxOnly = await AgreeProjectAsync(director, project.Id, 2, opened, 180_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "Record that no tax was charged");
        Assert.Equal(3, taxOnly.AgreedPrice!.Sequence);
        Assert.Equal(180_000m, taxOnly.Receivable!.Amount);
        Assert.Equal(2, taxOnly.Receivable.Adjustments.Length);

        var reduced = await AgreeProjectAsync(director, project.Id, 3, opened, 120_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "The client agreed a smaller price");
        Assert.Equal(120_000m, reduced.AgreedPrice!.Amount);
        Assert.Equal(120_000m, reduced.Receivable!.Amount);
        Assert.Equal(-60_000m, reduced.Receivable.Adjustments.Single(adjustment => adjustment.PriceVersionId == reduced.AgreedPrice.History[^1].Id).Delta);
        Assert.Equal(4, await ProjectVersionCountAsync(project.Id));
        Assert.Equal(1, await ObligationCountAsync(project.Id));

        var renamed = await UpdateProjectAsync(director, await GetProjectAsync(director, project.Id), "Lobby signs", []);
        Assert.Equal(opened + 1, renamed.Version);
        var still = await ReadProjectAsync(director, project.Id);
        Assert.Equal(120_000m, still.AgreedPrice!.Amount);
        Assert.Equal(120_000m, still.Receivable!.Amount);

        var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
        var revisedChild = await UpdateOrderAsync(director, child, "Cover revised");
        var second = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Insert"));
        await CancelOrderAsync(director, second.Id, second.Version, "The insert stopped.");
        var afterChildren = await ReadProjectAsync(director, project.Id);
        Assert.Equal(120_000m, afterChildren.AgreedPrice!.Amount);
        Assert.Equal(4, afterChildren.AgreedPrice.Sequence);
        Assert.Equal(120_000m, afterChildren.Receivable!.Amount);
        Assert.Equal(3, afterChildren.Receivable.Adjustments.Length);
        Assert.Equal(0, await ObligationCountAsync(child.Id));
        Assert.Equal(0, await ObligationCountAsync(second.Id));
        Assert.Equal(0, await ProjectVersionCountAsync(child.Id));
        var childPrice = await PostPriceAsync(director, child.Id, 0, revisedChild.Version, 10_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(childPrice, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var childRoute = await AuthClient.PostAsync(
            director,
            $"/api/work/projects/{project.Id}/orders/{child.Id}/agreed-price",
            new { expectedSequence = 0, expectedProjectVersion = opened, amount = 10_000m, currency = "AMD", taxTreatment = "includes_tax" },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, childRoute.StatusCode);
        var childJson = await director.GetStringAsync($"/api/work/orders/{child.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", childJson, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", childJson, StringComparison.Ordinal);
        var childList = await director.GetStringAsync($"/api/work/projects/{project.Id}/orders?page=1&pageSize=20", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", childList, StringComparison.Ordinal);
        Assert.DoesNotContain("agreedTotal", childList, StringComparison.Ordinal);

        var dashboard = await director.GetFromJsonAsync<ProjectPriceListPage>(
            "/api/work/orders?inProgress=true&page=1&pageSize=50&groupBy=status",
            TestContext.Current.CancellationToken);
        var listedProject = dashboard!.Groups!.SelectMany(group => group.Items).Single(item => item.Id == project.Id);
        Assert.Equal(120_000m, listedProject.AgreedTotal);
        Assert.Equal(AgreedPriceRules.Amd, listedProject.AgreedCurrency);
        Assert.Equal(SettlementStates.Outstanding, listedProject.SettlementState);
        var listedChild = dashboard.Groups!.SelectMany(group => group.Items).Single(item => item.Id == child.Id);
        Assert.Null(listedChild.AgreedTotal);
        var finishedChild = await FinishOrderAsync(director, revisedChild.Id, revisedChild.Version, "");
        Assert.NotNull(finishedChild.WorkFinishedAt);
        Assert.Equal(120_000m, (await ReadProjectAsync(director, project.Id)).AgreedPrice!.Amount);
        var current = await GetProjectAsync(director, project.Id);
        var finishedProject = await FinishProjectAsync(director, project.Id, current.Version, "");
        Assert.NotNull(finishedProject.WorkFinishedAt);
        var afterFinish = await ReadProjectAsync(director, project.Id);
        Assert.Equal(120_000m, afterFinish.AgreedPrice!.Amount);
        Assert.Equal(120_000m, afterFinish.Receivable!.Amount);
        Assert.Equal(SettlementStates.Outstanding, afterFinish.SettlementState);
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, afterFinish.DerivedStatus);
        var history = await director.GetStringAsync(HistoryPath("company", company.Id, "company"), TestContext.Current.CancellationToken);
        Assert.Contains("\"agreedTotal\":120000", history, StringComparison.Ordinal);
        var childHistory = await director.GetStringAsync(
            $"/api/work/partner-history/projects/{project.Id}/orders?subject=company&id={company.Id}&view=company&page=1&pageSize=20",
            TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", childHistory, StringComparison.Ordinal);

        var standalone = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var orderPrice = await AgreeAsync(director, standalone.Id, 0, standalone.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        Assert.Equal(40_000m, orderPrice.Receivable!.Amount);
        Assert.Equal(120_000m, (await ReadProjectAsync(director, project.Id)).Receivable!.Amount);

        var empty = await CreateProjectAsync(director, company.Id, "Empty hall", null, null);
        var finished = await FinishProjectAsync(director, empty.Id, empty.Version, "");
        Assert.NotNull(finished.WorkFinishedAt);
        var finishedPrice = await AgreeProjectAsync(director, empty.Id, 0, finished.Version, 50_000m, AgreedPriceRules.Amd, AgreedPriceRules.NotRecorded, null);
        Assert.Equal(finished.Version, finishedPrice.Version);
        Assert.True(finishedPrice.CanApprovePrice);
        Assert.Equal(SettlementStates.Outstanding, finishedPrice.SettlementState);
        Assert.DoesNotContain("completed", finishedPrice.DerivedStatus, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("paid", finishedPrice.DerivedStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProjectPrice_RollsBack_AndReplaysTheFinancialKey()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var other = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var project = await CreateProjectAsync(director, company.Id, "Lobby refresh", null, null);
        fixture.Factory.PriceFault.AfterVersion = 1;
        var versionFault = await PostProjectPriceAsync(director, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(versionFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        Assert.Equal(0, await ProjectVersionCountAsync(project.Id));
        Assert.Equal(0, await ObligationCountAsync(project.Id));
        Assert.Equal(0, await AdjustmentCountAsync());
        Assert.Equal(0, await FinancialKeyCountAsync());
        Assert.Equal(0, await ProjectPriceActivityCountAsync(project.Id));

        fixture.Factory.PriceFault.AfterReceivable = 1;
        var receivableFault = await PostProjectPriceAsync(director, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(receivableFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        Assert.Equal(0, await ProjectVersionCountAsync(project.Id));
        Assert.Equal(0, await FinancialKeyCountAsync());

        var key = Guid.NewGuid();
        var first = await AgreeProjectAsync(director, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var replay = await AgreeProjectAsync(director, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        Assert.Equal(first.AgreedPrice!.History[0].Id, replay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await ProjectVersionCountAsync(project.Id));
        Assert.Equal(1, await ProjectAdjustmentCountAsync(project.Id));
        var changed = await PostProjectPriceAsync(director, project.Id, 0, project.Version, 41_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await ProjectVersionCountAsync(project.Id));

        var concurrentKey = Guid.NewGuid();
        var next = await CreateProjectAsync(director, company.Id, "Second hall", null, null);
        var concurrent = await Task.WhenAll(
            PostProjectPriceAsync(director, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey),
            PostProjectPriceAsync(other, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey));
        Assert.All(concurrent, response => Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
            response.StatusCode.ToString()));
        Assert.Equal(1, await ProjectVersionCountAsync(next.Id));
        var replayed = await AgreeProjectAsync(director, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey);
        Assert.Equal(12_000m, replayed.AgreedPrice!.Amount);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var record = await db.IdempotencyRecords.SingleAsync(
                candidate => candidate.IdempotencyKey == key,
                TestContext.Current.CancellationToken);
            Assert.Equal(IdempotencyRecord.Financial, record.CommandClass);
            Assert.Null(record.ExpiresAt);
            Assert.Equal(WorkCommands.AgreeProjectPrice, record.CommandType);
        }

        fixture.Factory.Clock.SetUtc(DateTimeOffset.UtcNow.AddDays(8));
        try
        {
            using var renewed = await SignedInDirectorAsync();
            var later = await AgreeProjectAsync(renewed, project.Id, 0, project.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
            Assert.Equal(first.AgreedPrice.History[0].Id, later.AgreedPrice!.History[0].Id);
            Assert.Equal(1, await ProjectVersionCountAsync(project.Id));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }

        await using var duplicateScope = fixture.Factory.Services.CreateAsyncScope();
        var duplicates = duplicateScope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var version = await duplicates.AgreedPriceVersions.SingleAsync(candidate => candidate.ProjectId == project.Id, TestContext.Current.CancellationToken);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => duplicates.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO work.agreed_price_versions
                (id, order_id, project_id, sequence, amount, currency, tax_treatment, source_kind, reason, actor_user_id, agreed_at, idempotency_key)
            VALUES
                ({Guid.CreateVersion7()}, NULL, {version.ProjectId}, {version.Sequence}, 20, {"AMD"}, {"no_tax"}, {"manual"}, {"copy"}, {version.ActorUserId}, {DateTimeOffset.UtcNow}, {Guid.CreateVersion7()})
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }

    [Fact]
    public async Task ProjectPrice_SerializesEditsApprovalsAndCancellation()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var other = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var project = await CreateProjectAsync(director, company.Id, "Lobby refresh", null, null);

        var (entered, release) = ArmOrderLock();
        try
        {
            var edit = PutProjectAsync(other, project, "Lobby revised");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var approval = PostProjectPriceAsync(director, project.Id, 0, project.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            var edited = await edit;
            var priced = await approval;
            Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
            await AuthClient.AssertErrorAsync(priced, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PriceFault.Clear();
        }

        Assert.Equal(0, await ProjectVersionCountAsync(project.Id));
        var current = await GetProjectAsync(director, project.Id);
        Assert.Equal(project.Version + 1, current.Version);
        var staleKey = Guid.NewGuid();
        var stale = await PostProjectPriceAsync(director, project.Id, 0, project.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, staleKey);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var recovered = await AgreeProjectAsync(director, project.Id, 0, current.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, staleKey);
        Assert.Equal(current.Version, recovered.Version);
        Assert.Equal(18_000m, recovered.AgreedPrice!.Amount);

        var open = await CreateProjectAsync(director, company.Id, "Open hall", null, null);
        var (priceEntered, priceRelease) = ArmOrderLock();
        try
        {
            var approval = PostProjectPriceAsync(director, open.Id, 0, open.Version, 22_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
            await priceEntered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var edit = PutProjectAsync(other, open, "Open hall revised");
            await WaitForWaitingAdvisoryLockAsync();
            priceRelease.TrySetResult();
            var priced = await approval;
            var edited = await edit;
            Assert.Equal(HttpStatusCode.OK, priced.StatusCode);
            Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        }
        finally
        {
            priceRelease.TrySetResult();
            fixture.Factory.PriceFault.Clear();
        }

        var openAfter = await ReadProjectAsync(director, open.Id);
        Assert.Equal(open.Version + 1, openAfter.Version);
        Assert.Equal(22_000m, openAfter.AgreedPrice!.Amount);
        Assert.Equal(22_000m, openAfter.Receivable!.Amount);

        var raced = await Task.WhenAll(
            PostProjectPriceAsync(director, open.Id, 1, openAfter.Version, 30_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "First change"),
            PostProjectPriceAsync(other, open.Id, 1, openAfter.Version, 31_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "Second change"));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, await ProjectVersionCountAsync(open.Id));
        Assert.Equal(2, await ProjectAdjustmentCountAsync(open.Id));

        var unpriced = await CreateProjectAsync(director, company.Id, "Plain hall", null, null);
        var plain = await CancelProjectAsync(director, unpriced.Id, unpriced.Version, "Not wanted.");
        Assert.NotNull(plain.CancelledAt);
        Assert.Equal(0, await ObligationCountAsync(unpriced.Id));
        var rejected = await PostProjectPriceAsync(director, unpriced.Id, 0, plain.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var approvalFirst = await CreateProjectAsync(director, company.Id, "Approval first", null, null);
        await RunLockedRaceAsync(
            () => PostProjectPriceAsync(director, approvalFirst.Id, 0, approvalFirst.Version, 15_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null),
            () => PostReasonAsync(other, $"/api/work/projects/{approvalFirst.Id}/cancel", "Stopped.", approvalFirst.Version));
        var approvalOutcome = await ReadProjectAsync(director, approvalFirst.Id);
        Assert.NotNull(approvalOutcome.CancelledAt);
        Assert.Equal(15_000m, approvalOutcome.AgreedPrice!.Amount);
        Assert.True(approvalOutcome.AgreedPrice.CancellationTreatmentPending);
        Assert.Equal(15_000m, approvalOutcome.Receivable!.Amount);
        Assert.Equal(FinanceRules.CancellationPending, approvalOutcome.Receivable.CancellationTreatment);
        Assert.False(approvalOutcome.CanApprovePrice);

        var cancelFirst = await CreateProjectAsync(director, company.Id, "Cancel first", null, null);
        await RunLockedRaceAsync(
            () => PostReasonAsync(director, $"/api/work/projects/{cancelFirst.Id}/cancel", "Stopped.", cancelFirst.Version),
            () => PostProjectPriceAsync(other, cancelFirst.Id, 0, cancelFirst.Version, 16_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null));
        var cancelOutcome = await ReadProjectAsync(director, cancelFirst.Id);
        Assert.NotNull(cancelOutcome.CancelledAt);
        Assert.Null(cancelOutcome.AgreedPrice);
        Assert.Equal(0, await ObligationCountAsync(cancelFirst.Id));
    }

    [Fact]
    public async Task ProjectPrice_StaysOnTheDirector_AndOmitsHiddenFields()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var project = await CreateProjectAsync(director, company.Id, "Lobby refresh", null, null);
        var anonymous = fixture.Factory.CreateClient();
        var unsigned = await AuthClient.PostAsync(
            anonymous,
            $"/api/work/projects/{project.Id}/agreed-price",
            new { expectedSequence = 0, expectedProjectVersion = project.Version, amount = 10m, currency = "AMD", taxTreatment = "includes_tax" },
            headers: Key(Guid.NewGuid()));
        await AuthClient.AssertErrorAsync(unsigned, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var permissions = await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        Guid Id(string code) => permissions!.Single(permission => permission.Code == code).Id;
        var reusable = await CreateRoleAsync(
            director,
            "Almost everything",
            permissions!.Where(permission => permission.Code != PermissionCatalog.AgreePrice.Code).Select(permission => permission.Id).ToArray());
        await CreateUserAsync(director, "clerk", [reusable]);
        using var clerk = await SignedInAsync("clerk");
        var denied = await PostProjectPriceAsync(clerk, project.Id, 0, project.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(0, await ProjectVersionCountAsync(project.Id));

        var key = Guid.NewGuid();
        var priced = await AgreeProjectAsync(director, project.Id, 0, project.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var found = await director.GetFromJsonAsync<ProjectPriceCommit>($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, found!.VersionId);
        Assert.Equal(project.Id, found.ProjectId);
        Assert.Null(found.OrderId);
        var hiddenLookup = await clerk.GetAsync($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hiddenLookup, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var viewWork = Id(PermissionCatalog.ViewWork.Code);
        var viewPartners = Id(PermissionCatalog.ViewPartners.Code);
        var selling = Id(PermissionCatalog.ViewSellingPrice.Code);
        var money = Id(PermissionCatalog.ViewCustomerMoney.Code);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Viewer", [viewWork, viewPartners])]);
        await CreateUserAsync(director, "seller", [await CreateRoleAsync(director, "Seller", [viewWork, viewPartners, selling])]);
        await CreateUserAsync(director, "cashier", [await CreateRoleAsync(director, "Cashier", [viewWork, viewPartners, money])]);
        using var viewer = await SignedInAsync("viewer");
        using var seller = await SignedInAsync("seller");
        using var cashier = await SignedInAsync("cashier");

        var hidden = await viewer.GetStringAsync($"/api/work/projects/{project.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", hidden, StringComparison.Ordinal);
        Assert.DoesNotContain("includes_tax", hidden, StringComparison.Ordinal);
        var hiddenList = await viewer.GetStringAsync("/api/work/orders?inProgress=true&page=1&pageSize=50&groupBy=status", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", hiddenList, StringComparison.Ordinal);
        var hiddenHistory = await viewer.GetStringAsync(HistoryPath("company", company.Id, "company"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", hiddenHistory, StringComparison.Ordinal);

        var visible = await seller.GetStringAsync($"/api/work/projects/{project.Id}", TestContext.Current.CancellationToken);
        Assert.Contains("agreedPrice", visible, StringComparison.Ordinal);
        Assert.Contains("includes_tax", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", visible, StringComparison.Ordinal);
        Assert.DoesNotContain("canApprovePrice\":true", visible, StringComparison.Ordinal);
        var visibleList = await seller.GetStringAsync("/api/work/orders?inProgress=true&page=1&pageSize=50&groupBy=status", TestContext.Current.CancellationToken);
        Assert.Contains("\"agreedTotal\":70000", visibleList, StringComparison.Ordinal);
        var visibleHistory = await seller.GetStringAsync(HistoryPath("company", company.Id, "company"), TestContext.Current.CancellationToken);
        Assert.Contains("\"agreedTotal\":70000", visibleHistory, StringComparison.Ordinal);

        var moneyOnly = await cashier.GetStringAsync($"/api/work/projects/{project.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", moneyOnly, StringComparison.Ordinal);
        Assert.Contains("receivable", moneyOnly, StringComparison.Ordinal);
        Assert.Contains("70000", moneyOnly, StringComparison.Ordinal);
        var moneyList = await cashier.GetStringAsync("/api/work/orders?inProgress=true&page=1&pageSize=50&groupBy=status", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", moneyList, StringComparison.Ordinal);

        var sort = await seller.GetAsync("/api/work/orders?inProgress=true&page=1&pageSize=50&price=asc", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(sort, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    private static async Task<PricedProject> AgreeProjectAsync(
        HttpClient client,
        Guid projectId,
        int expectedSequence,
        int expectedProjectVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        Guid? key = null,
        string? creditConfirmation = null)
    {
        var response = await PostProjectPriceAsync(client, projectId, expectedSequence, expectedProjectVersion, amount, currency, taxTreatment, reason, key, creditConfirmation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PricedProject>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostProjectPriceAsync(
        HttpClient client,
        Guid projectId,
        int expectedSequence,
        int expectedProjectVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        Guid? key = null,
        string? creditConfirmation = null) =>
        AuthClient.PostAsync(
            client,
            $"/api/work/projects/{projectId}/agreed-price",
            new { expectedSequence, expectedProjectVersion, amount, currency, taxTreatment, reason, creditConfirmation },
            headers: Key(key ?? Guid.NewGuid()));

    private static Task<HttpResponseMessage> PutProjectAsync(HttpClient client, ProjectBody project, string title) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/projects/{project.Id}", new
        {
            title,
            project.Description,
            project.Deadline,
            project.IsUrgent,
            representativeContactId = project.Representative?.Id,
            version = project.Version,
        });

    private static async Task<PricedProject> ReadProjectAsync(HttpClient client, Guid projectId) =>
        (await client.GetFromJsonAsync<PricedProject>($"/api/work/projects/{projectId}", TestContext.Current.CancellationToken))!;

    private async Task<int> ProjectVersionCountAsync(Guid ownerId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.AgreedPriceVersions.CountAsync(
            version => version.ProjectId == ownerId || version.OrderId == ownerId,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> ProjectAdjustmentCountAsync(Guid projectId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var obligationId = await db.Obligations
            .Where(obligation => obligation.Kind == FinanceRules.CustomerReceivable && obligation.OwnerId == projectId)
            .Select(obligation => (Guid?)obligation.Id)
            .SingleOrDefaultAsync(TestContext.Current.CancellationToken);
        if (obligationId is null)
        {
            return 0;
        }

        return await db.ObligationAdjustments.CountAsync(
            adjustment => adjustment.ObligationId == obligationId,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> ProjectPriceActivityCountAsync(Guid projectId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Activity.CountAsync(
            entry => entry.ProjectId == projectId && entry.Action == WorkActions.PriceApproved,
            TestContext.Current.CancellationToken);
    }

    private sealed record PricedProject(
        Guid Id,
        int Version,
        string SettlementState,
        string DerivedStatus,
        DateTimeOffset? WorkFinishedAt,
        DateTimeOffset? CancelledAt,
        bool CanApprovePrice,
        PriceView? AgreedPrice,
        ReceivableView? Receivable,
        ProjectActivityView[] Activity);

    private sealed record ProjectActivityView(string Action, string Summary);

    private sealed record ProjectPriceCommit(Guid VersionId, Guid? OrderId, Guid? ProjectId, int Sequence);

    private sealed record ProjectPriceListPage(ProjectPriceGroup[]? Groups);

    private sealed record ProjectPriceGroup(string Id, ProjectPriceItem[] Items);

    private sealed record ProjectPriceItem(Guid Id, string RecordType, string SettlementState, decimal? AgreedTotal, string? AgreedCurrency);
}
