using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Files;
using Lithograph.Application.Modules.Work;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Work;
using SkiaSharp;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed partial class WorkTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task ProjectChild_DerivesTheClient_AndKeepsItsCopiedTeam()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var representative = await CreateContactAsync(director, "Nareh Avagyan", company.Id, clientRole: false);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var assignee = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        var participant = await CreateEmployeeAsync(director, "Cara Participant", "CP", "teal");
        var inactive = await CreateEmployeeAsync(director, "Davit Inactive", "DI", "pink");
        var observer = await CreateEmployeeAsync(director, "Eva Observer", "EO", "blue");
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var projectTeam = Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee, participant, TeamRoles.Participant, inactive, TeamRoles.Observer);
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", projectTeam, representative.Id);

        await DeactivateEmployeeAsync(director, inactive);
        var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover", representativeId: representative.Id));
        var year = ReferenceNumbers.Year(DateTimeOffset.UtcNow, "Asia/Yerevan");
        Assert.Equal($"PRJ-{year}-000001", project.ReferenceNumber);
        Assert.Equal($"ORD-{year}-000001", child.ReferenceNumber);
        Assert.Equal("company", child.Customer.Kind);
        Assert.Equal(company.Id, child.Customer.Id);
        Assert.Equal("North Press", child.Customer.Name);
        Assert.Equal(representative.Id, child.Representative!.Id);
        Assert.Equal(
            new[] { owner.Id, assignee.Id, participant.Id }.Order(),
            child.Team.Select(member => member.EmployeeId).Order());
        Assert.DoesNotContain(child.Team, member => member.EmployeeId == inactive.Id);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            var row = await db.WorkOrders.AsNoTracking().SingleAsync(order => order.Id == child.Id, TestContext.Current.CancellationToken);
            Assert.Equal(WorkKinds.Project, row.Kind);
            Assert.Equal(project.Id, row.ProjectId);
            Assert.Null(row.CustomerCompanyId);
            Assert.Null(row.CustomerContactId);
            Assert.Equal(representative.Id, row.RepresentativeContactId);
        }

        var editedProject = await UpdateProjectAsync(director, project, "Spring catalog", Team(
            owner, TeamRoles.Owner,
            observer, TeamRoles.Assignee,
            participant, TeamRoles.Participant,
            inactive, TeamRoles.Observer));
        var childAfterProjectEdit = await GetOrderAsync(director, child.Id);
        Assert.Equal(child.Team.Select(member => (member.Role, member.EmployeeId)).OrderBy(slot => slot.Role).ThenBy(slot => slot.EmployeeId),
            childAfterProjectEdit.Team.Select(member => (member.Role, member.EmployeeId)).OrderBy(slot => slot.Role).ThenBy(slot => slot.EmployeeId));
        Assert.Contains(editedProject.Team, member => member.EmployeeId == observer.Id && member.Role == TeamRoles.Assignee);
        Assert.Contains(editedProject.Team, member => member.EmployeeId == inactive.Id && !member.EmployeeIsActive);

        var editedChild = await UpdateOrderAsync(director, childAfterProjectEdit, title: "Cover revised", team: Team(
            owner, TeamRoles.Owner,
            participant, TeamRoles.Assignee,
            participant, TeamRoles.Participant));
        var projectAfterChildEdit = await GetProjectAsync(director, project.Id);
        Assert.Contains(projectAfterChildEdit.Team, member => member.EmployeeId == observer.Id && member.Role == TeamRoles.Assignee);
        Assert.Contains(editedChild.Team, member => member.EmployeeId == participant.Id && member.Role == TeamRoles.Assignee);

        var emptyTeam = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Empty team", team: []));
        Assert.Empty(emptyTeam.Team);
        var explicitTeam = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Own team", team: Team(observer, TeamRoles.Owner)));
        Assert.Equal([observer.Id], explicitTeam.Team.Select(member => member.EmployeeId).ToArray());

        var individual = await CreateContactAsync(director, "Levon Petrosyan", null, clientRole: true);
        var standalone = await CreateOrderAsync(director, StandaloneOrder(individual.Id, "contact", orderType.Id, "Card"));
        Assert.Equal(individual.Id, standalone.Customer.Id);
        Assert.Null(standalone.ProjectId);
        var withRepresentative = await PostOrderAsync(director, StandaloneOrder(individual.Id, "contact", orderType.Id, "Card", representative.Id));
        await AuthClient.AssertErrorAsync(withRepresentative, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var carriedClient = await PostOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Extra", customerId: company.Id));
        await AuthClient.AssertErrorAsync(carriedClient, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task TeamAndClientRules_RejectInvalidAssignments()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var assignee = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        var inactive = await CreateEmployeeAsync(director, "Davit Inactive", "DI", "pink");
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        await DeactivateEmployeeAsync(director, inactive);

        var twoOwners = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Two owners", team: Team(owner, TeamRoles.Owner, assignee, TeamRoles.Owner)));
        await AuthClient.AssertErrorAsync(twoOwners, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var duplicate = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Duplicate", team: Team(owner, TeamRoles.Participant, owner, TeamRoles.Participant)));
        await AuthClient.AssertErrorAsync(duplicate, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var unknown = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Unknown", team: [new TeamSlotBody("lead", owner.Id)]));
        await AuthClient.AssertErrorAsync(unknown, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var inactiveMember = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Inactive", team: Team(inactive, TeamRoles.Owner)));
        await AuthClient.AssertErrorAsync(inactiveMember, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Kept", team: Team(owner, TeamRoles.Owner)));
        await DeactivateEmployeeAsync(director, owner);
        var kept = await UpdateOrderAsync(director, await GetOrderAsync(director, order.Id), title: "Kept revised", team: Team(owner, TeamRoles.Owner));
        Assert.Equal("Kept revised", kept.Title);
        Assert.False(kept.Team.Single().EmployeeIsActive);
        var added = await PutOrderAsync(director, kept, "Kept revised", Team(owner, TeamRoles.Owner, inactive, TeamRoles.Observer));
        await AuthClient.AssertErrorAsync(added, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Single((await GetOrderAsync(director, order.Id)).Team);

        await DeactivateCompanyAsync(director, company);
        var inactiveClient = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Closed"));
        await AuthClient.AssertErrorAsync(inactiveClient, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Lifecycle_PreservesHistory_AndUnavailableNeverCompletes()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var me = (await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken))!;
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
        var standalone = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster", workState: WorkStates.Pricing));
        var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover", workState: WorkStates.Pricing));
        var otherChild = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Insert", workState: WorkStates.InProduction));

        var blocked = await PutOrderAsync(director, standalone, "Changed while finished", standalone.Team.Select(TeamSlotBody.From).ToArray(), version: standalone.Version);
        Assert.Equal(HttpStatusCode.OK, blocked.StatusCode);
        standalone = (await blocked.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
        var finished = await FinishOrderAsync(director, standalone.Id, standalone.Version, "Ready for the client.");
        Assert.Equal(WorkStates.Pricing, finished.WorkState);
        Assert.NotNull(finished.WorkFinishedAt);
        Assert.Equal(SettlementStates.NotPriced, finished.SettlementState);
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, finished.DerivedStatus);
        Assert.NotEqual(DerivedWorkStatus.Completed, finished.DerivedStatus);
        var editFinished = await PutOrderAsync(director, finished, "Should not stick", finished.Team.Select(TeamSlotBody.From).ToArray());
        await AuthClient.AssertErrorAsync(editFinished, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var missingReason = await PostReasonAsync(director, $"/api/work/orders/{finished.Id}/reopen", "  ", finished.Version);
        await AuthClient.AssertErrorAsync(missingReason, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var reopened = await ReopenOrderAsync(director, finished.Id, finished.Version, "The client asked for another round.");
        Assert.Equal(WorkStates.InProduction, reopened.WorkState);
        Assert.Null(reopened.WorkFinishedAt);
        Assert.Equal(WorkStates.InProduction, reopened.DerivedStatus);
        Assert.Contains(reopened.Activity, entry => entry.Action == WorkActions.Reopened && entry.Summary.Contains("In production", StringComparison.Ordinal) && entry.Summary.Contains("another round", StringComparison.Ordinal));
        Assert.All(reopened.Activity, entry => Assert.Equal(me.Id, entry.ActorUserId));

        var finishedAgain = await FinishOrderAsync(director, reopened.Id, reopened.Version, "Ready again.");
        var cancelled = await CancelOrderAsync(director, finishedAgain.Id, finishedAgain.Version, "The job was withdrawn.");
        Assert.NotNull(cancelled.WorkFinishedAt);
        Assert.Equal("The job was withdrawn.", cancelled.CancellationReason);
        Assert.Equal(DerivedWorkStatus.Cancelled, cancelled.DerivedStatus);
        Assert.Equal(SettlementStates.NotPriced, cancelled.SettlementState);
        var reopenCancelled = await PostReasonAsync(director, $"/api/work/orders/{cancelled.Id}/reopen", "Try again", cancelled.Version);
        await AuthClient.AssertErrorAsync(reopenCancelled, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(
            new[] { WorkActions.Created, WorkActions.Updated, WorkActions.Finished, WorkActions.Reopened, WorkActions.Finished, WorkActions.Cancelled },
            cancelled.Activity.Select(entry => entry.Action).ToArray());

        var finishedChild = await FinishOrderAsync(director, child.Id, child.Version, "Cover is printed.");
        Assert.Equal(SettlementStates.NotApplicable, finishedChild.SettlementState);
        Assert.Equal(DerivedWorkStatus.Finished, finishedChild.DerivedStatus);
        var openProject = await GetProjectAsync(director, project.Id);
        Assert.Null(openProject.WorkFinishedAt);
        Assert.Equal(DerivedWorkStatus.Open, openProject.DerivedStatus);
        Assert.Equal(SettlementStates.NotPriced, openProject.SettlementState);

        var blockedFinish = await PostReasonAsync(director, $"/api/work/projects/{project.Id}/finish", "Project work is done.", openProject.Version);
        await AuthClient.AssertErrorAsync(blockedFinish, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Null((await GetProjectAsync(director, project.Id)).WorkFinishedAt);
        Assert.Null((await GetOrderAsync(director, otherChild.Id)).WorkFinishedAt);
        var finishedInsert = await FinishOrderAsync(director, otherChild.Id, otherChild.Version, "Insert is printed.");
        var finishedProject = await FinishProjectAsync(director, project.Id, openProject.Version, "Project work is done.");
        Assert.Equal(DerivedWorkStatus.AwaitingPayment, finishedProject.DerivedStatus);
        Assert.NotEqual(DerivedWorkStatus.Completed, finishedProject.DerivedStatus);
        Assert.NotNull(finishedInsert.WorkFinishedAt);
        var added = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Too late"));
        var openedAgain = await GetProjectAsync(director, project.Id);
        Assert.Null(openedAgain.WorkFinishedAt);
        Assert.Contains(openedAgain.Activity, entry => entry.Action == WorkActions.Reopened && entry.Summary == WorkText.ProjectReopenedForNewOrder);
        Assert.Equal(project.Id, added.ProjectId);

        var cancelledProject = await CancelProjectAsync(director, project.Id, openedAgain.Version, "The project stopped.");
        Assert.Equal("The project stopped.", cancelledProject.CancellationReason);
        var childAfter = await GetOrderAsync(director, otherChild.Id);
        Assert.Null(childAfter.CancelledAt);
        Assert.DoesNotContain(childAfter.Activity, entry => entry.Action == WorkActions.Cancelled);
        var reopenedProject = await PostReasonAsync(director, $"/api/work/projects/{project.Id}/reopen", "Not this one", cancelledProject.Version);
        await AuthClient.AssertErrorAsync(reopenedProject, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task StaleUpdates_DoNotOverwrite_AndRelationshipsStayFixed()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        var company = await CreateCompanyAsync(first, "North Press", clientRole: true);
        var other = await CreateCompanyAsync(first, "South Press", clientRole: true);
        var activeType = await CreateOrderTypeAsync(first, "Brochure", true);
        var replacement = await CreateOrderTypeAsync(first, "Poster", true);
        var order = await CreateOrderAsync(first, StandaloneOrder(company.Id, "company", activeType.Id, "Poster"));
        var project = await CreateProjectAsync(first, company.Id, "Spring catalog", null, null);

        var same = await UpdateOrderAsync(first, order, title: "Poster");
        Assert.Equal(1, same.Version);
        Assert.Single(same.Activity);

        var renamed = await UpdateOrderAsync(first, same, title: "Poster revised");
        Assert.Equal(2, renamed.Version);
        Assert.Equal("Poster revised", renamed.Title);
        var stale = await PutOrderAsync(first, renamed, "Lost title", version: 1);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal("Poster revised", (await GetOrderAsync(first, order.Id)).Title);

        var current = await GetOrderAsync(first, order.Id);
        var token = await AuthClient.TokenAsync(first);
        var raced = await Task.WhenAll(
            PutOrderAsync(first, current, "Left title", token: token),
            PutOrderAsync(first, current, "Right title", token: token));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, raced.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        var stored = await GetOrderAsync(first, order.Id);
        Assert.Equal(3, stored.Version);
        Assert.True(stored.Title is "Left title" or "Right title");
        Assert.Equal(2, stored.Activity.Count(entry => entry.Action == WorkActions.Updated));

        var movedClient = await PutOrderAsync(first, stored, stored.Title, customerId: other.Id);
        await AuthClient.AssertErrorAsync(movedClient, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var movedKind = await PutOrderAsync(first, stored, stored.Title, kind: WorkKinds.Project, projectId: project.Id);
        await AuthClient.AssertErrorAsync(movedKind, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(company.Id, (await GetOrderAsync(first, order.Id)).Customer.Id);
        Assert.Null((await GetOrderAsync(first, order.Id)).ProjectId);

        var inactiveType = await UpdateOrderTypeAsync(first, replacement, "Poster", false);
        var keptType = await UpdateOrderAsync(first, await GetOrderAsync(first, order.Id), title: "Poster kept", orderTypeId: activeType.Id);
        await UpdateOrderTypeAsync(first, activeType, "Brochure", false);
        var stillKept = await UpdateOrderAsync(first, keptType, title: "Poster still kept", orderTypeId: activeType.Id);
        Assert.Equal(activeType.Id, stillKept.OrderTypeId);
        var switched = await PutOrderAsync(first, stillKept, stillKept.Title, orderTypeId: inactiveType.Id);
        await AuthClient.AssertErrorAsync(switched, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var newWithInactive = await PostOrderAsync(first, StandaloneOrder(company.Id, "company", activeType.Id, "New inactive"));
        await AuthClient.AssertErrorAsync(newWithInactive, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        var bound = await PostOrderTypeAsync(first, "Bound", true, Guid.NewGuid());
        await AuthClient.AssertErrorAsync(bound, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        var staleType = await PutOrderTypeAsync(first, inactiveType, "Poster renamed", true, version: inactiveType.Version - 1);
        await AuthClient.AssertErrorAsync(staleType, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        Assert.Equal("Poster", (await GetOrderTypesAsync(first)).Single(type => type.Id == inactiveType.Id).Name);
    }

    [Fact]
    public async Task OrderDetails_SaveFoldersDeadlineAndPermissions()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var posterType = await CreateOrderTypeAsync(director, "Poster", true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var assignee = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        var inactive = await CreateEmployeeAsync(director, "Davit Inactive", "DI", "pink");
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster", team: Team(owner, TeamRoles.Owner)));
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditWorkCode);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        await CreateUserAsync(director, "editor", [await CreateRoleAsync(director, "Work editor", [viewId, editId])]);
        using var viewer = await SignedInAsync("viewer");
        using var editor = await SignedInAsync("editor");

        var saved = await SaveDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = "Poster revised",
            description = "Երկար նկարագրություն with English notes.",
            quantity = 12,
            workState = WorkStates.InProduction,
            deadline = Local(2026, 10, 11, 18, 0),
            isUrgent = true,
            team = Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee, inactive, TeamRoles.Participant),
            folders = new object[]
            {
                new { label = "Artwork", folderPath = @"\\SERVER\Orders\2026-0148", fileName = "reception-cut.cdr" },
                new { label = "Proofs", folderPath = @"D:\Jobs\Proofs", fileName = (string?)null },
            },
            version = order.Version,
        });
        Assert.Equal("Poster revised", saved.Title);
        Assert.Equal(12, saved.Quantity);
        Assert.Equal(WorkStates.InProduction, saved.WorkState);
        Assert.True(saved.IsUrgent);
        Assert.Equal(posterType.Id, (await GetOrderAsync(director, order.Id)).OrderTypeId);
        Assert.Equal(Local(2026, 10, 11, 18, 0).ToUniversalTime(), saved.Deadline!.Value.ToUniversalTime());
        Assert.Equal("Asia/Yerevan", saved.TimeZone);
        Assert.Equal("18:00", saved.DefaultDeadlineTime);
        Assert.Equal(["Artwork", "Proofs"], saved.Folders.Select(folder => folder.Label).ToArray());
        Assert.Equal(@"\\SERVER\Orders\2026-0148", saved.Folders[0].FolderPath);
        Assert.Equal("reception-cut.cdr", saved.Folders[0].FileName);
        Assert.Equal(0, saved.Folders[0].SortOrder);
        Assert.Equal(1, saved.Folders[1].SortOrder);
        Assert.DoesNotContain(saved.Folders, folder => folder.FolderPath.Contains("reception-cut.cdr", StringComparison.Ordinal));
        Assert.Contains(saved.Activity, entry => entry.Action == WorkActions.Updated && entry.Summary.Contains("folder links", StringComparison.Ordinal) && entry.ActorName == "director");
        Assert.Contains(saved.Team, member => member.EmployeeId == assignee.Id && member.Initials == "BA" && member.AvatarColor == "violet");

        var reordered = await SaveDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = saved.Title,
            description = saved.Description,
            quantity = saved.Quantity,
            workState = saved.WorkState,
            deadline = saved.Deadline,
            isUrgent = saved.IsUrgent,
            team = Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee, inactive, TeamRoles.Participant),
            folders = new object[]
            {
                new { label = "Proofs", folderPath = @"D:\Jobs\Proofs", fileName = (string?)null },
                new { label = "Artwork", folderPath = @"\\SERVER\Orders\2026-0148", fileName = "reception-cut.cdr" },
            },
            version = saved.Version,
        });
        Assert.Equal(["Proofs", "Artwork"], reordered.Folders.Select(folder => folder.Label).ToArray());

        var titleOnly = await SaveDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = "Poster kept",
            description = reordered.Description,
            quantity = reordered.Quantity,
            workState = reordered.WorkState,
            deadline = reordered.Deadline,
            isUrgent = reordered.IsUrgent,
            team = Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee, inactive, TeamRoles.Participant),
            version = reordered.Version,
        });
        Assert.Equal("Poster kept", titleOnly.Title);
        Assert.Equal(["Proofs", "Artwork"], titleOnly.Folders.Select(folder => folder.Label).ToArray());

        var stale = await PutDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = "Lost title",
            description = titleOnly.Description,
            quantity = titleOnly.Quantity,
            workState = titleOnly.WorkState,
            deadline = titleOnly.Deadline,
            isUrgent = titleOnly.IsUrgent,
            folders = new object[] { new { label = "Replaced", folderPath = @"E:\Other", fileName = "other.cdr" } },
            version = order.Version,
        });
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var afterStale = await GetDetailAsync(director, order.Id);
        Assert.Equal("Poster kept", afterStale.Title);
        Assert.Equal(["Proofs", "Artwork"], afterStale.Folders.Select(folder => folder.Label).ToArray());

        var badName = await PutDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = afterStale.Title,
            quantity = afterStale.Quantity,
            workState = afterStale.WorkState,
            folders = new object[] { new { label = "Artwork", folderPath = @"D:\Jobs", fileName = @"notes\file.cdr" } },
            version = afterStale.Version,
        });
        await AuthClient.AssertErrorAsync(badName, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Equal(["Proofs", "Artwork"], (await GetDetailAsync(director, order.Id)).Folders.Select(folder => folder.Label).ToArray());

        var tooMany = await PutDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = afterStale.Title,
            quantity = afterStale.Quantity,
            workState = afterStale.WorkState,
            folders = Enumerable.Range(0, 21).Select(index => new { label = $"Link {index}", folderPath = @"D:\Jobs", fileName = (string?)null }).ToArray(),
            version = afterStale.Version,
        });
        await AuthClient.AssertErrorAsync(tooMany, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken)).StatusCode);
        var viewerUpdate = await PutDetailAsync(viewer, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = "Hidden",
            quantity = 1,
            workState = WorkStates.Pricing,
            folders = Array.Empty<object>(),
            version = afterStale.Version,
        });
        await AuthClient.AssertErrorAsync(viewerUpdate, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/work/assignment-candidates", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/people/employees", TestContext.Current.CancellationToken)).StatusCode);
        var candidates = (await editor.GetFromJsonAsync<CandidateBody[]>("/api/work/assignment-candidates", TestContext.Current.CancellationToken))!;
        Assert.Contains(candidates, candidate => candidate.Id == owner.Id);
        Assert.Contains(candidates, candidate => candidate.Id == inactive.Id);

        await DeactivateEmployeeAsync(director, inactive);
        var keptInactive = await SaveDetailAsync(director, order.Id, new
        {
            orderTypeId = posterType.Id,
            title = afterStale.Title,
            description = afterStale.Description,
            quantity = afterStale.Quantity,
            workState = afterStale.WorkState,
            deadline = afterStale.Deadline,
            isUrgent = afterStale.IsUrgent,
            team = Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee, inactive, TeamRoles.Participant),
            version = (await GetDetailAsync(director, order.Id)).Version,
        });
        Assert.Contains(keptInactive.Team, member => member.EmployeeId == inactive.Id && !member.EmployeeIsActive && member.Initials == "DI");
        var activeCandidates = (await editor.GetFromJsonAsync<CandidateBody[]>("/api/work/assignment-candidates", TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(activeCandidates, candidate => candidate.Id == inactive.Id);
        Assert.Contains(activeCandidates, candidate => candidate.Id == assignee.Id);

        var profile = (await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken))!;
        var clock = await AuthClient.SendAsync(director, HttpMethod.Put, "/api/company/profile", new
        {
            profile.Name,
            profile.PrimaryColor,
            profile.AccentColor,
            TimeZone = "UTC",
            DefaultDeadline = "09:30",
            profile.LogoFileId,
            profile.Version,
        });
        Assert.Equal(HttpStatusCode.OK, clock.StatusCode);
        var zoned = await GetDetailAsync(director, order.Id);
        Assert.Equal("UTC", zoned.TimeZone);
        Assert.Equal("09:30", zoned.DefaultDeadlineTime);
        Assert.Equal(Local(2026, 10, 11, 18, 0).ToUniversalTime(), zoned.Deadline!.Value.ToUniversalTime());

        var finished = await FinishOrderAsync(director, order.Id, zoned.Version, "Printed.");
        var finishedDetail = await GetDetailAsync(director, order.Id);
        Assert.NotNull(finished.WorkFinishedAt);
        Assert.Equal(["Proofs", "Artwork"], finishedDetail.Folders.Select(folder => folder.Label).ToArray());
        Assert.Contains(finishedDetail.Activity, entry => entry.Action == WorkActions.Finished);
        var reopened = await ReopenOrderAsync(director, order.Id, finished.Version, "Another round.");
        Assert.Equal(["Proofs", "Artwork"], (await GetDetailAsync(director, order.Id)).Folders.Select(folder => folder.Label).ToArray());
        var cancelled = await CancelOrderAsync(director, order.Id, reopened.Version, "Withdrawn.");
        Assert.NotNull(cancelled.CancelledAt);
        Assert.Equal(["Proofs", "Artwork"], (await GetDetailAsync(director, order.Id)).Folders.Select(folder => folder.Label).ToArray());
    }

    [Fact]
    public async Task ConcurrentCreates_AllocateUniqueReferences()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var token = await AuthClient.TokenAsync(director);
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            AuthClient.PostAsync(
                director,
                "/api/work/orders",
                StandaloneOrder(company.Id, "company", orderType.Id, "Job " + index),
                token,
                Key(Guid.NewGuid()))));
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var created = await Task.WhenAll(responses.Select(response => response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken)));
        var numbers = created.Select(order => order!.ReferenceNumber).ToArray();
        Assert.Equal(8, numbers.Distinct(StringComparer.Ordinal).Count());
        Assert.All(numbers, number => Assert.Matches(@"^ORD-\d{4}-\d{6}$", number));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(8, await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
        var counter = await db.ReferenceCounters.SingleAsync(row => row.Kind == "order", TestContext.Current.CancellationToken);
        Assert.Equal(8, counter.LastValue);
    }

    [Fact]
    public async Task ReferenceYear_FollowsTheCompanyTimeZone()
    {
        await fixture.ResetAsync();
        fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 12, 31, 19, 0, 0, TimeSpan.Zero));
        try
        {
            using var director = await DirectorClientAsync();
            var profile = (await director.GetFromJsonAsync<ProfileBody>("/api/company/profile", TestContext.Current.CancellationToken))!;
            Assert.Equal("Asia/Yerevan", profile.TimeZone);
            var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
            var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
            var thisYear = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Before midnight"));
            var thisProject = await CreateProjectAsync(director, company.Id, "Before midnight", null, null);
            Assert.Equal("ORD-2026-000001", thisYear.ReferenceNumber);
            Assert.Equal("PRJ-2026-000001", thisProject.ReferenceNumber);

            fixture.Factory.Clock.SetUtc(new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero));
            var nextYear = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "After midnight"));
            var nextProject = await CreateProjectAsync(director, company.Id, "After midnight", null, null);
            Assert.Equal("ORD-2027-000001", nextYear.ReferenceNumber);
            Assert.Equal("PRJ-2027-000001", nextProject.ReferenceNumber);

            var saved = await AuthClient.SendAsync(director, HttpMethod.Put, "/api/company/profile", new
            {
                profile.Name,
                profile.PrimaryColor,
                profile.AccentColor,
                timeZone = "UTC",
                profile.DefaultDeadline,
                profile.LogoFileId,
                profile.Version,
            });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            var utcOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "UTC year"));
            var utcProject = await CreateProjectAsync(director, company.Id, "UTC year", null, null);
            Assert.Equal("ORD-2026-000002", utcOrder.ReferenceNumber);
            Assert.Equal("PRJ-2026-000002", utcProject.ReferenceNumber);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task IdempotentCreate_AllocatesOneCommittedNumber()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var key = Guid.NewGuid();
        var invalid = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Bad", quantity: 0), key);
        await AuthClient.AssertErrorAsync(invalid, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
            Assert.Equal(0, await db.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, await db.ReferenceCounters.CountAsync(TestContext.Current.CancellationToken));
            Assert.Equal(0, await db.IdempotencyRecords.CountAsync(record => record.CommandType == WorkCommands.CreateOrder, TestContext.Current.CancellationToken));
        }

        var body = StandaloneOrder(company.Id, "company", orderType.Id, "One job");
        var created = await CreateOrderAsync(director, body, key);
        var replayed = await CreateOrderAsync(director, body, key);
        Assert.Equal(created.Id, replayed.Id);
        Assert.Equal(created.ReferenceNumber, replayed.ReferenceNumber);
        var mismatch = await PostOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Other job"), key);
        await AuthClient.AssertErrorAsync(mismatch, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        var missing = await AuthClient.PostAsync(director, "/api/work/orders", body);
        await AuthClient.AssertErrorAsync(missing, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);

        await using var check = fixture.Factory.Services.CreateAsyncScope();
        var database = check.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await database.WorkOrders.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, (await database.ReferenceCounters.SingleAsync(counter => counter.Kind == "order", TestContext.Current.CancellationToken)).LastValue);
        Assert.EndsWith("000001", created.ReferenceNumber, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Authorization_RejectsAnonymousAndUnauthorizedCalls()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var order = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster"));
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        var createId = await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode);
        var editId = await PermissionIdAsync(director, PermissionCatalog.EditWorkCode);
        await CreateUserAsync(director, "viewer", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        await CreateUserAsync(director, "maker", [await CreateRoleAsync(director, "Work maker", [createId])]);
        await CreateUserAsync(director, "editor", [await CreateRoleAsync(director, "Work editor", [viewId, editId])]);

        using var viewer = await SignedInAsync("viewer");
        using var maker = await SignedInAsync("maker");
        using var editor = await SignedInAsync("editor");
        using var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken)).StatusCode);
        var viewerCreate = await PostOrderAsync(viewer, StandaloneOrder(company.Id, "company", orderType.Id, "Hidden"));
        await AuthClient.AssertErrorAsync(viewerCreate, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var viewerType = await PostOrderTypeAsync(viewer, "Hidden type", true, null);
        await AuthClient.AssertErrorAsync(viewerType, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var made = await CreateOrderAsync(maker, StandaloneOrder(company.Id, "company", orderType.Id, "Maker job"));
        var makerFinish = await PostReasonAsync(maker, $"/api/work/orders/{made.Id}/finish", "Done", made.Version);
        await AuthClient.AssertErrorAsync(makerFinish, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Null((await GetOrderAsync(director, made.Id)).WorkFinishedAt);
        var editorCancel = await PostReasonAsync(editor, $"/api/work/orders/{order.Id}/cancel", "No", order.Version);
        await AuthClient.AssertErrorAsync(editorCancel, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.Null((await GetOrderAsync(director, order.Id)).CancelledAt);

        var unsignedGet = await anonymous.GetAsync($"/api/work/orders/{order.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, unsignedGet.StatusCode);
        var unsignedPost = await AuthClient.PostAsync(anonymous, "/api/work/orders", StandaloneOrder(company.Id, "company", orderType.Id, "Hidden"), headers: Key(Guid.NewGuid()));
        await AuthClient.AssertErrorAsync(unsignedPost, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
    }

    [Fact]
    public async Task ProjectFinish_BlocksOpenAndCancelledChildren_AndReopensWithThem()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
        var openChild = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover"));
        var other = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Insert"));

        var blocked = await PostReasonAsync(director, $"/api/work/projects/{project.Id}/finish", "Done", project.Version);
        var blockedBody = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(WorkText.FinishOpenChildren, blockedBody.Errors!["projectId"]);
        Assert.Null((await GetProjectAsync(director, project.Id)).WorkFinishedAt);

        await FinishOrderAsync(director, openChild.Id, openChild.Version, "Cover is printed.");
        var cancelledChild = await CancelOrderAsync(director, other.Id, other.Version, "Insert was dropped.");
        var finishedWithCancelledChild = await FinishProjectAsync(director, project.Id, project.Version, "Done");
        Assert.NotNull(finishedWithCancelledChild.WorkFinishedAt);
        Assert.NotNull(cancelledChild.CancelledAt);
        Assert.Equal(SettlementStates.NotPriced, finishedWithCancelledChild.SettlementState);

        var clean = await CreateProjectAsync(director, company.Id, "Clean catalog", null, null);
        var only = await CreateOrderAsync(director, ProjectOrder(clean.Id, orderType.Id, "Only"));
        var finishedOnly = await FinishOrderAsync(director, only.Id, only.Version, "Printed.");
        var finishedProject = await FinishProjectAsync(director, clean.Id, clean.Version, "Project work is done.");
        Assert.NotNull(finishedProject.WorkFinishedAt);

        var reopened = await ReopenOrderAsync(director, finishedOnly.Id, finishedOnly.Version, "One more pass.");
        var opened = await GetProjectAsync(director, clean.Id);
        Assert.Null(opened.WorkFinishedAt);
        Assert.Contains(opened.Activity, entry => entry.Action == WorkActions.Reopened && entry.Summary == WorkText.ProjectReopenedForReopenedOrder);
        Assert.Equal(WorkStates.InProduction, reopened.WorkState);

        var finishedAgain = await FinishOrderAsync(director, reopened.Id, reopened.Version, "Printed again.");
        var finishedClean = await FinishProjectAsync(director, clean.Id, opened.Version, "Project work is done.");
        var cancelBlocked = await PostReasonAsync(director, $"/api/work/orders/{finishedAgain.Id}/cancel", "Stop", finishedAgain.Version);
        var cancelBody = await AuthClient.AssertErrorAsync(cancelBlocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(WorkText.CancelChildOfFinishedProject, cancelBody.Errors!["orderId"]);
        Assert.Null((await GetOrderAsync(director, finishedAgain.Id)).CancelledAt);
        Assert.NotNull((await GetProjectAsync(director, clean.Id)).WorkFinishedAt);
        Assert.NotNull(finishedClean.WorkFinishedAt);

        var empty = await CreateProjectAsync(director, company.Id, "Empty catalog", null, null);
        var finishedEmpty = await FinishProjectAsync(director, empty.Id, empty.Version, "Nothing left to produce.");
        Assert.NotNull(finishedEmpty.WorkFinishedAt);
    }

    [Fact]
    public async Task OrderList_FiltersSearchAndAssignment()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var person = await CreateContactAsync(director, "Գոհար Մկրտչյան", null, clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        var clerkUser = (await director.GetFromJsonAsync<UserSummaryBody[]>("/api/access/users", TestContext.Current.CancellationToken))!
            .Single(user => user.Username == "clerk");
        var linked = await AuthClient.PostAsync(director, "/api/people/employees", new
        {
            fullName = "Linked Clerk",
            initials = "LC",
            avatarColor = "violet",
            isActive = true,
            userId = clerkUser.Id,
        });
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var linkedEmployee = (await linked.Content.ReadFromJsonAsync<EmployeeBody>(TestContext.Current.CancellationToken))!;

        var poster = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Poster", team: Team(linkedEmployee, TeamRoles.Assignee)));
        var awaiting = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Awaiting cover"));
        awaiting = await FinishOrderAsync(director, awaiting.Id, awaiting.Version, "Printed.");
        var withdrawn = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Withdrawn"));
        withdrawn = await CancelOrderAsync(director, withdrawn.Id, withdrawn.Version, "Stopped.");
        var underscore = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Size_A"));
        var card = await CreateOrderAsync(director, StandaloneOrder(person.Id, "contact", orderType.Id, "Քարտ"));
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", null, null);
        var finishedChild = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover done"));
        finishedChild = await FinishOrderAsync(director, finishedChild.Id, finishedChild.Version, "Printed.");
        var openChild = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Cover open", team: Team(linkedEmployee, TeamRoles.Owner, owner, TeamRoles.Assignee)));

        var unlinked = await ListOrdersAsync(director, "?assignedToMe=true&inProgress=true");
        Assert.Equal("unlinked", unlinked.Assignment);
        Assert.Empty(unlinked.Items);
        Assert.Equal(0, unlinked.Total);
        Assert.All(unlinked.Groups!, group => Assert.Equal(0, group.Total));

        using var clerk = await SignedInAsync("clerk");
        var mine = await ListOrdersAsync(clerk, "?assignedToMe=true&inProgress=true");
        Assert.Equal("ready", mine.Assignment);
        Assert.Equal([poster.Id], Shown(mine).Select(item => item.Id).ToArray());
        Assert.Equal("LC", Shown(mine)[0].Assignee!.Initials);
        Assert.DoesNotContain(Shown(mine), item => item.Id == openChild.Id);

        var active = await ListOrdersAsync(director, "?inProgress=true&assignedToMe=false");
        Assert.Equal("ready", active.Assignment);
        Assert.Equal(OrderGrouping.ByDeadline, active.GroupBy);
        Assert.Empty(active.Items);
        var activeItems = Shown(active);
        Assert.Contains(activeItems, item => item.Id == awaiting.Id && item.DerivedStatus == DerivedWorkStatus.AwaitingPayment && item.Subsection == OrderGrouping.PaymentPending);
        Assert.Contains(activeItems, item => item.Id == poster.Id);
        Assert.Contains(activeItems, item => item.Id == openChild.Id && item.ProjectTitle == "Spring catalog");
        Assert.Contains(activeItems, item => item.Id == card.Id && item.ClientName == "Գոհար Մկրտչյան");
        Assert.DoesNotContain(activeItems, item => item.Id == withdrawn.Id);
        Assert.DoesNotContain(activeItems, item => item.Id == finishedChild.Id);
        Assert.DoesNotContain(activeItems, item => item.Id == project.Id);
        Assert.DoesNotContain(active.Groups!.Where(group => group.Id != OrderGrouping.NoDeadline).SelectMany(group => group.Items), item => item.Id == awaiting.Id);

        var all = await ListOrdersAsync(director, "?inProgress=false&groupBy=deadline");
        Assert.Null(all.GroupBy);
        Assert.Null(all.Groups);
        Assert.Contains(all.Items, item => item.Id == withdrawn.Id && item.DerivedStatus == DerivedWorkStatus.Cancelled);
        Assert.Contains(all.Items, item => item.Id == finishedChild.Id && item.DerivedStatus == DerivedWorkStatus.Finished);
        Assert.Equal(all.Items.Select(item => item.Id).OrderByDescending(id => id), all.Items.Select(item => item.Id));

        var byClient = await ListOrdersAsync(director, "?inProgress=false&search=" + Uri.EscapeDataString("Գոհար"));
        Assert.Equal([card.Id], byClient.Items.Select(item => item.Id).ToArray());
        var byReference = await ListOrdersAsync(director, "?inProgress=false&search=" + Uri.EscapeDataString(underscore.ReferenceNumber));
        Assert.Equal([underscore.Id], byReference.Items.Select(item => item.Id).ToArray());
        var byUnderscore = await ListOrdersAsync(director, "?inProgress=false&search=_");
        Assert.Equal([underscore.Id], byUnderscore.Items.Select(item => item.Id).ToArray());

        var badPage = await director.GetAsync("/api/work/orders?pageSize=25", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badPage, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        using var anonymous = fixture.Factory.CreateClient();
        var unsigned = await anonymous.GetAsync("/api/work/orders", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(unsigned, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        await CreateUserAsync(director, "maker", [await CreateRoleAsync(director, "Work maker", [await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode)])]);
        using var maker = await SignedInAsync("maker");
        var forbidden = await maker.GetAsync("/api/work/orders", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(forbidden, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var json = await director.GetStringAsync("/api/work/orders?inProgress=true&pageSize=50", TestContext.Current.CancellationToken);
        Assert.Contains("awaiting_payment", json, StringComparison.Ordinal);
        Assert.Contains("not_priced", json, StringComparison.Ordinal);
        Assert.DoesNotContain("agreedPrice", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("agreedTotal", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("receivable", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("paid", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amount", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("completed", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OrderList_PagesOneHundredTwenty_AndFindsTheLastPage()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Batch Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        for (var index = 1; index <= 120; index++)
        {
            await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, $"Order {index:000}"));
        }

        var first = await ListOrdersAsync(director, "?inProgress=true&page=1&pageSize=50");
        var third = await ListOrdersAsync(director, "?inProgress=true&page=3&pageSize=50");
        var firstNone = first.Groups!.Single(group => group.Id == OrderGrouping.NoDeadline);
        var thirdNone = third.Groups!.Single(group => group.Id == OrderGrouping.NoDeadline);
        Assert.Equal(120, first.Total);
        Assert.Equal(120, firstNone.Total);
        Assert.Equal(50, firstNone.Items.Length);
        Assert.Equal(20, thirdNone.Items.Length);
        Assert.Equal(120, thirdNone.Total);
        Assert.All(thirdNone.Items, item => Assert.Equal(SettlementStates.NotPriced, item.SettlementState));
        Assert.Equal(3, (int)Math.Ceiling(firstNone.Total / (double)first.PageSize));
        Assert.Equal("Order 120", firstNone.Items[0].Title);
        Assert.Contains(thirdNone.Items, item => item.Title == "Order 001");
        Assert.All(first.Groups!, group => Assert.True(group.Id == OrderGrouping.NoDeadline || group.Total == 0));
        var found = await ListOrdersAsync(director, "?inProgress=true&pageSize=50&search=" + Uri.EscapeDataString("Order 001"));
        Assert.Equal(1, found.Total);
        Assert.Equal("Order 001", Shown(found)[0].Title);
        var byClient = await ListOrdersAsync(director, "?inProgress=false&pageSize=100&search=" + Uri.EscapeDataString("Batch Press"));
        Assert.Equal(120, byClient.Total);
        Assert.Equal(100, byClient.Items.Length);
    }

    [Fact]
    public async Task OrderGrouping_FollowsTheCompanyClock_AndKeepsFinishedWorkOutOfProduction()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Clock Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var yesterday = Local(2026, 10, 10, 18, 0);
        var six = Local(2026, 10, 11, 18, 0);
        var urgent = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Urgent overdue", deadline: yesterday, urgent: true));
        var exact = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Exact six", deadline: six));
        var midnight = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Midnight", deadline: Local(2026, 10, 11, 0, 0)));
        var tomorrow = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Tomorrow", deadline: Local(2026, 10, 12, 0, 0)));
        var plusSeven = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Plus seven", deadline: Local(2026, 10, 18, 23, 59)));
        var plusEight = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Plus eight", deadline: Local(2026, 10, 19, 0, 0)));
        var none = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "No deadline"));
        var finished = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Finished urgent", deadline: yesterday, urgent: true));
        finished = await FinishOrderAsync(director, finished.Id, finished.Version, "Printed.");
        var cancelled = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Cancelled", deadline: yesterday));
        await CancelOrderAsync(director, cancelled.Id, cancelled.Version, "Stopped.");
        var project = await CreateProjectAsync(director, company.Id, "Open catalog", null, null);
        var child = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Still open"));
        var finishedChild = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Already printed"));
        finishedChild = await FinishOrderAsync(director, finishedChild.Id, finishedChild.Version, "Printed.");

        try
        {
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 0, 0));
            var atMidnight = await GroupsAsync(director, OrderGrouping.ByDeadline);
            Assert.Equal(OrderGrouping.Today, ColumnOf(atMidnight, midnight.Id));
            Assert.Equal(OrderGrouping.Today, ColumnOf(atMidnight, exact.Id));
            Assert.Equal(OrderGrouping.Urgent, ColumnOf(atMidnight, urgent.Id));
            Assert.Equal(OrderGrouping.NextSevenDays, ColumnOf(atMidnight, tomorrow.Id));
            Assert.Equal(OrderGrouping.NextSevenDays, ColumnOf(atMidnight, plusSeven.Id));
            Assert.Equal(OrderGrouping.Later, ColumnOf(atMidnight, plusEight.Id));
            Assert.Equal(OrderGrouping.NoDeadline, ColumnOf(atMidnight, none.Id));
            Assert.Null(Item(atMidnight, none.Id).Subsection);
            Assert.Equal(OrderGrouping.NoDeadline, ColumnOf(atMidnight, finished.Id));
            Assert.Equal(OrderGrouping.PaymentPending, Item(atMidnight, finished.Id).Subsection);
            Assert.True(Item(atMidnight, urgent.Id).Overdue);
            Assert.False(Item(atMidnight, exact.Id).Overdue);
            Assert.False(Item(atMidnight, finished.Id).Overdue);
            Assert.Equal(yesterday, Item(atMidnight, finished.Id).Deadline);
            Assert.Equal(SettlementStates.NotPriced, Item(atMidnight, finished.Id).SettlementState);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, Item(atMidnight, finished.Id).DerivedStatus);
            Assert.DoesNotContain(Shown(atMidnight), item => item.Id == cancelled.Id || item.Id == finishedChild.Id || item.Id == project.Id);
            Assert.Single(atMidnight.Groups!.SelectMany(group => group.Items), item => item.Id == urgent.Id);

            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 0, 0).AddSeconds(1));
            Assert.Equal(OrderGrouping.PastDeadline, ColumnOf(await GroupsAsync(director, OrderGrouping.ByDeadline), midnight.Id));

            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 17, 59));
            Assert.Equal(OrderGrouping.Today, ColumnOf(await GroupsAsync(director, OrderGrouping.ByDeadline), exact.Id));
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 18, 0));
            Assert.Equal(OrderGrouping.Today, ColumnOf(await GroupsAsync(director, OrderGrouping.ByDeadline), exact.Id));
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 18, 0).AddSeconds(1));
            var justAfter = await GroupsAsync(director, OrderGrouping.ByDeadline);
            Assert.Equal(OrderGrouping.PastDeadline, ColumnOf(justAfter, exact.Id));
            Assert.True(Item(justAfter, exact.Id).Overdue);
            Assert.Equal(OrderGrouping.NoDeadline, ColumnOf(justAfter, finished.Id));
            Assert.False(Item(justAfter, finished.Id).Overdue);
            Assert.DoesNotContain(justAfter.Groups!.Where(group => group.Id is OrderGrouping.PastDeadline or OrderGrouping.Urgent).SelectMany(group => group.Items), item => item.Id == finished.Id);

            var status = await GroupsAsync(director, OrderGrouping.ByStatus);
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, ColumnOf(status, finished.Id));
            Assert.Equal(DerivedWorkStatus.AwaitingPayment, ColumnOf(status, project.Id));
            Assert.Equal(OrderGrouping.Project, Item(status, project.Id).RecordType);
            Assert.Equal(SettlementStates.NotPriced, Item(status, project.Id).SettlementState);
            Assert.Equal(DerivedWorkStatus.Open, Item(status, project.Id).DerivedStatus);
            Assert.Equal(WorkStates.NeedsClarification, ColumnOf(status, child.Id));
            Assert.Equal(SettlementStates.NotApplicable, Item(status, child.Id).SettlementState);
            Assert.DoesNotContain(status.Groups!.Single(group => group.Id == DerivedWorkStatus.AwaitingPayment).Items, item => item.Id == child.Id);
            Assert.DoesNotContain(Shown(status), item => item.Id == cancelled.Id || item.Id == finishedChild.Id);
            var body = await director.GetStringAsync("/api/work/orders?inProgress=true&groupBy=status", TestContext.Current.CancellationToken);
            Assert.DoesNotContain("paid", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("completed", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("amount", body, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    [Fact]
    public async Task OrderGrouping_PagesAfterClassification_AndMatchesProjectAssignees()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Mixed Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        await CreateUserAsync(director, "clerk", [await CreateRoleAsync(director, "Work viewer", [viewId])]);
        var clerkUser = (await director.GetFromJsonAsync<UserSummaryBody[]>("/api/access/users", TestContext.Current.CancellationToken))!
            .Single(user => user.Username == "clerk");
        var linked = await AuthClient.PostAsync(director, "/api/people/employees", new
        {
            fullName = "Linked Clerk",
            initials = "LC",
            avatarColor = "violet",
            isActive = true,
            userId = clerkUser.Id,
        });
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        var clerkEmployee = (await linked.Content.ReadFromJsonAsync<EmployeeBody>(TestContext.Current.CancellationToken))!;
        var other = await CreateEmployeeAsync(director, "Other Owner", "OO", "teal");
        var today = Local(2026, 10, 11, 18, 0);
        try
        {
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 12, 0));
            var oldest = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Today hold", deadline: today, workState: WorkStates.OnHold));
            for (var index = 1; index <= 50; index++)
            {
                await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, $"Plain {index:000}"));
            }

            var page = await GroupsAsync(director, OrderGrouping.ByDeadline);
            var groups = page.Groups!;
            var todayGroup = groups.Single(group => group.Id == OrderGrouping.Today);
            var noneGroup = groups.Single(group => group.Id == OrderGrouping.NoDeadline);
            Assert.Equal(1, todayGroup.Total);
            Assert.Equal([oldest.Id], todayGroup.Items.Select(item => item.Id).ToArray());
            Assert.Equal(50, noneGroup.Total);
            Assert.Equal(50, noneGroup.Items.Length);
            Assert.Equal(51, page.Total);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }

        var mineOrder = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Clerk order", team: Team(clerkEmployee, TeamRoles.Assignee)));
        var ownedOnly = await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, "Owned only", team: Team(clerkEmployee, TeamRoles.Owner, other, TeamRoles.Assignee)));
        var catalog = await CreateProjectAsync(director, company.Id, "Գարնանային նախագիծ", Team(clerkEmployee, TeamRoles.Assignee), null, deadline: today);
        var child = await CreateOrderAsync(director, ProjectOrder(catalog.Id, orderType.Id, "Child still open", team: Team(other, TeamRoles.Assignee)));
        var dropped = await CreateProjectAsync(director, company.Id, "Dropped catalog", Team(clerkEmployee, TeamRoles.Assignee), null);
        await CancelProjectAsync(director, dropped.Id, dropped.Version, "Stopped.");

        using var clerk = await SignedInAsync("clerk");
        var deadlineMine = await GroupsAsync(clerk, OrderGrouping.ByDeadline, "&assignedToMe=true");
        Assert.Equal([mineOrder.Id], Shown(deadlineMine).Select(item => item.Id).ToArray());
        var statusMine = await GroupsAsync(clerk, OrderGrouping.ByStatus, "&assignedToMe=true");
        Assert.Contains(Shown(statusMine), item => item.Id == mineOrder.Id && item.RecordType == OrderGrouping.Order);
        Assert.Contains(Shown(statusMine), item => item.Id == catalog.Id && item.RecordType == OrderGrouping.Project && item.Deadline == today);
        Assert.DoesNotContain(Shown(statusMine), item => item.Id == ownedOnly.Id || item.Id == child.Id || item.Id == dropped.Id);
        var byTitle = await GroupsAsync(director, OrderGrouping.ByStatus, "&search=" + Uri.EscapeDataString("նախագիծ"));
        Assert.Equal([catalog.Id], Shown(byTitle).Select(item => item.Id).ToArray());
        var byClient = await GroupsAsync(director, OrderGrouping.ByStatus, "&search=" + Uri.EscapeDataString("Mixed Press"));
        Assert.Contains(Shown(byClient), item => item.RecordType == OrderGrouping.Project && item.Id == catalog.Id);
        Assert.Contains(Shown(byClient), item => item.RecordType == OrderGrouping.Order && item.Id == child.Id);

        var badGroup = await director.GetAsync("/api/work/orders?inProgress=true&groupBy=later", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badGroup, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task OrderGrouping_PagesEachGroupInTheDatabase()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "Page Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var yesterday = Local(2026, 10, 10, 8, 0);
        try
        {
            fixture.Factory.Clock.SetUtc(Local(2026, 10, 11, 12, 0));
            for (var index = 1; index <= 55; index++)
            {
                await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, $"Past {index:000}", deadline: yesterday));
            }

            for (var index = 1; index <= 60; index++)
            {
                await CreateOrderAsync(director, StandaloneOrder(company.Id, "company", orderType.Id, $"Open {index:000}"));
            }

            using var capture = new CommandCapture();
            var second = await ListOrdersAsync(director, "?inProgress=true&groupBy=deadline&page=2&pageSize=50");
            var past = second.Groups!.Single(group => group.Id == OrderGrouping.PastDeadline);
            var none = second.Groups!.Single(group => group.Id == OrderGrouping.NoDeadline);
            Assert.Equal(2, second.Page);
            Assert.Equal(115, second.Total);
            Assert.Equal(55, past.Total);
            Assert.Equal(5, past.Items.Length);
            Assert.Equal(60, none.Total);
            Assert.Equal(10, none.Items.Length);
            Assert.Equal(15, past.Items.Length + none.Items.Length);
            Assert.Contains(none.Items, item => item.Title == "Open 001");
            Assert.DoesNotContain(none.Items, item => item.Title == "Open 060");
            Assert.All(past.Items, item => Assert.True(item.Overdue));
            Assert.All(none.Items, item => Assert.False(item.Overdue));
            Assert.All(second.Groups!.Where(group => group.Id is not OrderGrouping.PastDeadline and not OrderGrouping.NoDeadline), group =>
            {
                Assert.Equal(0, group.Total);
                Assert.Empty(group.Items);
            });

            var orderCommands = capture.Commands.Where(sql => sql.Contains("work.orders", StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(orderCommands);
            Assert.Contains(orderCommands, sql => sql.Contains("COUNT(", StringComparison.OrdinalIgnoreCase));
            var readers = orderCommands.Where(sql => !sql.Contains("COUNT(", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.NotEmpty(readers);
            Assert.All(readers, sql => Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase));

            var tooFar = await ListOrdersAsync(director, "?inProgress=true&groupBy=deadline&page=9&pageSize=50");
            Assert.Equal(2, tooFar.Page);
            Assert.Equal(5, tooFar.Groups!.Single(group => group.Id == OrderGrouping.PastDeadline).Items.Length);
            Assert.Equal(10, tooFar.Groups!.Single(group => group.Id == OrderGrouping.NoDeadline).Items.Length);
        }
        finally
        {
            fixture.Factory.Clock.Reset();
        }
    }

    private static Task<OrderListBody> GroupsAsync(HttpClient client, string groupBy, string extra = "") =>
        ListOrdersAsync(client, $"?inProgress=true&groupBy={groupBy}{extra}");

    private static string ColumnOf(OrderListBody page, Guid id) =>
        page.Groups!.Single(group => group.Items.Any(item => item.Id == id)).Id;

    private static OrderCard Item(OrderListBody page, Guid id) =>
        page.Groups!.SelectMany(group => group.Items).Single(item => item.Id == id);

    private static OrderCard[] Shown(OrderListBody page) =>
        page.GroupBy is null ? page.Items : page.Groups!.SelectMany(group => group.Items).ToArray();

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.FromHours(4));

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        return await SignedInDirectorAsync(client);
    }

    private async Task<HttpClient> SignedInDirectorAsync(HttpClient? client = null)
    {
        client ??= fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<HttpClient> SignedInAsync(string username)
    {
        var client = fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username, password = ClerkPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<IdBody>(TestContext.Current.CancellationToken))!.Id;
    }

    private static async Task CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<CompanyBody> CreateCompanyAsync(HttpClient client, string name, bool clientRole)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/companies",
            new { name, isClient = clientRole, isSupplier = false, stage = "potential", isActive = true },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task DeactivateCompanyAsync(HttpClient client, CompanyBody company)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/partners/companies/{company.Id}", new
        {
            company.Name,
            company.IsClient,
            isSupplier = false,
            stage = "potential",
            isActive = false,
            company.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<ContactBody> CreateContactAsync(HttpClient client, string name, Guid? companyId, bool clientRole)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/partners/contacts",
            new { name, companyId, isRepresentative = companyId is not null, isClient = clientRole, isSupplier = false, stage = "potential", isActive = true },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContactBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<EmployeeBody> CreateEmployeeAsync(HttpClient client, string fullName, string initials, string color)
    {
        var response = await AuthClient.PostAsync(client, "/api/people/employees", new { fullName, initials, avatarColor = color, isActive = true });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EmployeeBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task DeactivateEmployeeAsync(HttpClient client, EmployeeBody employee)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/people/employees/{employee.Id}", new
        {
            fullName = employee.FullName,
            initials = "DI",
            avatarColor = "pink",
            isActive = false,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<OrderTypeBody> CreateOrderTypeAsync(HttpClient client, string name, bool active)
    {
        var response = await PostOrderTypeAsync(client, name, active, null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostOrderTypeAsync(HttpClient client, string name, bool active, Guid? calculatorTemplateId) =>
        AuthClient.PostAsync(client, "/api/work/order-types", new { name, isActive = active, calculatorTemplateId });

    private static async Task<OrderTypeBody> UpdateOrderTypeAsync(HttpClient client, OrderTypeBody orderType, string name, bool active)
    {
        var response = await PutOrderTypeAsync(client, orderType, name, active, orderType.Version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderTypeBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PutOrderTypeAsync(HttpClient client, OrderTypeBody orderType, string name, bool active, int version) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/order-types/{orderType.Id}", new { name, isActive = active, version });

    private static async Task<OrderListBody> ListOrdersAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<OrderListBody>("/api/work/orders" + query, TestContext.Current.CancellationToken))!;

    private static async Task<OrderTypeBody[]> GetOrderTypesAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<OrderTypeBody[]>("/api/work/order-types", TestContext.Current.CancellationToken))!;

    private static async Task<ProjectBody> CreateProjectAsync(
        HttpClient client,
        Guid customerId,
        string title,
        TeamSlotBody[]? team,
        Guid? representativeId,
        DateTimeOffset? deadline = null,
        bool urgent = false)
    {
        var response = await AuthClient.PostAsync(
            client,
            "/api/work/projects",
            new { customerKind = "company", customerId, representativeContactId = representativeId, title, deadline, isUrgent = urgent, team },
            headers: Key(Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ProjectBody> GetProjectAsync(HttpClient client, Guid projectId) =>
        (await client.GetFromJsonAsync<ProjectBody>($"/api/work/projects/{projectId}", TestContext.Current.CancellationToken))!;

    private static async Task<ProjectBody> UpdateProjectAsync(HttpClient client, ProjectBody project, string title, TeamSlotBody[] team)
    {
        var response = await AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/projects/{project.Id}", new
        {
            title,
            project.Description,
            project.Deadline,
            project.IsUrgent,
            representativeContactId = project.Representative?.Id,
            team,
            project.Version,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderBody> CreateOrderAsync(HttpClient client, object body, Guid? key = null)
    {
        var response = await PostOrderAsync(client, body, key);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostOrderAsync(HttpClient client, object body, Guid? key = null) =>
        AuthClient.PostAsync(client, "/api/work/orders", body, headers: Key(key ?? Guid.NewGuid()));

    private static async Task<OrderBody> GetOrderAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<OrderBody>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static async Task<DetailOrder> GetDetailAsync(HttpClient client, Guid orderId) =>
        (await client.GetFromJsonAsync<DetailOrder>($"/api/work/orders/{orderId}", TestContext.Current.CancellationToken))!;

    private static Task<HttpResponseMessage> PutDetailAsync(HttpClient client, Guid orderId, object body) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{orderId}", body);

    private static async Task<DetailOrder> SaveDetailAsync(HttpClient client, Guid orderId, object body)
    {
        var response = await PutDetailAsync(client, orderId, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DetailOrder>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderBody> UpdateOrderAsync(
        HttpClient client,
        OrderBody order,
        string title,
        TeamSlotBody[]? team = null,
        Guid? orderTypeId = null)
    {
        var response = await PutOrderAsync(client, order, title, team, orderTypeId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PutOrderAsync(
        HttpClient client,
        OrderBody order,
        string title,
        TeamSlotBody[]? team = null,
        Guid? orderTypeId = null,
        Guid? customerId = null,
        string? kind = null,
        Guid? projectId = null,
        int? version = null,
        string? token = null) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/orders/{order.Id}", new
        {
            kind = kind ?? order.Kind,
            projectId = projectId ?? order.ProjectId,
            customerKind = order.Customer.Kind,
            customerId = customerId ?? order.Customer.Id,
            representativeContactId = order.Representative?.Id,
            orderTypeId = orderTypeId ?? order.OrderTypeId,
            title,
            order.Description,
            order.Quantity,
            order.WorkState,
            order.Deadline,
            order.IsUrgent,
            team,
            version = version ?? order.Version,
        }, token);

    private static async Task<OrderBody> FinishOrderAsync(HttpClient client, Guid orderId, int version, string reason)
    {
        var response = await PostReasonAsync(client, $"/api/work/orders/{orderId}/finish", reason, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderBody> ReopenOrderAsync(HttpClient client, Guid orderId, int version, string reason)
    {
        var response = await PostReasonAsync(client, $"/api/work/orders/{orderId}/reopen", reason, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<OrderBody> CancelOrderAsync(HttpClient client, Guid orderId, int version, string reason)
    {
        var response = await PostReasonAsync(client, $"/api/work/orders/{orderId}/cancel", reason, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ProjectBody> FinishProjectAsync(HttpClient client, Guid projectId, int version, string reason)
    {
        var response = await PostReasonAsync(client, $"/api/work/projects/{projectId}/finish", reason, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<ProjectBody> CancelProjectAsync(HttpClient client, Guid projectId, int version, string reason)
    {
        var response = await PostReasonAsync(client, $"/api/work/projects/{projectId}/cancel", reason, version);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProjectBody>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> PostReasonAsync(HttpClient client, string path, string reason, int version) =>
        AuthClient.PostAsync(client, path, new { reason, version });

    private static object StandaloneOrder(
        Guid customerId,
        string customerKind,
        Guid orderTypeId,
        string title,
        Guid? representativeId = null,
        string? workState = null,
        TeamSlotBody[]? team = null,
        int? quantity = null,
        DateTimeOffset? deadline = null,
        bool urgent = false) => new
    {
        kind = WorkKinds.Standalone,
        customerKind,
        customerId,
        representativeContactId = representativeId,
        orderTypeId,
        title,
        quantity = quantity ?? 1,
        workState = workState ?? WorkStates.NeedsClarification,
        deadline,
        isUrgent = urgent,
        team,
    };

    private static object ProjectOrder(
        Guid projectId,
        Guid orderTypeId,
        string title,
        Guid? representativeId = null,
        string? workState = null,
        TeamSlotBody[]? team = null,
        Guid? customerId = null) => new
    {
        kind = WorkKinds.Project,
        projectId,
        customerId,
        representativeContactId = representativeId,
        orderTypeId,
        title,
        quantity = 1,
        workState = workState ?? WorkStates.NeedsClarification,
        isUrgent = false,
        team,
    };

    private static TeamSlotBody[] Team(params object[] roleThenEmployee)
    {
        var slots = new List<TeamSlotBody>();
        for (var index = 0; index < roleThenEmployee.Length; index += 2)
        {
            slots.Add(new TeamSlotBody((string)roleThenEmployee[index + 1], ((EmployeeBody)roleThenEmployee[index]).Id));
        }

        return slots.ToArray();
    }

    private static Dictionary<string, string> Key(Guid key) => new() { ["Idempotency-Key"] = key.ToString() };

    private sealed record UserSummaryBody(Guid Id, string Username);

    private sealed record OrderListBody(
        OrderCard[] Items,
        int Page,
        int PageSize,
        int Total,
        string Assignment,
        string? GroupBy,
        OrderGroupBody[]? Groups);

    private sealed record OrderGroupBody(string Id, int Total, OrderCard[] Items);

    private sealed record OrderCard(
        Guid Id,
        string RecordType,
        string ReferenceNumber,
        string Title,
        string ClientName,
        string DerivedStatus,
        DateTimeOffset? Deadline,
        bool IsUrgent,
        AssigneeCard? Assignee,
        string? ProjectTitle,
        string? ProjectReferenceNumber,
        string SettlementState,
        string? Subsection,
        bool Overdue);

    private sealed record AssigneeCard(string Initials, string AvatarColor, string FullName);

    private sealed record CompanyBody(Guid Id, string Name, bool IsClient, int Version);

    private sealed record ContactBody(Guid Id, string Name);

    private sealed record EmployeeBody(Guid Id, string FullName);

    private sealed record OrderTypeBody(Guid Id, string Name, bool IsActive, int Version);

    private sealed record TeamSlotBody(string Role, Guid EmployeeId)
    {
        public static TeamSlotBody From(TeamBody member) => new(member.Role, member.EmployeeId);
    }

    private sealed record CustomerBody(string Kind, Guid Id, string Name);

    private sealed record TeamBody(string Role, Guid EmployeeId, string EmployeeName, bool EmployeeIsActive);

    private sealed record ActivityBody(Guid Id, Guid ActorUserId, string Action, string Summary, DateTimeOffset At);

    private sealed record ProjectBody(
        Guid Id,
        string ReferenceNumber,
        CustomerBody Customer,
        CustomerBody? Representative,
        string Title,
        string? Description,
        DateTimeOffset? Deadline,
        bool IsUrgent,
        DateTimeOffset? WorkFinishedAt,
        DateTimeOffset? CancelledAt,
        string? CancellationReason,
        string SettlementState,
        string DerivedStatus,
        int Version,
        TeamBody[] Team,
        ActivityBody[] Activity);

    private sealed record DetailOrder(
        Guid Id,
        string Title,
        string? Description,
        int Quantity,
        string WorkState,
        DateTimeOffset? Deadline,
        bool IsUrgent,
        int Version,
        DetailTeam[] Team,
        DetailActivity[] Activity,
        FolderBody[] Folders,
        string TimeZone,
        string DefaultDeadlineTime);

    private sealed record DetailTeam(string Role, Guid EmployeeId, string EmployeeName, bool EmployeeIsActive, string Initials, string AvatarColor);

    private sealed record DetailActivity(Guid Id, string ActorName, string Action, string Summary, DateTimeOffset At);

    private sealed record FolderBody(Guid Id, string Label, string FolderPath, string? FileName, int SortOrder);

    private sealed record CandidateBody(Guid Id, string FullName);

    private sealed record OrderBody(
        Guid Id,
        string ReferenceNumber,
        string Kind,
        Guid? ProjectId,
        CustomerBody Customer,
        CustomerBody? Representative,
        Guid OrderTypeId,
        string Title,
        string? Description,
        int Quantity,
        string WorkState,
        DateTimeOffset? WorkFinishedAt,
        DateTimeOffset? CancelledAt,
        string? CancellationReason,
        DateTimeOffset? Deadline,
        bool IsUrgent,
        string SettlementState,
        string DerivedStatus,
        int Version,
        TeamBody[] Team,
        ActivityBody[] Activity);

    private sealed record ProfileBody(
        Guid Id,
        string Name,
        string PrimaryColor,
        string AccentColor,
        string TimeZone,
        string DefaultDeadline,
        Guid? LogoFileId,
        int Version);

    private sealed record PermissionBody(Guid Id, string Code);

    private sealed record IdBody(Guid Id);

    private sealed class CommandCapture : IObserver<DiagnosticListener>, IDisposable
    {
        private readonly List<IDisposable> subscriptions = [];

        public CommandCapture()
        {
            subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
        }

        public List<string> Commands { get; } = [];

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void OnNext(DiagnosticListener value)
        {
            if (value.Name == "Microsoft.EntityFrameworkCore")
            {
                subscriptions.Add(value.Subscribe(new CommandObserver(Commands)));
            }
        }

        public void Dispose()
        {
            foreach (var subscription in subscriptions)
            {
                subscription.Dispose();
            }
        }

        private sealed class CommandObserver(List<string> commands) : IObserver<KeyValuePair<string, object?>>
        {
            public void OnCompleted()
            {
            }

            public void OnError(Exception error)
            {
            }

            public void OnNext(KeyValuePair<string, object?> value)
            {
                if (value.Value is CommandExecutedEventData data)
                {
                    commands.Add(data.Command.CommandText);
                }
            }
        }
    }
}
