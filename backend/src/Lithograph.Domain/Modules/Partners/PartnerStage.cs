namespace Lithograph.Domain.Modules.Partners;

public static class PartnerStage
{
    public const string Potential = "potential";

    public const string Established = "established";

    public static bool IsKnown(string? value) => value is Potential or Established;
}
