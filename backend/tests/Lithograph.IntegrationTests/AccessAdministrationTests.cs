using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Lithograph.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

[Collection(nameof(AccessDatabaseCollection))]
[Trait("Category", "Database")]
public sealed class AccessAdministrationTests(AccessDatabaseFixture fixture)
{
    private const string Password = "Test-Director-1";
    private const string ClerkPassword = "Test-Clerk-1";
    private const string ResetPassword = "Test-Clerk-2";

    [Fact]
    public async Task AnonymousAndUnauthorized_CannotAdminister()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var calculation = await PermissionIdAsync(director, PermissionCatalog.UseCalculator.Code);
        var role = await CreateRoleAsync(director, "Clerk", [calculation]);
        await CreateUserAsync(director, "clerk", ClerkPassword, [role.Id]);

        using var anonymous = fixture.Factory.CreateClient();
        var anon = await anonymous.GetAsync("/api/access/users", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        using var clerk = fixture.Factory.CreateClient();
        var login = await AuthClient.PostAsync(clerk, "/api/auth/login", new { username = "clerk", password = ClerkPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var users = await clerk.GetAsync("/api/access/users", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(users, HttpStatusCode.Forbidden, "FORBIDDEN");
        var created = await AuthClient.PostAsync(clerk, "/api/access/roles", new { name = "Escalated", permissionIds = Array.Empty<Guid>() });
        await AuthClient.AssertErrorAsync(created, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Administration_CoversUsersRolesHistoryAndDoesNotReturnSecrets()
    {
        await fixture.ResetAsync();
        fixture.Factory.Logs.Clear();
        using var director = await DirectorClientAsync();
        var selling = await PermissionIdAsync(director, PermissionCatalog.ViewSellingPrice.Code);
        var role = await CreateRoleAsync(director, "Prices", [selling]);
        var created = await CreateUserAsync(director, "clerk", ClerkPassword, [role.Id], active: true);
        Assert.Equal("clerk", created.Username);
        Assert.Equal(["Prices"], created.Roles.Select(item => item.Name).ToArray());
        Assert.Equal([PermissionCatalog.ViewSellingPrice.Code], created.EffectivePermissions);
        var createdJson = await director.GetStringAsync($"/api/access/users/{created.Id}", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("passwordHash", createdJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(ClerkPassword, createdJson, StringComparison.Ordinal);

        var duplicate = await AuthClient.PostAsync(director, "/api/access/users", new { username = " Clerk ", password = ClerkPassword, isActive = true, roleIds = Array.Empty<Guid>() });
        await AuthClient.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "USERNAME_TAKEN");

        using var clerk = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(clerk, "/api/auth/login", new { username = "clerk", password = ClerkPassword })).StatusCode);

        var reset = await AuthClient.PostAsync(director, $"/api/access/users/{created.Id}/password", new { password = ResetPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        var revoked = await clerk.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(revoked, HttpStatusCode.Unauthorized, "SESSION_REVOKED");
        using var oldPassword = fixture.Factory.CreateClient();
        var oldLogin = await AuthClient.PostAsync(oldPassword, "/api/auth/login", new { username = "clerk", password = ClerkPassword });
        await AuthClient.AssertErrorAsync(oldLogin, HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS");
        using var resetLogin = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(resetLogin, "/api/auth/login", new { username = "clerk", password = ResetPassword })).StatusCode);

        var deactivate = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{created.Id}", new { username = "clerk", isActive = false, roleIds = new[] { role.Id } });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var afterDeactivate = await resetLogin.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(afterDeactivate, HttpStatusCode.Unauthorized, "SESSION_REVOKED");

        var inUse = await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/access/roles/{role.Id}");
        await AuthClient.AssertErrorAsync(inUse, HttpStatusCode.Conflict, "ROLE_IN_USE");
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        Assert.Equal(1, await db.UserRoles.CountAsync(assignment => assignment.RoleId == role.Id, TestContext.Current.CancellationToken));

        var changes = await director.GetFromJsonAsync<AccessChangeBody[]>("/api/access/changes", TestContext.Current.CancellationToken);
        Assert.Contains(changes!, change => change.Action == AccessActions.PasswordReset);
        var historyJson = await director.GetStringAsync("/api/access/changes", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(ClerkPassword, historyJson, StringComparison.Ordinal);
        Assert.DoesNotContain(ResetPassword, historyJson, StringComparison.Ordinal);
        Assert.DoesNotContain("passwordHash", historyJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.Factory.Logs.Snapshot(), line => line.Contains(ClerkPassword, StringComparison.Ordinal) || line.Contains(ResetPassword, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemovingARolePermission_TakesEffectOnTheNextRequest()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var administer = await PermissionIdAsync(director, PermissionCatalog.AdministerUsers.Code);
        var role = await CreateRoleAsync(director, "User admin", [administer]);
        await CreateUserAsync(director, "admin2", ClerkPassword, [role.Id]);
        using var admin = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(admin, "/api/auth/login", new { username = "admin2", password = ClerkPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/access/users", TestContext.Current.CancellationToken)).StatusCode);

        var cleared = await AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/roles/{role.Id}", new { name = "User admin", permissionIds = Array.Empty<Guid>() });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        var again = await admin.GetAsync("/api/access/users", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(again, HttpStatusCode.Forbidden, "FORBIDDEN");
        var me = await admin.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.DoesNotContain(PermissionCatalog.AdministerUsers.Code, me!.Permissions);
    }

    [Fact]
    public async Task PrivilegeEscalation_AndLastDirector_AreRejected()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var administerUsers = await PermissionIdAsync(director, PermissionCatalog.AdministerUsers.Code);
        var selling = await PermissionIdAsync(director, PermissionCatalog.ViewSellingPrice.Code);
        var limited = await CreateRoleAsync(director, "Limited", [administerUsers]);
        var created = await CreateUserAsync(director, "limited", ClerkPassword, [limited.Id]);
        using var actor = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(actor, "/api/auth/login", new { username = "limited", password = ClerkPassword })).StatusCode);

        var grant = await AuthClient.SendAsync(actor, HttpMethod.Put, $"/api/access/roles/{limited.Id}", new { name = "Limited", permissionIds = new[] { administerUsers, selling } });
        await AuthClient.AssertErrorAsync(grant, HttpStatusCode.Forbidden, "FORBIDDEN");

        var administerRoles = await PermissionIdAsync(director, PermissionCatalog.AdministerRoles.Code);
        var roleAdminRole = await CreateRoleAsync(director, "Role admin", [administerRoles]);
        await CreateUserAsync(director, "roleadmin", ClerkPassword, [roleAdminRole.Id]);
        using var roleAdmin = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(roleAdmin, "/api/auth/login", new { username = "roleadmin", password = ClerkPassword })).StatusCode);
        var escalate = await AuthClient.SendAsync(roleAdmin, HttpMethod.Put, $"/api/access/roles/{limited.Id}", new { name = "Limited", permissionIds = new[] { administerUsers, selling } });
        await AuthClient.AssertErrorAsync(escalate, HttpStatusCode.Forbidden, "PRIVILEGE_ESCALATION");

        var roles = await director.GetFromJsonAsync<RoleSummaryBody[]>("/api/access/roles", TestContext.Current.CancellationToken);
        var directorRoleId = roles!.Single(role => role.IsSystem).Id;
        var assign = await AuthClient.SendAsync(actor, HttpMethod.Put, $"/api/access/users/{created.Id}", new { username = "limited", isActive = true, roleIds = new[] { directorRoleId } });
        await AuthClient.AssertErrorAsync(assign, HttpStatusCode.Forbidden, "PRIVILEGE_ESCALATION");

        var demote = await AuthClient.SendAsync(director, HttpMethod.Put, "/api/access/users/" + (await CurrentUserIdAsync(director)), new { username = "director", isActive = false, roleIds = Array.Empty<Guid>() });
        await AuthClient.AssertErrorAsync(demote, HttpStatusCode.Conflict, "LAST_DIRECTOR");
        var deleteDirector = await AuthClient.SendAsync(director, HttpMethod.Delete, $"/api/access/roles/{directorRoleId}");
        await AuthClient.AssertErrorAsync(deleteDirector, HttpStatusCode.Conflict, "ROLE_PROTECTED");
    }

    [Fact]
    public async Task ConcurrentDemotion_LeavesOneUsableDirector()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var directorId = await CurrentUserIdAsync(director);
        var roles = await director.GetFromJsonAsync<RoleSummaryBody[]>("/api/access/roles", TestContext.Current.CancellationToken);
        var directorRoleId = roles!.Single(role => role.IsSystem).Id;
        var second = await CreateUserAsync(director, "second", ClerkPassword, [directorRoleId]);
        using var other = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(other, "/api/auth/login", new { username = "second", password = ClerkPassword })).StatusCode);

        var results = await Task.WhenAll(
            AuthClient.SendAsync(director, HttpMethod.Put, $"/api/access/users/{second.Id}", new { username = "second", isActive = false, roleIds = new[] { directorRoleId } }),
            AuthClient.SendAsync(other, HttpMethod.Put, $"/api/access/users/{directorId}", new { username = "director", isActive = false, roleIds = new[] { directorRoleId } }));

        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, results.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var usable = await db.Users.CountAsync(
            user => user.IsActive && user.RoleAssignments.Any(assignment => assignment.Role.IsSystem),
            TestContext.Current.CancellationToken);
        Assert.Equal(1, usable);
    }

    [Fact]
    public async Task FieldProbe_OmitsHiddenFields_AndRejectsAHiddenSort()
    {
        await fixture.ResetAsync();
        using var director = await DirectorClientAsync();
        var selling = await PermissionIdAsync(director, PermissionCatalog.ViewSellingPrice.Code);
        var role = await CreateRoleAsync(director, "Selling", [selling]);
        await CreateUserAsync(director, "seller", ClerkPassword, [role.Id]);

        await using var probe = new LithographApiFactory(fixture.ConnectionString, includeErrorProbe: true, synchronizeCatalog: true);
        using var seller = probe.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await AuthClient.PostAsync(seller, "/api/auth/login", new { username = "seller", password = ClerkPassword })).StatusCode);
        var sample = await seller.GetFromJsonAsync<FieldSample>("/test-only/fields/sample", TestContext.Current.CancellationToken);
        Assert.Equal(1200m, sample!.SellingPrice);
        Assert.Null(sample.EstimatedCost);
        Assert.Null(sample.Margin);

        var hidden = await seller.GetAsync("/test-only/fields/sample?sort=estimatedCost", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(hidden, HttpStatusCode.Forbidden, "FORBIDDEN");
        var allowed = await seller.GetAsync("/test-only/fields/sample?sort=sellingPrice", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        using var anonymous = probe.CreateClient();
        var anon = await anonymous.GetAsync("/test-only/fields/sample", TestContext.Current.CancellationToken);
        await AuthClient.AssertErrorAsync(anon, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    private async Task<HttpClient> DirectorClientAsync()
    {
        var client = fixture.Factory.CreateClient();
        var setup = await AuthClient.PostAsync(client, "/api/auth/setup", new { password = Password });
        Assert.Equal(HttpStatusCode.NoContent, setup.StatusCode);
        var login = await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<Guid> PermissionIdAsync(HttpClient client, string code)
    {
        var permissions = await client.GetFromJsonAsync<PermissionBody[]>("/api/access/permissions", TestContext.Current.CancellationToken);
        return permissions!.Single(permission => permission.Code == code).Id;
    }

    private static async Task<RoleDetailBody> CreateRoleAsync(HttpClient client, string name, Guid[] permissionIds)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/roles", new { name, permissionIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<RoleDetailBody>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<UserDetailBody> CreateUserAsync(HttpClient client, string username, string password, Guid[] roleIds, bool active = true)
    {
        var response = await AuthClient.PostAsync(client, "/api/access/users", new { username, password, isActive = active, roleIds });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain(password, json, StringComparison.Ordinal);
        return JsonSerializer.Deserialize<UserDetailBody>(json, JsonSerializerOptions.Web)!;
    }

    private static async Task<Guid> CurrentUserIdAsync(HttpClient client)
    {
        var me = await client.GetFromJsonAsync<CurrentUserBody>("/api/auth/me", TestContext.Current.CancellationToken);
        return me!.Id;
    }

    private sealed record PermissionBody(Guid Id, string Code, bool Enforced);

    private sealed record RoleSummaryBody(Guid Id, string Name, bool IsSystem);

    private sealed record RoleDetailBody(Guid Id, string Name, bool IsSystem, Guid[] PermissionIds);

    private sealed record UserRoleBody(Guid Id, string Name, bool IsSystem);

    private sealed record UserDetailBody(Guid Id, string Username, bool IsActive, UserRoleBody[] Roles, string[] EffectivePermissions);

    private sealed record AccessChangeBody(Guid Id, string? ActorUsername, string Action, string Summary);

    private sealed record FieldSample(decimal? SellingPrice, decimal? EstimatedCost, decimal? Margin);
}
