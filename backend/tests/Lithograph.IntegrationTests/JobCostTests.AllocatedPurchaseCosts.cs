using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Modules.Purchasing;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class JobCostTests
{
    private const string Report = "/api/reports/allocated-purchase-costs";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AllocatedPurchaseCosts_ThreeIdsAcrossPagesMatchB2_IncludingFinishedAndCancelled()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var viewer = await UserClientAsync(director, "cost-reader", PermissionCatalog.ViewActualCostCode, PermissionCatalog.ViewWorkCode);
        var company = await CreateCompanyAsync(director, "Synthetic mill");
        var type = await CreateOrderTypeAsync(director, "Print");
        var project = await CreateProjectAsync(director, company.Id, "Run");
        var finished = await CreateChildAsync(director, project.Id, type.Id, "Cover");
        var cancelled = await CreateChildAsync(director, project.Id, type.Id, "Insert");
        var purchase = await CreatePurchaseAsync(director, company.Id, ("280000", "Paper"));
        var saved = await SaveAsync(director, purchase.Id, 0,
            Target("project", null, project.Id, "20000"), Target("order", finished.Id, null, "100000"),
            Target("order", cancelled.Id, null, "140000"), Target("overhead", null, null, "20000"));
        foreach (var (child, action) in new[] { (finished, "finish"), (cancelled, "cancel") })
        {
            var response = await AuthClient.PostAsync(director, $"/api/work/orders/{child.Id}/{action}", new { child.Version, reason = "Synthetic run" });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        }

        var b2 = Read<ProjectCost>(await viewer.GetStringAsync(ProjectPath(project.Id), Ct));
        var query = $"projectId={project.Id}&supplierId={company.Id}&purchasedFrom=2026-10-15&purchasedTo=2026-10-15";
        var rows = new List<AllocatedPurchaseCostRow>();
        for (var page = 1; page <= 4; page++)
        {
            var result = await RunReport(viewer, $"{query}&pageSize=1&page={page}");
            Assert.Equal((3, "260000", "AMD", page, 1), (result.TotalCount, result.Total, result.Currency, result.Page, result.PageSize));
            Assert.Equal(b2.Total, result.Total);
            if (page == 4) Assert.Empty(result.Rows);
            else rows.Add(Assert.Single(result.Rows));
        }
        Assert.Equal(b2.Lines.Select(l => l.AllocationId).Order(), rows.Select(r => r.AllocationId));
        foreach (var row in rows)
        {
            var allocation = saved.Allocations.Single(a => a.Id == row.AllocationId);
            Assert.Equal((purchase.Id, new DateOnly(2026, 10, 15), company.Id, "Synthetic mill", allocation.Amount, "AMD"),
                (row.PurchaseId, row.PurchasedOn, row.SupplierId, row.SupplierName, row.Amount, row.Currency));
            Assert.Equal(allocation.TargetKind, row.TargetKind);
            Assert.Equal(allocation.OrderId == finished.Id ? finished.ReferenceNumber :
                allocation.OrderId == cancelled.Id ? cancelled.ReferenceNumber : project.ReferenceNumber, row.TargetReference);
            Assert.Equal(allocation.OrderId.HasValue ? project.ReferenceNumber : null, row.ProjectReference);
        }
        var one = await RunReport(viewer, $"{query}&orderId={cancelled.Id}");
        Assert.Equal(("140000", cancelled.ReferenceNumber), (one.Total, Assert.Single(one.Rows).TargetReference));
        Assert.Equal(3, (await RunReport(viewer, "")).TotalCount); // overhead is not a work target
        foreach (var filter in new[] { $"supplierId={Guid.NewGuid()}", $"projectId={Guid.NewGuid()}", $"orderId={Guid.NewGuid()}",
            "purchasedFrom=2026-10-16", "purchasedTo=2026-10-14" })
        {
            var empty = await RunReport(viewer, filter);
            Assert.Equal((0, "0", "AMD"), (empty.TotalCount, empty.Total, empty.Currency));
            Assert.Empty(empty.Rows);
        }

        using var workOnly = await UserClientAsync(director, "work-only", PermissionCatalog.ViewWorkCode);
        using var costOnly = await UserClientAsync(director, "cost-only", PermissionCatalog.ViewActualCostCode);
        string? denial = null;
        foreach (var restricted in new[] { workOnly, costOnly })
        foreach (var filter in new[] { query, $"projectId={Guid.NewGuid()}", "projectId=invalid", "pageSize=0", "amount=140000" })
        {
            var raw = await ReadDeniedAsync(restricted, $"{Report}?{filter}", HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
            Assert.Equal(denial ??= raw, raw);
            using var json = JsonDocument.Parse(raw);
            Assert.Equal(new[] { "code", "message" }, json.RootElement.EnumerateObject()
                .Where(p => p.Value.ValueKind != JsonValueKind.Null).Select(p => p.Name).Order());
            Assert.Equal("You do not have permission for this action.", json.RootElement.GetProperty("message").GetString());
        }
        using var anonymous = fixture.Factory.CreateClient();
        await ReadDeniedAsync(anonymous, $"{Report}?projectId=invalid", HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        foreach (var invalid in new[] { "purchasedFrom=2026-10-17&purchasedTo=2026-10-15", "amount=1", "pageSize=0" })
            await ReadDeniedAsync(viewer, $"{Report}?{invalid}", HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task AllocatedPurchaseCosts_EqualAmountsSurviveRevisionAndRemoval()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Paper mill");
        var type = await CreateOrderTypeAsync(director, "Print");
        var order = await CreateOrderAsync(director, company.Id, type.Id, "Standalone");
        var project = await CreateProjectAsync(director, company.Id, "Removed target");
        var first = await CreatePurchaseAsync(director, company.Id, ("200", "Paper"));
        var second = await CreatePurchaseAsync(director, company.Id, ("100", "Ink"));
        var old = await SaveAsync(director, first.Id, 0, Target("order", order.Id, null, "80"), Target("project", null, project.Id, "20"));
        var kept = old.Allocations.Single(a => a.OrderId == order.Id).Id;
        await SaveAsync(director, first.Id, old.AllocationSequence, Target("order", order.Id, null, "100", kept));
        var added = await SaveAsync(director, second.Id, 0, Target("order", order.Id, null, "100"));

        var result = await RunReport(director, "purchasedTo=2026-10-15");
        Assert.Equal((2, "200"), (result.TotalCount, result.Total));
        Assert.Equal(new[] { kept, Assert.Single(added.Allocations).Id }.Order(), result.Rows.Select(r => r.AllocationId));
        Assert.All(result.Rows, r => { Assert.Equal("100", r.Amount); Assert.Null(r.ProjectReference); });
    }

    [Fact]
    public async Task AllocatedPurchaseCosts_RejectsOffPageForeignCurrencyOnlyInsideFilter()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Mill");
        var type = await CreateOrderTypeAsync(director, "Print");
        var project = await CreateProjectAsync(director, company.Id, "Print job");
        var cover = await CreateChildAsync(director, project.Id, type.Id, "Cover");
        var insert = await CreateChildAsync(director, project.Id, type.Id, "Insert");
        var purchase = await CreatePurchaseAsync(director, company.Id, ("100", "Stock"));
        await SaveAsync(director, purchase.Id, 0, Target("order", cover.Id, null, "70"), Target("order", insert.Id, null, "30"));
        var second = Assert.Single((await RunReport(director, "pageSize=1&page=2")).Rows);
        var (foreign, amd) = second.TargetReference == cover.ReferenceNumber ? (cover, insert) : (insert, cover);

        // A persisted foreign-currency purchase is not a valid fixture. Substitute only
        // the currency projection for the second ID; SQL filtering, totals and paging remain real.
        await using var factory = new LithographApiFactory(fixture.ConnectionString, configureTestServices: services =>
            services.AddScoped<EffectivePurchaseAllocations>(s => new CurrencyFixture(s.GetRequiredService<LithographDbContext>(), second.AllocationId)));
        using var reader = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(reader, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        foreach (var path in new[] { $"{Report}?pageSize=1&page=1", ProjectPath(project.Id), OrderPath(foreign.Id) })
        {
            var raw = await ReadDeniedAsync(reader, path, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.Contains("\"currency\"", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("\"total\"", raw, StringComparison.Ordinal);
        }
        var allowed = await RunReport(reader, $"orderId={amd.Id}");
        Assert.Equal(amd.ReferenceNumber, Assert.Single(allowed.Rows).TargetReference);
        Assert.Equal(amd == cover ? "70" : "30", allowed.Total);
    }

    [Fact]
    public async Task AllocatedPurchaseCosts_RevisionCommittedBetweenTotalAndPageAppearsOnlyOnNextRequest()
    {
        await fixture.ResetAsync();
        using var writer = await DirectorClientAsync();
        var company = await CreateCompanyAsync(writer, "Mill");
        var project = await CreateProjectAsync(writer, company.Id, "Run");
        var purchase = await CreatePurchaseAsync(writer, company.Id, ("100", "Stock"));
        var saved = await SaveAsync(writer, purchase.Id, 0, Target("project", null, project.Id, "35"));
        var id = Assert.Single(saved.Allocations).Id;
        var pause = new PauseAllocationPage();
        await using var factory = new LithographApiFactory(fixture.ConnectionString, configureTestServices: services =>
            services.ConfigureDbContext<LithographDbContext>(b => b.AddInterceptors(pause)));
        using var reader = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(reader, "/api/auth/login", new { username = "director", password = Password })).StatusCode);
        var reading = RunReport(reader, "");
        try
        {
            await pause.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            await SaveAsync(writer, purchase.Id, saved.AllocationSequence, Target("project", null, project.Id, "50", id));
        }
        finally
        {
            pause.Release.TrySetResult();
        }
        var previous = await reading;
        Assert.Equal(("35", "35"), (previous.Total, Assert.Single(previous.Rows).Amount));
        var current = await RunReport(reader, "");
        Assert.Equal(("50", "50"), (current.Total, Assert.Single(current.Rows).Amount));
    }

    private sealed class PauseAllocationPage : DbCommandInterceptor
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("cost_allocation_versions", StringComparison.Ordinal) &&
                command.CommandText.Contains("OFFSET", StringComparison.Ordinal))
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private static async Task<AllocatedPurchaseCostReport> RunReport(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<AllocatedPurchaseCostReport>($"{Report}?{query}", Ct))!;

    private sealed class CurrencyFixture(LithographDbContext db, Guid foreignId) : EffectivePurchaseAllocations(db)
    {
        public override IQueryable<EffectiveCostRow> Query() => base.Query().Select(r => new EffectiveCostRow
        {
            AllocationId = r.AllocationId, PurchaseId = r.PurchaseId, SupplierId = r.SupplierId, SupplierName = r.SupplierName,
            PurchasedOn = r.PurchasedOn, OrderId = r.OrderId, ProjectId = r.ProjectId, TargetKind = r.TargetKind,
            Amount = r.Amount, Currency = r.AllocationId == foreignId ? "USD" : r.Currency,
        });
    }
}
