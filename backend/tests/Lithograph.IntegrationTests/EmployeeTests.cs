using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Errors;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class EmployeeTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";

    [Fact]
    public async Task EmployeeAndLogin_StayIndependent_AndOneUserLinksOnce()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var alone = await CreateEmployeeAsync(director, "Aram Khachatryan", "AK", "orange", true, null);
        Assert.Null(alone.UserId);
        Assert.Null(alone.Username);

        var clerkRole = await CreateRoleAsync(director, "Clerk", []);
        var clerk = await CreateUserAsync(director, "clerk", [clerkRole]);
        var linked = await CreateEmployeeAsync(director, "Samvel Martirosyan", "SM", "violet", true, clerk.Id);
        Assert.Equal("clerk", linked.Username);
        Assert.Equal(true, linked.UserIsActive);

        var duplicate = await SendEmployeeAsync(director, HttpMethod.Post, "/api/people/employees", EmployeeBody("Other Person", "OP", "teal", true, clerk.Id));
        await AuthClient.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, ErrorCodes.UserAlreadyLinked);
        var still = await director.GetFromJsonAsync<EmployeeBodyResponse>($"/api/people/employees/{linked.Id}", TestContext.Current.CancellationToken);
        Assert.Equal(clerk.Id, still!.UserId);

        var deactivated = await SendEmployeeAsync(director, HttpMethod.Put, $"/api/people/employees/{linked.Id}", EmployeeBody("Samvel Martirosyan", "SM", "violet", false, clerk.Id));
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var user = await db.Users.SingleAsync(candidate => candidate.Id == clerk.Id, TestContext.Current.CancellationToken);
        Assert.True(user.IsActive);
        using var clerkLogin = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(clerkLogin, "/api/auth/login", new { username = "clerk", password = ClerkPassword })).StatusCode);

        var userUpdate = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{clerk.Id}", new { username = "clerk", isActive = false, roleIds = new[] { clerkRole } });
        Assert.Equal(HttpStatusCode.OK, userUpdate.StatusCode);
        var employee = await db.Employees.SingleAsync(candidate => candidate.Id == linked.Id, TestContext.Current.CancellationToken);
        Assert.False(employee.IsActive);
        var shown = await director.GetFromJsonAsync<EmployeeBodyResponse>($"/api/people/employees/{linked.Id}", TestContext.Current.CancellationToken);
        Assert.False(shown!.IsActive);
        Assert.False(shown.UserIsActive);
    }

    [Fact]
    public async Task ConcurrentLink_LeavesTheFirstAssignment()
    {
        await fixture.ResetAsync();
        using var first = await DirectorClientAsync();
        using var second = await SignedInDirectorAsync();
        var role = await CreateRoleAsync(first, "Clerk", []);
        var user = await CreateUserAsync(first, "clerk", [role]);
        var left = await CreateEmployeeAsync(first, "Artyom Tsaturyan", "AT", "teal", true, null);
        var right = await CreateEmployeeAsync(first, "Suren Gasparyan", "SG", "pink", true, null);

        var results = await Task.WhenAll(
            SendEmployeeAsync(first, HttpMethod.Put, $"/api/people/employees/{left.Id}", EmployeeBody("Artyom Tsaturyan", "AT", "teal", true, user.Id)),
            SendEmployeeAsync(second, HttpMethod.Put, $"/api/people/employees/{right.Id}", EmployeeBody("Suren Gasparyan", "SG", "pink", true, user.Id)));

        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await db.Employees.CountAsync(employee => employee.UserId == user.Id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SearchAndPermissions_DoNotExposeAccountAdministration()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        await CreateEmployeeAsync(director, "Aram Khachatryan", "AK", "orange", true, null);
        await CreateEmployeeAsync(director, "Samvel Martirosyan", "SM", "violet", false, null);

        var found = await director.GetFromJsonAsync<EmployeeBodyResponse[]>("/api/people/employees?search=sam&status=inactive", TestContext.Current.CancellationToken);
        var match = Assert.Single(found!);
        Assert.Equal("Samvel Martirosyan", match.FullName);
        var active = await director.GetFromJsonAsync<EmployeeBodyResponse[]>("/api/people/employees?search=sam&status=active", TestContext.Current.CancellationToken);
        Assert.Empty(active!);

        using var anonymous = fixture.Factory.CreateClient();
        var anon = await anonymous.GetAsync("/api/people/employees", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, ErrorCodes.Unauthenticated);

        var view = await PermissionIdAsync(director, PermissionCatalog.ViewEmployees.Code);
        var link = await PermissionIdAsync(director, PermissionCatalog.LinkLogin.Code);
        var viewRole = await CreateRoleAsync(director, "Viewer", [view]);
        await CreateUserAsync(director, "viewer", [viewRole]);
        using var viewer = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(viewer, "/api/auth/login", new { username = "viewer", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync("/api/people/employees", TestContext.Current.CancellationToken)).StatusCode);
        var created = await SendEmployeeAsync(viewer, HttpMethod.Post, "/api/people/employees", EmployeeBody("New Person", "NP", "blue", true, null));
        await AuthClient.AssertErrorAsync(created, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var accountsDenied = await viewer.GetAsync("/api/people/employees/login-accounts", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(accountsDenied, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);

        var edit = await PermissionIdAsync(director, PermissionCatalog.EditEmployees.Code);
        var editRole = await CreateRoleAsync(director, "Editor", [edit]);
        await CreateUserAsync(director, "editor", [editRole]);
        var aram = (await director.GetFromJsonAsync<EmployeeBodyResponse[]>("/api/people/employees?status=all", TestContext.Current.CancellationToken))!
            .Single(employee => employee.FullName == "Aram Khachatryan");
        using var editor = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(editor, "/api/auth/login", new { username = "editor", password = ClerkPassword })).StatusCode);
        var renamed = await SendEmployeeAsync(editor, HttpMethod.Put, $"/api/people/employees/{aram.Id}", EmployeeBody("Aram K.", "AK", "orange", true, null));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var directorId = (await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken))!.Id;
        var linkAttempt = await SendEmployeeAsync(editor, HttpMethod.Put, $"/api/people/employees/{aram.Id}", EmployeeBody("Aram K.", "AK", "orange", true, directorId));
        await AuthClient.AssertErrorAsync(linkAttempt, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var unchanged = await director.GetFromJsonAsync<EmployeeBodyResponse>($"/api/people/employees/{aram.Id}", TestContext.Current.CancellationToken);
        Assert.Null(unchanged!.UserId);

        var linkRole = await CreateRoleAsync(director, "Linker", [link]);
        await CreateUserAsync(director, "linker", [linkRole]);
        using var linker = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(linker, "/api/auth/login", new { username = "linker", password = ClerkPassword })).StatusCode);
        var users = await linker.GetAsync("/api/access/users", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(users, HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        var accounts = await linker.GetAsync("/api/people/employees/login-accounts", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, accounts.StatusCode);
        var json = await accounts.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("passwordHash", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("effectivePermissions", json, StringComparison.OrdinalIgnoreCase);
        using var document = JsonDocument.Parse(json);
        foreach (var account in document.RootElement.EnumerateArray())
        {
            Assert.Equal(["id", "username", "isActive", "linked"], account.EnumerateObject().Select(property => property.Name).ToArray());
        }
    }

    [Fact]
    public async Task OrderPricingRole_GrantsOnlySellingPriceAndCalculator()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var selling = await PermissionIdAsync(director, PermissionCatalog.ViewSellingPrice.Code);
        var calculator = await PermissionIdAsync(director, PermissionCatalog.UseCalculator.Code);
        var role = await CreateRoleAsync(director, "Order pricing", [selling, calculator]);
        var detail = await director.GetFromJsonAsync<RoleDetailBody>($"/api/access/roles/{role}", TestContext.Current.CancellationToken);
        Assert.Equal(new[] { selling, calculator }.Order().ToArray(), detail!.PermissionIds.Order().ToArray());
        var user = await CreateUserAsync(director, "pricing", [role]);
        Assert.Equal(
            [PermissionCatalog.UseCalculator.Code, PermissionCatalog.ViewSellingPrice.Code],
            user.EffectivePermissions);
        var permissions = await director.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        Assert.Contains(permissions!, permission => permission.Code == PermissionCatalog.ViewSellingPrice.Code && !permission.Enforced && permission.Description == "Shows agreed customer prices. It does not approve a price.");
        Assert.Contains(permissions!, permission => permission.Code == PermissionCatalog.UseCalculator.Code && permission.Enforced && permission.Description == "Calculate from a published template. This does not show estimated costs or supplier prices, and it does not approve a customer price.");
    }

    [Fact]
    public async Task LinkedEmployee_UpdatesTheSignedInAvatarWithoutANewLogin()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var me = await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Null(me!.Employee);
        var created = await CreateEmployeeAsync(director, "Aram Khachatryan", "AK", "orange", true, me.Id);
        var linked = await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal("AK", linked!.Employee!.Initials);
        Assert.Equal("orange", linked.Employee.AvatarColor);

        var updated = await SendEmployeeAsync(director, HttpMethod.Put, $"/api/people/employees/{created.Id}", EmployeeBody("Aram Khachatryan", "AA", "orange", true, me.Id));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var refreshed = await director.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal("AA", refreshed!.Employee!.Initials);
    }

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

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var role = await response.Content.ReadFromJsonAsync<RoleDetailBody>(TestContext.Current.CancellationToken);
        return role!.Id;
    }

    private static async Task<UserDetailBody> CreateUserAsync(HttpClient client, string username, Guid[] roleIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password = ClerkPassword, isActive = true, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserDetailBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<EmployeeBodyResponse> CreateEmployeeAsync(
        HttpClient client,
        string fullName,
        string initials,
        string color,
        bool active,
        Guid? userId)
    {
        var response = await SendEmployeeAsync(client, HttpMethod.Post, "/api/people/employees", EmployeeBody(fullName, initials, color, active, userId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EmployeeBodyResponse>(TestContext.Current.CancellationToken))!;
    }

    private static Task<HttpResponseMessage> SendEmployeeAsync(HttpClient client, HttpMethod method, string path, object body) =>
        AuthClient.SendAsync(client, method, path, body);

    private static object EmployeeBody(string fullName, string initials, string color, bool active, Guid? userId) =>
        new { fullName, initials, avatarColor = color, isActive = active, userId };

    private sealed record PermissionBody(Guid Id, string Code, bool Enforced, string? Description);

    private sealed record RoleDetailBody(Guid Id, Guid[] PermissionIds);

    private sealed record UserDetailBody(Guid Id, string[] EffectivePermissions);

    private sealed record EmployeeBodyResponse(Guid Id, string FullName, bool IsActive, Guid? UserId, string? Username, bool? UserIsActive);

    private sealed record CurrentUserBody(Guid Id, EmployeeBadgeBody? Employee);

    private sealed record EmployeeBadgeBody(string Initials, string AvatarColor);
}
