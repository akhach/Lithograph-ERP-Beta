namespace Lithograph.Domain.Modules.Calculation;

/// <summary>Template lifecycle and field codes. The rules are A-CAL-02, A-CAL-09, A-CAL-12, P-32, and Q-39…Q-41, Q-43.</summary>
public static class CalculationRules
{
    public const int NameMax = 200;

    public const int LabelMax = 200;

    public const int UnitLabelMax = 80;

    public const int ElementLimit = 200;

    public const string Draft = "draft";

    public const string Published = "published";

    public const string Retired = "retired";

    public const string Input = "input";

    public const string Constant = "constant";

    public const string Calculated = "calculated";

    public const string CatalogValue = "catalog_value";

    public const string RateValue = "rate_value";

    public const string Label = "label";

    public const string Section = "section";

    public const string Table = "table";

    public const string TableColumn = "table_column";

    public const string Number = "number";

    public const string Boolean = "boolean";

    public const string SellingPrice = "selling_price";

    public const string EstimatedCost = "estimated_cost";

    public const string SupplierPrice = "supplier_price";

    public const string SupplierQuotation = "supplier_quotation";

    public const string InternalRate = "internal_rate";

    public const string PurchasePrice = "purchase";

    public const string UnitBasis = "unit";

    public const string BatchBasis = "batch";

    public const string MidpointAwayFromZero = "midpoint_away_from_zero";

    public const string AwayFromZero = "away_from_zero";

    public const string TowardZero = "toward_zero";

    public static bool IsValueRole(string role) =>
        role is Input or Constant or Calculated or CatalogValue or RateValue;

    public static bool IsLayoutRole(string role) =>
        role is Label or Section or Table or TableColumn;
}
