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

public sealed class LoanEventAdministration(LithographDbContext db, ICommandRunner runner, IHostEnvironment environment) : ILoanEvents
{
    public async Task<LoanReceipt> RecordAsync(Caller actor, RecordLoanEvent input, CancellationToken ct)
    {
        await RequireAccess(actor, true, ct);
        if (input.IdempotencyKey == Guid.Empty) throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        if (!input.Completed) throw RequestException.Validation("completed", "Confirm the cash event already happened.");
        if (input.RecordedElsewhere) throw RequestException.Validation("recordedElsewhere", "Do not post the same cash event again.");
        var direction = input.Kind switch
        {
            "receipt" => AccountMovementDirection.In,
            "payment" => AccountMovementDirection.Out,
            _ => throw RequestException.Validation("kind", "Select receipt or payment."),
        };
        var lender = input.Lender?.Trim() ?? string.Empty;
        if (lender.Length is 0 or > 200 || lender.Any(char.IsControl))
            throw RequestException.Validation("lender", "Enter the lender name, up to 200 characters.");
        var amount = SupplierPaymentValidation.ParseAmount(input.Amount);
        decimal? principal = input.PrincipalPaid is null ? null : SupplierPaymentValidation.ParseAmount(input.PrincipalPaid);
        decimal? interest = input.InterestPaid is null ? null : SupplierPaymentValidation.ParseAmount(input.InterestPaid);
        if (direction == AccountMovementDirection.In ? principal.HasValue || interest.HasValue :
            principal.GetValueOrDefault() + interest.GetValueOrDefault() != amount)
            throw RequestException.Validation("principalPaid", "Only payments take portions. Document the full payment without estimating.");

        var fields = new Dictionary<string, string?>
        {
            ["accountId"] = input.AccountId.ToString("D"), ["kind"] = input.Kind, ["lender"] = lender,
            ["businessOn"] = input.BusinessOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["amount"] = FormatWhole(amount),
            ["principalPaid"] = Portion(principal), ["interestPaid"] = Portion(interest),
        };
        if (input.LoanId is Guid loan)
        {
            if (direction != AccountMovementDirection.Out || loan == Guid.Empty)
                throw RequestException.Validation("loanId", "Only a payment can refer to an opening loan.");
            fields["loanId"] = loan.ToString("D");
        }
        var fingerprint = RequestFingerprint.Of(fields);
        var scope = new IdempotencyScope(actor.UserId, LoanAccess.Record, input.IdempotencyKey, fingerprint, IdempotencyRecord.Financial);
        try
        {
            return await runner.RunIdempotentAsync(scope, Post, Replay, ct);
        }
        catch (RequestException e) when (e.Code is ErrorCodes.IdempotencyKeyReused or ErrorCodes.IdempotencyInProgress)
        {
            // A contended claim can resolve before either delegate runs. Do not confirm
            // even the existence of the key if authority was lost during that wait.
            await RequireAccess(actor, true, ct);
            throw;
        }

        async Task<IdempotencyOutcome> Post(ICommandContext ctx, CancellationToken token)
        {
            await ctx.AcquireAsync(FinanceAdvisoryLocks.Account(input.AccountId), token);
            if (input.LoanId.HasValue)
                await ctx.AcquireAsync(FinanceAdvisoryLocks.Loan(input.LoanId.Value), token);
            await RequireAccess(actor, true, token);
            if (input.LoanId is Guid loanId)
            {
                var balance = await Loans().SingleOrDefaultAsync(l => l.Id == loanId, token);
                if (balance == null || balance.Lender != lender || input.BusinessOn < balance.StartingOn)
                    throw RequestException.Validation("loanId", "Select the matching opening loan and a valid payment date.");
                if (principal.GetValueOrDefault() > balance.Remaining)
                    throw RequestException.Validation("principalPaid", "Principal payment exceeds remaining principal.");
            }
            var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == input.AccountId, token);
            if (account is null || account.Currency != AccountRules.Amd)
                throw RequestException.Validation("accountId", "Choose an existing AMD account.");
            var zone = await db.CompanyProfiles.Select(p => p.TimeZone).SingleOrDefaultAsync(token);
            if (input.BusinessOn < account.OpeningOn || input.BusinessOn > Today(ctx.UtcNow, zone))
                throw RequestException.Validation("businessOn", "Choose a date from account opening through company today.");
            var last = await db.Movements.Where(m => m.AccountId == account.Id).MaxAsync(m => (int?)m.PostingSequence, token);
            var movement = AccountMovementWriter.AddLoan(db, direction, account.Id, amount, input.BusinessOn,
                (last ?? 0) + 1, actor.UserId, ctx.UtcNow);
            var fact = new LoanEvent { Id = Guid.CreateVersion7(), MovementId = movement.Id, Lender = lender,
                PrincipalPaid = principal, InterestPaid = interest, LoanId = input.LoanId };
            db.LoanEvents.Add(fact);
            await ctx.FlushAsync(ModuleNames.Finance, token);
            var history = await FinanceLedger.LoadAsync(db, [account.Id], token);
            if (EffectiveHistory.FirstBreach(account.OpeningAmount, FinanceLedger.Entries(history, account.Id)) is not null)
                throw RequestException.Validation("amount", "This entry would put the dated account balance outside its limits.");
            return new IdempotencyOutcome(LoanEvent.Purpose, fact.Id);
        }

        async Task<LoanReceipt> Replay(Guid id, CancellationToken token)
        {
            await RequireAccess(actor, true, token);
            return new LoanReceipt(id);
        }
    }

    public Task<LoanReceipt> RecoverAsync(Caller actor, Guid key, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, true, token);
            if (key == Guid.Empty) throw Missing();
            var saved = await runner.ReadCommittedResourceAsync(actor.UserId, LoanAccess.Record, key, token);
            return saved is { ResourceType: LoanEvent.Purpose } r ? new LoanReceipt(r.ResourceId) : throw Missing();
        }, ct);

    public Task<LoanDetail> DetailAsync(Caller actor, Guid id, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, false, token);
            var row = await (from f in db.LoanEvents join m in db.Movements on f.MovementId equals m.Id
                             where f.Id == id
                             select new { f.Lender, f.PrincipalPaid, f.InterestPaid, f.LoanId, m.Direction, m.Amount, m.Currency, m.BusinessOn })
                .SingleOrDefaultAsync(token) ?? throw Missing();
            return new LoanDetail(id, row.Direction == AccountMovementDirection.In ? "receipt" : "payment", row.Lender,
                row.BusinessOn, row.Currency, FormatWhole(row.Amount), Portion(row.PrincipalPaid), Portion(row.InterestPaid), row.LoanId);
        }, ct);

    private sealed record LoanRow(Guid Id, string Reference, string Lender, DateOnly BusinessOn, DateOnly StartingOn,
        decimal Principal, decimal Remaining);

    private IQueryable<LoanRow> Loans() => db.Database.SqlQueryRaw<LoanRow>("""
        SELECT id AS "Id", reference AS "Reference", lender AS "Lender", business_on AS "BusinessOn",
               starting_on AS "StartingOn", principal AS "Principal", remaining AS "Remaining"
        FROM finance.loan_balances
        """);

    public Task<LoanBalance[]> LoansAsync(Caller actor, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireAccess(actor, false, token);
            var loans = await Loans().OrderBy(l => l.Reference).ToListAsync(token);
            return loans.Select(l => new LoanBalance(l.Id, l.Reference, l.Lender, l.BusinessOn, AccountRules.Amd,
                FormatWhole(l.Principal), FormatWhole(l.Principal - l.Remaining), FormatWhole(l.Remaining))).ToArray();
        }, ct);

    private async Task RequireAccess(Caller actor, bool recording, CancellationToken ct)
    {
        if (environment.EnvironmentName != DatabaseOptionsValidator.TestingEnvironment ||
            !await db.Users.AsNoTracking().AnyAsync(u => u.Id == actor.UserId && u.IsActive &&
                u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == LoanAccess.View)) &&
                (!recording || (u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == LoanAccess.Record)) &&
                                u.RoleAssignments.Any(r => r.Role.PermissionAssignments.Any(g => g.Permission.Code == PermissionCatalog.ViewAccountsCode)))), ct))
            throw new RequestException(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);
    }

    private static string? Portion(decimal? value) => value.HasValue ? FormatWhole(value.Value) : null;
    private static RequestException Missing() => new(ErrorCodes.NotFound, "No matching record.", 404);
}
