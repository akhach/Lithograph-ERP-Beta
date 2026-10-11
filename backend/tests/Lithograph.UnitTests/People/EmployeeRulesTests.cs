using Lithograph.Application.Modules.People;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.People;

namespace Lithograph.UnitTests.People;

public sealed class EmployeeRulesTests
{
    [Theory]
    [InlineData("Aram Khachatryan", "AK")]
    [InlineData("Samvel Martirosyan", "SM")]
    [InlineData("Artyom Tsaturyan", "AT")]
    [InlineData("Suren Gasparyan", "SG")]
    [InlineData("  aram   khachatryan ", "AK")]
    [InlineData("Director", "DI")]
    [InlineData("A", "A")]
    public void Initials_AreSuggestedFromTheName(string name, string expected) =>
        Assert.Equal(expected, EmployeeText.SuggestInitials(name));

    [Fact]
    public void CreatingWithALogin_RequiresCreateAndLink()
    {
        var required = EmployeeAccess.Required(null, Sample(userId: Guid.NewGuid()));

        Assert.Equal([PermissionCatalog.CreateEmployees.Code, PermissionCatalog.LinkLogin.Code], required);
    }

    [Fact]
    public void EditingName_DoesNotRequireDeactivateOrLink()
    {
        var current = Sample(userId: null);
        var next = current with { FullName = "Aram Khachatryan" };

        Assert.Equal([PermissionCatalog.EditEmployees.Code], EmployeeAccess.Required(current, next));
    }

    [Fact]
    public void ChangingActiveState_RequiresOnlyDeactivate()
    {
        var current = Sample(userId: null);
        var next = current with { IsActive = false };

        Assert.Equal([PermissionCatalog.DeactivateEmployees.Code], EmployeeAccess.Required(current, next));
    }

    [Fact]
    public void UnchangedEmployee_RequiresNoPermission()
    {
        var current = Sample(userId: null);

        Assert.Empty(EmployeeAccess.Required(current, current));
    }

    [Fact]
    public void AvatarColors_IncludeTheFourNamedColors()
    {
        Assert.Contains("orange", AvatarColors.Allowed);
        Assert.Contains("violet", AvatarColors.Allowed);
        Assert.Contains("teal", AvatarColors.Allowed);
        Assert.Contains("pink", AvatarColors.Allowed);
        Assert.False(AvatarColors.IsAllowed("#FFFFFF"));
    }

    private static EmployeeState Sample(Guid? userId) =>
        new("Example Person", "EP", "orange", true, userId);
}
