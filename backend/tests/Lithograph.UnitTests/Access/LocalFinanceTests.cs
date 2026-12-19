using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Lithograph.Infrastructure;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Lithograph.Infrastructure.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lithograph.UnitTests.Access;

public sealed class LocalFinanceTests
{
    [Fact]
    public void BindingIsExplicitIdempotentAndCannotMoveWithRoleOrEmployeeLink()
    {
        var role = new Role { IsSystem = true, NormalizedName = DirectorRole.NormalizedName };
        var owner = new UserAccount { Id = Guid.NewGuid(), IsActive = true };
        var later = new UserAccount { Id = Guid.NewGuid(), IsActive = true };
        owner.RoleAssignments.Add(new() { Role = role });
        later.RoleAssignments.Add(new() { Role = role });
        var employee = new Employee { Id = Guid.NewGuid(), UserId = owner.Id, IsActive = true };
        var other = new Employee { Id = Guid.NewGuid(), UserId = later.Id, IsActive = true };
        var state = new InstallationState { InitializedAt = DateTimeOffset.UtcNow };
        IQueryable<Guid> Matches(UserAccount user, bool bound = true) =>
            LocalFinanceAccess.MatchingEmployees(new[] { state }.AsQueryable(), new[] { owner, later }.AsQueryable(),
                new[] { employee, other }.AsQueryable(), user.Id, bound);

        Assert.Empty(Matches(owner, false));
        Assert.Throws<InvalidOperationException>(() => state.BindLocalFinance(owner.Id, employee.Id));
        state.InitialLocalDirectorId = owner.Id;
        Assert.Equal(employee.Id, Assert.Single(Matches(owner, false)));
        Assert.Empty(Matches(owner));
        Assert.Empty(Matches(later, false));
        Assert.Throws<InvalidOperationException>(() => state.BindLocalFinance(later.Id, other.Id));
        Assert.True(state.BindLocalFinance(owner.Id, employee.Id));
        Assert.False(state.BindLocalFinance(owner.Id, employee.Id));
        Assert.Throws<InvalidOperationException>(() => state.BindLocalFinance(owner.Id, other.Id));
        Assert.Equal(employee.Id, Assert.Single(Matches(owner)));
        Assert.Empty(Matches(later));
        employee.IsActive = false;
        Assert.Empty(Matches(owner));
        employee.IsActive = true;
        other.UserId = owner.Id;
        Assert.Empty(Matches(owner));
        employee.UserId = null;
        Assert.Empty(Matches(owner));
        other.UserId = later.Id;
        employee.UserId = owner.Id;
        owner.IsActive = false;
        Assert.Empty(Matches(owner));
        owner.IsActive = true;
        role.IsSystem = false;
        Assert.Empty(Matches(owner));
    }

    [Fact]
    public void BindingQueryTranslatesWithTheProtectedInstallationAndLiveIdentity()
    {
        var options = new DbContextOptionsBuilder<LithographDbContext>();
        options.UseLithographNpgsql("Host=model-only.invalid;Database=model_only;Username=model");
        using var db = new LithographDbContext(options.Options, Options.Create(new PersistenceOptions()));
        var sql = LocalFinanceAccess.MatchingEmployees(db.InstallationStates, db.Users, db.Employees,
            Guid.NewGuid(), true).ToQueryString();
        Assert.Contains("initial_local_director_id", sql);
        Assert.Contains("local_finance_employee_id", sql);
        Assert.Contains("people.employees", sql);
        Assert.Contains("access.user_roles", sql);
    }

    [Fact]
    public void ExactlyTenPrivateGrantsNeverEnterTheDirectorCatalogOrSurviveIdentityLoss()
    {
        string[] expected = [.. SalaryAccess.Capabilities, BalanceCheckAccess.View, BalanceCheckAccess.Save,
            LoanAccess.View, LoanAccess.Record];
        Assert.Equal(10, expected.Distinct().Count());
        Assert.DoesNotContain(PermissionCatalog.All, p => expected.Contains(p.Code));
        List<string> grants = [PermissionCatalog.ViewAccountsCode, SalaryAccess.View];
        LocalFinanceAccess.ApplyBinding(grants, null);
        Assert.Equal([PermissionCatalog.ViewAccountsCode], grants);
        LocalFinanceAccess.ApplyBinding(grants, Guid.NewGuid());
        Assert.Equal([PermissionCatalog.ViewAccountsCode, .. expected], grants);
        LocalFinanceAccess.ApplyBinding(grants, null);
        Assert.Equal([PermissionCatalog.ViewAccountsCode], grants);
    }

    [Theory]
    [InlineData(OfficeEnvironment.Local, true, false)]
    [InlineData("Testing", true, true)]
    [InlineData(OfficeEnvironment.Name, false, true)]
    [InlineData("Development", false, true)]
    [InlineData("Production", false, true)]
    [InlineData("localoperation", false, true)]
    public void OnlyLocalRequiresACompleteChainFromFirstPosting(string profile, bool supported, bool noChain)
    {
        Assert.Equal(supported, LocalFinanceAccess.SupportsOpening(profile));
        Assert.Equal(noChain, LockHelper.AllowsPosting(profile, null));
        Assert.False(LockHelper.AllowsPosting(profile, false));
        Assert.Equal(supported, LockHelper.AllowsPosting(profile, true));
    }
}
