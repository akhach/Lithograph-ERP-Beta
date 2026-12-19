using System.Security.Cryptography;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.People;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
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
