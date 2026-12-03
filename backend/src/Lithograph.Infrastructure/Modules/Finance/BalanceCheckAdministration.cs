using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Platform;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using static Lithograph.Application.Modules.Finance.AccountValidation;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class BalanceCheckAdministration(LithographDbContext db, ICommandRunner runner, TimeProvider clock,
    IHostEnvironment environment) : IBalanceChecks
{
    private const string Command = "finance.save_balance_check";
    private const string Resource = "balance_check";
    private const int PageSize = 50;

    public Task<BalanceReview> PreviewAsync(Caller actor, Guid accountId, PreviewBalanceCheck request, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, false, token);
            var account = await Account(accountId, token);
            var observed = ParseAmount(request.Observed, "observed");
            await ValidateObservation(account, request.Cutoff, observed, token);
            var ledger = await Ledger(account, request.Cutoff, token);
            return new BalanceReview(accountId, request.Cutoff, account.Currency, FormatWhole(observed), FormatWhole(ledger),
                FormatWhole(observed - ledger), Fingerprint(accountId, request.Cutoff, observed, ledger));
        }, ct);

    public async Task<SavedObservation> SaveAsync(Caller actor, Guid accountId, SaveBalanceCheck request, CancellationToken ct)
    {
        await RequireAccess(actor, true, ct);
        if (request.IdempotencyKey == Guid.Empty)
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        var observed = ParseAmount(request.Observed, "observed");
        var reviewed = ParseAmount(request.ReviewedLedger, "reviewedLedger");
        var fingerprint = Fingerprint(accountId, request.Cutoff, observed, reviewed);
        if (request.ReviewToken != fingerprint)
            throw RequestException.Validation("reviewToken", "Preview these figures before saving.");

        var scope = new IdempotencyScope(actor.UserId, Command, request.IdempotencyKey, fingerprint, IdempotencyRecord.Financial);
        return await runner.RunIdempotentAsync(scope, async (ctx, token) =>
        {
            await ctx.AcquireAsync(FinanceAdvisoryLocks.Account(accountId), token);
            await RequireAccess(actor, true, token);
            var account = await Account(accountId, token);
            await ValidateObservation(account, request.Cutoff, observed, token);
            var ledger = await Ledger(account, request.Cutoff, token);
            if (ledger != reviewed)
                throw new RequestException(ErrorCodes.ConcurrencyConflict,
                    $"The cutoff ledger is now {FormatWhole(ledger)} AMD; the difference is {FormatWhole(observed - ledger)} AMD. Preview again before saving.", 409);

            var check = new BalanceCheck
            {
                Id = Guid.CreateVersion7(), AccountId = accountId, Cutoff = request.Cutoff, Observed = observed,
                ReviewedLedger = ledger, Difference = observed - ledger, ActorUserId = actor.UserId,
                RecordedAt = ctx.UtcNow, IdempotencyKey = request.IdempotencyKey,
            };
            db.BalanceChecks.Add(check);
            await ctx.FlushAsync(ModuleNames.Finance, token);
            return new IdempotencyOutcome(Resource, check.Id);
        }, (id, token) => runner.ReadSnapshotAsync(async t =>
        {
            await RequireAccess(actor, true, t);
            return Original(await Check(accountId, id, t));
        }, token), ct);
    }

    public Task<SavedObservation> RecoverAsync(Caller actor, Guid accountId, Guid key, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, true, token);
            if (key == Guid.Empty) throw NotFound();
            var committed = await runner.ReadCommittedResourceAsync(actor.UserId, Command, key, token);
            if (committed is not { ResourceType: Resource } result) throw NotFound();
            return Original(await Check(accountId, result.ResourceId, token));
        }, ct);

    public Task<BalanceCheckDetail> DetailAsync(Caller actor, Guid accountId, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, false, token);
            var check = await Check(accountId, id, token);
            var ledger = await Ledger(await Account(accountId, token), check.Cutoff, token);
            return new BalanceCheckDetail(Original(check), new LaterComparison(FormatWhole(ledger),
                FormatWhole(check.Observed - ledger), clock.GetUtcNow()));
        }, ct);

    public Task<IReadOnlyList<SavedObservation>> ListAsync(Caller actor, Guid accountId, int page, CancellationToken ct) =>
        runner.ReadSnapshotAsync<IReadOnlyList<SavedObservation>>(async token =>
        {
            await RequireAccess(actor, false, token);
            if (page < 1 || page > int.MaxValue / PageSize) throw RequestException.Validation("page", "Select a valid page.");
            await Account(accountId, token);
            var rows = await db.BalanceChecks.AsNoTracking().Where(c => c.AccountId == accountId)
                .OrderByDescending(c => c.RecordedAt).ThenByDescending(c => c.Id)
                .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(token);
            return rows.Select(Original).ToArray();
        }, ct);

    private async Task RequireAccess(Caller actor, bool saving, CancellationToken ct)
    {
        // Request policies alone are insufficient: grants may have changed during the lock wait.
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == actor.UserId && u.IsActive &&
                u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == PermissionCatalog.ViewAccountsCode)) &&
                u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == BalanceCheckAccess.View)) &&
                (!saving || u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == BalanceCheckAccess.Save))), ct))
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
    }

    private async Task ValidateObservation(MoneyAccount account, DateOnly cutoff, decimal observed, CancellationToken ct)
    {
        var zone = await db.CompanyProfiles.AsNoTracking().Select(p => p.TimeZone).SingleOrDefaultAsync(ct);
        if (cutoff < account.OpeningOn || cutoff > Today(clock.GetUtcNow(), zone))
            throw RequestException.Validation("cutoff", "Select a date from account opening through company today.");
        if (account.Kind == AccountRules.Cash && observed < 0)
            throw RequestException.Validation("observed", "A physical count cannot be negative.");
    }

    private async Task<decimal> Ledger(MoneyAccount account, DateOnly cutoff, CancellationToken ct)
    {
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], ct);
        var effective = FinanceLedger.Entries(snapshot, account.Id);
        return AccountBalances.Current(account.OpeningAmount, EffectiveHistory.SignedTotal(effective.Where(e => e.BusinessOn <= cutoff).ToArray()));
    }

    private async Task<MoneyAccount> Account(Guid id, CancellationToken ct) =>
        await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct) ?? throw NotFound();

    private async Task<BalanceCheck> Check(Guid accountId, Guid id, CancellationToken ct) =>
        await db.BalanceChecks.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id && c.AccountId == accountId, ct) ?? throw NotFound();

    private static SavedObservation Original(BalanceCheck c) => new(c.Id, c.AccountId, c.Cutoff, AccountRules.Amd,
        FormatWhole(c.Observed), FormatWhole(c.ReviewedLedger), FormatWhole(c.Difference), c.ActorUserId, c.RecordedAt);

    private static string Fingerprint(Guid accountId, DateOnly cutoff, decimal observed, decimal ledger) =>
        RequestFingerprint.Of(new Dictionary<string, string?>
        {
            ["accountId"] = accountId.ToString("D"), ["cutoff"] = cutoff.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["observed"] = FormatWhole(observed), ["reviewedLedger"] = FormatWhole(ledger),
        });

    private static decimal ParseAmount(string text, string field)
    {
        // Leave room for subtracting any representable ledger balance, including on later reads.
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
            || FormatWhole(value) != text || value < decimal.MinValue + AccountRules.MaximumBalance)
            throw RequestException.Validation(field, "Enter a representable whole AMD amount in canonical decimal notation.");
        return value;
    }

    private static RequestException NotFound() => new(ErrorCodes.NotFound, "No matching record.", 404);
}
