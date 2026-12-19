namespace Lithograph.Domain.Modules.Finance;

// A-DEP-75. Fixed, not derived from future additions to any catalog or role.
public static class LocalFinancePermissions
{
    public static IReadOnlyList<string> Codes { get; } =
    [
        SalaryAccess.View, SalaryAccess.Prepare, SalaryAccess.Approve, SalaryAccess.RecordPayment,
        SalaryAccess.RecordAdvance, SalaryAccess.ApplyAdvance, BalanceCheckAccess.View, BalanceCheckAccess.Save,
        LoanAccess.View, LoanAccess.Record,
    ];
}
