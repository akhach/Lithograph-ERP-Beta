using System.Globalization;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;

namespace Lithograph.Application.Modules.Finance;

/// <summary>
/// The opaque confirmation of one server-built release plan (A-PRC-20).
/// The caller echoes it. Amounts, order, and the customer are not accepted from the client.
/// </summary>
public static class CreditConfirmation
{
    public const string Order = "order";

    public const string Project = "project";

    public static string? Clean(string? confirmation)
    {
        if (string.IsNullOrWhiteSpace(confirmation))
        {
            return null;
        }

        return confirmation.Trim();
    }

    public static string Token(
        string ownerKind,
        Guid ownerId,
        int expectedSequence,
        int expectedVersion,
        decimal proposedAmount,
        string taxTreatment,
        string? rawReason,
        Guid? calculationResultId,
        string? outputFieldId,
        Guid? customerCompanyId,
        Guid? customerContactId,
        decimal currentAmount,
        decimal receivableTotal,
        decimal allocatedAmount,
        decimal excess,
        IReadOnlyList<PlannedRelease> releases) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["ownerKind"] = ownerKind,
            ["ownerId"] = ownerId.ToString("D"),
            ["expectedSequence"] = expectedSequence.ToString(CultureInfo.InvariantCulture),
            ["expectedVersion"] = expectedVersion.ToString(CultureInfo.InvariantCulture),
            ["amount"] = Whole(proposedAmount),
            ["taxTreatment"] = taxTreatment,
            ["reason"] = rawReason,
            ["calculationResultId"] = calculationResultId?.ToString("D"),
            ["outputFieldId"] = outputFieldId,
            ["customerCompanyId"] = customerCompanyId?.ToString("D"),
            ["customerContactId"] = customerContactId?.ToString("D"),
            ["currentAmount"] = Whole(currentAmount),
            ["receivableTotal"] = Whole(receivableTotal),
            ["allocatedAmount"] = Whole(allocatedAmount),
            ["excessAmount"] = Whole(excess),
            ["releases"] = string.Join(
                ";",
                releases.Select(release => string.Join(
                    ":",
                    release.ReceiptId.ToString("D"),
                    Whole(release.Amount),
                    release.NewestPostingSequence.ToString(CultureInfo.InvariantCulture)))),
        });

    private static string Whole(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);
}
