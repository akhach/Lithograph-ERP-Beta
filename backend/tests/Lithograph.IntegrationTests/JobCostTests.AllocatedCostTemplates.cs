using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Reporting;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Reporting;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class JobCostTests
{
    private const string Templates = "/api/reports/allocated-cost-templates";
    private const string Design = Templates + "/design";
    private const string Work = PermissionCatalog.ViewWorkCode, Cost = PermissionCatalog.ViewActualCostCode;

    [Fact]
    public async Task AllocatedCostTemplates_OnlyRunVersionsOpenedByThatRecipient_WithCurrentFactsAndConstraints()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var designer = await DesignerClient(director);
        using var recipient = await UserClientAsync(director, "recipient", Work, Cost);
        var user = (await recipient.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!;
        var company = await CreateCompanyAsync(director, "Synthetic supplier");
        var type = await CreateOrderTypeAsync(director, "Synthetic print");
        var p = await CreateProjectAsync(director, company.Id, "P");
        var a = await CreateChildAsync(director, p.Id, type.Id, "A");
        var b = await CreateChildAsync(director, p.Id, type.Id, "B");
        var other = await CreateOrderAsync(director, company.Id, type.Id, "Outside P");
        var purchase = await CreatePurchaseAsync(director, company.Id, ("300000", "Paper"));
        var allocations = await SaveAsync(director, purchase.Id, 0, Target("project", null, p.Id, "20000"),
            Target("order", a.Id, null, "100000"), Target("order", b.Id, null, "140000"), Target("order", other.Id, null, "10000"));
        var settings = new PilotSettings("Project P", new() { ["projectId"] = p.Id.ToString() },
            ["orderId", "projectId"], new() { ["projectId"] = p.Id.ToString() });
        var draft = await CreatePilot(designer, settings);
        draft = await SetRecipients(designer, draft, user.Id);
        Assert.Empty((await recipient.GetFromJsonAsync<ListedPilot[]>(Templates, Ct))!);
        await ReadDeniedAsync(recipient, $"{Templates}/{draft.Id}", HttpStatusCode.NotFound, ErrorCodes.NotFound);
        draft = await Publish(designer, draft);
        var path = $"{Templates}/{draft.Id}";
        async Task<PublishedPilot> Open() => (await recipient.GetFromJsonAsync<PublishedPilot>(path, Ct))!;
        var first = await Open();
        Assert.Equal((draft.Id, 1, "Project P"), (first.Id, first.Version, first.Definition.Settings.Title));
        var direct = await RunReport(recipient, $"projectId={p.Id}");
        var v1 = await RunOpened(recipient, first);
        Assert.Equal((1, 3, "260000", "AMD"), (v1.Version, v1.Report.TotalCount, v1.Report.Total, v1.Report.Currency));
        Assert.Equal(direct.Total, v1.Report.Total);
        Assert.Equal(direct.Rows.ToArray(), v1.Report.Rows.ToArray());
        var cleared = await RunOpened(recipient, first, "projectId=&pageSize=1");
        Assert.Equal(("260000", 3, 1), (cleared.Report.Total, cleared.Report.TotalCount, cleared.Report.Rows.Count));
        Assert.Equal("100000", (await RunOpened(recipient, first, $"orderId={a.Id}")).Report.Total);
        var miss = (await RunOpened(recipient, first, $"orderId={other.Id}")).Report;
        Assert.Empty(miss.Rows);
        Assert.Equal(("0", 0), (miss.Total, miss.TotalCount));
        foreach (var invalid in new[] { $"projectId={Guid.NewGuid()}", "supplierId=", "sort=amount", "pageSize=101", "orderId=&orderId=" })
            await AssertRunError(recipient, $"{path}/versions/1/run?{invalid}", first.OpenReceipt, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var narrow = new PilotSettings("Child A", new() { ["projectId"] = p.Id.ToString(), ["orderId"] = a.Id.ToString(),
                ["purchasedFrom"] = "2026-10-15", ["purchasedTo"] = "2026-10-18" },
            ["orderId", "supplierId", "purchasedFrom", "purchasedTo"], new() { ["supplierId"] = company.Id.ToString() });
        draft = await ChangeDraft(designer, draft, narrow);
        Assert.Equal("Project P", (await Open()).Definition.Settings.Title);
        Assert.Equal("260000", (await RunOpened(recipient, first)).Report.Total);
        draft = await Publish(designer, draft);
        using var late = await UserClientAsync(director, "late-recipient", Work, Cost);
        var lateId = (await late.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!.Id;
        await SetRecipients(designer, draft, user.Id, lateId);
        var listed = Assert.Single((await late.GetFromJsonAsync<ListedPilot[]>(Templates, Ct))!);
        Assert.Equal(2, listed.Version);
        var missing = await ReadDeniedAsync(late, $"{Templates}/{Guid.NewGuid()}", HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(missing, await AssertRunError(late, $"{path}/versions/{listed.Version}/run", null));
        var second = (await late.GetFromJsonAsync<PublishedPilot>(path, Ct))!;
        Assert.Equal((2, "Child A"), (second.Version, second.Definition.Settings.Title));
        var laterPage = (await RunOpened(recipient, first, "page=2&pageSize=1")).Report;
        Assert.Equal(("260000", direct.Rows[1].AllocationId), (laterPage.Total, Assert.Single(laterPage.Rows).AllocationId));
        Assert.Equal("100000", (await RunOpened(late, second)).Report.Total);

        // Both actors have current shares and views. Only the first actually opened version 1.
        foreach (var receipt in new[] { null, second.OpenReceipt, first.OpenReceipt, "not-an-open-receipt" })
        foreach (var version in new[] { first.Version, 999 })
            Assert.Equal(missing, await AssertRunError(late, $"{path}/versions/{version}/run?page=2&pageSize=1", receipt));
        var receiptChars = second.OpenReceipt.ToCharArray();
        var middle = receiptChars.Length / 2;
        receiptChars[middle] = receiptChars[middle] == 'A' ? 'B' : 'A';
        Assert.Equal(missing, await AssertRunError(late, RunPath(second), new string(receiptChars)));
        var another = await Publish(designer, await CreatePilot(designer, settings));
        await SetRecipients(designer, another, user.Id);
        Assert.Equal(missing, await AssertRunError(recipient, RunPath(first with { Id = another.Id }), first.OpenReceipt));

        Assert.Equal("100000", (await RunOpened(late, second, "orderId=&supplierId=&purchasedFrom=2026-01-01")).Report.Total);
        Assert.Equal("0", (await RunOpened(late, second, $"supplierId={Guid.NewGuid()}")).Report.Total);
        Assert.Equal("0", (await RunOpened(late, second, "purchasedFrom=2026-10-16")).Report.Total);
        foreach (var invalid in new[] { $"orderId={b.Id}", "purchasedTo=2026-10-14", "purchasedFrom=2026-10-19" })
            await AssertRunError(late, $"{path}/versions/2/run?{invalid}", second.OpenReceipt, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        await SaveAsync(director, purchase.Id, allocations.AllocationSequence, allocations.Allocations.Select(row =>
            Target(row.TargetKind, row.OrderId, row.ProjectId, row.OrderId == a.Id ? "90000" : row.Amount, row.Id)).ToArray());
        var changed = (await RunOpened(recipient, first)).Report;
        Assert.Equal("250000", changed.Total);
        Assert.Equal(direct.Rows.Select(r => r.AllocationId), changed.Rows.Select(r => r.AllocationId));
        Assert.Equal("90000", (await RunOpened(late, second)).Report.Total);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        foreach (FormattableString mutation in new FormattableString[] {
            $"UPDATE reporting.allocated_cost_versions SET definition = definition WHERE template_id = {draft.Id} AND version = 1",
            $"DELETE FROM reporting.allocated_cost_versions WHERE template_id = {draft.Id} AND version = 1" })
        {
            var immutable = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync(mutation, Ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, immutable.SqlState);
        }
    }

    [Fact]
    public async Task AllocatedCostTemplates_RevokeAfterOpen_ConcealsEvenInvalidRuns()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var designer = await DesignerClient(director);
        using var reader = await UserClientAsync(director, "recipient", Work, Cost);
        var readerId = (await reader.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", Ct))!.Id;
        var settings = new PilotSettings("Sensitive title", new(), [], new());
        var draft = await Publish(designer, await CreatePilot(designer, settings));
        var id = draft.Id;

        foreach (var nonDesigner in new[] { director, reader })
        {
            foreach (var (method, route, body) in new (HttpMethod, string, object)[] {
                (HttpMethod.Post, Design, settings), (HttpMethod.Put, $"{Design}/{id}", new EditPilot(draft.Revision, settings)),
                (HttpMethod.Post, $"{Design}/{id}/publish", new PublishPilot(draft.Revision)),
                (HttpMethod.Put, $"{Design}/{id}/recipients", new SharePilot(draft.Revision, [readerId])) })
                await AuthClient.AssertErrorAsync(await AuthClient.SendAsync(nonDesigner, method, route, body), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        }

        async Task<PublishedPilot> Open()
        {
            using var response = await reader.GetAsync($"{Templates}/{id}", Ct);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("Sensitive title", Assert.Single((await reader.GetFromJsonAsync<ListedPilot[]>(Templates, Ct))!).Title);
            return (await response.Content.ReadFromJsonAsync<PublishedPilot>(Ct))!;
        }
        async Task Concealed(PublishedPilot pin)
        {
            Assert.Equal("[]", await reader.GetStringAsync(Templates, Ct));
            var absent = $"{Templates}/{Guid.NewGuid()}";
            var expected = await ReadDeniedAsync(reader, absent, HttpStatusCode.NotFound, ErrorCodes.NotFound);
            Assert.Equal("The requested resource was not found.", Read<ErrorBody>(expected).Message);
            Assert.Null(Read<ErrorBody>(expected).Errors);
            foreach (var target in new[] { absent, $"{Templates}/{id}" })
            foreach (var suffix in new[] { "", $"/versions/{pin.Version}/run", $"/versions/{pin.Version}/run?orderId=invalid&pageSize=0",
                         "/versions/999/run?unknown=value", "/versions/not-a-number/run" })
                Assert.Equal(expected, await AssertRunError(reader, target + suffix, pin.OpenReceipt));
        }

        draft = await SetRecipients(designer, draft, readerId);
        var pin = await Open();
        draft = await SetRecipients(designer, draft);
        await Concealed(pin);
        draft = await SetRecipients(designer, draft, readerId);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var role = await db.Roles.SingleAsync(r => r.Name == "recipient role", Ct);
        var grants = await db.Permissions.Where(p => p.Code == Work || p.Code == Cost).ToDictionaryAsync(p => p.Code, p => p.Id, Ct);
        async Task Grants(params string[] codes) => (await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/roles/{role.Id}",
            new { role.Name, permissionIds = codes.Select(c => grants[c]) })).EnsureSuccessStatusCode();
        foreach (var remaining in new[] { Work, Cost })
        {
            pin = await Open();
            await Grants(remaining);
            await Concealed(pin);
            await Grants(Work, Cost);
        }
        // Losing a data permission also locks the explicitly authorized designer out of draft inspection.
        var designerRole = await db.Roles.SingleAsync(r => r.Name == "designer role", Ct);
        await scope.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            db.Remove(await db.RolePermissions.SingleAsync(r => r.RoleId == designerRole.Id && r.PermissionId == grants[Cost], ct));
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, Ct);
        await ReadDeniedAsync(designer, $"{Design}/{id}", HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task AllocatedCostTemplates_CompetingPublicationsAndEditsConsumeOneRevision()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var designer = await DesignerClient(director);
        var settings = new PilotSettings("First", new(), [], new());
        var draft = await CreatePilot(designer, settings);
        var path = $"{Design}/{draft.Id}";
        var token = await AuthClient.TokenAsync(designer);
        async Task<DraftState> Race(Func<Task<HttpResponseMessage>> change)
        {
            var pair = await Task.WhenAll(change(), change());
            var winner = Assert.Single(pair, r => r.StatusCode == HttpStatusCode.OK);
            await AuthClient.AssertErrorAsync(Assert.Single(pair, r => r != winner), HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
            return (await winner.Content.ReadFromJsonAsync<DraftState>(Ct))!;
        }
        draft = await Race(() => AuthClient.PostAsync(designer, $"{path}/publish", new PublishPilot(draft.Revision), token));
        Assert.Equal((2, 1), (draft.Revision, draft.PublishedVersion));
        draft = await Race(() => AuthClient.SendAsync(designer, HttpMethod.Put, path, new EditPilot(draft.Revision,
            settings with { Title = Guid.NewGuid().ToString() }), token));
        var saved = (await designer.GetFromJsonAsync<DraftState>(path, Ct))!;
        Assert.Equal((3, 1, draft.Draft.Settings.Title), (saved.Revision, saved.PublishedVersion, saved.Draft.Settings.Title));
    }

    [Fact]
    public async Task AllocatedCostTemplates_RejectUnsupportedDesignAndUnusableDefaults()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        using var designer = await DesignerClient(director);
        var settings = new PilotSettings("Fixed report", new(), [], new());
        var supplier = Guid.NewGuid().ToString();
        foreach (var invalid in new[] {
            settings with { Constraints = new() { ["page"] = "2" } },
            settings with { EnabledInputs = ["amount"] },
            settings with { ReplaceableDefaults = new() { ["supplierId"] = supplier } },
            settings with { EnabledInputs = ["supplierId"], Constraints = new() { ["supplierId"] = supplier },
                ReplaceableDefaults = new() { ["supplierId"] = Guid.NewGuid().ToString() } },
            settings with { Constraints = new() { ["purchasedFrom"] = "2026-10-18", ["purchasedTo"] = "2026-10-15" } } })
            await AuthClient.AssertErrorAsync(await AuthClient.PostAsync(designer, Design, invalid),
                HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var unsupported = await AuthClient.PostAsync(designer, Design, new { settings.Title, settings.Constraints,
            settings.EnabledInputs, settings.ReplaceableDefaults, columns = new[] { "purchaseTotal" } });
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);
        Assert.Equal(0, await CountAsync("reporting.allocated_cost_templates"));
    }

    private static string RunPath(PublishedPilot opened) => $"{Templates}/{opened.Id}/versions/{opened.Version}/run";

    private static async Task<HttpResponseMessage> GetWithReceipt(HttpClient client, string path, string? receipt)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (receipt is not null) request.Headers.Add("X-Report-Open-Receipt", receipt);
        return await client.SendAsync(request, Ct);
    }

    private static async Task<PilotResult> RunOpened(HttpClient client, PublishedPilot opened, string query = "")
    {
        using var response = await GetWithReceipt(client, $"{RunPath(opened)}?{query}", opened.OpenReceipt);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PilotResult>(Ct))!;
    }

    private static async Task<string> AssertRunError(HttpClient client, string path, string? receipt,
        HttpStatusCode status = HttpStatusCode.NotFound, string code = ErrorCodes.NotFound)
    {
        using var response = await GetWithReceipt(client, path, receipt);
        await AuthClient.AssertErrorAsync(response, status, code);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    private async Task<HttpClient> DesignerClient(HttpClient director)
    {
        var designer = await UserClientAsync(director, "designer", Work, Cost);
        await GrantSyntheticDesigner(fixture.Factory.Services);
        return designer;
    }

    private static async Task GrantSyntheticDesigner(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        await scope.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            var role = await db.Roles.SingleAsync(r => r.Name == "designer role", ct);
            var cap = new Permission { Id = Guid.NewGuid(), Code = PilotDesignAccess.Design, Module = "reporting_test",
                Name = "Synthetic pilot designer", Enforced = true, CreatedAt = ctx.UtcNow };
            db.Permissions.Add(cap);
            db.RolePermissions.Add(new RolePermission { PermissionId = cap.Id, RoleId = role.Id, AssignedAt = ctx.UtcNow });
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, Ct);
        await scope.ServiceProvider.GetRequiredService<IAccessCatalog>().SynchronizeAsync(Ct);
        Assert.Equal(1, await db.RolePermissions.CountAsync(g => g.Permission.Code == PilotDesignAccess.Design, Ct));
    }

    private static Task<DraftState> CreatePilot(HttpClient client, PilotSettings settings) =>
        DraftResponse(AuthClient.PostAsync(client, Design, settings));
    private static Task<DraftState> Publish(HttpClient client, DraftState d) =>
        DraftResponse(AuthClient.PostAsync(client, $"{Design}/{d.Id}/publish", new PublishPilot(d.Revision)));
    private static Task<DraftState> ChangeDraft(HttpClient client, DraftState d, PilotSettings settings) =>
        DraftResponse(AuthClient.SendAsync(client, HttpMethod.Put, $"{Design}/{d.Id}", new EditPilot(d.Revision, settings)));
    private static Task<DraftState> SetRecipients(HttpClient client, DraftState d, params Guid[] users) =>
        DraftResponse(AuthClient.SendAsync(client, HttpMethod.Put, $"{Design}/{d.Id}/recipients", new SharePilot(d.Revision, users)));
    private static async Task<DraftState> DraftResponse(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<DraftState>(Ct))!;
    }
}
