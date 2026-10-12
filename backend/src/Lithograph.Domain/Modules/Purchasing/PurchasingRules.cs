namespace Lithograph.Domain.Modules.Purchasing;

/// <summary>Supplier quotations and internal rates (A-PUR-10…18). Work-order quantities are not these quantities.</summary>
public static class PurchasingRules
{
    public const string Included = "included";

    public const string Excluded = "excluded";

    public const string Unknown = "unknown";

    public const string QuotationSource = "quotation";

    public const string Machine = "machine";

    public const string Labor = "labor";

    public const int AmountScale = 6;

    public const decimal MaximumAmount = 999_999_999_999.999999m;

    public const int QuantityScale = 6;

    public const decimal MinimumQuantity = 0.000001m;

    public const decimal MaximumQuantity = 999_999_999_999m;

    public const int BasisMax = 80;

    public const int NameMax = 200;

    public const int TextMax = 2000;

    public const string AmountMessage =
        "Enter a positive amount with at most 6 decimal places, up to 999,999,999,999.999999. Extra decimal places are not rounded.";

    public const string QuantityMessage =
        "Enter a quantity from 0.000001 through 999,999,999,999 with at most 6 decimal places. Extra decimal places are not rounded.";

    public static readonly string[] Currencies = ["AMD", "USD", "EUR", "RUB", "GBP", "CNY"];

    public static int Scale(decimal value) => (decimal.GetBits(value)[3] >> 16) & 0x7F;

    public static bool IsAmount(decimal amount) =>
        amount > 0 && amount <= MaximumAmount && Scale(amount) <= AmountScale;

    /// <summary>Quoted batch and range quantities (A-PUR-18). This is not the work-order cap.</summary>
    public static bool IsQuantity(decimal quantity) =>
        quantity >= MinimumQuantity && quantity <= MaximumQuantity && Scale(quantity) <= QuantityScale;

    public static bool IsCurrency(string? value) =>
        value is not null && Array.IndexOf(Currencies, value) >= 0;

    public static bool IsTax(string? value) =>
        value is Included or Excluded or Unknown;

    public static bool IsKind(string? value) =>
        value is Machine or Labor;
}
