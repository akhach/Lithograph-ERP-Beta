using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

/// <summary>Cash and bank account amounts for M1a (P-44, P-45). Movements are not posted here.</summary>
public static class AccountRules
{
    public const string Amd = "AMD";

    public const string Cash = "cash";

    public const string Bank = "bank";

    public const string CreateCommand = "finance.create_account";

    public const string Resource = "account";

    /// <summary>Documented for a later posting slice. It is not in the permission catalog in M1a.</summary>
    public const string PostMovementsCode = "finance.post_account_movements";

    /// <summary>Later movements use business date, then this account's posting sequence. The recorded time is audit only.</summary>
    public const string MovementOrder = "business_date, posting_sequence";

    public const int NameMax = 200;

    public const decimal MinimumOpening = 0m;

    public const decimal MaximumOpening = 999_999_999_999m;

    public const decimal MinimumMovement = 1m;

    public const decimal MaximumMovement = 999_999_999_999m;

    public const decimal MaximumBalance = 9_999_999_999_999_999m;

    public const string OpeningAmountMessage =
        "Enter a whole AMD opening amount from 0 through 999,999,999,999. Fractions are not rounded.";

    public const string FutureDateMessage = "Enter an opening date on or before today.";

    public const string CurrencyMessage = "Choose AMD.";

    public const string KindMessage = "Choose cash or bank.";

    public const string NameMessage = "Enter an account name up to 200 characters.";

    public static bool IsKind(string? kind) => kind is Cash or Bank;

    public static bool IsOpeningAmount(decimal amount) =>
        amount == decimal.Truncate(amount) && amount >= MinimumOpening && amount <= MaximumOpening;
}

/// <summary>
/// M1a balance is the opening amount, counted once. A later slice adds signed movements
/// after this amount, in <see cref="AccountRules.MovementOrder"/>, and checks every later balance.
/// </summary>
public static class AccountBalances
{
    public static decimal Current(decimal openingAmount) => openingAmount;
}

/// <summary>One posted account. Its opening amount is not a movement and is not revised in place.</summary>
public sealed class MoneyAccount : IImmutablePosting
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Currency { get; set; } = AccountRules.Amd;

    public decimal OpeningAmount { get; set; }

    public DateOnly OpeningOn { get; set; }

    public Guid? ResponsibleEmployeeId { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
