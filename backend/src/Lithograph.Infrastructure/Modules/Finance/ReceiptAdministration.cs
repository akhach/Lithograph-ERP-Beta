using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Work;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.Partners;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class ReceiptAdministration(
    LithographDbContext db,
    ICommandRunner runner,
    TimeProvider clock,
    IDirectorMembership directors,
    IReceiptRecordFault faults,
    IFinishedWorkLookup finishedWork) : IReceiptAdministration
{
    public Task<ReceiptListResponse> ListAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        var list = CleanPage(page, pageSize);
        return runner.ReadSnapshotAsync(token => ReadListAsync(actor, search, list, token), cancellationToken);
    }

    public Task<ReceiptResponse> ReadAsync(Caller actor, Guid receiptId, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        return runner.ReadSnapshotAsync(token => ReadOneAsync(actor, receiptId, token), cancellationToken);
    }

    public async Task<ReceiptResponse> CreateAsync(
        Caller actor,
        ReceiptInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        RequireRecord(actor);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = ReceiptValidation.Normalize(input, today);
        if (draft.Allocations.Count > 0)
        {
            RequireAllocate(actor);
        }

        var scope = ReceiptValidation.Scope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostAsync(actor, draft, idempotencyKey, context, token),
            (receiptId, token) => ReadRecordedAsync(actor, receiptId, idempotencyKey, token),
            cancellationToken);
    }

    public async Task<ReceiptResponse> ResolveAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        RequireRecord(actor);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, ReceiptRules.Command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != ReceiptRules.Resource)
        {
            throw NotMatched();
        }

        return await ReadRecordedAsync(actor, resource.ResourceId, idempotencyKey, cancellationToken);
    }

    public Task<ReceiptCustomerListResponse> SearchCustomersAsync(
        Caller actor,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!ReceiptValidation.CanSeeCustomer(actor))
        {
            throw Forbidden();
        }

        var list = CleanPage(page, pageSize);
        return runner.ReadSnapshotAsync(token => ReadCustomersAsync(search, list, token), cancellationToken);
    }

    public async Task<ReceiptCorrectionResponse> CorrectAsync(
        Caller actor,
        ReceiptCorrectionInput input,
        Guid idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (idempotencyKey == Guid.Empty)
        {
            throw RequestException.Validation("idempotencyKey", "Enter an idempotency key.");
        }

        await RequireCorrectAsync(actor, cancellationToken);
        var today = AccountValidation.Today(clock.GetUtcNow(), await TimeZoneIdAsync(cancellationToken));
        var draft = ReceiptValidation.NormalizeCorrection(input, today);
        var scope = ReceiptValidation.CorrectionScope(actor.UserId, idempotencyKey, draft);
        return await runner.RunIdempotentAsync(
            scope,
            (context, token) => PostCorrectionAsync(actor, draft, idempotencyKey, context, token),
            (correctionId, token) => ReadCorrectionForActorAsync(actor, correctionId, token),
            cancellationToken);
    }

    public Task<ReceiptCorrectionResponse> ReadCorrectionAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken = default)
    {
        RequireRead(actor);
        return runner.ReadSnapshotAsync(token => ReadCorrectionOneAsync(actor, correctionId, token), cancellationToken);
    }

    public async Task<ReceiptCorrectionResponse> ResolveCorrectionAsync(Caller actor, Guid idempotencyKey, CancellationToken cancellationToken = default)
    {
        await RequireCorrectAsync(actor, cancellationToken);
        var committed = await runner.ReadCommittedResourceAsync(actor.UserId, ReceiptCorrectionRules.Command, idempotencyKey, cancellationToken);
        if (committed is not CommittedResource resource || resource.ResourceType != ReceiptCorrectionRules.Resource)
        {
            throw CorrectionNotMatched();
        }

        return await ReadCorrectionForActorAsync(actor, resource.ResourceId, cancellationToken);
    }

    private async Task<IdempotencyOutcome> PostAsync(
        Caller actor,
        ReceiptDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        RequireRecord(actor);
        if (draft.Allocations.Count > 0)
        {
            RequireAllocate(actor);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Account(draft.AccountId), cancellationToken);
        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var account = await db.Accounts.SingleOrDefaultAsync(candidate => candidate.Id == draft.AccountId, cancellationToken);
        if (account is null)
        {
            throw RequestException.Validation("accountId", ReceiptRules.AccountMessage);
        }

        if (!string.Equals(account.Currency, AccountRules.Amd, StringComparison.Ordinal))
        {
            throw RequestException.Validation("currency", AccountRules.CurrencyMessage);
        }

        if (draft.BusinessOn < account.OpeningOn)
        {
            throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
        }

        var customer = await RequireCustomerAsync(draft.CustomerKind, draft.CustomerId, cancellationToken);
        var recordedAt = context.UtcNow;
        var receiptId = Guid.CreateVersion7();
        if (draft.Allocations.Count > 0)
        {
            await PrepareInitialTargetsAsync(context, receiptId, customer, draft, cancellationToken);
        }
        var sequence = await NextSequenceAsync(account.Id, cancellationToken);
        var snapshot = await FinanceLedger.LoadAsync(db, [account.Id], cancellationToken);
        var movements = snapshot.Movements.Append(Incoming(account.Id, receiptId, draft.Amount, draft.BusinessOn, sequence)).ToArray();
        var receipts = snapshot.Receipts.Append(new LedgerReceipt(receiptId, account.Id, draft.Amount, draft.BusinessOn)).ToArray();
        RejectBreach(
            account,
            movements,
            snapshot.Transfers,
            snapshot.Corrections,
            receipts,
            snapshot.ReceiptCorrections,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections,
            "accountId",
            ReceiptRules.BelowZeroMessage,
            ReceiptRules.AboveCeilingMessage);
        db.Receipts.Add(new CustomerReceipt
        {
            Id = receiptId,
            AccountId = account.Id,
            CustomerCompanyId = customer.CompanyId,
            CustomerContactId = customer.ContactId,
            Amount = draft.Amount,
            Currency = draft.Currency,
            BusinessOn = draft.BusinessOn,
            Note = draft.Note,
            Declaration = ReceiptRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
        });
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterReceiptFlush();
        AccountMovementWriter.AddReceipt(
            db,
            account.Id,
            receiptId,
            draft.Amount,
            draft.Currency,
            draft.BusinessOn,
            sequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterMovementFlush();
        if (draft.Allocations.Count > 0)
        {
            AddRows(receiptId, draft.Allocations, AllocationRules.Allocate, 1m, actor, idempotencyKey, recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
            faults.AfterAllocationFlush();
            await faults.AfterAllocationHeldAsync(cancellationToken);
        }

        await faults.AfterReceiptHeldAsync(cancellationToken);
        return new IdempotencyOutcome(ReceiptRules.Resource, receiptId);
    }

    private async Task<IdempotencyOutcome> PostCorrectionAsync(
        Caller actor,
        ReceiptCorrectionDraft draft,
        Guid idempotencyKey,
        ICommandContext context,
        CancellationToken cancellationToken)
    {
        await RequireCorrectAsync(actor, cancellationToken);
        await faults.BeforeFinancialLocksAsync(cancellationToken);
        var target = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(receipt => receipt.Id == draft.TargetReceiptId, cancellationToken);
        if (target is null)
        {
            throw RequestException.Validation("targetReceiptId", CorrectionRules.TargetMessage);
        }

        var lockedOwners = await LockCorrectionWorkAsync(context, target.Id, draft.KeptAllocations, cancellationToken);
        var replacementAccountId = draft.AccountId ?? target.AccountId;
        foreach (var accountLock in FinanceAdvisoryLocks.Accounts(target.AccountId, replacementAccountId))
        {
            await context.AcquireAsync(accountLock, cancellationToken);
        }

        await context.AcquireAsync(FinanceAdvisoryLocks.Receipt(target.Id), cancellationToken);
        if ((await CommitmentsAsync([target.Id], cancellationToken)).GetValueOrDefault(target.Id) > 0)
        {
            throw RequestException.Validation("targetReceiptId", AllocationRules.CommittedReceiptMessage);
        }

        target = await db.Receipts.SingleOrDefaultAsync(receipt => receipt.Id == draft.TargetReceiptId, cancellationToken);
        if (target is null)
        {
            throw RequestException.Validation("targetReceiptId", CorrectionRules.TargetMessage);
        }

        if (await db.ReceiptCorrections.AnyAsync(correction => correction.TargetReceiptId == target.Id, cancellationToken))
        {
            throw RequestException.Validation("targetReceiptId", CorrectionRules.StaleTargetMessage);
        }

        var today = AccountValidation.Today(context.UtcNow, await TimeZoneIdAsync(cancellationToken));
        if (draft.BusinessOn is DateOnly replacementDate && replacementDate > today)
        {
            throw RequestException.Validation("businessOn", TransferRules.FutureDateMessage);
        }

        var accounts = await db.Accounts
            .Where(account => account.Id == target.AccountId || account.Id == replacementAccountId)
            .ToListAsync(cancellationToken);
        var sourceAccount = accounts.SingleOrDefault(account => account.Id == target.AccountId);
        if (sourceAccount is null)
        {
            throw RequestException.Validation("targetReceiptId", ReceiptRules.AccountMessage);
        }

        CustomerPair? replacementCustomer = null;
        MoneyAccount? destination = sourceAccount;
        if (draft.Action == CorrectionRules.Replace)
        {
            destination = accounts.SingleOrDefault(account => account.Id == draft.AccountId);
            if (destination is null)
            {
                throw RequestException.Validation("accountId", ReceiptRules.AccountMessage);
            }

            if (!string.Equals(destination.Currency, AccountRules.Amd, StringComparison.Ordinal))
            {
                throw RequestException.Validation("currency", AccountRules.CurrencyMessage);
            }

            if (draft.BusinessOn < destination.OpeningOn)
            {
                throw RequestException.Validation("businessOn", ReceiptRules.OpeningDateMessage);
            }

            replacementCustomer = await RequireCorrectionCustomerAsync(target, draft.CustomerKind!, draft.CustomerId!.Value, cancellationToken);
        }

        var restatement = await RestateAllocationsAsync(context, target, draft, replacementCustomer, lockedOwners, cancellationToken);
        var recordedAt = context.UtcNow;
        var correctionId = Guid.CreateVersion7();
        var replacementId = draft.Action == CorrectionRules.Replace ? Guid.CreateVersion7() : (Guid?)null;
        var snapshot = await FinanceLedger.LoadAsync(db, [target.AccountId, replacementAccountId], cancellationToken);
        var sourceSequence = await NextSequenceAsync(target.AccountId, cancellationToken);
        var destinationSequence = destination!.Id == target.AccountId
            ? sourceSequence + 1
            : await NextSequenceAsync(destination.Id, cancellationToken);
        var movements = snapshot.Movements.Append(Offset(target.AccountId, correctionId, target.Amount, target.BusinessOn, sourceSequence)).ToArray();
        var receiptRows = snapshot.Receipts.ToList();
        var correctionRows = snapshot.ReceiptCorrections.Append(new LedgerReceiptCorrection(
            correctionId,
            target.Id,
            draft.Action,
            replacementId)).ToArray();
        if (replacementId is Guid newReceiptId)
        {
            movements = movements.Append(Incoming(destination.Id, newReceiptId, draft.Amount!.Value, draft.BusinessOn!.Value, destinationSequence)).ToArray();
            receiptRows.Add(new LedgerReceipt(newReceiptId, destination.Id, draft.Amount!.Value, draft.BusinessOn!.Value));
        }

        RejectBreach(
            sourceAccount,
            movements,
            snapshot.Transfers,
            snapshot.Corrections,
            receiptRows,
            correctionRows,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections,
            "targetReceiptId",
            ReceiptCorrectionRules.BelowZeroMessage,
            ReceiptCorrectionRules.AboveCeilingMessage);
        if (destination.Id != sourceAccount.Id)
        {
            RejectBreach(
                destination,
                movements,
                snapshot.Transfers,
                snapshot.Corrections,
            receiptRows,
            correctionRows,
            snapshot.SupplierPayments,
            snapshot.SupplierPaymentCorrections,
            snapshot.SupplierAdvances,
            snapshot.SupplierAdvanceCorrections,
            snapshot.SupplierRefunds,
            snapshot.SupplierRefundCorrections,
            snapshot.CustomerRefunds,
            snapshot.CustomerRefundCorrections,
            "accountId",
            ReceiptCorrectionRules.BelowZeroMessage,
                ReceiptCorrectionRules.AboveCeilingMessage);
        }

        if (replacementId is Guid postedReceiptId && replacementCustomer is not null)
        {
            db.Receipts.Add(new CustomerReceipt
            {
                Id = postedReceiptId,
                AccountId = destination.Id,
                CustomerCompanyId = replacementCustomer.CompanyId,
                CustomerContactId = replacementCustomer.ContactId,
                Amount = draft.Amount!.Value,
                Currency = AccountRules.Amd,
                BusinessOn = draft.BusinessOn!.Value,
                Note = draft.Note,
                Declaration = ReceiptRules.Declaration,
                ActorUserId = actor.UserId,
                IdempotencyKey = Guid.CreateVersion7(),
                RecordedAt = recordedAt,
            });
        }

        db.ReceiptCorrections.Add(new ReceiptCorrection
        {
            Id = correctionId,
            TargetReceiptId = target.Id,
            Action = draft.Action,
            Reason = draft.Reason,
            Declaration = CorrectionRules.Declaration,
            ActorUserId = actor.UserId,
            IdempotencyKey = idempotencyKey,
            RecordedAt = recordedAt,
            ReplacementReceiptId = replacementId,
            ReplacementAccountId = draft.Action == CorrectionRules.Replace ? destination.Id : null,
            ReplacementCustomerCompanyId = replacementCustomer?.CompanyId,
            ReplacementCustomerContactId = replacementCustomer?.ContactId,
            ReplacementAmount = draft.Amount,
            ReplacementBusinessOn = draft.BusinessOn,
            ReplacementNote = draft.Note,
            FinishedWorkLeftOutstanding = restatement.FinishedWorkLeftOutstanding,
        });
        try
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }
        catch (DbUpdateException exception) when (IsDuplicateTarget(exception))
        {
            throw RequestException.Validation("targetReceiptId", CorrectionRules.StaleTargetMessage);
        }

        faults.AfterCorrectionFlush();
        AccountMovementWriter.AddReceiptOffset(
            db,
            target.AccountId,
            correctionId,
            target.Amount,
            target.Currency,
            target.BusinessOn,
            sourceSequence,
            actor.UserId,
            recordedAt);
        await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        faults.AfterCorrectionOffsetFlush();
        if (replacementId is Guid incomingReceiptId)
        {
            AccountMovementWriter.AddReceipt(
                db,
                destination.Id,
                incomingReceiptId,
                draft.Amount!.Value,
                AccountRules.Amd,
                draft.BusinessOn!.Value,
                destinationSequence,
                actor.UserId,
                recordedAt);
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
        }

        if (restatement.Releases.Count > 0)
        {
            AddRows(target.Id, restatement.Releases, AllocationRules.Correction, -1m, actor, idempotencyKey, recordedAt);
        }

        if (replacementId is Guid allocatedReceiptId && restatement.Kept.Count > 0)
        {
            AddRows(allocatedReceiptId, restatement.Kept, AllocationRules.Correction, 1m, actor, idempotencyKey, recordedAt);
        }

        if (restatement.Releases.Count > 0 || restatement.Kept.Count > 0)
        {
            await context.FlushAsync(ModuleNames.Finance, cancellationToken);
            faults.AfterAllocationFlush();
            await faults.AfterAllocationHeldAsync(cancellationToken);
        }

        await faults.AfterCorrectionHeldAsync(cancellationToken);
        return new IdempotencyOutcome(ReceiptCorrectionRules.Resource, correctionId);
    }

    private async Task<ReceiptResponse> ReadForRecorderAsync(Caller actor, Guid receiptId, CancellationToken cancellationToken)
    {
        RequireRecord(actor);
        return await runner.ReadSnapshotAsync(token => ReadOneAsync(actor, receiptId, token), cancellationToken);
    }

    private async Task<ReceiptCorrectionResponse> ReadCorrectionForActorAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken)
    {
        await RequireCorrectAsync(actor, cancellationToken);
        return await runner.ReadSnapshotAsync(token => ReadCorrectionOneAsync(actor, correctionId, token), cancellationToken);
    }

    private async Task<ReceiptListResponse> ReadListAsync(Caller actor, string? search, ReceiptPage list, CancellationToken cancellationToken)
    {
        var accounts = ReceiptValidation.CanSeeAccounts(actor);
        var customer = ReceiptValidation.CanSeeCustomer(actor);
        var query = db.Receipts.AsNoTracking();
        var pattern = LikePattern(search);
        if (pattern is not null)
        {
            if (accounts && customer)
            {
                query = query.Where(receipt =>
                    (receipt.Note != null && EF.Functions.ILike(receipt.Note, pattern, "\\"))
                    || db.Accounts.Any(account => account.Id == receipt.AccountId && EF.Functions.ILike(account.Name, pattern, "\\"))
                    || db.PartnerCompanies.Any(company => company.Id == receipt.CustomerCompanyId && EF.Functions.ILike(company.Name, pattern, "\\"))
                    || db.Contacts.Any(contact => contact.Id == receipt.CustomerContactId && EF.Functions.ILike(contact.Name, pattern, "\\")));
            }
            else if (accounts)
            {
                query = query.Where(receipt =>
                    db.Accounts.Any(account => account.Id == receipt.AccountId && EF.Functions.ILike(account.Name, pattern, "\\")));
            }
            else
            {
                query = query.Where(receipt =>
                    (receipt.Note != null && EF.Functions.ILike(receipt.Note, pattern, "\\"))
                    || db.PartnerCompanies.Any(company => company.Id == receipt.CustomerCompanyId && EF.Functions.ILike(company.Name, pattern, "\\"))
                    || db.Contacts.Any(contact => contact.Id == receipt.CustomerContactId && EF.Functions.ILike(contact.Name, pattern, "\\")));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(receipt => receipt.BusinessOn)
            .ThenByDescending(receipt => receipt.Id)
            .Skip((list.Page - 1) * list.PageSize)
            .Take(list.PageSize)
            .ToListAsync(cancellationToken);
        var receiptIds = rows.Select(receipt => receipt.Id).ToArray();
        var corrections = await db.ReceiptCorrections.AsNoTracking()
            .Where(correction => receiptIds.Contains(correction.TargetReceiptId))
            .ToListAsync(cancellationToken);
        var names = await NamesAsync(rows, accounts, customer, cancellationToken);
        var sequences = await SequencesAsync(rows.Select(receipt => receipt.Id).ToArray(), cancellationToken);
        var allocations = customer
            ? await LoadAllocationFactsAsync(receiptIds, history: false, cancellationToken)
            : null;
        var receipts = rows.Select(receipt => Project(
            receipt,
            corrections,
            names,
            sequences,
            accounts,
            customer,
            chain: null,
            allocations is null ? null : allocations.GetValueOrDefault(receipt.Id))).ToArray();
        return new ReceiptListResponse(receipts, list.Page, list.PageSize, totalCount);
    }

    private async Task<ReceiptResponse> ReadOneAsync(Caller actor, Guid receiptId, CancellationToken cancellationToken)
    {
        var receipt = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == receiptId, cancellationToken);
        if (receipt is null)
        {
            throw NotMatched();
        }

        var accounts = ReceiptValidation.CanSeeAccounts(actor);
        var customer = ReceiptValidation.CanSeeCustomer(actor);
        var corrections = await CorrectionChains.ForReceiptAsync(db, receipt.Id, cancellationToken);
        var chainIds = ChainReceiptIds(receipt.Id, corrections).ToArray();
        var chainReceipts = await db.Receipts.AsNoTracking().Where(candidate => chainIds.Contains(candidate.Id)).ToListAsync(cancellationToken);
        var names = await NamesAsync(chainReceipts, accounts, customer, cancellationToken);
        var sequences = await SequencesAsync(chainIds, cancellationToken);
        var chain = chainReceipts
            .OrderBy(candidate => candidate.RecordedAt)
            .ThenBy(candidate => candidate.Id)
            .Select(candidate => ChainEntry(candidate, corrections, names, accounts))
            .ToArray();
        AllocationFacts? facts = null;
        if (customer)
        {
            var loaded = await LoadAllocationFactsAsync([receipt.Id], history: true, cancellationToken);
            facts = loaded.GetValueOrDefault(receipt.Id);
        }

        return Project(receipt, corrections, names, sequences, accounts, customer, chain, facts);
    }

    private async Task<ReceiptCorrectionResponse> ReadCorrectionOneAsync(Caller actor, Guid correctionId, CancellationToken cancellationToken)
    {
        var correction = await db.ReceiptCorrections.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == correctionId, cancellationToken);
        if (correction is null)
        {
            throw CorrectionNotMatched();
        }

        var accounts = ReceiptValidation.CanSeeAccounts(actor);
        var customer = ReceiptValidation.CanSeeCustomer(actor);
        string? accountName = null;
        if (accounts && correction.ReplacementAccountId is Guid accountId)
        {
            accountName = await db.Accounts.AsNoTracking()
                .Where(account => account.Id == accountId)
                .Select(account => account.Name)
                .SingleOrDefaultAsync(cancellationToken);
        }

        string? customerKind = null;
        Guid? customerId = null;
        string? customerName = null;
        if (customer && correction.Action == CorrectionRules.Replace)
        {
            if (correction.ReplacementCustomerCompanyId is Guid companyId)
            {
                customerKind = CustomerParty.Company;
                customerId = companyId;
                customerName = await db.PartnerCompanies.AsNoTracking()
                    .Where(company => company.Id == companyId)
                    .Select(company => company.Name)
                    .SingleOrDefaultAsync(cancellationToken);
            }
            else if (correction.ReplacementCustomerContactId is Guid contactId)
            {
                customerKind = CustomerParty.Contact;
                customerId = contactId;
                customerName = await db.Contacts.AsNoTracking()
                    .Where(contact => contact.Id == contactId)
                    .Select(contact => contact.Name)
                    .SingleOrDefaultAsync(cancellationToken);
            }
        }

        return new ReceiptCorrectionResponse(
            correction.Id,
            correction.TargetReceiptId,
            correction.Action,
            customer ? correction.Reason : null,
            correction.Declaration,
            correction.ReplacementReceiptId,
            accounts ? correction.ReplacementAccountId : null,
            accountName,
            customerKind,
            customerId,
            customerName,
            correction.ReplacementAmount is decimal amount ? AccountValidation.FormatWhole(amount) : null,
            correction.ReplacementBusinessOn?.ToString("yyyy-MM-dd"),
            customer ? correction.ReplacementNote : null,
            correction.RecordedAt,
            customer ? correction.FinishedWorkLeftOutstanding : null);
    }

    private async Task<ReceiptCustomerListResponse> ReadCustomersAsync(string? search, ReceiptPage list, CancellationToken cancellationToken)
    {
        var companies = db.PartnerCompanies.AsNoTracking()
            .Where(company => company.IsClient)
            .Select(company => new { Kind = CustomerParty.Company, company.Id, company.Name, company.IsActive });
        var contacts = db.Contacts.AsNoTracking()
            .Where(contact => contact.IsClient)
            .Select(contact => new { Kind = CustomerParty.Contact, contact.Id, contact.Name, contact.IsActive });
        var combined = companies.Concat(contacts);
        var pattern = LikePattern(search);
        var filtered = pattern is null
            ? combined
            : combined.Where(item => EF.Functions.ILike(item.Name, pattern, "\\"));
        var ordered = filtered.OrderBy(item => item.Name).ThenBy(item => item.Id);
        var total = await ordered.CountAsync(cancellationToken);
        var rows = await ordered.Skip((list.Page - 1) * list.PageSize).Take(list.PageSize).ToListAsync(cancellationToken);
        var customers = rows.Select(row => new ReceiptCustomerItem(row.Kind, row.Id, row.Name, row.IsActive)).ToArray();
        return new ReceiptCustomerListResponse(customers, list.Page, list.PageSize, total);
    }

    private async Task<CustomerPair> RequireCorrectionCustomerAsync(
        CustomerReceipt target,
        string kind,
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var sameStoredCustomer = kind == CustomerParty.Company
            ? target.CustomerCompanyId == customerId && target.CustomerContactId is null
            : kind == CustomerParty.Contact
                && target.CustomerContactId == customerId
                && target.CustomerCompanyId is null;
        if (!sameStoredCustomer)
        {
            return await RequireCustomerAsync(kind, customerId, cancellationToken);
        }

        if (kind == CustomerParty.Company)
        {
            var company = await db.PartnerCompanies.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == customerId, cancellationToken);
            if (company is null)
            {
                throw RequestException.Validation("customerId", ReceiptRules.CustomerMessage);
            }

            return new CustomerPair(company.Id, null);
        }

        var contact = await db.Contacts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == customerId, cancellationToken);
        if (contact is null)
        {
            throw RequestException.Validation("customerId", ReceiptRules.CustomerMessage);
        }

        return new CustomerPair(null, contact.Id);
    }

    private async Task<CustomerPair> RequireCustomerAsync(string kind, Guid customerId, CancellationToken cancellationToken)
    {
        if (kind == CustomerParty.Company)
        {
            var company = await db.PartnerCompanies.AsNoTracking()
                .SingleOrDefaultAsync(candidate => candidate.Id == customerId, cancellationToken);
            if (company is null || !company.IsClient)
            {
                throw RequestException.Validation("customerId", ReceiptRules.CustomerMessage);
            }

            return new CustomerPair(company.Id, null);
        }

        var contact = await db.Contacts.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == customerId, cancellationToken);
        if (contact is null || !contact.IsClient)
        {
            throw RequestException.Validation(
                "customerId",
                contact is { IsRepresentative: true } ? ReceiptRules.RepresentativeMessage : ReceiptRules.CustomerMessage);
        }

        return new CustomerPair(null, contact.Id);
    }

    private async Task<NameMaps> NamesAsync(
        IReadOnlyList<CustomerReceipt> receipts,
        bool accounts,
        bool customer,
        CancellationToken cancellationToken)
    {
        var accountNames = new Dictionary<Guid, string>();
        if (accounts)
        {
            var ids = receipts.Select(receipt => receipt.AccountId).Distinct().ToArray();
            accountNames = await db.Accounts.AsNoTracking()
                .Where(account => ids.Contains(account.Id))
                .ToDictionaryAsync(account => account.Id, account => account.Name, cancellationToken);
        }

        var companyNames = new Dictionary<Guid, (string Name, bool IsActive)>();
        var contactNames = new Dictionary<Guid, (string Name, bool IsActive)>();
        if (customer)
        {
            var companyIds = receipts.Where(receipt => receipt.CustomerCompanyId is not null).Select(receipt => receipt.CustomerCompanyId!.Value).Distinct().ToArray();
            var contactIds = receipts.Where(receipt => receipt.CustomerContactId is not null).Select(receipt => receipt.CustomerContactId!.Value).Distinct().ToArray();
            companyNames = await db.PartnerCompanies.AsNoTracking()
                .Where(company => companyIds.Contains(company.Id))
                .ToDictionaryAsync(company => company.Id, company => (company.Name, company.IsActive), cancellationToken);
            contactNames = await db.Contacts.AsNoTracking()
                .Where(contact => contactIds.Contains(contact.Id))
                .ToDictionaryAsync(contact => contact.Id, contact => (contact.Name, contact.IsActive), cancellationToken);
        }

        return new NameMaps(accountNames, companyNames, contactNames);
    }

    private async Task<Dictionary<Guid, int>> SequencesAsync(IReadOnlyCollection<Guid> receiptIds, CancellationToken cancellationToken)
    {
        if (receiptIds.Count == 0)
        {
            return [];
        }

        return await db.Movements.AsNoTracking()
            .Where(movement => movement.ReceiptId != null && receiptIds.Contains(movement.ReceiptId.Value))
            .ToDictionaryAsync(movement => movement.ReceiptId!.Value, movement => movement.PostingSequence, cancellationToken);
    }

    private static ReceiptResponse Project(
        CustomerReceipt receipt,
        IReadOnlyList<ReceiptCorrection> corrections,
        NameMaps names,
        IReadOnlyDictionary<Guid, int> sequences,
        bool accounts,
        bool customer,
        IReadOnlyList<ReceiptChainEntry>? chain,
        AllocationFacts? allocation = null)
    {
        var correction = corrections.SingleOrDefault(candidate => candidate.TargetReceiptId == receipt.Id);
        var state = correction is null
            ? "current"
            : correction.Action == CorrectionRules.Void ? "voided" : "superseded";
        var current = correction is null;
        string? customerKind = null;
        Guid? customerId = null;
        string? customerName = null;
        bool? customerActive = null;
        if (customer && receipt.CustomerCompanyId is Guid companyId && names.Companies.TryGetValue(companyId, out var company))
        {
            customerKind = CustomerParty.Company;
            customerId = companyId;
            customerName = company.Name;
            customerActive = company.IsActive;
        }
        else if (customer && receipt.CustomerContactId is Guid contactId && names.Contacts.TryGetValue(contactId, out var contact))
        {
            customerKind = CustomerParty.Contact;
            customerId = contactId;
            customerName = contact.Name;
            customerActive = contact.IsActive;
        }

        var amount = AccountValidation.FormatWhole(receipt.Amount);
        var allocated = customer ? allocation?.Allocated ?? 0 : 0;
        var commitment = customer ? allocation?.Commitment ?? 0 : 0;
        var unapplied = current ? receipt.Amount - allocated - commitment : 0;
        string effect;
        string? unappliedAmount;
        if (!current)
        {
            effect = state == "voided" ? "Voided" : "Superseded";
            unappliedAmount = customer ? AccountValidation.FormatWhole(0) : null;
        }
        else if (!customer)
        {
            effect = ReceiptRules.Label;
            unappliedAmount = null;
        }
        else
        {
            unappliedAmount = AccountValidation.FormatWhole(unapplied);
            effect = commitment > 0
                ? ReceiptRules.RefundCommitment
                : unapplied == 0 && allocated > 0 ? "Allocated" : ReceiptRules.Unapplied;
        }

        return new ReceiptResponse(
            receipt.Id,
            accounts ? receipt.AccountId : null,
            accounts && names.Accounts.TryGetValue(receipt.AccountId, out var accountName) ? accountName : null,
            customerKind,
            customerId,
            customerName,
            customerActive,
            amount,
            receipt.Currency,
            receipt.BusinessOn.ToString("yyyy-MM-dd"),
            customer ? receipt.Note : null,
            effect,
            unappliedAmount,
            receipt.Declaration,
            current,
            state,
            accounts && sequences.TryGetValue(receipt.Id, out var sequence) ? sequence : null,
            receipt.RecordedAt,
            chain,
            customer ? AccountValidation.FormatWhole(allocated) : null,
            customer ? allocation?.Version ?? 0 : null,
            customer ? allocation?.History : null,
            customer ? AccountValidation.FormatWhole(commitment) : null);
    }

    private static ReceiptChainEntry ChainEntry(
        CustomerReceipt receipt,
        IReadOnlyList<ReceiptCorrection> corrections,
        NameMaps names,
        bool accounts)
    {
        var correction = corrections.SingleOrDefault(candidate => candidate.TargetReceiptId == receipt.Id);
        var state = correction is null
            ? "current"
            : correction.Action == CorrectionRules.Void ? "voided" : "superseded";
        return new ReceiptChainEntry(
            receipt.Id,
            accounts ? receipt.AccountId : null,
            accounts && names.Accounts.TryGetValue(receipt.AccountId, out var accountName) ? accountName : null,
            AccountValidation.FormatWhole(receipt.Amount),
            receipt.BusinessOn.ToString("yyyy-MM-dd"),
            state,
            correction?.Id,
            correction?.Action);
    }

    private static List<Guid> ChainReceiptIds(Guid receiptId, IReadOnlyList<ReceiptCorrection> corrections)
    {
        var createdBy = corrections
            .Where(correction => correction.ReplacementReceiptId is not null)
            .ToDictionary(correction => correction.ReplacementReceiptId!.Value);
        var byTarget = corrections.ToDictionary(correction => correction.TargetReceiptId);
        var current = receiptId;
        var guard = 0;
        while (createdBy.TryGetValue(current, out var previous))
        {
            if (++guard > corrections.Count + 1)
            {
                break;
            }

            current = previous.TargetReceiptId;
        }

        var ids = new List<Guid>();
        while (true)
        {
            ids.Add(current);
            if (!byTarget.TryGetValue(current, out var next) || next.ReplacementReceiptId is not Guid replacementId)
            {
                break;
            }

            current = replacementId;
            if (ids.Count > corrections.Count + 1)
            {
                break;
            }
        }

        return ids;
    }

    private static void RejectBreach(
        MoneyAccount account,
        IReadOnlyList<LedgerMovement> movements,
        IReadOnlyList<LedgerTransfer> transfers,
        IReadOnlyList<LedgerCorrection> corrections,
        IReadOnlyList<LedgerReceipt> receipts,
        IReadOnlyList<LedgerReceiptCorrection> receiptCorrections,
        IReadOnlyList<LedgerPayment> payments,
        IReadOnlyList<LedgerSupplierPaymentCorrection> supplierPaymentCorrections,
        IReadOnlyList<LedgerPayment> supplierAdvances,
        IReadOnlyList<LedgerSupplierPaymentCorrection> supplierAdvanceCorrections,
        IReadOnlyList<LedgerPayment> supplierRefunds,
        IReadOnlyList<LedgerSupplierPaymentCorrection> supplierRefundCorrections,
        IReadOnlyList<LedgerPayment> customerRefunds,
        IReadOnlyList<LedgerSupplierPaymentCorrection> customerRefundCorrections,
        string field,
        string below,
        string above)
    {
        var entries = EffectiveHistory.ForAccount(
            account.Id,
            movements,
            transfers,
            corrections,
            receipts,
            receiptCorrections,
            payments,
            supplierPaymentCorrections,
            supplierAdvances,
            supplierAdvanceCorrections,
            supplierRefunds,
            supplierRefundCorrections,
            customerRefunds,
            customerRefundCorrections);
        var breach = EffectiveHistory.FirstBreach(account.OpeningAmount, entries);
        if (breach is null)
        {
            return;
        }

        var message = breach < 0m ? below : above;
        throw RequestException.Validation(field, $"{account.Name}: {message}");
    }

    private static LedgerMovement Incoming(Guid accountId, Guid receiptId, decimal amount, DateOnly businessOn, int sequence) =>
        new(
            Guid.CreateVersion7(),
            accountId,
            null,
            null,
            AccountMovementDirection.In,
            ReceiptRules.Purpose,
            null,
            amount,
            businessOn,
            sequence,
            receiptId,
            null);

    private static LedgerMovement Offset(Guid accountId, Guid correctionId, decimal amount, DateOnly businessOn, int sequence) =>
        new(
            Guid.CreateVersion7(),
            accountId,
            null,
            null,
            AccountMovementDirection.Out,
            ReceiptCorrectionRules.Purpose,
            ReceiptCorrectionRules.Offset,
            amount,
            businessOn,
            sequence,
            null,
            correctionId);

    private async Task<int> NextSequenceAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var max = await db.Movements
            .Where(movement => movement.AccountId == accountId)
            .MaxAsync(movement => (int?)movement.PostingSequence, cancellationToken);
        return (max ?? 0) + 1;
    }

    private Task<string?> TimeZoneIdAsync(CancellationToken cancellationToken) =>
        db.CompanyProfiles.AsNoTracking().Select(profile => profile.TimeZone).SingleOrDefaultAsync(cancellationToken);

    private static ReceiptPage CleanPage(int page, int pageSize)
    {
        if (page < 1)
        {
            throw RequestException.Validation("page", "Page must be 1 or greater.");
        }

        if (pageSize is not (50 or 100))
        {
            throw RequestException.Validation("pageSize", "Choose a page size of 50 or 100.");
        }

        return new ReceiptPage(page, pageSize);
    }

    private static string? LikePattern(string? search)
    {
        var term = search?.Trim();
        if (string.IsNullOrEmpty(term))
        {
            return null;
        }

        return "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }

    private static void RequireRead(Caller actor)
    {
        if (!ReceiptValidation.CanSeeAccounts(actor) && !ReceiptValidation.CanSeeCustomer(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireRecord(Caller actor)
    {
        if (!ReceiptValidation.CanRecord(actor))
        {
            throw Forbidden();
        }
    }

    private static void RequireAllocate(Caller actor)
    {
        if (!ReceiptValidation.CanAllocate(actor))
        {
            throw Forbidden();
        }
    }

    private async Task<ReceiptResponse> ReadRecordedAsync(Caller actor, Guid receiptId, Guid idempotencyKey, CancellationToken cancellationToken)
    {
        RequireRecord(actor);
        if (await RecordedWithAllocationAsync(receiptId, idempotencyKey, cancellationToken))
        {
            RequireAllocate(actor);
        }

        return await ReadForRecorderAsync(actor, receiptId, cancellationToken);
    }

    private async Task RequireCorrectAsync(Caller actor, CancellationToken cancellationToken)
    {
        if (!ReceiptValidation.CanSeeAccounts(actor)
            || !ReceiptValidation.CanSeeCustomer(actor)
            || !await directors.IsActiveDirectorAsync(actor.UserId, cancellationToken))
        {
            throw Forbidden();
        }
    }

    private static bool IsDuplicateTarget(DbUpdateException exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && postgres.ConstraintName is not null
                && postgres.ConstraintName.Contains("target", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static RequestException Forbidden() =>
        new(ErrorCodes.Forbidden, "You do not have permission for this action.", 403);

    private static RequestException NotMatched() =>
        new(ErrorCodes.NotFound, ReceiptRules.NotFoundMessage, 404);

    private static RequestException CorrectionNotMatched() =>
        new(ErrorCodes.NotFound, ReceiptCorrectionRules.NotFoundMessage, 404);

    private sealed record ReceiptPage(int Page, int PageSize);

    private sealed record CustomerPair(Guid? CompanyId, Guid? ContactId);

    private sealed record NameMaps(
        IReadOnlyDictionary<Guid, string> Accounts,
        IReadOnlyDictionary<Guid, (string Name, bool IsActive)> Companies,
        IReadOnlyDictionary<Guid, (string Name, bool IsActive)> Contacts);
}
