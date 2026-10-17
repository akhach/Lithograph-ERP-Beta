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
    public async Task AgreedPrice_CreatesOneReceivable_AndKeepsLaterChangesConsistent()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var before = await ListOrdersAsync(director, "?inProgress=true&page=1&pageSize=50&groupBy=status");
        var groupBefore = GroupOf(before, order.Id);

        var priced = await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        Assert.Equal(order.Version, priced.Version);
        Assert.True(priced.CanApprovePrice);
        Assert.Equal(SettlementStates.Outstanding, priced.SettlementState);
        Assert.NotEqual(DerivedWorkStatus.Completed, priced.DerivedStatus);
        var current = priced.AgreedPrice!;
        Assert.Equal(1, current.Sequence);
        Assert.Equal(150_000m, current.Amount);
        Assert.Equal(AgreedPriceRules.Amd, current.Currency);
        Assert.Equal(AgreedPriceRules.IncludesTax, current.TaxTreatment);
        Assert.False(current.CancellationTreatmentPending);
        Assert.Single(current.History);
        var receivable = priced.Receivable!;
        Assert.Equal(150_000m, receivable.Amount);
        Assert.Equal(AgreedPriceRules.Amd, receivable.Currency);
        Assert.Equal(FinanceRules.CancellationNone, receivable.CancellationTreatment);
        var opening = Assert.Single(receivable.Adjustments);
        Assert.Equal(150_000m, opening.Delta);
        Assert.Equal(FinanceRules.OpeningReason, opening.Reason);
        Assert.Equal(current.History[0].Id, opening.PriceVersionId);
        Assert.Contains(priced.Activity, entry => entry.Action == WorkActions.PriceApproved && entry.Summary == "Approved the agreed price.");
        Assert.DoesNotContain(priced.Activity, entry => entry.Summary.Contains("150", StringComparison.Ordinal));
        var after = await ListOrdersAsync(director, "?inProgress=true&page=1&pageSize=50&groupBy=status");
        Assert.Equal(groupBefore, GroupOf(after, order.Id));
        Assert.Equal(SettlementStates.Outstanding, after.Groups!.SelectMany(group => group.Items).Single(item => item.Id == order.Id).SettlementState);

        var noReason = await PostPriceAsync(director, order.Id, 1, priced.Version, 140_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, " ");
        await AuthClient.AssertErrorAsync(noReason, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(1, await VersionCountAsync(order.Id));

        var same = await PostPriceAsync(director, order.Id, 1, priced.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "Again");
        await AuthClient.AssertErrorAsync(same, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(1, await VersionCountAsync(order.Id));

        var taxOnly = await AgreeAsync(director, order.Id, 1, priced.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "Record that no tax was charged");
        Assert.Equal(priced.Version, taxOnly.Version);
        Assert.Equal(2, taxOnly.AgreedPrice!.Sequence);
        Assert.Equal(150_000m, taxOnly.Receivable!.Amount);
        Assert.Single(taxOnly.Receivable.Adjustments);
        Assert.Contains(taxOnly.Activity, entry => entry.Summary == "Changed the agreed price.");

        var reduced = await AgreeAsync(director, order.Id, 2, taxOnly.Version, 100_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "The client agreed a smaller price");
        Assert.Equal(100_000m, reduced.AgreedPrice!.Amount);
        Assert.Equal(100_000m, reduced.Receivable!.Amount);
        Assert.Equal(2, reduced.Receivable.Adjustments.Length);
        Assert.Equal(-50_000m, reduced.Receivable.Adjustments.Single(adjustment => adjustment.PriceVersionId == reduced.AgreedPrice.History[^1].Id).Delta);

        var kept = await UpdateOrderAsync(director, order, "Poster kept");
        Assert.Equal(priced.Version + 1, kept.Version);
        var stillPriced = await ReadPriceAsync(director, order.Id);
        Assert.Equal(100_000m, stillPriced.AgreedPrice!.Amount);

        var finished = await FinishOrderAsync(director, order.Id, kept.Version, "");
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, finished.DerivedStatus);
        Assert.Equal(SettlementStates.Outstanding, finished.SettlementState);
        var finishedPrice = await ReadPriceAsync(director, order.Id);
        Assert.True(finishedPrice.CanApprovePrice);
        Assert.Equal(100_000m, finishedPrice.AgreedPrice!.Amount);
        var finishedList = await ListOrdersAsync(director, "?inProgress=true&page=1&pageSize=50&groupBy=status");
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, GroupOf(finishedList, order.Id));
        var detailJson = await director.GetStringAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"completed\"", detailJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"paid\"", detailJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AgreedPrice_RejectsInvalidAmounts_AndProjectChildren()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        foreach (var (amount, currency, tax) in new (decimal Amount, string? Currency, string? Tax)[]
        {
            (0m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax),
            (-5m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax),
            (1.5m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax),
            (1_000_000_000_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax),
            (10m, "USD", AgreedPriceRules.IncludesTax),
            (10m, "amd", AgreedPriceRules.NoTax),
            (10m, AgreedPriceRules.Amd, null),
            (10m, AgreedPriceRules.Amd, "vat"),
        })
        {
            var rejected = await PostPriceAsync(director, order.Id, 0, order.Version, amount, currency, tax, null);
            await AuthClient.AssertErrorAsync(rejected, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        }

        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.Equal(0, await ObligationCountAsync(order.Id));
        var ceiling = await AgreeAsync(director, order.Id, 0, order.Version, AgreedPriceRules.MaximumAmount, AgreedPriceRules.Amd, AgreedPriceRules.NotRecorded, null);
        Assert.Equal(AgreedPriceRules.MaximumAmount, ceiling.AgreedPrice!.Amount);

        var project = await CreateProjectAsync(director, company.Id, "Lobby", null, null);
        var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
        var childPrice = await PostPriceAsync(director, child.Id, 0, child.Version, 20_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(childPrice, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(0, await VersionCountAsync(child.Id));
        Assert.Equal(0, await ObligationCountAsync(child.Id));
        var childRead = await ReadPriceAsync(director, child.Id);
        Assert.False(childRead.CanApprovePrice);
        Assert.Null(childRead.AgreedPrice);
        Assert.Null(childRead.Receivable);

        var cancelled = await CancelOrderAsync(director, child.Id, child.Version, "Dropped.");
        Assert.Equal(0, await ObligationCountAsync(child.Id));
        var cancelledStandalone = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Withdrawn"));
        var withdrawn = await CancelOrderAsync(director, cancelledStandalone.Id, cancelledStandalone.Version, "Stopped.");
        var late = await PostPriceAsync(director, withdrawn.Id, 0, withdrawn.Version, 20_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(late, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(0, await VersionCountAsync(withdrawn.Id));
        Assert.Equal(cancelled.Version, (await ReadPriceAsync(director, child.Id)).Version);
    }

    [Fact]
    public async Task AgreedPrice_RollsBackBothSides_AndReplaysOnlyTheFinancialKey()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var other = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        fixture.Factory.PriceFault.AfterVersion = 1;
        var versionFault = await PostPriceAsync(director, order.Id, 0, order.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(versionFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.Equal(0, await ObligationCountAsync(order.Id));
        Assert.Equal(0, await AdjustmentCountAsync());
        Assert.Equal(0, await FinancialKeyCountAsync());
        Assert.Equal(0, await PriceActivityCountAsync(order.Id));

        fixture.Factory.PriceFault.AfterReceivable = 1;
        var receivableFault = await PostPriceAsync(director, order.Id, 0, order.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(receivableFault, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
        fixture.Factory.PriceFault.Clear();
        Assert.Equal(0, await VersionCountAsync(order.Id));
        Assert.Equal(0, await FinancialKeyCountAsync());

        var key = Guid.NewGuid();
        var first = await AgreeAsync(director, order.Id, 0, order.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var replay = await AgreeAsync(director, order.Id, 0, order.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        Assert.Equal(first.AgreedPrice!.History[0].Id, replay.AgreedPrice!.History[0].Id);
        Assert.Equal(1, await VersionCountAsync(order.Id));
        Assert.Equal(1, await AdjustmentCountAsync());
        var changed = await PostPriceAsync(director, order.Id, 0, order.Version, 41_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.Equal(1, await VersionCountAsync(order.Id));

        var concurrentKey = Guid.NewGuid();
        var next = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Second"));
        var concurrent = await Task.WhenAll(
            PostPriceAsync(director, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey),
            PostPriceAsync(other, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey));
        Assert.All(concurrent, response => Assert.True(
            response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
            response.StatusCode.ToString()));
        Assert.Equal(1, await VersionCountAsync(next.Id));
        var replayed = await AgreeAsync(director, next.Id, 0, next.Version, 12_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null, concurrentKey);
        Assert.Equal(1, await VersionCountAsync(next.Id));
        Assert.Equal(12_000m, replayed.AgreedPrice!.Amount);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var record = await db.IdempotencyRecords.SingleAsync(
                candidate => candidate.IdempotencyKey == key,
                TestContext.Current.CancellationToken);
            Assert.Equal(IdempotencyRecord.Financial, record.CommandClass);
            Assert.Null(record.ExpiresAt);
        }

        fixture.Factory.Clock.SetUtc(DateTimeOffset.UtcNow.AddDays(8));
        try
        {
            using var renewed = await SignedInDirectorAsync();
            var later = await AgreeAsync(renewed, order.Id, 0, order.Version, 40_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
            Assert.Equal(first.AgreedPrice.History[0].Id, later.AgreedPrice!.History[0].Id);
            Assert.Equal(1, await VersionCountAsync(order.Id));
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }

        await using var duplicateScope = fixture.Factory.Services.CreateAsyncScope();
        var duplicates = duplicateScope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var version = await duplicates.AgreedPriceVersions.SingleAsync(candidate => candidate.OrderId == order.Id, TestContext.Current.CancellationToken);
        var obligation = await duplicates.Obligations.SingleAsync(candidate => candidate.OwnerId == order.Id, TestContext.Current.CancellationToken);
        var adjustment = await duplicates.ObligationAdjustments.SingleAsync(candidate => candidate.ObligationId == obligation.Id, TestContext.Current.CancellationToken);
        var versionDuplicate = await Assert.ThrowsAsync<PostgresException>(() => duplicates.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO work.agreed_price_versions
                (id, order_id, sequence, amount, currency, tax_treatment, source_kind, reason, actor_user_id, agreed_at, idempotency_key)
            VALUES
                ({Guid.CreateVersion7()}, {version.OrderId}, 99, 20, {"AMD"}, {"no_tax"}, {"manual"}, {"copy"}, {version.ActorUserId}, {DateTimeOffset.UtcNow}, {version.IdempotencyKey})
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, versionDuplicate.SqlState);
        var sequenceDuplicate = await Assert.ThrowsAsync<PostgresException>(() => duplicates.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO work.agreed_price_versions
                (id, order_id, sequence, amount, currency, tax_treatment, source_kind, reason, actor_user_id, agreed_at, idempotency_key)
            VALUES
                ({Guid.CreateVersion7()}, {version.OrderId}, {version.Sequence}, 20, {"AMD"}, {"no_tax"}, {"manual"}, {"copy"}, {version.ActorUserId}, {DateTimeOffset.UtcNow}, {Guid.CreateVersion7()})
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, sequenceDuplicate.SqlState);
        var adjustmentDuplicate = await Assert.ThrowsAsync<PostgresException>(() => duplicates.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO finance.obligation_adjustments
                (id, obligation_id, delta, reason, price_version_id, actor_user_id, adjusted_at, idempotency_key)
            VALUES
                ({Guid.CreateVersion7()}, {adjustment.ObligationId}, 5, {"copy"}, {(Guid?)null}, {adjustment.ActorUserId}, {DateTimeOffset.UtcNow}, {adjustment.IdempotencyKey})
            """,
            TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, adjustmentDuplicate.SqlState);
    }

    [Fact]
    public async Task AgreedPrice_LookupAndSequenceConflicts_StayWithTheApprovingDirector()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var second = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var anonymous = fixture.Factory.CreateClient();
        var unsigned = await AuthClient.PostAsync(
            anonymous,
            $"/api/work/orders/{order.Id}/agreed-price",
            new { expectedSequence = 0, expectedOrderVersion = order.Version, amount = 10m, currency = "AMD", taxTreatment = "includes_tax" },
            headers: Key(Guid.NewGuid()));
        await AuthClient.AssertErrorAsync(unsigned, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        var unsignedLookup = await anonymous.GetAsync($"/api/work/price-approvals/{Guid.NewGuid()}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(unsignedLookup, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var key = Guid.NewGuid();
        var priced = await AgreeAsync(director, order.Id, 0, order.Version, 25_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var found = await director.GetFromJsonAsync<PriceCommit>($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, found!.VersionId);
        Assert.Equal(order.Id, found.OrderId);
        Assert.Equal(1, found.Sequence);
        var roles = await director.GetFromJsonAsync<RoleListItem[]>("/api/access/roles", TestContext.Current.CancellationToken);
        await CreateUserAsync(director, "auditor", [roles!.Single(role => role.IsSystem).Id]);
        using var auditor = await SignedInAsync("auditor");
        var hidden = await auditor.GetAsync($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hidden, HttpStatusCode.NotFound, ErrorCodes.NotFound);

        var raced = await Task.WhenAll(
            PostPriceAsync(director, order.Id, 1, order.Version, 30_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, "First change"),
            PostPriceAsync(second, order.Id, 1, order.Version, 31_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, "Second change"));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await AuthClient.AssertErrorAsync(raced.Single(response => response.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(2, await VersionCountAsync(order.Id));
        var stale = await PostPriceAsync(director, order.Id, 1, order.Version, 32_000m, AgreedPriceRules.Amd, AgreedPriceRules.NotRecorded, "Too late");
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal(2, await VersionCountAsync(order.Id));
    }

    [Fact]
    public async Task AgreedPrice_ConflictsWithAStaleOrderVersion_WithoutBlockingTheSameDraft()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var editor = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var (entered, release) = ArmOrderLock();
        try
        {
            var edit = PutOrderAsync(editor, order, "Poster revised");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var approval = PostPriceAsync(director, order.Id, 0, order.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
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

        Assert.Equal(0, await VersionCountAsync(order.Id));
        var current = await GetOrderAsync(director, order.Id);
        Assert.Equal(order.Version + 1, current.Version);
        var staleKey = Guid.NewGuid();
        var stale = await PostPriceAsync(director, order.Id, 0, order.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, staleKey);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var recovered = await AgreeAsync(director, order.Id, 0, current.Version, 18_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, staleKey);
        Assert.Equal(current.Version, recovered.Version);
        var saved = await UpdateOrderAsync(director, current, "Poster kept");
        Assert.Equal(current.Version + 1, saved.Version);
        Assert.Equal(18_000m, (await ReadPriceAsync(director, order.Id)).AgreedPrice!.Amount);
    }

    [Fact]
    public async Task CancelAndPrice_PreserveOneConsistentHistory()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var other = await SignedInDirectorAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var unpriced = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Plain"));
        var plain = await CancelOrderAsync(director, unpriced.Id, unpriced.Version, "Not wanted.");
        Assert.NotNull(plain.CancelledAt);
        Assert.Equal(0, await ObligationCountAsync(unpriced.Id));

        var priced = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Priced"));
        var agreed = await AgreeAsync(director, priced.Id, 0, priced.Version, 70_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        var cancelled = await ReadPriceAsync(director, (await CancelOrderAsync(director, priced.Id, agreed.Version, "The job stopped.")).Id);
        Assert.Equal(70_000m, cancelled.AgreedPrice!.Amount);
        Assert.True(cancelled.AgreedPrice.CancellationTreatmentPending);
        Assert.Equal(70_000m, cancelled.Receivable!.Amount);
        Assert.Equal(FinanceRules.CancellationPending, cancelled.Receivable.CancellationTreatment);
        Assert.Single(cancelled.Receivable.Adjustments);
        Assert.False(cancelled.CanApprovePrice);

        var approvalFirst = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Approval first"));
        await RunLockedRaceAsync(
            () => PostPriceAsync(director, approvalFirst.Id, 0, approvalFirst.Version, 15_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null),
            () => PostReasonAsync(other, $"/api/work/orders/{approvalFirst.Id}/cancel", "Stopped.", approvalFirst.Version));
        var approvalOutcome = await ReadPriceAsync(director, approvalFirst.Id);
        Assert.NotNull(approvalOutcome.CancelledAt);
        Assert.NotNull(approvalOutcome.AgreedPrice);
        Assert.True(approvalOutcome.AgreedPrice!.CancellationTreatmentPending);
        Assert.Equal(approvalOutcome.AgreedPrice.Amount, approvalOutcome.Receivable!.Amount);

        var cancelFirst = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Cancel first"));
        await RunLockedRaceAsync(
            () => PostReasonAsync(director, $"/api/work/orders/{cancelFirst.Id}/cancel", "Stopped.", cancelFirst.Version),
            () => PostPriceAsync(other, cancelFirst.Id, 0, cancelFirst.Version, 16_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null));
        var cancelOutcome = await ReadPriceAsync(director, cancelFirst.Id);
        Assert.NotNull(cancelOutcome.CancelledAt);
        Assert.Null(cancelOutcome.AgreedPrice);
        Assert.Equal(0, await ObligationCountAsync(cancelFirst.Id));

        var openRace = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Open race"));
        await Task.WhenAll(
            PostPriceAsync(director, openRace.Id, 0, openRace.Version, 21_000m, AgreedPriceRules.Amd, AgreedPriceRules.NoTax, null),
            PostReasonAsync(other, $"/api/work/orders/{openRace.Id}/cancel", "Stopped.", openRace.Version));
        var raced = await ReadPriceAsync(director, openRace.Id);
        if (raced.AgreedPrice is null)
        {
            Assert.NotNull(raced.CancelledAt);
            Assert.Equal(0, await ObligationCountAsync(openRace.Id));
        }
        else
        {
            Assert.NotNull(raced.CancelledAt);
            Assert.True(raced.AgreedPrice.CancellationTreatmentPending);
            Assert.Equal(raced.AgreedPrice.Amount, raced.Receivable!.Amount);
            Assert.Equal(FinanceRules.CancellationPending, raced.Receivable.CancellationTreatment);
        }
    }

    [Fact]
    public async Task AgreedPrice_StaysOnTheDirectorRole()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var permissions = await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        var agree = permissions!.Single(permission => permission.Code == PermissionCatalog.AgreePrice.Code);
        var rejectedRole = await AuthClient.PostAsync(director, "/api/access/roles", new { name = "Pricers", permissionIds = new[] { agree.Id } });
        await AuthClient.AssertErrorAsync(rejectedRole, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var reusable = await CreateRoleAsync(
            director,
            "Almost everything",
            permissions!.Where(permission => permission.Code != PermissionCatalog.AgreePrice.Code).Select(permission => permission.Id).ToArray());
        await CreateUserAsync(director, "clerk", [reusable]);
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var directorCodes = await db.RolePermissions.Where(assignment => assignment.Role.IsSystem)
                .Select(assignment => assignment.Permission.Code)
                .ToListAsync(TestContext.Current.CancellationToken);
            Assert.Contains(PermissionCatalog.AgreePrice.Code, directorCodes);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO access.role_permissions (role_id, permission_id, assigned_at) VALUES ({reusable}, {agree.Id}, {DateTimeOffset.UtcNow})",
                TestContext.Current.CancellationToken);
        }

        using var clerk = await SignedInAsync("clerk");
        var me = await clerk.GetFromJsonAsync<CurrentPermissions>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Contains(PermissionCatalog.AgreePrice.Code, me!.Permissions);
        Assert.DoesNotContain("Director", me.Roles);
        var denied = await PostPriceAsync(clerk, order.Id, 0, order.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(0, await VersionCountAsync(order.Id));

        var roles = await director.GetFromJsonAsync<RoleListItem[]>("/api/access/roles", TestContext.Current.CancellationToken);
        var directorRoleId = roles!.Single(role => role.IsSystem).Id;
        await CreateUserAsync(director, "pricer", [directorRoleId]);
        using var pricer = await SignedInAsync("pricer");
        var key = Guid.NewGuid();
        var priced = await AgreeAsync(pricer, order.Id, 0, order.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        var viewRole = await CreateRoleAsync(director, "Viewer", [permissions!.Single(permission => permission.Code == PermissionCatalog.ViewWork.Code).Id]);
        Guid pricerId;
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            pricerId = await db.Users.Where(user => user.Username == "pricer").Select(user => user.Id).SingleAsync(TestContext.Current.CancellationToken);
        }

        var demote = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{pricerId}", new { username = "pricer", isActive = true, roleIds = new[] { viewRole } });
        Assert.Equal(HttpStatusCode.OK, demote.StatusCode);
        var replay = await PostPriceAsync(pricer, order.Id, 0, order.Version, 9_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null, key);
        await AuthClient.AssertErrorAsync(replay, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var lookup = await pricer.GetAsync($"/api/work/price-approvals/{key}", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(lookup, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(priced.AgreedPrice!.History[0].Id, (await ReadPriceAsync(director, order.Id)).AgreedPrice!.History[0].Id);
    }

    [Fact]
    public async Task AgreedPrice_IsProjectedSeparatelyFromTheReceivable()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Window graphic"));
        await AgreeAsync(director, order.Id, 0, order.Version, 150_000m, AgreedPriceRules.Amd, AgreedPriceRules.IncludesTax, null);
        var permissions = await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        Guid Id(string code) => permissions!.Single(permission => permission.Code == code).Id;
        var viewWork = Id(PermissionCatalog.ViewWork.Code);
        var viewPartners = Id(PermissionCatalog.ViewPartners.Code);
        var selling = Id(PermissionCatalog.ViewSellingPrice.Code);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Viewer", [viewWork, viewPartners])]);
        await CreateUserAsync(director, "seller", [await CreateRoleAsync(director, "Seller", [viewWork, viewPartners, selling])]);
        using var viewer = await SignedInAsync("viewer");
        using var seller = await SignedInAsync("seller");

        var hiddenOrder = await viewer.GetStringAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedPrice", hiddenOrder, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", hiddenOrder, StringComparison.Ordinal);
        Assert.DoesNotContain("includes_tax", hiddenOrder, StringComparison.Ordinal);
        var hiddenList = await viewer.GetStringAsync("/api/work/orders?inProgress=true&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", hiddenList, StringComparison.Ordinal);
        var hiddenHistory = await viewer.GetStringAsync(HistoryPath("company", company.Id, "company"), TestContext.Current.CancellationToken);
        Assert.DoesNotContain("agreedTotal", hiddenHistory, StringComparison.Ordinal);
        Assert.DoesNotContain("pricingNote", hiddenHistory, StringComparison.Ordinal);

        var visibleOrder = await seller.GetStringAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
        Assert.Contains("agreedPrice", visibleOrder, StringComparison.Ordinal);
        Assert.Contains("includes_tax", visibleOrder, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", visibleOrder, StringComparison.Ordinal);
        var visibleList = await seller.GetStringAsync("/api/work/orders?inProgress=true&page=1&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("agreedTotal", visibleList, StringComparison.Ordinal);
        Assert.Contains("150000", visibleList, StringComparison.Ordinal);
        var visibleHistory = await seller.GetStringAsync(HistoryPath("company", company.Id, "company"), TestContext.Current.CancellationToken);
        Assert.Contains("agreedTotal", visibleHistory, StringComparison.Ordinal);
        Assert.DoesNotContain("pricingNote", visibleHistory, StringComparison.Ordinal);

        var hiddenSort = await viewer.GetAsync("/api/work/orders?sort=price&page=1&pageSize=50", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hiddenSort, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var visibleSort = await seller.GetAsync("/api/work/orders?price=150000&page=1&pageSize=50", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(visibleSort, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var cancelled = await CancelOrderAsync(director, order.Id, order.Version, "Stopped.");
        var pending = await seller.GetStringAsync($"/api/work/orders/{cancelled.Id}", TestContext.Current.CancellationToken);
        Assert.Contains("\"cancellationTreatmentPending\":true", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("receivable", pending, StringComparison.Ordinal);
        var directorView = await ReadPriceAsync(director, order.Id);
        Assert.True(directorView.AgreedPrice!.CancellationTreatmentPending);
        Assert.Equal(150_000m, directorView.Receivable!.Amount);
    }

    private (TaskCompletionSource Entered, TaskCompletionSource Release) ArmOrderLock()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Factory.PriceFault.ArmLock(entered, release.Task);
        return (entered, release);
    }

    private async Task RunLockedRaceAsync(Func<Task<HttpResponseMessage>> winner, Func<Task<HttpResponseMessage>> waiter)
    {
        var (entered, release) = ArmOrderLock();
        try
        {
            var first = winner();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4), TestContext.Current.CancellationToken);
            var second = waiter();
            await WaitForWaitingAdvisoryLockAsync();
            release.TrySetResult();
            var responses = await Task.WhenAll(first, second);
            Assert.Contains(responses, response => response.IsSuccessStatusCode);
        }
        finally
        {
            release.TrySetResult();
            fixture.Factory.PriceFault.Clear();
        }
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

    private static async Task<PricedOrder> AgreeAsync(
        HttpClient client,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        Guid? key = null,
        string? creditConfirmation = null)
    {
        var response = await PostPriceAsync(client, orderId, expectedSequence, expectedOrderVersion, amount, currency, taxTreatment, reason, key, creditConfirmation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PricedOrder>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostPriceAsync(
        HttpClient client,
        Guid orderId,
        int expectedSequence,
        int expectedOrderVersion,
        decimal amount,
        string? currency,
        string? taxTreatment,
        string? reason,
        Guid? key = null,
        string? creditConfirmation = null) =>
        AuthClient.PostAsync(
            client,
            $"/api/work/orders/{orderId}/agreed-price",
            new { expectedSequence, expectedOrderVersion, amount, currency, taxTreatment, reason, creditConfirmation },
            headers: Key(key ?? Guid.NewGuid()));

    private static async Task<PricedOrder> ReadPriceAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<PricedOrder>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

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
            obligation => obligation.Kind == FinanceRules.CustomerReceivable && obligation.OwnerId == orderId,
            TestContext.Current.CancellationToken);
    }

    private async Task<int> AdjustmentCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.ObligationAdjustments.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> FinancialKeyCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.IdempotencyRecords.CountAsync(record => record.CommandClass == IdempotencyRecord.Financial, TestContext.Current.CancellationToken);
    }

    private async Task<int> PriceActivityCountAsync(Guid orderId)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Activity.CountAsync(
            entry => entry.OrderId == orderId && entry.Action == WorkActions.PriceApproved,
            TestContext.Current.CancellationToken);
    }

    private static string? GroupOf(OrderListBody page, Guid id) =>
        page.Groups?.FirstOrDefault(group => group.Items.Any(item => item.Id == id))?.Id;

    private sealed record PricedOrder(
        Guid Id,
        int Version,
        string Kind,
        string SettlementState,
        string DerivedStatus,
        DateTimeOffset? WorkFinishedAt,
        DateTimeOffset? CancelledAt,
        bool CanApprovePrice,
        PriceView? AgreedPrice,
        ReceivableView? Receivable,
        ActivityView[] Activity);

    private sealed record ActivityView(string Action, string Summary);

    private sealed record PriceView(
        int Sequence,
        decimal Amount,
        string Currency,
        string TaxTreatment,
        bool CancellationTreatmentPending,
        PriceHistory[] History);

    private sealed record PriceHistory(Guid Id, int Sequence, decimal Amount, string TaxTreatment, string? Reason);

    private sealed record ReceivableView(decimal Amount, string Currency, string CancellationTreatment, AdjustmentView[] Adjustments);

    private sealed record AdjustmentView(Guid Id, decimal Delta, string Reason, Guid? PriceVersionId);

    private sealed record PriceCommit(Guid VersionId, Guid OrderId, int Sequence);

    private sealed record CurrentPermissions(string[] Roles, string[] Permissions);

    private sealed record RoleListItem(Guid Id, string Name, bool IsSystem);
}
