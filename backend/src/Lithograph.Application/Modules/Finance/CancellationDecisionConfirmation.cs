using System.Globalization;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;

namespace Lithograph.Application.Modules.Finance;

/// <summary>
/// The opaque confirmation of one server-built cancellation plan.
/// The caller echoes it. The server does not accept the adjustment, the refund, or the receipt list from the client.
/// </summary>
public static class CancellationDecisionConfirmation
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
        decimal retained,
        decimal receivableBefore,
        decimal allocated,
        IReadOnlyList<PlannedRelease> releases) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["ownerKind"] = ownerKind,
            ["ownerId"] = ownerId.ToString("D"),
            ["retained"] = Whole(retained),
            ["receivableBefore"] = Whole(receivableBefore),
            ["allocated"] = Whole(allocated),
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
