namespace Lithograph.Domain.Modules.Catalog;

/// <summary>Limits and codes for parameter categories. The business rules are A-CAT-01 and A-CAT-03.</summary>
public static class CatalogRules
{
    public const int NameMax = 200;

    public const int UnitMax = 40;

    public const int TextMax = 2000;

    public const int MaxFields = 100;

    public const int MaxChoices = 50;

    public const int MaxCategories = 200;

    public const string Material = "material";

    public const string Service = "service";

    public const string Text = "text";

    public const string Number = "number";

    public const string Choice = "choice";

    public const string Dimensions = "dimensions";

    public const string YesNo = "yes_no";

    public static bool HasUnit(string fieldType) => fieldType is Number or Dimensions;
}
