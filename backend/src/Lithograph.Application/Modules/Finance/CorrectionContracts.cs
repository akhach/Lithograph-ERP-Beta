using System.Globalization;
using System.Text.RegularExpressions;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface ICorrectionAdministration
{
    Task<CorrectionResponse> CreateAsync(
        Caller actor,
        CorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<CorrectionResponse> ReadAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken = default);

    Task<CorrectionResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw leaves the correction transaction uncommitted.</summary>
public interface ICorrectionRecordFault
{
    void AfterOffsetFlush();

    Task AfterCorrectionHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoCorrectionRecordFault : ICorrectionRecordFault
{
    public void AfterOffsetFlush()
    {
    }

    public Task AfterCorrectionHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record CorrectionInput(
    Guid? TargetTransferId,
    Guid? TargetCorrectionId,
    string? Action,
    Guid? SourceAccountId,
    Guid? DestinationAccountId,
    string? Amount,
    string? BusinessOn,
    string? Reason,
    bool? CorrectionDeclared);

public sealed record CorrectionDraft(
    Guid? TargetTransferId,
    Guid? TargetCorrectionId,
    string Action,
    Guid? SourceAccountId,
    Guid? DestinationAccountId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string Reason);

public sealed record CorrectionAccount(Guid Id, string Name, string Kind);

public sealed record CorrectionResponse(
    Guid Id,
    string Action,
    Guid? TargetTransferId,
    Guid? TargetCorrectionId,
    Guid RootTransferId,
    string Reason,
    string Declaration,
    DateTimeOffset RecordedAt,
    Guid? SourceAccountId,
    string? SourceAccountName,
    string? SourceAccountKind,
    Guid? DestinationAccountId,
    string? DestinationAccountName,
    string? DestinationAccountKind,
    string? Amount,
    string? BusinessOn,
    string Effect,
    IReadOnlyList<CorrectionAccount> AffectedAccounts);

public static class CorrectionValidation
{
    public static CorrectionDraft Normalize(CorrectionInput input, DateOnly today)
    {
        var targetTransferId = OptionalAccount(input.TargetTransferId);
        var targetCorrectionId = OptionalAccount(input.TargetCorrectionId);
        if ((targetTransferId is null && targetCorrectionId is null) || (targetTransferId is not null && targetCorrectionId is not null))
        {
            throw RequestException.Validation("targetTransferId", CorrectionRules.TargetMessage);
        }

        var action = input.Action?.Trim() ?? string.Empty;
        if (action is not (CorrectionRules.Void or CorrectionRules.Replace))
        {
            throw RequestException.Validation("action", CorrectionRules.ActionMessage);
        }

        var reason = CleanReason(input.Reason);
        if (input.CorrectionDeclared != true)
        {
            throw RequestException.Validation("correctionDeclared", CorrectionRules.ConfirmationMessage);
        }

        if (action == CorrectionRules.Void)
        {
            if (input.SourceAccountId is not null
                || input.DestinationAccountId is not null
                || !string.IsNullOrWhiteSpace(input.Amount)
                || !string.IsNullOrWhiteSpace(input.BusinessOn))
            {
                throw RequestException.Validation("action", "A void has no replacement facts.");
            }

            return new CorrectionDraft(targetTransferId, targetCorrectionId, action, null, null, null, null, reason);
        }

        var source = RequiredAccount(input.SourceAccountId, "sourceAccountId");
        var destination = RequiredAccount(input.DestinationAccountId, "destinationAccountId");
        if (source == destination)
        {
            throw RequestException.Validation("destinationAccountId", TransferRules.SameAccountMessage);
        }

        return new CorrectionDraft(
            targetTransferId,
            targetCorrectionId,
            action,
            source,
            destination,
            ParseAmount(input.Amount),
            ParseDate(input.BusinessOn, today),
            reason);
    }

    public static string Fingerprint(CorrectionDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["targetTransferId"] = draft.TargetTransferId?.ToString("D"),
            ["targetCorrectionId"] = draft.TargetCorrectionId?.ToString("D"),
            ["action"] = draft.Action,
            ["sourceAccountId"] = draft.SourceAccountId?.ToString("D"),
            ["destinationAccountId"] = draft.DestinationAccountId?.ToString("D"),
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reason"] = draft.Reason,
            ["declaration"] = CorrectionRules.Declaration,
            ["correctionDeclared"] = "true",
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, CorrectionDraft draft) =>
        new(actorUserId, CorrectionRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    private static Guid? OptionalAccount(Guid? value) => value is Guid id && id != Guid.Empty ? id : null;

    private static Guid RequiredAccount(Guid? value, string field)
    {
        if (value is not Guid id || id == Guid.Empty)
        {
            throw RequestException.Validation(field, TransferRules.AccountMessage);
        }

        return id;
    }

    private static decimal ParseAmount(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!Regex.IsMatch(trimmed, @"^[1-9]\d{0,11}$")
            || !decimal.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            || !TransferRules.IsMovementAmount(amount))
        {
            throw RequestException.Validation("amount", TransferRules.AmountMessage);
        }

        return amount;
    }

    private static DateOnly ParseDate(string? text, DateOnly today)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (!DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw RequestException.Validation("businessOn", TransferRules.DateMessage);
        }

        if (date > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        return date;
    }

    private static string CleanReason(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length is < 1 or > CorrectionRules.ReasonMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation("reason", CorrectionRules.ReasonMessage);
        }

        return trimmed;
    }
}
