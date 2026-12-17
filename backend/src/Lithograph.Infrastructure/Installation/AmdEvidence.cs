namespace Lithograph.Infrastructure.Installation;

// Independent observations from fresh authorized sessions, not a new
// financial projection or a route around the application's permissions.
internal sealed record AmdEvidence(string Point, string Customer, string Order, string Title, string WorkStatus,
    string ArtworkSha256, string Receipt, int Received, int ReceiptAllocated, int Unapplied, int CustomerDue,
    string Purchase, int Payable, int CostAllocated, int Paid, int Liability, int ActualCost,
    string Account, int Opening, int PaymentMovement, int ReceiptMovement, int Balance)
{
    public override string ToString() => nameof(AmdEvidence);

    internal void Compare(AmdEvidence restored, string point, byte[] download)
    {
        OfficePlan.Require(this == restored && Point == point && OfficePlan.Digest(point)
            && download.Length > 0 && ArtworkSha256 == OfficePlan.Hash(download)
            && !new[] { Customer, Order, Title, WorkStatus, Receipt, Purchase, Account }.Any(string.IsNullOrWhiteSpace)
            && Received == 150_000 && ReceiptAllocated == Received && Unapplied == 0 && CustomerDue == 0
            && Payable == 100_000 && CostAllocated == Payable && ActualCost == Payable
            && Paid == 60_000 && Liability == Payable - Paid && Opening == 60_000
            && PaymentMovement == -Paid && ReceiptMovement == Received
            && Balance == Opening + PaymentMovement + ReceiptMovement);
    }
}
