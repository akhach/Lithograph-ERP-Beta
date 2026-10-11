using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;

namespace Lithograph.UnitTests.Access;

public sealed class AccessAdministrationRulesTests
{
    [Theory]
    [InlineData(1, false, false, true)]
    [InlineData(0, true, true, true)]
    [InlineData(0, false, true, false)]
    [InlineData(0, true, false, false)]
    [InlineData(0, false, false, false)]
    public void LastDirector_StaysUsable(int others, bool active, bool hasDirectorRole, bool kept)
    {
        Assert.Equal(kept, DirectorProtection.KeepsAUsableDirector(others, active, hasDirectorRole));
    }

    [Fact]
    public void Grant_RejectsAPermissionTheActorDoesNotHold()
    {
        var actor = new HashSet<string>([PermissionCatalog.AdministerUsers.Code], StringComparer.Ordinal);
        var missing = AssignmentGuard.NotHeld(actor, [PermissionCatalog.AdministerUsers.Code, PermissionCatalog.ViewSellingPrice.Code]);

        Assert.Equal([PermissionCatalog.ViewSellingPrice.Code], missing);
    }

    [Fact]
    public void Projection_OmitsAFieldAndADerivedValueWithoutEveryClass()
    {
        var sellingOnly = new HashSet<string>([PermissionCatalog.ViewSellingPrice.Code], StringComparer.Ordinal);

        Assert.Equal(12m, FieldProjection.Value(sellingOnly, 12m, "selling_price"));
        Assert.Null(FieldProjection.Value(sellingOnly, 4m, "estimated_cost"));
        Assert.Null(FieldProjection.Value(sellingOnly, 8m, "selling_price", "estimated_cost"));

        var both = new HashSet<string>(
            [PermissionCatalog.ViewSellingPrice.Code, PermissionCatalog.ViewEstimatedCost.Code],
            StringComparer.Ordinal);
        Assert.Equal(8m, FieldProjection.Value(both, 8m, "selling_price", "estimated_cost"));
    }

    [Fact]
    public void SortGuard_RejectsAHiddenField()
    {
        var sellingOnly = new HashSet<string>([PermissionCatalog.ViewSellingPrice.Code], StringComparer.Ordinal);

        FieldQueryGuard.RejectHidden(sellingOnly, "sellingPrice", "selling_price");
        var error = Assert.Throws<RequestException>(() => FieldQueryGuard.RejectHidden(sellingOnly, "estimatedCost", "estimated_cost"));

        Assert.Equal(ErrorCodes.Forbidden, error.Code);
        Assert.Equal(403, error.StatusCode);
    }

    [Fact]
    public void Catalog_MarksAdministrationAsEnforced_AndLeavesFeaturePermissionsUnused()
    {
        Assert.True(PermissionCatalog.AdministerUsers.Enforced);
        Assert.True(PermissionCatalog.AdministerRoles.Enforced);
        Assert.True(PermissionCatalog.ViewEmployees.Enforced);
        Assert.True(PermissionCatalog.CreateEmployees.Enforced);
        Assert.True(PermissionCatalog.EditEmployees.Enforced);
        Assert.True(PermissionCatalog.DeactivateEmployees.Enforced);
        Assert.True(PermissionCatalog.LinkLogin.Enforced);
        Assert.True(PermissionCatalog.ViewCompanySettings.Enforced);
        Assert.True(PermissionCatalog.EditCompanySettings.Enforced);
        Assert.True(PermissionCatalog.UploadFiles.Enforced);
        Assert.True(PermissionCatalog.ViewPartners.Enforced);
        Assert.True(PermissionCatalog.CreatePartners.Enforced);
        Assert.True(PermissionCatalog.EditPartners.Enforced);
        Assert.True(PermissionCatalog.DeactivatePartners.Enforced);
        Assert.True(PermissionCatalog.ViewWork.Enforced);
        Assert.True(PermissionCatalog.CreateWork.Enforced);
        Assert.True(PermissionCatalog.EditWork.Enforced);
        Assert.True(PermissionCatalog.FinishWork.Enforced);
        Assert.True(PermissionCatalog.ReopenWork.Enforced);
        Assert.True(PermissionCatalog.CancelWork.Enforced);
        Assert.True(PermissionCatalog.ManageOrderTypes.Enforced);
        Assert.False(PermissionCatalog.ViewSellingPrice.Enforced);
        Assert.False(PermissionCatalog.UseCalculator.Enforced);
        Assert.Equal("Awaiting the selling-price screens. Not enforced yet.", PermissionCatalog.ViewSellingPrice.Description);
        Assert.Equal("Awaiting the calculator. Not enforced yet.", PermissionCatalog.UseCalculator.Description);
        Assert.All(
            PermissionCatalog.All.Where(definition => !definition.Enforced && definition.Code is not "sales.view_selling_price" and not "calculation.use"),
            definition => Assert.Equal("Not used by a screen yet.", definition.Description));
    }
}
