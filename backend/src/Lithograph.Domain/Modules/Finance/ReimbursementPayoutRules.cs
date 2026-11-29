namespace Lithograph.Domain.Modules.Finance;

public static class ReimbursementPayoutRules
{
    public const string Purpose = "reimbursement_payout";
    public const string Command = "finance.record_reimbursement_payout";
    public const string OverRemaining = "This payout exceeds the unpaid reimbursement.";
}
