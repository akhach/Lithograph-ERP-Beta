namespace Lithograph.Domain.Modules.Access;

/// <summary>Passwords are not trimmed or case-folded. This is a length rule, not a character-class policy.</summary>
public static class PasswordRules
{
    public const int MinimumLength = 8;

    public const int MaximumLength = 200;

    public static bool IsAcceptable(string? password) =>
        password is not null
        && password.Length >= MinimumLength
        && password.Length <= MaximumLength
        && !string.IsNullOrWhiteSpace(password);
}
