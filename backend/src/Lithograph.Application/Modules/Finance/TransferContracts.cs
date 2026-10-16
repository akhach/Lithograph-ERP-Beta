using System.Globalization;
using System.Text.RegularExpressions;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface ITransferAdministration
{
    Task<TransferListResponse> ListAsync(Caller actor, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<TransferResponse> ReadAsync(Caller actor, Guid transferId, CancellationToken cancellationToken = default);

    Task<TransferResponse> CreateAsync(Caller actor, TransferInput input, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<TransferResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw leaves the transfer transaction uncommitted.</summary>
public interface ITransferRecordFault
{
    void AfterOutgoingFlush();

    Task AfterTransferHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoTransferRecordFault : ITransferRecordFault
{
    public void AfterOutgoingFlush()
    {
    }

    public Task AfterTransferHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record TransferInput(
    Guid? SourceAccountId,
    Guid? DestinationAccountId,
    string? Amount,
    string? Currency,
    string? BusinessOn,
    string? Note,
    bool? CompletionDeclared);

public sealed record TransferDraft(
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    DateOnly BusinessOn,
    string? Note,
    bool CompletionDeclared);

public sealed record TransferResponse(
    Guid Id,
    Guid SourceAccountId,
    string SourceAccountName,
    string SourceAccountKind,
    Guid DestinationAccountId,
    string DestinationAccountName,
    string DestinationAccountKind,
    string Amount,
    string Currency,
    string BusinessOn,
    string? Note,
    string Declaration,
    int SourcePostingSequence,
    int DestinationPostingSequence,
    DateTimeOffset RecordedAt,
    string Effect,
    Guid? CorrectionTargetId,
    string? CorrectionTargetKind,
    IReadOnlyList<TransferChainEntry> Chain);

public sealed record TransferChainEntry(
    Guid Id,
    string Action,
    string Reason,
    string Declaration,
    DateTimeOffset RecordedAt,
    Guid? SourceAccountId,
    string? SourceAccountName,
    Guid? DestinationAccountId,
    string? DestinationAccountName,
    string? Amount,
    string? BusinessOn,
    bool Current);

public sealed record TransferListResponse(
    IReadOnlyList<TransferResponse> Transfers,
    int Page,
    int PageSize,
    int TotalCount);

public static class TransferValidation
{
    public static bool CanTransfer(Caller actor) =>
        AccountValidation.CanView(actor) && actor.Permissions.Contains(PermissionCatalog.TransferBetweenAccountsCode);

    public static TransferDraft Normalize(TransferInput input, DateOnly today)
    {
        var source = RequiredAccount(input.SourceAccountId, "sourceAccountId");
        var destination = RequiredAccount(input.DestinationAccountId, "destinationAccountId");
        if (source == destination)
        {
            throw RequestException.Validation("destinationAccountId", TransferRules.SameAccountMessage);
        }

        var amount = ParseAmount(input.Amount);
        var currency = CleanCurrency(input.Currency);
        var businessOn = ParseDate(input.BusinessOn, today);
        var note = CleanNote(input.Note);
        if (input.CompletionDeclared != true)
        {
            throw RequestException.Validation("completionDeclared", TransferRules.ConfirmationMessage);
        }

        return new TransferDraft(source, destination, amount, currency, businessOn, note, true);
    }

    public static string Fingerprint(TransferDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["sourceAccountId"] = draft.SourceAccountId.ToString("D"),
            ["destinationAccountId"] = draft.DestinationAccountId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["currency"] = draft.Currency,
            ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["note"] = draft.Note,
            ["completionDeclared"] = "true",
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, TransferDraft draft) =>
        new(actorUserId, TransferRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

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

    private static string CleanCurrency(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!string.Equals(trimmed, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", AccountRules.CurrencyMessage);
        }

        return AccountRules.Amd;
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

    private static string? CleanNote(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > TransferRules.NoteMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation("note", TransferRules.NoteMessage);
        }

        return trimmed;
    }
}
