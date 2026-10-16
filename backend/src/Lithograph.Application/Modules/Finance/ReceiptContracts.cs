using System.Globalization;
using System.Text.RegularExpressions;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface IReceiptAdministration
{
    Task<ReceiptListResponse> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<ReceiptResponse> ReadAsync(Caller actor, Guid receiptId, CancellationToken cancellationToken = default);

    Task<ReceiptResponse> CreateAsync(Caller actor, ReceiptInput input, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<ReceiptResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<ReceiptCustomerListResponse> SearchCustomersAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<ReceiptCorrectionResponse> CorrectAsync(Caller actor, ReceiptCorrectionInput input, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<ReceiptCorrectionResponse> ReadCorrectionAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken = default);

    Task<ReceiptCorrectionResponse> ResolveCorrectionAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw leaves the receipt transaction uncommitted.</summary>
public interface IReceiptRecordFault
{
    void AfterReceiptFlush();

    void AfterMovementFlush();

    void AfterCorrectionFlush();

    void AfterCorrectionOffsetFlush();

    Task AfterReceiptHeldAsync(CancellationToken cancellationToken);

    Task AfterCorrectionHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoReceiptRecordFault : IReceiptRecordFault
{
    public void AfterReceiptFlush()
    {
    }

    public void AfterMovementFlush()
    {
    }

    public void AfterCorrectionFlush()
    {
    }

    public void AfterCorrectionOffsetFlush()
    {
    }

    public Task AfterReceiptHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task AfterCorrectionHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record ReceiptInput(
    Guid? AccountId,
    string? CustomerKind,
    Guid? CustomerId,
    string? Amount,
    string? Currency,
    string? BusinessOn,
    string? Note,
    bool? ReceiptDeclared);

public sealed record ReceiptDraft(
    Guid AccountId,
    string CustomerKind,
    Guid CustomerId,
    decimal Amount,
    string Currency,
    DateOnly BusinessOn,
    string? Note);

public sealed record ReceiptChainEntry(
    Guid ReceiptId,
    Guid? AccountId,
    string? AccountName,
    string? Amount,
    string? BusinessOn,
    string State,
    Guid? CorrectionId,
    string? Action);

public sealed record ReceiptResponse(
    Guid Id,
    Guid? AccountId,
    string? AccountName,
    string? CustomerKind,
    Guid? CustomerId,
    string? CustomerName,
    bool? CustomerIsActive,
    string? Amount,
    string? Currency,
    string? BusinessOn,
    string? Note,
    string? Effect,
    string? UnappliedAmount,
    string? Declaration,
    bool? IsCurrent,
    string? State,
    int? PostingSequence,
    DateTimeOffset? RecordedAt,
    IReadOnlyList<ReceiptChainEntry>? Chain);

public sealed record ReceiptListResponse(
    IReadOnlyList<ReceiptResponse> Receipts,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReceiptCustomerItem(string Kind, Guid Id, string Name, bool IsActive);

public sealed record ReceiptCustomerListResponse(
    IReadOnlyList<ReceiptCustomerItem> Customers,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ReceiptCorrectionInput(
    Guid? TargetReceiptId,
    string? Action,
    Guid? AccountId,
    string? CustomerKind,
    Guid? CustomerId,
    string? Amount,
    string? BusinessOn,
    string? Note,
    string? Reason,
    bool? CorrectionDeclared);

public sealed record ReceiptCorrectionDraft(
    Guid TargetReceiptId,
    string Action,
    Guid? AccountId,
    string? CustomerKind,
    Guid? CustomerId,
    decimal? Amount,
    DateOnly? BusinessOn,
    string? Note,
    string Reason);

public sealed record ReceiptCorrectionResponse(
    Guid Id,
    Guid TargetReceiptId,
    string Action,
    string? Reason,
    string Declaration,
    Guid? ReplacementReceiptId,
    Guid? ReplacementAccountId,
    string? ReplacementAccountName,
    string? ReplacementCustomerKind,
    Guid? ReplacementCustomerId,
    string? ReplacementCustomerName,
    string? ReplacementAmount,
    string? ReplacementBusinessOn,
    string? ReplacementNote,
    DateTimeOffset RecordedAt);

public static class ReceiptValidation
{
    public static bool CanRecord(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.RecordCustomerReceiptsCode)
        && AccountValidation.CanView(actor)
        && actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoneyCode);

    public static bool CanSeeAccounts(Caller actor) => AccountValidation.CanView(actor);

    public static bool CanSeeCustomer(Caller actor) =>
        actor.Permissions.Contains(PermissionCatalog.ViewCustomerMoneyCode);

    public static ReceiptDraft Normalize(ReceiptInput input, DateOnly today)
    {
        var accountId = RequiredId(input.AccountId, "accountId", ReceiptRules.AccountMessage);
        var (kind, customerId) = RequiredCustomer(input.CustomerKind, input.CustomerId);
        var amount = ParseAmount(input.Amount);
        var currency = CleanCurrency(input.Currency);
        var businessOn = ParseDate(input.BusinessOn, today);
        var note = CleanNote(input.Note);
        if (input.ReceiptDeclared != true)
        {
            throw RequestException.Validation("receiptDeclared", ReceiptRules.ConfirmationMessage);
        }

        return new ReceiptDraft(accountId, kind, customerId, amount, currency, businessOn, note);
    }

    public static string Fingerprint(ReceiptDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = draft.AccountId.ToString("D"),
            ["customerKind"] = draft.CustomerKind,
            ["customerId"] = draft.CustomerId.ToString("D"),
            ["amount"] = AccountValidation.FormatWhole(draft.Amount),
            ["currency"] = draft.Currency,
            ["businessOn"] = draft.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["note"] = draft.Note,
            ["declaration"] = ReceiptRules.Declaration,
            ["receiptDeclared"] = "true",
        });

    public static IdempotencyScope Scope(Guid actorUserId, Guid idempotencyKey, ReceiptDraft draft) =>
        new(actorUserId, ReceiptRules.Command, idempotencyKey, Fingerprint(draft), IdempotencyRecord.Financial);

    public static ReceiptCorrectionDraft NormalizeCorrection(ReceiptCorrectionInput input, DateOnly today)
    {
        var targetId = RequiredId(input.TargetReceiptId, "targetReceiptId", CorrectionRules.TargetMessage);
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
            if (input.AccountId is not null
                || !string.IsNullOrWhiteSpace(input.CustomerKind)
                || input.CustomerId is not null
                || !string.IsNullOrWhiteSpace(input.Amount)
                || !string.IsNullOrWhiteSpace(input.BusinessOn)
                || !string.IsNullOrWhiteSpace(input.Note))
            {
                throw RequestException.Validation("action", "A void has no replacement facts.");
            }

            return new ReceiptCorrectionDraft(targetId, action, null, null, null, null, null, null, reason);
        }

        var accountId = RequiredId(input.AccountId, "accountId", ReceiptRules.AccountMessage);
        var (kind, customerId) = RequiredCustomer(input.CustomerKind, input.CustomerId);
        return new ReceiptCorrectionDraft(
            targetId,
            action,
            accountId,
            kind,
            customerId,
            ParseAmount(input.Amount),
            ParseDate(input.BusinessOn, today),
            CleanNote(input.Note),
            reason);
    }

    public static string CorrectionFingerprint(ReceiptCorrectionDraft draft) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["targetReceiptId"] = draft.TargetReceiptId.ToString("D"),
            ["action"] = draft.Action,
            ["accountId"] = draft.AccountId?.ToString("D"),
            ["customerKind"] = draft.CustomerKind,
            ["customerId"] = draft.CustomerId?.ToString("D"),
            ["amount"] = draft.Amount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            ["businessOn"] = draft.BusinessOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["note"] = draft.Note,
            ["reason"] = draft.Reason,
            ["declaration"] = CorrectionRules.Declaration,
            ["correctionDeclared"] = "true",
        });

    public static IdempotencyScope CorrectionScope(Guid actorUserId, Guid idempotencyKey, ReceiptCorrectionDraft draft) =>
        new(actorUserId, ReceiptCorrectionRules.Command, idempotencyKey, CorrectionFingerprint(draft), IdempotencyRecord.Financial);

    private static Guid RequiredId(Guid? value, string field, string message)
    {
        if (value is not Guid id || id == Guid.Empty)
        {
            throw RequestException.Validation(field, message);
        }

        return id;
    }

    private static (string Kind, Guid Id) RequiredCustomer(string? kind, Guid? customerId)
    {
        var code = kind?.Trim() ?? string.Empty;
        if (customerId is not Guid id || id == Guid.Empty || code is not ("company" or "contact"))
        {
            throw RequestException.Validation("customerId", ReceiptRules.CustomerMessage);
        }

        return (code, id);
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
        if (trimmed.Length > ReceiptRules.NoteMax || trimmed.Any(char.IsControl))
        {
            throw RequestException.Validation("note", TransferRules.NoteMessage);
        }

        return trimmed;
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
