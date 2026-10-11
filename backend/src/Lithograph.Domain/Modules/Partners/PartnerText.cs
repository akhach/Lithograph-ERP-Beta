namespace Lithograph.Domain.Modules.Partners;

public static class PartnerText
{
    public const int NameMax = 200;

    public const int PhoneMax = 80;

    public const int EmailMax = 200;

    public static bool HasControlCharacter(string value) => value.Any(char.IsControl);

    public static bool IsEmailAddress(string value)
    {
        var at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || at >= value.Length - 1)
        {
            return false;
        }

        var domain = value[(at + 1)..];
        return domain[0] != '.'
            && domain[^1] != '.'
            && domain.Contains('.')
            && !domain.Contains("..", StringComparison.Ordinal)
            && !value.Contains(' ');
    }
}
