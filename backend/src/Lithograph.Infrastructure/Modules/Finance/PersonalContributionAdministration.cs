using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class PersonalContributionAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    IDirectorMembership directors,
    IPersonalContributionFault faults) : IPersonalContributions
{
    public async Task<PersonalContributionResponse> ConfirmAsync(
        Caller actor,
        PersonalContributionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequireKey(idempotencyKey);
        await RequireConfirmAsync(actor, cancellationToken);
        var draft = PersonalContributionValidation.Normalize(input);
        return await runner.RunIdempotentAsync(
            PersonalContributionValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (contributionId, token) => ReadStoredAsync(actor, contributionId, confirm: true, token),
            cancellationToken);
    }

    public async Task<PersonalContributionResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await RequireConfirmAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            PersonalContributionRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource found || found.ResourceType != PersonalContributionRules.Resource)
        {
            throw NotFound();
        }

        return await ReadStoredAsync(actor, found.ResourceId, confirm: true, cancellationToken);
    }

    public Task<PersonalContributionResponse> ReadAsync(
        Caller actor,
        Guid contributionId,
        CancellationToken cancellationToken = default) =>
        ReadStoredAsync(actor, contributionId, confirm: false, cancellationToken);

    public async Task<PersonalContributionEmployeePage> ListEmployeesAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        await RequireConfirmAsync(actor, cancellationToken);
        var list = PurchasingValidation.CleanPage(search, page, pageSize);
        var query = db.Employees.AsNoTracking().Where(employee => employee.IsActive);
        if (list.Pattern is string pattern)
        {
            query = query.Where(employee => EF.Functions.ILike(employee.FullName, pattern, "\\"));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(employee => employee.FullName)
            .ThenBy(employee => employee.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .Select(employee => new PersonalContributionEmployeeOption(employee.Id, employee.FullName))
            .ToListAsync(cancellationToken);
        return new PersonalContributionEmployeePage(items, list.Page, list.PageSize, total);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        PersonalContributionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireConfirmAsync(actor, cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(draft.PurchaseId), cancellationToken);
        var employee = await db.Employees.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == draft.EmployeeId, cancellationToken);
        if (employee is null || !employee.IsActive)
        {
            throw RequestException.Validation("employeeId", PersonalContributionRules.EmployeeMessage);
        }

        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == draft.PurchaseId,
            cancellationToken) ?? throw NotFound();
        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, obligation.Id, cancellationToken);
        if (draft.Amount > payable - applied)
        {
            throw RequestException.Validation("amount", PersonalContributionRules.OverPayableMessage);
        }

        var contributionId = Guid.CreateVersion7();
        var recordedAt = context.UtcNow;
        db.PersonalContributions.Add(new PersonalContribution
        {
            Id = contributionId,
            EmployeeId = employee.Id,
            PurchaseId = draft.PurchaseId,
            ObligationId = obligation.Id,
            Amount = draft.Amount,
            Currency = AccountRules.Amd,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (ExceedsPayable(exception))
        {
            throw RequestException.Validation("amount", PersonalContributionRules.OverPayableMessage);
        }

        faults.AfterContribution();
        db.ApprovedReimbursements.Add(new ApprovedReimbursement
        {
            Id = Guid.CreateVersion7(),
            ContributionId = contributionId,
            EmployeeId = employee.Id,
            Amount = draft.Amount,
            Currency = AccountRules.Amd,
            ActorUserId = actor.UserId,
            RecordedAt = recordedAt,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        return new IdempotencyOutcome(PersonalContributionRules.Resource, contributionId);
    }

    private async Task<PersonalContributionResponse> ReadStoredAsync(
        Caller actor,
        Guid contributionId,
        bool confirm,
        CancellationToken cancellationToken)
    {
        if (confirm)
        {
            await RequireConfirmAsync(actor, cancellationToken);
        }
        else
        {
            await RequireReadAsync(actor, cancellationToken);
        }

        return await runner.ReadSnapshotAsync(
            async token =>
            {
                var contribution = await db.PersonalContributions.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.Id == contributionId, token)
                    ?? throw NotFound();
                var reimbursement = await db.ApprovedReimbursements.AsNoTracking()
                    .SingleOrDefaultAsync(row => row.ContributionId == contribution.Id, token)
                    ?? throw NotFound();
                var payable = await db.ObligationAdjustments.AsNoTracking()
                    .Where(row => row.ObligationId == contribution.ObligationId)
                    .SumAsync(row => (decimal?)row.Delta, token) ?? 0m;
                var applied = await SupplierPayableBalance.AppliedAsync(db, contribution.ObligationId, token);
                var due = await ReimbursementBalances.Query(db)
                    .Where(row => row.EmployeeId == contribution.EmployeeId)
                    .SumAsync(row => (decimal?)(row.Approved - row.Paid), token) ?? 0m;
                return new PersonalContributionResponse(
                    contribution.Id,
                    reimbursement.Id,
                    contribution.EmployeeId,
                    contribution.PurchaseId,
                    AccountValidation.FormatWhole(contribution.Amount),
                    contribution.Currency,
                    AccountValidation.FormatWhole(payable - applied),
                    AccountValidation.FormatWhole(due));
            },
            cancellationToken);
    }

    private async Task RequireConfirmAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null
            || !PersonalContributionValidation.CanConfirm(current)
            || !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private async Task RequireReadAsync(Caller actor, CancellationToken cancellationToken)
    {
        var current = await ReloadAsync(actor, cancellationToken);
        if (current is null || !PersonalContributionValidation.CanRead(current))
        {
            throw Forbidden();
        }
    }

    private async Task<Caller?> ReloadAsync(Caller actor, CancellationToken cancellationToken)
    {
        var active = await db.Users.AsNoTracking().AnyAsync(
            user => user.Id == actor.UserId && user.IsActive,
            cancellationToken);
        if (!active)
        {
            return null;
        }

        var codes = await (
            from userRole in db.UserRoles.AsNoTracking()
            join grant in db.RolePermissions.AsNoTracking() on userRole.RoleId equals grant.RoleId
            join permission in db.Permissions.AsNoTracking() on grant.PermissionId equals permission.Id
            where userRole.UserId == actor.UserId
            select permission.Code).ToListAsync(cancellationToken);
        return new Caller(actor.UserId, actor.Username, codes.ToHashSet(StringComparer.Ordinal));
    }

    private static void RequireKey(Guid idempotencyKey)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }
    }

    private static bool ExceedsPayable(DbUpdateException exception) =>
        exception.GetBaseException().Message.Contains("exceed the payable", StringComparison.OrdinalIgnoreCase);

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, PersonalContributionRules.PermissionMessage, StatusCodes.Status403Forbidden);

    private static RequestException NotFound() =>
        new(ErrorCodes.NotFound, PersonalContributionRules.NotFoundMessage, StatusCodes.Status404NotFound);
}
