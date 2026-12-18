using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class ExpenseAdvanceRules
{
    public const string Command = "finance.record_expense_advance";

    public const string Resource = "expense-advance";

    public const string Purpose = "expense_advance";

    public const string Source = "expense_advance";

    public const string Label = "Expense advance";

    public const string PermissionMessage =
        "Recording an expense advance requires permission to record it, to view accounts, and to view employee money.";

    public const string EmployeeMessage = "Choose an active employee.";

    public const string NotFoundMessage = "This expense advance could not be matched.";

    public const string AgreementMessage = "An expense advance does not match its movement.";

    public const string OverHeldMessage = "This amount is more than the expense advance still held.";
}

public static class ExpenseAdvanceApplicationRules
{
    public const string Command = "finance.apply_expense_advance";

    public const string Resource = "expense-advance-application";

    public const string PermissionMessage =
        "Applying an expense advance requires permission to apply it, to view employee money, and to read the purchase.";

    public const string OverPayableMessage = "This application is more than the amount still owed.";

    public const string NotFoundMessage = "This expense-advance application could not be matched.";
}

public static class ExpenseAdvanceReturnRules
{
    public const string Command = "finance.return_expense_advance";

    public const string Resource = "expense-advance-return";

    public const string Purpose = "expense_advance_return";

    public const string Source = "expense_advance_return";

    public const string Label = "Expense advance return";

    public const string PermissionMessage =
        "Recording returned expense-advance cash requires permission to record it, to view accounts, and to view employee money.";

    public const string NotFoundMessage = "This expense-advance return could not be matched.";

    public const string AgreementMessage = "An expense-advance return does not match its movement.";
}

/// <summary>
/// Company money given to an employee for a purchase. The row is sealed.
/// Applying it and returning unused cash are separate records. This checkpoint does not correct a mistaken entry.
/// </summary>
public sealed class ExpenseAdvance : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid EmployeeId { get; set; }

    public Guid? AccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Serializes applications and cash returns of one expense advance.</summary>
public sealed class ExpenseAdvanceEpoch
{
    public Guid AdvanceId { get; set; }

    public int Epoch { get; set; }
}

/// <summary>One application of an expense advance to one purchase payable. It posts no movement.</summary>
public sealed class ExpenseAdvanceApplication : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AdvanceId { get; set; }

    public Guid PurchaseId { get; set; }

    public Guid ObligationId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Unused company money the employee actually returned. It posts one incoming movement.</summary>
public sealed class ExpenseAdvanceReturn : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid AdvanceId { get; set; }

    public Guid AccountId { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = AccountRules.Amd;

    public DateOnly BusinessOn { get; set; }

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}
