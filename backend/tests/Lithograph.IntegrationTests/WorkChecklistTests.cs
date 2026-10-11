using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task Checklist_SavesNestedRows_WithoutFinishingOrPaying()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var active = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var other = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        var parent = Guid.CreateVersion7();
        var child = Guid.CreateVersion7();
        var sibling = Guid.CreateVersion7();

        var saved = await SaveChecklistAsync(director, order, order.Version, [
            Row(parent, null, "Prepare plates", false, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", false),
            Row(sibling, null, "Pack", false),
        ]);
        Assert.Equal(3, saved.Checklist.Length);
        Assert.Equal(0, saved.Checklist.Single(item => item.Id == parent).SortOrder);
        Assert.Equal(0, saved.Checklist.Single(item => item.Id == child).SortOrder);
        Assert.Equal(parent, saved.Checklist.Single(item => item.Id == child).ParentId);
        Assert.Equal(1, saved.Checklist.Single(item => item.Id == sibling).SortOrder);
        Assert.False(saved.Checklist.Single(item => item.Id == parent).Completed);
        Assert.False(saved.Checklist.Single(item => item.Id == child).Completed);
        Assert.Equal("Check the cyan plate.\nThen the black.", saved.Checklist.Single(item => item.Id == parent).Notes);
        Assert.Equal(@"\\SERVER\Jobs", saved.Checklist.Single(item => item.Id == parent).FolderPath);
        Assert.Equal("cover.cdr", saved.Checklist.Single(item => item.Id == parent).FileName);
        Assert.Equal(active.Id, saved.Checklist.Single(item => item.Id == parent).Assignees.Single().EmployeeId);
        Assert.Contains(saved.Activity, entry => entry.Summary.Contains("checklist", StringComparison.Ordinal));
        Assert.DoesNotContain(saved.Activity, entry => entry.Summary.Contains("removed checklist items", StringComparison.Ordinal));
        Assert.Null(saved.WorkFinishedAt);
        Assert.Equal("unavailable", saved.SettlementState);

        var childDone = await SaveChecklistAsync(director, order, saved.Version, [
            Row(parent, null, "Prepare plates", false, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", true),
            Row(sibling, null, "Pack", false),
        ]);
        Assert.False(childDone.Checklist.Single(item => item.Id == parent).Completed);
        Assert.True(childDone.Checklist.Single(item => item.Id == child).Completed);
        Assert.Null(childDone.WorkFinishedAt);

        var parentDone = await SaveChecklistAsync(director, order, childDone.Version, [
            Row(parent, null, "Prepare plates", true, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", false),
            Row(sibling, null, "Pack", true),
        ]);
        Assert.True(parentDone.Checklist.Single(item => item.Id == parent).Completed);
        Assert.False(parentDone.Checklist.Single(item => item.Id == child).Completed);
        Assert.True(parentDone.Checklist.Single(item => item.Id == sibling).Completed);
        Assert.Null(parentDone.WorkFinishedAt);
        Assert.Equal("unavailable", parentDone.SettlementState);

        var reordered = await SaveChecklistAsync(director, order, parentDone.Version, [
            Row(sibling, null, "Pack", true),
            Row(parent, null, "Prepare plates", true, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", false),
        ]);
        Assert.Equal(0, reordered.Checklist.Single(item => item.Id == sibling).SortOrder);
        Assert.Equal(1, reordered.Checklist.Single(item => item.Id == parent).SortOrder);
        Assert.Equal(parent, reordered.Checklist.Single(item => item.Id == child).ParentId);

        var titledResponse = await PutOrderAsync(director, order, "Poster revised", version: reordered.Version);
        Assert.Equal(HttpStatusCode.OK, titledResponse.StatusCode);
        var titled = (await titledResponse.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
        Assert.Equal("Poster revised", titled.Title);
        var kept = await GetChecklistAsync(director, order.Id);
        Assert.Equal("Poster revised", kept.Title);
        Assert.Equal(3, kept.Checklist.Length);

        var duplicate = await PutChecklistAsync(director, order, kept.Version, [
            Row(parent, null, "Prepare plates", false, employees: [other.Id, other.Id]),
        ]);
        await AssertChecklistErrorAsync(duplicate, "Each person can be assigned to a checklist item only once.");
        Assert.Equal(kept.Version, (await GetChecklistAsync(director, order.Id)).Version);

        await DeactivateEmployeeAsync(director, active);
        var inactiveKept = await SaveChecklistAsync(director, order, kept.Version, [
            Row(sibling, null, "Pack", true),
            Row(parent, null, "Prepare plates", true, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", false),
        ]);
        Assert.False(inactiveKept.Checklist.Single(item => item.Id == parent).Assignees.Single().IsActive);

        var inactiveNew = await PutChecklistAsync(director, order, inactiveKept.Version, [
            Row(sibling, null, "Pack", true, employees: [active.Id]),
            Row(parent, null, "Prepare plates", true, "Check the cyan plate.\nThen the black.", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
            Row(child, parent, "Print proof", false),
        ]);
        await AssertChecklistErrorAsync(inactiveNew, "Choose an active employee.");
        var afterInactive = await GetChecklistAsync(director, order.Id);
        Assert.Empty(afterInactive.Checklist.Single(item => item.Id == sibling).Assignees);
        Assert.Equal(inactiveKept.Version, afterInactive.Version);

        var removed = await SaveChecklistAsync(director, order, inactiveKept.Version, [
            Row(sibling, null, "Pack", true),
        ]);
        Assert.Equal([sibling], removed.Checklist.Select(item => item.Id).ToArray());
        Assert.Contains(removed.Activity, entry => entry.Summary.Contains("removed checklist items", StringComparison.Ordinal));
        Assert.Null(removed.WorkFinishedAt);
    }

    [Fact]
    public async Task Checklist_RejectsCyclesSelfParentsAndOtherOrders()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var first = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var second = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Card"));
        var owned = Guid.CreateVersion7();
        var saved = await SaveChecklistAsync(director, first, first.Version, [Row(owned, null, "Owned")]);

        var parent = Guid.CreateVersion7();
        var child = Guid.CreateVersion7();
        var cycle = await PutChecklistAsync(director, first, saved.Version, [
            Row(parent, child, "Parent"),
            Row(child, parent, "Child"),
        ]);
        await AssertChecklistErrorAsync(cycle, "cannot be placed under one of its own sub-items");
        var self = await PutChecklistAsync(director, first, saved.Version, [Row(owned, owned, "Owned")]);
        await AssertChecklistErrorAsync(self, "cannot be its own parent");
        var foreign = await PutChecklistAsync(director, second, second.Version, [Row(owned, null, "Stolen")]);
        await AssertChecklistErrorAsync(foreign, "belongs to another order");
        var missingParent = await PutChecklistAsync(director, second, second.Version, [Row(Guid.CreateVersion7(), owned, "Orphan")]);
        await AssertChecklistErrorAsync(missingParent, "Choose a parent in this checklist.");

        var unchanged = await GetChecklistAsync(director, first.Id);
        Assert.Equal([owned], unchanged.Checklist.Select(item => item.Id).ToArray());
        Assert.Equal("Owned", unchanged.Checklist[0].Text);
        Assert.Empty((await GetChecklistAsync(director, second.Id)).Checklist);

        var tooDeep = new List<object>();
        Guid? parentId = null;
        for (var level = 0; level < ChecklistRules.MaxDepth + 1; level++)
        {
            var id = Guid.CreateVersion7();
            tooDeep.Add(Row(id, parentId, $"Level {level + 1}"));
            parentId = id;
        }

        var depth = await PutChecklistAsync(director, first, saved.Version, tooDeep.ToArray());
        await AssertChecklistErrorAsync(depth, $"at most {ChecklistRules.MaxDepth} levels");
        Assert.Equal(saved.Version, (await GetChecklistAsync(director, first.Id)).Version);
    }

    [Fact]
    public async Task Checklist_RollsBackWithTheOrder_AndKeepsAStaleDraftOnTheServer()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var item = Guid.CreateVersion7();
        var saved = await SaveChecklistAsync(director, order, order.Version, [Row(item, null, "Pack")]);

        var conflict = await PutChecklistAsync(director, order, saved.Version - 1, [Row(item, null, "Should not replace")]);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        var afterConflict = await GetChecklistAsync(director, order.Id);
        Assert.Equal("Pack", afterConflict.Checklist.Single().Text);
        Assert.Equal(saved.Version, afterConflict.Version);

        var rolled = await PutChecklistAsync(director, order, saved.Version, [Row(item, item, "Loop")], "Should not stick");
        await AssertChecklistErrorAsync(rolled, "cannot be its own parent");
        var afterRollback = await GetChecklistAsync(director, order.Id);
        Assert.Equal("Poster", afterRollback.Title);
        Assert.Equal("Pack", afterRollback.Checklist.Single().Text);
        Assert.Equal(saved.Version, afterRollback.Version);
    }

    [Fact]
    public async Task Checklist_ShowsPermittedContent_AndRejectsReadersWhoCannotEdit()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var active = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditWorkCode);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        await CreateUserAsync(director, "editor", [await CreateRoleAsync(director, "Work editor", [viewId, editId])]);
        using var viewer = await SignedInAsync("viewer");
        using var editor = await SignedInAsync("editor");
        var item = Guid.CreateVersion7();
        var saved = await SaveChecklistAsync(director, order, order.Version, [
            Row(item, null, "Prepare plates", false, "Press notes", @"\\SERVER\Jobs", "cover.cdr", [active.Id]),
        ]);

        var seen = await GetChecklistAsync(viewer, order.Id);
        Assert.Equal("Press notes", seen.Checklist.Single().Notes);
        Assert.Equal(@"\\SERVER\Jobs", seen.Checklist.Single().FolderPath);
        Assert.Equal("cover.cdr", seen.Checklist.Single().FileName);
        Assert.Equal("AO", seen.Checklist.Single().Assignees.Single().Initials);
        var denied = await PutChecklistAsync(viewer, order, saved.Version, [Row(item, null, "Changed")]);
        await AuthClient.AssertErrorAsync(denied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var permissions = await RolePermissionCountAsync();
        var edited = await SaveChecklistAsync(editor, order, saved.Version, [Row(item, null, "Prepare plates", true, "Press notes", @"\\SERVER\Jobs", "cover.cdr", [active.Id])]);
        Assert.True(edited.Checklist.Single().Completed);
        Assert.Equal(permissions, await RolePermissionCountAsync());
    }

    private async Task<int> RolePermissionCountAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.RolePermissions.CountAsync(TestContext.Current.CancellationToken);
    }

    private static object Row(
        Guid id,
        Guid? parentId,
        string text,
        bool completed = false,
        string? notes = null,
        string? folderPath = null,
        string? fileName = null,
        Guid[]? employees = null) => new
    {
        id,
        parentId,
        text,
        completed,
        notes,
        folderPath,
        fileName,
        employeeIds = employees ?? [],
    };

    private static async Task<ChecklistView> SaveChecklistAsync(HttpClient client, OrderBody order, int version, object[] checklist, string? title = null)
    {
        var response = await PutChecklistAsync(client, order, version, checklist, title);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ChecklistView>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PutChecklistAsync(HttpClient client, OrderBody order, int version, object[] checklist, string? title = null) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            orderTypeId = order.OrderTypeId,
            title = title ?? order.Title,
            description = order.Description,
            quantity = order.Quantity,
            workState = order.WorkState,
            deadline = order.Deadline,
            isUrgent = order.IsUrgent,
            checklist,
            version,
        });

    private static async Task<ChecklistView> GetChecklistAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<ChecklistView>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task AssertChecklistErrorAsync(HttpResponseMessage response, string message)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(message, body, StringComparison.Ordinal);
    }

    private sealed record ChecklistView(
        Guid Id,
        string Title,
        int Version,
        string WorkState,
        DateTimeOffset? WorkFinishedAt,
        string SettlementState,
        ChecklistRowBody[] Checklist,
        ChecklistActivityBody[] Activity);

    private sealed record ChecklistRowBody(
        Guid Id,
        Guid? ParentId,
        int SortOrder,
        string Text,
        bool Completed,
        string? Notes,
        string? FolderPath,
        string? FileName,
        ChecklistPersonBody[] Assignees);

    private sealed record ChecklistPersonBody(Guid EmployeeId, string FullName, string Initials, bool IsActive);

    private sealed record ChecklistActivityBody(string Action, string Summary);
}
