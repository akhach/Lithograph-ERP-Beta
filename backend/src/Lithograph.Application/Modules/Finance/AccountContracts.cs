using Lithograph.Application.Modules.Access;
using Lithograph.Application.Platform;

namespace Lithograph.Application.Modules.Finance;

public interface IAccountAdministration
{
    Task<AccountListResponse> ListAsync(Caller actor, string? search, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<AccountResponse> ReadAsync(Caller actor, Guid accountId, CancellationToken cancellationToken = default);

    Task<AccountResponse> CreateAsync(Caller actor, AccountInput input, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<AccountResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default);

    Task<AccountHistoryResponse> HistoryAsync(Caller actor, Guid accountId, int page, int pageSize, CancellationToken cancellationToken = default);
}

/// <summary>A test seam. Production does nothing. A throw leaves the account transaction uncommitted.</summary>
public interface IAccountCreateFault
{
    void AfterAccountFlush();

    Task AfterAccountHeldAsync(CancellationToken cancellationToken);
}

public sealed class NoAccountCreateFault : IAccountCreateFault
{
    public void AfterAccountFlush()
    {
    }

    public Task AfterAccountHeldAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>A test seam inside an account-list snapshot. Production does nothing.</summary>
public interface IAccountReadFault
{
    Task AfterAccountListCountAsync(CancellationToken cancellationToken);
}

public sealed class NoAccountReadFault : IAccountReadFault
{
    public Task AfterAccountListCountAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record AccountInput(
    string? Name,
    string? Kind,
    string? Currency,
    string? OpeningAmount,
    string? OpeningOn,
    Guid? ResponsibleEmployeeId);

public sealed record AccountEmployeeResponse(
    Guid Id,
    string FullName,
    string Initials,
    string AvatarColor,
    bool IsActive);

public sealed record AccountResponse(
    Guid Id,
    string Name,
    string Kind,
    string Currency,
    string OpeningAmount,
    string OpeningOn,
    string Balance,
    DateTimeOffset RecordedAt,
    AccountEmployeeResponse? ResponsibleEmployee);

public sealed record AccountListResponse(
    IReadOnlyList<AccountResponse> Accounts,
    string Currency,
    string BalanceTotal,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record AccountHistoryEntry(
    Guid Id,
    Guid? TransferId,
    string Direction,
    string Label,
    string Amount,
    string Currency,
    string BusinessOn,
    int PostingSequence,
    Guid? CounterpartyAccountId,
    string? CounterpartyAccountName,
    string BalanceAfter);

public sealed record AccountHistoryResponse(
    Guid AccountId,
    string OpeningAmount,
    string OpeningOn,
    string Balance,
    string Currency,
    IReadOnlyList<AccountHistoryEntry> Entries,
    int Page,
    int PageSize,
    int TotalCount);
