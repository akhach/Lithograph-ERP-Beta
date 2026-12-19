using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Modules.Access;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed class SupplierPaymentAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IHostEnvironment environment,
    IDirectorMembership directors,
    ISupplierPaymentFault faults) : ISupplierPayments
{
    private async Task RequireDebtAccessAsync(Caller actor, CancellationToken ct)
    {
        if (!LocalFinanceAccess.SupportsOpening(environment.EnvironmentName) ||
            !(SupplierPaymentValidation.CanPost(actor) ||
              (SupplierPaymentCorrectionValidation.CanCorrect(actor) && await directors.IsActiveDirectorAsync(actor.UserId, ct))))
            throw Forbidden();
    }

    // The sealed root identifies the document. Opening corrections and payments affect only settlement figures.
    private IQueryable<SupplierDebtOption> Debts(Guid? sourceId = null) =>
        from fact in db.OpeningFacts
        join company in db.PartnerCompanies on fact.SupplierId equals company.Id
        where fact.Kind == "supplierDebt" && fact.PreviousId == null && (sourceId == null || fact.SourceId == sourceId)
        orderby company.Name, fact.Reference
        select new SupplierDebtOption(fact.SourceId, fact.Reference, fact.BusinessOn, company.Name);

    public async Task<IReadOnlyList<SupplierDebtOption>> ListDebtsAsync(Caller actor, CancellationToken ct)
    {
        await RequireDebtAccessAsync(actor, ct);
        return await Debts().ToListAsync(ct);
    }

    public Task<SupplierDebtDetail> ReadDebtAsync(Caller actor, Guid sourceId, CancellationToken ct) =>
        runner.ReadSnapshotAsync(async token =>
        {
            await RequireDebtAccessAsync(actor, token);
            var debt = await Debts(sourceId).SingleOrDefaultAsync(token) ?? throw NotMatched();
            var settlement = await ReadSettlementAsync(sourceId, token);
            var payments = settlement.Payments.Where(p => p.State != "voided").Select(p =>
            {
                var tip = p.Corrections.SingleOrDefault(c => c.Current);
                return new SupplierDebtPayment(tip == null ? p.Id : null, tip?.Id,
                    AccountValidation.FormatWhole(tip?.Amount ?? p.Amount),
                    tip?.BusinessOn ?? p.BusinessOn, tip?.AccountName ?? p.AccountName);
            }).ToArray();
            return new SupplierDebtDetail(debt.Id, debt.SupplierName, AccountValidation.FormatWhole(settlement.Payable),
                AccountValidation.FormatWhole(settlement.Applied), AccountValidation.FormatWhole(settlement.Payable - settlement.Applied), payments);
        }, ct);

    public async Task<SupplierPaymentResponse> CreateAsync(
        Caller actor,
        SupplierPaymentInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequirePost(actor);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = SupplierPaymentValidation.Normalize(input, today);
        return await runner.RunIdempotentAsync(
            SupplierPaymentValidation.Scope(actor.UserId, idempotencyKey, draft),
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (paymentId, token) => ReadForActorAsync(actor, paymentId, token),
            cancellationToken);
    }

    public async Task<SupplierPaymentResponse> ResolveAsync(
        Caller actor,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        RequirePost(actor);
        var committed = await runner.ReadCommittedResourceAsync(
            actor.UserId,
            SupplierPaymentRules.Command,
            idempotencyKey,
            cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != SupplierPaymentRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    public async Task<SupplierSettlementRead> ReadSettlementAsync(Guid purchaseId, CancellationToken cancellationToken = default)
    {
        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == purchaseId,
            cancellationToken);
        if (obligation is null)
        {
            return new SupplierSettlementRead(0m, 0m, [], []);
        }

        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        await faults.AfterPayableTotalAsync(cancellationToken);
        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(payment => payment.ObligationId == obligation.Id)
            .OrderBy(payment => payment.BusinessOn)
            .ThenBy(payment => payment.RecordedAt)
            .ThenBy(payment => payment.Id)
            .ToListAsync(cancellationToken);
        var corrections = payments.Count == 0
            ? []
            : await CorrectionChains.SupplierPaymentsTouchingAsync(
                db,
                payments.Select(payment => payment.Id).ToArray(),
                [],
                cancellationToken);
        var ledgerPayments = payments
            .Select(payment => new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn))
            .ToArray();
        var ledgerCorrections = corrections.Select(SupplierPayableBalance.Map).ToArray();
        var accountIds = payments.Select(payment => payment.AccountId)
            .Concat(corrections.Where(correction => correction.ReplacementAccountId is not null).Select(correction => correction.ReplacementAccountId!.Value))
            .Distinct()
            .ToArray();
        var names = accountIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await db.Accounts.AsNoTracking()
                .Where(account => accountIds.Contains(account.Id))
                .ToDictionaryAsync(account => account.Id, account => account.Name, cancellationToken);
        var lines = payments.Select(payment =>
        {
            var ledger = new LedgerPayment(payment.Id, payment.AccountId, payment.Amount, payment.BusinessOn);
            var tip = SupplierPaymentEffect.Resolve(ledger, ledgerCorrections);
            var state = tip.Voided ? "voided" : tip.CorrectionId is null ? "current" : "superseded";
            var chain = SupplierPaymentEffect.Chain(payment.Id, ledgerCorrections)
                .Select(correction => new SupplierPaymentCorrectionLine(
                    correction.Id,
                    correction.Action,
                    correction.Reason,
                    correction.ReplacementAmount,
                    correction.ReplacementBusinessOn,
                    correction.ReplacementAccountId,
                    correction.ReplacementAccountId is Guid accountId && names.TryGetValue(accountId, out var accountName) ? accountName : null,
                    correction.Id == tip.CorrectionId))
                .ToArray();
            return new SupplierPaymentLine(
                payment.Id,
                payment.Amount,
                payment.BusinessOn,
                payment.AccountId,
                names[payment.AccountId],
                state,
                chain);
        }).ToArray();
        var applications = await db.SupplierAdvanceApplications.AsNoTracking()
            .Where(application => application.ObligationId == obligation.Id)
            .OrderBy(application => application.RecordedAt)
            .ThenBy(application => application.Id)
            .ToListAsync(cancellationToken);
        var applicationIds = applications.Select(application => application.Id).ToArray();
        var releasedRows = applicationIds.Length == 0
            ? []
            : await db.SupplierAdvanceReleases.AsNoTracking()
                .Where(release => applicationIds.Contains(release.ApplicationId))
                .Select(release => new { release.ApplicationId, release.Amount })
                .ToListAsync(cancellationToken);
        var releasedByApplication = releasedRows
            .GroupBy(release => release.ApplicationId)
            .ToDictionary(group => group.Key, group => group.Sum(release => release.Amount));
        var advanceApplications = applications
            .Select(application => new SupplierAdvanceApplicationRead(
                application.Id,
                application.AdvanceId,
                application.Amount,
                releasedByApplication.GetValueOrDefault(application.Id)))
            .ToArray();
        var advanceApplied = advanceApplications.Sum(application => application.Amount - application.Released);
        var employeeApplied = await SupplierPayableBalance.ExpenseApplicationsAsync(db, obligation.Id, cancellationToken);
        var personalApplied = await SupplierPayableBalance.PersonalContributionsAsync(db, obligation.Id, cancellationToken);
        return new SupplierSettlementRead(
            SupplierPaymentEffect.Applied(ledgerPayments, ledgerCorrections) + advanceApplied + employeeApplied + personalApplied
                + await SupplierPayableBalance.PriorAsync(db, obligation.Id, cancellationToken),
            payable,
            lines,
            advanceApplications);
    }

    public Task<DateOnly> CompanyTodayAsync(CancellationToken cancellationToken = default) =>
        TodayAsync(cancellationToken);

    public async Task EnsureCurrentPostAuthorityAsync(Caller actor, CancellationToken cancellationToken = default)
    {
        if (!await HasPostPermissionAsync(actor, cancellationToken))
        {
            throw Forbidden();
        }
    }

    public Task<IdempotencyOutcome> WriteAsync(
        ICommandContext context,
        Caller actor,
        SupplierPaymentDraft draft,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default) =>
        PostPreparedAsync(actor, draft, idempotencyKey, context, cancellationToken);

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        SupplierPaymentDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        RequirePost(actor);
        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        await context.AcquireAsync(FinanceAdvisoryLocks.Payable(draft.PurchaseId), cancellationToken);
        return await PostPreparedAsync(actor, draft, idempotencyKey, context, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostPreparedAsync(
        Caller actor,
        SupplierPaymentDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        if (!await HasPostPermissionAsync(actor, cancellationToken))
        {
            throw Forbidden();
        }

        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var account = await db.Accounts.AsNoTracking().SingleOrDefaultAsync(row => row.Id == draft.AccountId, cancellationToken);
        if (account is null
            || !string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal)
            || account.Kind is not (AccountRules.Cash or AccountRules.Bank))
        {
            throw RequestException.Validation("accountId", SupplierPaymentRules.AccountMessage);
        }

        if (draft.BusinessOn < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var obligation = await db.Obligations.AsNoTracking().SingleOrDefaultAsync(
            row => row.Kind == FinanceRules.SupplierPayable && row.OwnerId == draft.PurchaseId,
            cancellationToken);
        if (obligation is null || !string.Equals(obligation.Currency, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw NotMatched();
        }

        var payable = await db.ObligationAdjustments.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id)
            .SumAsync(row => (decimal?)row.Delta, cancellationToken) ?? 0m;
        var applied = await SupplierPayableBalance.AppliedAsync(db, obligation.Id, cancellationToken);
        if (draft.Amount > payable - applied)
        {
            throw RequestException.Validation("amount", SupplierPaymentRules.OverPaymentMessage);
        }

        var recordedAt = context.UtcNow;
        var paymentId = Guid.CreateVersion7();
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var prospectiveMovement = new LedgerMovement(
            Guid.CreateVersion7(),
            account.Id,
            null,
            null,
            AccountMovementDirection.Out,
            SupplierPaymentRules.Purpose,
            null,
            draft.Amount,
            draft.BusinessOn,
            sequence,
            null,
            null,
            paymentId);
        var proposed = snapshot with
        {
            Movements = snapshot.Movements.Append(prospectiveMovement).ToArray(),
            SupplierPayments = snapshot.SupplierPayments.Append(new LedgerPayment(paymentId, account.Id, draft.Amount, draft.BusinessOn)).ToArray(),
        };
        var entries = FinanceLedger.Entries(proposed, account.Id);
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is not null)
        {
            var message = breach < 0m ? SupplierPaymentRules.BelowZeroMessage : SupplierPaymentRules.AboveCeilingMessage;
            throw RequestException.Validation("accountId", $"{account.Name}: {message}");
        }

        await faults.BeforePaymentWriteAsync(cancellationToken);
        db.SupplierPayments.Add(new SupplierPayment
        {
            Id = paymentId,
            AccountId = account.Id,
            PurchaseId = draft.PurchaseId,
            ObligationId = obligation.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterPaymentFlush();

        db.SupplierPaymentApplications.Add(new SupplierPaymentApplication
        {
            Id = Guid.CreateVersion7(),
            PaymentId = paymentId,
            ObligationId = obligation.Id,
            Amount = draft.Amount,
            Currency = draft.Currency,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterApplicationFlush();

        AccountMovementWriter.AddSupplierPayment(
            db,
            account.Id,
            paymentId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterMovementFlush();
        return new IdempotencyOutcome(SupplierPaymentRules.Resource, paymentId);
    }

    private async Task<SupplierPaymentResponse> ReadForActorAsync(
        Caller actor,
        Guid paymentId,
        CancellationToken cancellationToken)
    {
        if (!await HasPostPermissionAsync(actor, cancellationToken))
        {
            throw Forbidden();
        }

        faults.AfterCommittedRead();
        return await runner.ReadSnapshotAsync(token => ReadCommittedResponseAsync(paymentId, token), cancellationToken);
    }

    private async Task<SupplierPaymentResponse> ReadCommittedResponseAsync(Guid paymentId, CancellationToken cancellationToken)
    {
        var payment = await db.SupplierPayments.AsNoTracking().SingleOrDefaultAsync(row => row.Id == paymentId, cancellationToken);
        if (payment is null)
        {
            throw NotMatched();
        }

        var accountName = await db.Accounts.AsNoTracking()
            .Where(row => row.Id == payment.AccountId)
            .Select(row => row.Name)
            .SingleAsync(cancellationToken);
        var settlement = await ReadSettlementAsync(payment.PurchaseId, cancellationToken);
        return new SupplierPaymentResponse(
            payment.Id,
            payment.PurchaseId,
            AccountValidation.FormatWhole(payment.Amount),
            payment.Currency,
            payment.BusinessOn.ToString("yyyy-MM-dd"),
            payment.AccountId,
            accountName,
            AccountValidation.FormatWhole(settlement.Applied),
            AccountValidation.FormatWhole(settlement.Payable - settlement.Applied));
    }

    private async Task<bool> HasPostPermissionAsync(Caller actor, CancellationToken cancellationToken)
    {
        var active = await db.Users.AsNoTracking().AnyAsync(
            user => user.Id == actor.UserId && user.IsActive,
            cancellationToken);
        if (!active)
        {
            return false;
        }

        var codes = await (
            from userRole in db.UserRoles.AsNoTracking()
            join grant in db.RolePermissions.AsNoTracking() on userRole.RoleId equals grant.RoleId
            join permission in db.Permissions.AsNoTracking() on grant.PermissionId equals permission.Id
            where userRole.UserId == actor.UserId
            select permission.Code).ToListAsync(cancellationToken);
        return SupplierPaymentValidation.CanPost(new Caller(actor.UserId, actor.Username, codes.ToHashSet(StringComparer.Ordinal)));
    }

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private async Task<DateOnly> TodayAsync(CancellationToken cancellationToken) =>
        AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static void RequirePost(Caller actor)
    {
        if (!SupplierPaymentValidation.CanPost(actor))
        {
            throw Forbidden();
        }
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, SupplierPaymentRules.PermissionMessage, 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, SupplierPaymentRules.NotFoundMessage, 404);
}
