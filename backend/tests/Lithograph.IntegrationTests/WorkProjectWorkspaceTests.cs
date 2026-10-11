using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Files;
using Lithograph.Domain.Modules.Work;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Fact]
    public async Task ProjectList_PagesSearch_AndRejectsMissingView()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var north = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var south = await CreateCompanyAsync(director, "South Press", clientRole: true);
        var assignee = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        await CreateProjectAsync(director, north.Id, "Alpha", Team(assignee, TeamRoles.Assignee), null);
        await CreateProjectAsync(director, north.Id, "Beta", null, null);
        var gamma = await CreateProjectAsync(director, south.Id, "Gamma", null, null);

        var first = await director.GetFromJsonAsync<ProjectPage>("/api/work/projects?page=1&pageSize=2", TestContext.Current.CancellationToken);
        var second = await director.GetFromJsonAsync<ProjectPage>("/api/work/projects?page=2&pageSize=2", TestContext.Current.CancellationToken);
        Assert.Equal(3, first!.Total);
        Assert.Equal(2, first.Items.Length);
        Assert.Single(second!.Items);
        Assert.Equal(2, second.Page);
        Assert.DoesNotContain(second.Items.Select(item => item.Id), id => first.Items.Any(item => item.Id == id));
        Assert.Equal("Alpha", second.Items[0].Title);
        Assert.Equal("BA", second.Items[0].AssigneeInitials);
        Assert.All(first.Items, item => Assert.Equal(SettlementStates.Unavailable, item.SettlementState));

        var found = await director.GetFromJsonAsync<ProjectPage>(
            "/api/work/projects?search=" + Uri.EscapeDataString("South"),
            TestContext.Current.CancellationToken);
        Assert.Equal([gamma.Id], found!.Items.Select(item => item.Id).ToArray());
        Assert.Equal("South Press", found.Items[0].CustomerName);

        var body = await director.GetStringAsync("/api/work/projects?pageSize=20", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("paid", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amount", body, StringComparison.OrdinalIgnoreCase);

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        await CreateUserAsync(director, "maker", [await CreateRoleAsync(director, "Maker", [await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode)])]);
        await CreateUserAsync(director, "viewer-list", [await CreateRoleAsync(director, "Viewer", [viewId])]);
        using var maker = await SignedInAsync("maker");
        using var viewer = await SignedInAsync("viewer-list");
        await AuthClient.AssertErrorAsync(await maker.GetAsync("/api/work/projects", TestContext.Current.CancellationToken), HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var visible = await viewer.GetFromJsonAsync<ProjectPage>("/api/work/projects?pageSize=20", TestContext.Current.CancellationToken);
        Assert.Equal(3, visible!.Total);
        using var anonymous = fixture.Factory.CreateClient();
        await AuthClient.AssertErrorAsync(await anonymous.GetAsync("/api/work/projects", TestContext.Current.CancellationToken), HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);
        var badPage = await director.GetAsync("/api/work/projects?pageSize=51", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(badPage, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task ProjectCreate_AttachesFoldersAndImages_Replays_AndRollsBack()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var image = await UploadPngAsync(director, EncodePng(wide: true), "cover.png");
        var key = Guid.NewGuid();
        var body = ProjectCreate(company.Id, "Spring catalog", owner.Id, image.Id, @"\\SERVER\Jobs", "cover.cdr");
        var created = await PostProjectAsync(director, body, key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var project = (await created.Content.ReadFromJsonAsync<WorkspaceProject>(TestContext.Current.CancellationToken))!;
        Assert.Equal(@"\\SERVER\Jobs", project.Folders.Single().FolderPath);
        Assert.Equal("cover.cdr", project.Folders.Single().FileName);
        Assert.DoesNotContain("cover.cdr", project.Folders.Single().FolderPath, StringComparison.Ordinal);
        Assert.Equal(image.Id, project.Images.Single().FileId);
        Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(image.Id));
        Assert.Equal(owner.Id, project.Team.Single().EmployeeId);
        Assert.Equal(SettlementStates.Unavailable, project.SettlementState);

        var replay = await PostProjectAsync(director, body, key);
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        var again = (await replay.Content.ReadFromJsonAsync<WorkspaceProject>(TestContext.Current.CancellationToken))!;
        Assert.Equal(project.Id, again.Id);
        Assert.Equal(project.ReferenceNumber, again.ReferenceNumber);
        Assert.Equal(1, await CountProjectsAsync());

        var changed = await PostProjectAsync(director, ProjectCreate(company.Id, "Revised catalog", owner.Id, image.Id, @"D:\Other", null), key);
        var reused = await AuthClient.AssertErrorAsync(changed, HttpStatusCode.UnprocessableEntity, ErrorCodes.IdempotencyKeyReused);
        Assert.DoesNotContain(project.ReferenceNumber, reused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await CountProjectsAsync());

        var match = await director.GetFromJsonAsync<CreationMatch>($"/api/work/project-creations/{key}", TestContext.Current.CancellationToken);
        Assert.Equal(project.Id, match!.Id);
        Assert.Equal(project.ReferenceNumber, match.ReferenceNumber);

        var viewId = await PermissionIdAsync(director, PermissionCatalog.ViewWorkCode);
        await CreateUserAsync(director, "viewer-create", [await CreateRoleAsync(director, "Viewer", [viewId])]);
        await CreateUserAsync(director, "maker", [await CreateRoleAsync(director, "Maker", [await PermissionIdAsync(director, PermissionCatalog.CreateWorkCode)])]);
        using var viewer = await SignedInAsync("viewer-create");
        using var maker = await SignedInAsync("maker");
        var hidden = await AuthClient.AssertErrorAsync(
            await viewer.GetAsync($"/api/work/project-creations/{key}", TestContext.Current.CancellationToken),
            HttpStatusCode.NotFound,
            ErrorCodes.NotFound);
        Assert.Equal("This save could not be matched to a project.", hidden.Message);
        Assert.DoesNotContain(project.ReferenceNumber, hidden.Message, StringComparison.Ordinal);
        var denied = await AuthClient.AssertErrorAsync(
            await maker.GetAsync($"/api/work/project-creations/{key}", TestContext.Current.CancellationToken),
            HttpStatusCode.Forbidden,
            ErrorCodes.Forbidden);
        Assert.DoesNotContain(project.ReferenceNumber, denied.Message, StringComparison.Ordinal);

        var rejected = await UploadPngAsync(director, EncodePng(wide: false), "rejected.png");
        fixture.Factory.FileFault.LifecycleFaults = 1;
        try
        {
            var failed = await PostProjectAsync(
                director,
                ProjectCreate(company.Id, "Rolled back", owner.Id, rejected.Id, @"E:\Jobs", "lost.cdr"),
                Guid.NewGuid());
            await AuthClient.AssertErrorAsync(failed, HttpStatusCode.InternalServerError, ErrorCodes.InternalError);
            Assert.Equal(1, await CountProjectsAsync());
            Assert.Equal(1, await CountFolderLinksAsync());
            Assert.Equal(FileLifecycle.Attached, await ImageLifecycleAsync(image.Id));
            Assert.Equal(FileLifecycle.Temporary, await ImageLifecycleAsync(rejected.Id));
        }
        finally
        {
            fixture.Factory.FileFault.Clear();
        }
    }

    [Fact]
    public async Task ProjectOrders_PagePastTheFirst_AndStayIndependentOfTheProjectTeam()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var orderType = await CreateOrderTypeAsync(director, "Brochure", true);
        var owner = await CreateEmployeeAsync(director, "Ani Owner", "AO", "orange");
        var assignee = await CreateEmployeeAsync(director, "Ben Assignee", "BA", "violet");
        var later = await CreateEmployeeAsync(director, "Cara Later", "CL", "teal");
        var image = await UploadPngAsync(director, EncodePng(wide: false), "child.png");
        var project = await CreateProjectAsync(director, company.Id, "Spring catalog", Team(owner, TeamRoles.Owner, assignee, TeamRoles.Assignee), null);
        var pictured = await CreateOrderAsync(director, new
        {
            kind = WorkKinds.Project,
            projectId = project.Id,
            orderTypeId = orderType.Id,
            title = "Cover",
            quantity = 1,
            workState = WorkStates.NeedsClarification,
            images = new[] { new { fileId = image.Id } },
        });
        var insert = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Insert"));
        var card = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Card"));
        await FinishOrderAsync(director, insert.Id, insert.Version, "Printed.");
        var dropped = await CreateOrderAsync(director, ProjectOrder(project.Id, orderType.Id, "Dropped"));
        await CancelOrderAsync(director, dropped.Id, dropped.Version, "Not needed.");

        var page = await director.GetFromJsonAsync<ChildPage>(
            $"/api/work/projects/{project.Id}/orders?page=2&pageSize=2",
            TestContext.Current.CancellationToken);
        Assert.Equal(4, page!.Total);
        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.Items.Length);
        Assert.Equal(1, page.FinishedCount);
        Assert.Equal(2, page.UnfinishedCount);
        Assert.Equal(1, page.CancelledCount);
        var searched = await director.GetFromJsonAsync<ChildPage>(
            $"/api/work/projects/{project.Id}/orders?search=Cover&pageSize=2",
            TestContext.Current.CancellationToken);
        Assert.Equal([pictured.Id], searched!.Items.Select(item => item.Id).ToArray());
        Assert.Equal(image.Id, searched.Items[0].PreviewFileId);
        Assert.Equal("BA", searched.Items[0].AssigneeInitials);
        Assert.Equal(2, searched.UnfinishedCount);
        var childBody = await director.GetStringAsync($"/api/work/projects/{project.Id}/orders?pageSize=20", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("paid", childBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("settlement", childBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("amount", childBody, StringComparison.OrdinalIgnoreCase);

        var edited = await UpdateProjectAsync(director, project, "Spring catalog", Team(owner, TeamRoles.Owner, later, TeamRoles.Assignee));
        var childAfter = await GetOrderAsync(director, pictured.Id);
        Assert.Equal(assignee.Id, childAfter.Team.Single(member => member.Role == TeamRoles.Assignee).EmployeeId);
        Assert.Equal(later.Id, edited.Team.Single(member => member.Role == TeamRoles.Assignee).EmployeeId);
        Assert.Contains(project.Team, member => member.EmployeeId == assignee.Id);

        var blocked = await PostReasonAsync(director, $"/api/work/projects/{project.Id}/finish", "Done", edited.Version);
        var blockedBody = await AuthClient.AssertErrorAsync(blocked, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(WorkText.FinishOpenChildren, blockedBody.Errors!["projectId"]);
        await FinishOrderAsync(director, pictured.Id, pictured.Version, "Cover is printed.");
        await FinishOrderAsync(director, card.Id, card.Version, "Card is printed.");
        var current = await GetProjectAsync(director, project.Id);
        var deferred = await PostReasonAsync(director, $"/api/work/projects/{project.Id}/finish", "Done", current.Version);
        var deferredBody = await AuthClient.AssertErrorAsync(deferred, HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
        Assert.Contains(WorkText.FinishCancelledChildren, deferredBody.Errors!["projectId"]);
        Assert.Null((await GetOrderAsync(director, pictured.Id)).CancelledAt);

        var cancelledProject = await CancelProjectAsync(director, project.Id, current.Version, "The project stopped.");
        Assert.NotNull(cancelledProject.CancelledAt);
        Assert.Null((await GetOrderAsync(director, pictured.Id)).CancelledAt);
        Assert.NotNull((await GetOrderAsync(director, dropped.Id)).CancelledAt);
    }

    [Fact]
    public async Task ProjectSave_StaleFolderWriteLeavesTheStoredLinks()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var company = await CreateCompanyAsync(director, "North Press", clientRole: true);
        var created = await PostProjectAsync(director, ProjectCreate(company.Id, "Spring catalog", null, null, @"D:\Jobs", "cover.cdr"), Guid.NewGuid());
        var project = (await created.Content.ReadFromJsonAsync<WorkspaceProject>(TestContext.Current.CancellationToken))!;
        var saved = await PutProjectFoldersAsync(director, project, @"E:\Proofs", "proof.pdf", project.Version);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var current = (await saved.Content.ReadFromJsonAsync<WorkspaceProject>(TestContext.Current.CancellationToken))!;
        Assert.Equal(@"E:\Proofs", current.Folders.Single().FolderPath);
        Assert.Equal("proof.pdf", current.Folders.Single().FileName);

        var stale = await PutProjectFoldersAsync(director, project, @"Z:\Lost", "lost.cdr", project.Version);
        await AuthClient.AssertErrorAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
        var stored = await director.GetFromJsonAsync<WorkspaceProject>($"/api/work/projects/{project.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(@"E:\Proofs", stored!.Folders.Single().FolderPath);
        Assert.Equal("proof.pdf", stored.Folders.Single().FileName);
        Assert.DoesNotContain("proof.pdf", stored.Folders.Single().FolderPath, StringComparison.Ordinal);
    }

    private static object ProjectCreate(Guid customerId, string title, Guid? ownerId, Guid? imageId, string? folderPath, string? fileName) => new
    {
        customerKind = "company",
        customerId,
        title,
        team = ownerId is Guid owner ? Team(new EmployeeBody(owner, "Owner"), TeamRoles.Owner) : null,
        folders = folderPath is null ? null : new[] { new { label = "Art", folderPath, fileName } },
        images = imageId is Guid file ? new[] { new { fileId = file } } : null,
    };

    private static Task<HttpResponseMessage> PostProjectAsync(HttpClient client, object body, Guid key) =>
        AuthClient.PostAsync(client, "/api/work/projects", body, headers: Key(key));

    private static Task<HttpResponseMessage> PutProjectFoldersAsync(HttpClient client, WorkspaceProject project, string folderPath, string fileName, int version) =>
        AuthClient.SendAsync(client, HttpMethod.Put, $"/api/work/projects/{project.Id}", new
        {
            title = project.Title,
            folders = new[] { new { label = "Art", folderPath, fileName } },
            version,
        });

    private async Task<int> CountProjectsAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.Projects.CountAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountFolderLinksAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        return await db.FolderLinks.CountAsync(TestContext.Current.CancellationToken);
    }

    private sealed record ProjectPage(ProjectListItem[] Items, int Page, int PageSize, int Total);

    private sealed record ProjectListItem(Guid Id, string Title, string CustomerName, string? AssigneeInitials, string SettlementState);

    private sealed record ChildPage(ChildCard[] Items, int Page, int PageSize, int Total, int FinishedCount, int UnfinishedCount, int CancelledCount);

    private sealed record ChildCard(Guid Id, string? AssigneeInitials, Guid? PreviewFileId);

    private sealed record WorkspaceProject(
        Guid Id,
        string ReferenceNumber,
        string Title,
        int Version,
        string SettlementState,
        WorkspaceFolder[] Folders,
        WorkspaceImage[] Images,
        WorkspaceTeam[] Team);

    private sealed record WorkspaceFolder(string FolderPath, string? FileName);

    private sealed record WorkspaceImage(Guid FileId);

    private sealed record WorkspaceTeam(string Role, Guid EmployeeId);
}
