using Lithograph.Domain.Modules;

namespace Lithograph.Domain.Modules.Finance;

public static class CorrectionRules
{
    public const string Command = "finance.correct_immediate_transfer";

    public const string Resource = "transfer-correction";

    public const string Purpose = "transfer_correction";

    public const string Void = "void";

    public const string Replace = "replace";

    public const string OffsetSource = "offset_source";

    public const string OffsetDestination = "offset_destination";

    public const string ReplacementSource = "replacement_source";

    public const string ReplacementDestination = "replacement_destination";

    public const string Declaration =
        "This corrects a recording mistake. It does not mean the money moved again.";

    public const int ReasonMax = 500;

    public const string ReasonMessage = "Enter a reason up to 500 characters.";

    public const string ConfirmationMessage =
        "Confirm that this corrects a recording mistake and does not mean the money moved again.";

    public const string ActionMessage = "Choose void or replace.";

    public const string TargetMessage = "Choose the current transfer record.";

    public const string StaleTargetMessage = "Only the current record can be corrected, and only once.";

    public const string VoidTargetMessage = "A voided record cannot be corrected.";

    public const string NotFoundMessage = "This correction could not be matched.";

    public static bool IsReplacementRole(string? legRole) =>
        legRole is ReplacementSource or ReplacementDestination;
}

/// <summary>One immutable correction of an immediate transfer record. It does not record a new movement of money.</summary>
public sealed class TransferCorrection : IImmutablePosting
{
    public Guid Id { get; set; }

    public Guid? TargetTransferId { get; set; }

    public Guid? TargetCorrectionId { get; set; }

    public string Action { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public string Declaration { get; set; } = CorrectionRules.Declaration;

    public Guid ActorUserId { get; set; }

    public Guid IdempotencyKey { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    public Guid? ReplacementSourceAccountId { get; set; }

    public Guid? ReplacementDestinationAccountId { get; set; }

    public decimal? ReplacementAmount { get; set; }

    public DateOnly? ReplacementBusinessOn { get; set; }
}
