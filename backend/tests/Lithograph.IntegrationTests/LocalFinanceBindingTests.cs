using System.Security.Cryptography;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.People;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Coordination;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LocalFinanceBinding_OnlyProvisionedDirectorCanSealAndUnlockPostings(bool includePersonalBalances)
    {
        await fixture.ResetAsync();
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<LithographDbContext>();
        var access = services.GetRequiredService<AccessService>();
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await access.SetupDirectorAsync(password, _ =>
        {
            fixture.RequireUnchangedTarget();
            return Task.CompletedTask;
        }, true, ct);
        using var client = fixture.Factory.CreateClient();
        (await AuthClient.PostAsync(client, "/api/auth/login", new { username = "director", password })).EnsureSuccessStatusCode();
        var example = await EmployeeExample(client);
        var id = await db.Users.Select(u => u.Id).SingleAsync(ct);
        var person = await db.Employees.SingleAsync(e => e.UserId == id, ct);
        var inherited = await access.GetCurrentUserAsync(id, ct);
        Assert.All(LocalFinancePermissions.Codes, code => Assert.Contains(code, inherited.Permissions));
        var actor = new Caller(id, inherited.Username, inherited.Permissions.ToHashSet());

        // Only these module instances receive the local policy input. The real host,
        // connection, interceptors and fixture remain Testing throughout.
        Assert.Equal("Testing", services.GetRequiredService<IHostEnvironment>().EnvironmentName);
        Assert.Equal("lithograph_beta_test", db.Database.GetDbConnection().Database);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(ct));
        var profile = new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = OfficeEnvironment.Local };
        var locks = ActivatorUtilities.CreateInstance<LockHelper>(services, profile);
        var runner = ActivatorUtilities.CreateInstance<CommandRunner>(services, locks);
        var accounts = ActivatorUtilities.CreateInstance<AccountAdministration>(services, runner);
        var opening = ActivatorUtilities.CreateInstance<FinancialOpeningWorkflow>(services, runner, locks, profile);
        Task<HashSet<string>> Local() => LocalFinanceAccess.CurrentAsync(db, OfficeEnvironment.Local, id, ct);
        Assert.Empty((await Local()).Intersect(LocalFinancePermissions.Codes));
        var account = new AccountInput("New cash", "cash", "AMD", "0", "2026-10-16", null);
        var key = Guid.NewGuid();
        async Task Blocked()
        {
            var error = await Assert.ThrowsAsync<RequestException>(() => accounts.CreateAsync(actor, account, key, ct));
            Assert.Equal(409, error.StatusCode);
            Assert.Equal("Financial initialization is incomplete.", error.Message);
            db.ChangeTracker.Clear();
            Assert.False(await db.Accounts.AnyAsync(ct));
        }

        await Blocked();
        var empty = example with { Employees = [], Loans = [] };
        var draft = await opening.SaveAsync(actor, new(Guid.NewGuid(), 0, empty), ct);
        Assert.False(draft.LocalConfirmationAllowed);
        var confirm = new ConfirmOpening(Guid.NewGuid(), draft.Revision, true);
        Assert.Equal(403, (await Assert.ThrowsAsync<RequestException>(() => opening.ConfirmAsync(actor, confirm, ct))).StatusCode);
        Assert.Equal("draft", (await opening.ReadAsync(actor, ct)).Stage);
        await Blocked();
        await runner.RunAsync(async (command, token) =>
        {
            await command.AcquireAsync(AccessAdvisoryLocks.Director, token);
            await LocalFinanceAccess.ProvisionAsync(db, command, id, person.Id, token);
        }, ct);
        actor = actor with { Permissions = await Local() };
        Assert.True((await opening.ReadAsync(actor, ct)).LocalConfirmationAllowed);
        var roles = await db.UserRoles.Where(r => r.UserId == id).Select(r => r.RoleId).ToArrayAsync(ct);
        await CreateUserAsync(client, "later-director", roles);
        var laterId = await db.Users.Where(u => u.Id != id).Select(u => u.Id).SingleAsync(ct);
        var later = await access.GetCurrentUserAsync(laterId, ct);
        Assert.Contains(DirectorRole.Name, later.Roles);
        Assert.All(LocalFinancePermissions.Codes, code => Assert.Contains(code, later.Permissions));
        Assert.Empty((await LocalFinanceAccess.CurrentAsync(db, OfficeEnvironment.Local, laterId, ct))
            .Intersect(LocalFinancePermissions.Codes));
        var other = new Caller(laterId, later.Username, later.Permissions.ToHashSet());
        Assert.Equal(403, (await Assert.ThrowsAsync<RequestException>(() => opening.ConfirmAsync(other, confirm, ct))).StatusCode);
        if (includePersonalBalances)
        {
            draft = await opening.SaveAsync(actor, new(Guid.NewGuid(), draft.Revision, example), ct);
            confirm = new(Guid.NewGuid(), draft.Revision, true);
        }
        await Blocked();
        var posted = await opening.ConfirmAsync(actor, confirm, ct);
        Assert.Equal("completed", posted.Stage);
        Assert.Equal(includePersonalBalances ? 800000m : 0m, posted.Totals.LoanPrincipal);
        Assert.False(await db.Movements.AnyAsync(ct));
        Assert.Equal(posted.Revision, (await opening.ConfirmAsync(actor, confirm, ct)).Revision);
        Assert.Equal("New cash", (await accounts.CreateAsync(actor, account, key, ct)).Name);
        await services.GetRequiredService<IEmployeeAdministration>().UpdateAsync(actor, person.Id,
            new(person.FullName, person.Initials, person.AvatarColor, true, null), ct);
        Assert.Equal(403, (await Assert.ThrowsAsync<RequestException>(() => opening.ConfirmAsync(actor, confirm, ct))).StatusCode);
        Assert.Equal("Testing", services.GetRequiredService<IHostEnvironment>().EnvironmentName);
    }

    // P-18 host and target stay Testing. Exercise private setup and local permission resolution
    // as module operations only, without a service, protected resources or machine credentials.
    [Fact]
    public async Task LocalFinanceBinding_RequiresVerifiedPair_AuditsOnce_AndNeverGrantsTestingRoles()
    {
        await fixture.ResetAsync();
        var ct = TestContext.Current.CancellationToken;
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<LithographDbContext>();
        var runner = services.GetRequiredService<ICommandRunner>();
        var access = services.GetRequiredService<AccessService>();
        var people = services.GetRequiredService<IEmployeeAdministration>();
        await access.SetupDirectorAsync(Convert.ToHexString(RandomNumberGenerator.GetBytes(24)), _ =>
        {
            fixture.RequireUnchangedTarget();
            return Task.CompletedTask;
        }, true, ct);
        var id = await db.Users.Select(u => u.Id).SingleAsync(ct);
        var director = await access.GetCurrentUserAsync(id, ct);
        var actor = new Caller(id, director.Username, director.Permissions.ToHashSet());
        Task<HashSet<string>> Local() => LocalFinanceAccess.CurrentAsync(db, OfficeEnvironment.Local, id, ct);
        Task Provision(Guid employee) => runner.RunAsync(async (command, token) =>
        {
            await command.AcquireAsync(AccessAdvisoryLocks.Director, token);
            await LocalFinanceAccess.ProvisionAsync(db, command, id, employee, token);
        }, ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Provision(Guid.NewGuid()));
        var input = new EmployeeWrite("Synthetic reviewer", "SR", "teal", true, id);
        var person = await people.CreateAsync(actor, input, ct);
        Assert.Empty((await Local()).Intersect(LocalFinancePermissions.Codes));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Provision(Guid.NewGuid()));
        await Provision(person.Id);
        await Provision(person.Id);
        db.ChangeTracker.Clear();
        var audit = await db.AccessChanges.SingleAsync(c => c.Action == "user.local_finance_provisioned", ct);
        Assert.Equal(id, audit.ActorUserId);
        Assert.Contains(person.Id.ToString("D"), audit.Summary);
        foreach (var code in LocalFinancePermissions.Codes) Assert.Contains(code, audit.Summary);
        Assert.True((await Local()).SetEquals(director.Permissions.Concat(LocalFinancePermissions.Codes)));
        Assert.Equal(director.Permissions, (await access.GetCurrentUserAsync(id, ct)).Permissions);
        Assert.False(await db.Permissions.AnyAsync(p => LocalFinancePermissions.Codes.Contains(p.Code), ct));
        await people.UpdateAsync(actor, person.Id, input with { UserId = null }, ct);
        Assert.Empty((await Local()).Intersect(LocalFinancePermissions.Codes));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Provision(person.Id));
    }
}
