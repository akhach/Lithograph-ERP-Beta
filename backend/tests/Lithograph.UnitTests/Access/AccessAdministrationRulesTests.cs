using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;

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
        Assert.True(PermissionCatalog.ViewParameters.Enforced);
        Assert.True(PermissionCatalog.ManageParameters.Enforced);
        Assert.True(PermissionCatalog.ViewSupplierPrices.Enforced);
        Assert.True(PermissionCatalog.ManageSupplierPrices.Enforced);
        Assert.True(PermissionCatalog.ViewActualCost.Enforced);
        Assert.True(PermissionCatalog.RecordPurchases.Enforced);
        Assert.True(PermissionCatalog.ViewAccounts.Enforced);
        Assert.True(PermissionCatalog.ManageAccounts.Enforced);
        Assert.Equal(PermissionCatalog.ViewAccountsCode, PermissionCatalog.ViewAccounts.Code);
        Assert.Equal(PermissionCatalog.ManageAccountsCode, PermissionCatalog.ManageAccounts.Code);
        Assert.DoesNotContain(PermissionCatalog.All, definition => definition.Code == AccountRules.PostMovementsCode);
        Assert.True(PermissionCatalog.TransferBetweenAccounts.Enforced);
        Assert.Equal(PermissionCatalog.TransferBetweenAccountsCode, PermissionCatalog.TransferBetweenAccounts.Code);
        Assert.True(PermissionCatalog.AllocatePurchaseCosts.Enforced);
        Assert.Equal(
            "Allocate a purchase's actual cost to an order, a project, or company overhead. This does not record a purchase, confirm tax, change a payable, or record a payment.",
            PermissionCatalog.AllocatePurchaseCosts.Description);
        Assert.True(PermissionCatalog.DesignTemplates.Enforced);
        Assert.True(PermissionCatalog.PublishTemplates.Enforced);
        Assert.False(PermissionCatalog.ViewSellingPrice.Enforced);
        Assert.True(PermissionCatalog.UseCalculator.Enforced);
        Assert.False(PermissionCatalog.AgreePrice.Enforced);
        Assert.Equal("Shows agreed customer prices. It does not approve a price.", PermissionCatalog.ViewSellingPrice.Description);
        Assert.Equal("Calculate from a published template. This does not show estimated costs or supplier prices, and it does not approve a customer price.", PermissionCatalog.UseCalculator.Description);
        Assert.Equal("Director role only. Other roles cannot hold this permission.", PermissionCatalog.AgreePrice.Description);
        Assert.All(
            PermissionCatalog.All.Where(definition => !definition.Enforced
                && definition.Code is not "sales.view_selling_price"
                and not "sales.agree_price"
                and not "purchasing.view_supplier_prices"),
            definition => Assert.Equal("Not used by a screen yet.", definition.Description));
    }
}
