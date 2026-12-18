using System.Net;
using System.Net.Http.Json;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Platform;
using Lithograph.Domain.Modules;
using Lithograph.Domain.Modules.Access;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Lithograph.IntegrationTests;

public sealed partial class WorkTests
{
    private const string LoanPath = "/api/finance/loan-events";
    private const string WagePath = "/api/finance/salary-payments";
    private const string PayoutPath = "/api/finance/reimbursement-payouts";
    private static readonly DateOnly PaymentDate = new(2026, 10, 16);
    private static CancellationToken OpeningCt => TestContext.Current.CancellationToken;

    private static async Task<T> OpeningResponse<T>(Task<HttpResponseMessage> task)
    {
        using var response = await task;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(OpeningCt));
        return (await response.Content.ReadFromJsonAsync<T>(OpeningCt))!;
    }

    // Use a separate removable fixture role. Catalog sync must never grant salary/loan access.
    private async Task<OpeningDraft> EmployeeExample(HttpClient client)
    {
        var draft = await OpeningExample(client);
        var role = await CreateRoleAsync(client, "Synthetic opening", []);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var director = await db.Users.Select(u => u.Id).SingleAsync(OpeningCt);
        var subject = await OpeningResponse<IdBody>(AuthClient.PostAsync(client, "/api/people/employees",
            new { fullName = "Synthetic technician", initials = "ST", avatarColor = "teal", isActive = true }));
        await OpeningResponse<IdBody>(AuthClient.PostAsync(client, "/api/people/employees",
            new { fullName = "Synthetic reviewer", initials = "SR", avatarColor = "teal", isActive = true, userId = director }));
        await scope.ServiceProvider.GetRequiredService<ICommandRunner>().RunAsync(async (ctx, ct) =>
        {
            foreach (var code in SalaryAccess.Capabilities.Concat([LoanAccess.View, LoanAccess.Record, BalanceCheckAccess.View, BalanceCheckAccess.Save]))
            {
                var id = Guid.NewGuid();
                db.Permissions.Add(new Permission
                {
                    Id = id, Code = code, Name = code, Module = "salary_test", Enforced = true, CreatedAt = ctx.UtcNow,
                });
                db.RolePermissions.Add(new RolePermission { PermissionId = id, RoleId = role, AssignedAt = ctx.UtcNow });
            }
            db.UserRoles.Add(new UserRole { UserId = director, RoleId = role, AssignedAt = ctx.UtcNow });
            await ctx.FlushAsync(ModuleNames.Access, ct);
        }, OpeningCt);
        var day = draft.StartingOn.AddDays(-1);
        return draft with
        {
            Employees =
            [
                new("Held cash", day, "expenseAdvance", subject.Id, 50000),
                new("Travel voucher", day, "reimbursement", subject.Id, 30000),
                new("Wage advance", day, "salaryAdvance", subject.Id, 40000),
                new("August arrears", day, "salaryArrears", subject.Id, 50000, "2026-08"),
                new("September arrears", day, "salaryArrears", subject.Id, 180000, "2026-09"),
            ],
            Loans = [new("Contract A", day, "Synthetic lender", 700000), new("Contract B", day, "Synthetic lender", 100000)],
        };
    }

    private static async Task<OpeningReview> OpenAll(HttpClient client, OpeningDraft draft)
    {
        var review = await OpeningResult(await SaveDraft(client, draft, 0));
        var totals = review.Totals;
        Assert.Equal((50000m, 30000m, 40000m, 230000m, 800000m), (totals.ExpenseAdvances, totals.Reimbursements,
            totals.SalaryAdvances, totals.SalaryArrears, totals.LoanPrincipal));
        var request = new ConfirmOpening(Guid.NewGuid(), 1, true);
        var posted = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", request));
        Assert.Equal("completed", posted.Stage);
        Assert.Equal(totals, posted.Totals);
        var retry = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm", request));
        Assert.Equal(posted.Positions, retry.Positions);
        return posted;
    }

    private static OpeningPosition Source(OpeningReview review, string reference) =>
        review.Positions.Single(p => p.Reference == reference);

    private static RecordLoanEvent LoanPayment(Guid id, Guid account, string amount, string? principal, string? interest = null) =>
        new(Guid.NewGuid(), account, "payment", "Synthetic lender", amount, PaymentDate, true, false, principal, interest, id);

    [Fact]
    public async Task FinancialOpening_EmployeesAndLoans_CorrectionsAndCompetingPrincipal()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await EmployeeExample(client);
        var opened = await OpenAll(client, draft);
        var cash = Source(opened, "Desk count").SourceId;
        var bank = Source(opened, "Bank statement").SourceId;
        var loan = Source(opened, "Contract B").SourceId;
        var current = opened;
        foreach (var (reference, amount) in new[] { ("Wage advance", 50000), ("August arrears", 65000),
            ("Travel voucher", 35000), ("Held cash", 60000), ("Contract B", 110000) })
        {
            var old = Source(current, reference);
            var correction = new CorrectOpening(Guid.NewGuid(), current.Revision, old.FactId, amount, "Original statement checked", true);
            current = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/corrections", correction));
            Assert.Equal(old.FactId, Source(current, reference).PreviousId);
            Assert.Equal((decimal)amount, Source(current, reference).Remaining);
            var replay = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/corrections", correction));
            Assert.Equal(current.Revision, replay.Revision);
        }
        Assert.Equal(0, await MovementCountAsync());
        var august = Source(opened, "August arrears").SourceId;
        var salary = await client.GetFromJsonAsync<SalaryDetail>($"/api/finance/salary-periods/{august}", OpeningCt);
        Assert.True(salary!.OpeningArrears);
        Assert.Null(salary.Components);
        Assert.Equal(("2026-08", "65000", "50000"), (salary.Month, salary.Net, salary.Approval!.Amount));
        var pay = new RecordSalaryPayment(draft.Employees![0].EmployeeId, cash, "65000", AllocationDay, Guid.NewGuid());
        var wages = await OpeningResponse<SalaryPaymentReceipt>(AuthClient.PostAsync(client, WagePath, pay));
        Assert.Equal("0", Assert.Single(wages.Allocations).Remaining);

        var invalid = LoanPayment(loan, bank, "10000", "10000") with { Lender = "Other lender" };
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, LoanPath, invalid)).StatusCode);
        var left = LoanPayment(loan, cash, "80000", "80000");
        var right = LoanPayment(loan, bank, "80000", "80000");
        var attempts = await Task.WhenAll(AuthClient.PostAsync(client, LoanPath, left), AuthClient.PostAsync(client, LoanPath, right));
        Assert.Single(attempts, a => a.IsSuccessStatusCode);
        Assert.Single(attempts, a => a.StatusCode == HttpStatusCode.BadRequest);
        var winner = attempts[0].IsSuccessStatusCode ? left : right;
        var switched = winner with { LoanId = Source(opened, "Contract A").SourceId };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await AuthClient.PostAsync(client, LoanPath, switched)).StatusCode);
        var underfunded = LoanPayment(loan, cash, "300000", "30000", "270000");
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, LoanPath, underfunded)).StatusCode);
        Assert.Equal(0, await IdempotencyCountAsync(underfunded.IdempotencyKey));
        Assert.Equal(1, await FinanceCountAsync("finance.loan_events"));
        Assert.Equal(2, await MovementCountAsync());
        var balances = await client.GetFromJsonAsync<LoanBalance[]>(LoanPath + "/loans", OpeningCt);
        Assert.Equal("30000", balances!.Single(l => l.LoanId == loan).RemainingPrincipal);
    }

    [Fact]
    public async Task FinancialOpening_EmployeesAndLoans_FailedPurchaseRollsBackTheWholeConfirmation()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await EmployeeExample(client);
        var invalid = draft.Purchases[0] with { Allocations = [new(null, "order", Guid.NewGuid(), null, null, "1")] };
        await OpeningResult(await SaveDraft(client, draft with { Purchases = [invalid] }, 0));
        var request = new ConfirmOpening(Guid.NewGuid(), 1, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, OpeningPath + "/confirm", request)).StatusCode);
        Assert.Equal(0, await IdempotencyCountAsync(request.IdempotencyKey));
        foreach (var table in new[] { "accounts", "opening_facts", "salary_periods", "salary_obligations",
            "salary_advances", "expense_advances", "approved_reimbursements", "obligations", "movements" })
            Assert.Equal(0, await FinanceCountAsync($"finance.{table}"));
        Assert.Equal("draft", (await OpeningResult(await client.GetAsync(OpeningPath, OpeningCt))).Stage);
        await OpeningResult(await SaveDraft(client, draft, 1));
        Assert.Equal(HttpStatusCode.Conflict, (await AuthClient.PostAsync(client, OpeningPath + "/confirm", request)).StatusCode);
        var confirmed = await OpeningResult(await AuthClient.PostAsync(client, OpeningPath + "/confirm",
            new ConfirmOpening(Guid.NewGuid(), 2, true)));
        Assert.Equal("completed", confirmed.Stage);
        Assert.Equal(2, await FinanceCountAsync("finance.salary_obligations"));
    }

    [Fact]
    public async Task FinancialOpening_EmployeesAndLoans_RecheckIdentityPermissionsHistoryAndRecovery()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var d = await EmployeeExample(client);
        var employee = d.Employees![0].EmployeeId;
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        var user = await db.Users.Select(u => u.Id).SingleAsync(OpeningCt);
        var reviewer = await db.Employees.Where(e => e.UserId == user).Select(e => e.Id).SingleAsync(OpeningCt);
        var self = d with { Employees = [d.Employees[3] with { EmployeeId = reviewer }] };
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveDraft(client, self, 0)).StatusCode);
        var duplicate = d with { Employees = [d.Employees[3], d.Employees[3] with { Reference = "Other evidence" }] };
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveDraft(client, duplicate, 0)).StatusCode);
        await OpeningResult(await SaveDraft(client, d with { Employees = null, Loans = null }, 0));
        var incomplete = new ConfirmOpening(Guid.NewGuid(), 1, true);
        Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, OpeningPath + "/confirm", incomplete)).StatusCode);
        await OpeningResult(await SaveDraft(client, d, 1));
        var confirm = new ConfirmOpening(Guid.NewGuid(), 2, true);
        Task<HttpResponseMessage> Confirm() => AuthClient.PostAsync(client, OpeningPath + "/confirm", confirm);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id=NULL WHERE id={reviewer}", OpeningCt);
        Assert.Equal(HttpStatusCode.Forbidden, (await Confirm()).StatusCode);
        Assert.Equal(0, await FinanceCountAsync("finance.accounts"));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id={user} WHERE id={reviewer}", OpeningCt);
        var posted = await OpeningResult(await Confirm());
        var cash = Source(posted, "Desk count").SourceId;
        var salary = new RecordSalaryPayment(employee, cash, "10000", AllocationDay, Guid.NewGuid());
        var repayment = LoanPayment(Source(posted, "Contract A").SourceId, cash, "5000", "5000");
        var payout = new ReimbursementPayoutInput(Guid.NewGuid(), Source(posted, "Travel voucher").SourceId, cash, "5000", AllocationDay);
        await OpeningResponse<SalaryPaymentReceipt>(AuthClient.PostAsync(client, WagePath, salary));
        await OpeningResponse<LoanReceipt>(AuthClient.PostAsync(client, LoanPath, repayment));
        await OpeningResponse<ReimbursementReceipt>(AuthClient.PostAsync(client, PayoutPath, payout));
        var role = await CreateRoleAsync(client, "Cash only", [await PermissionIdAsync(client, PermissionCatalog.ViewAccountsCode)]);
        await CreateUserAsync(client, "desk", [role]);
        using var desk = await SignedInAsync("desk");
        var raw = await desk.GetStringAsync($"/api/finance/accounts/{cash}/history?page=1&pageSize=50", OpeningCt);
        foreach (var secret in new[] { "salary", "loan", "reimbursement", "Synthetic lender", "Contract A", employee.ToString() })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);
        foreach (var route in new[] { OpeningPath, LoanPath + "/loans", $"{WagePath}/employees/{employee}/settlement" })
            Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync(route, OpeningCt)).StatusCode);

        // A changed verified identity cannot replay an earlier approval, salary or reimbursement.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id=NULL WHERE id={reviewer}", OpeningCt);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id={user} WHERE id={employee}", OpeningCt);
        Assert.Equal(HttpStatusCode.Forbidden, (await Confirm()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthClient.PostAsync(client, WagePath, salary)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthClient.PostAsync(client, PayoutPath, payout)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{WagePath}/recoveries/{salary.IdempotencyKey}", OpeningCt)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{PayoutPath}/recoveries/{payout.IdempotencyKey}", OpeningCt)).StatusCode);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id=NULL WHERE id={employee}", OpeningCt);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE people.employees SET user_id={user} WHERE id={reviewer}", OpeningCt);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM access.role_permissions WHERE permission_id IN
            (SELECT id FROM access.permissions WHERE code IN ({SalaryAccess.View},{LoanAccess.View}))
            """, OpeningCt);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(OpeningPath, OpeningCt)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Confirm()).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AuthClient.PostAsync(client, LoanPath, repayment)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{LoanPath}/recoveries/{repayment.IdempotencyKey}", OpeningCt)).StatusCode);
        Assert.Equal(3, await MovementCountAsync());
    }

    [Fact]
    public async Task FinancialOpening_EmployeesAndLoans_RejectUnbackedAndOverdrawnPostingsInDatabase()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await EmployeeExample(client);
        var opened = await OpenAll(client, draft);
        var loan = Source(opened, "Contract B").SourceId;
        var bank = Source(opened, "Bank statement").SourceId;
        await OpeningResponse<LoanReceipt>(AuthClient.PostAsync(client, LoanPath, LoanPayment(loan, bank, "90000", "90000")));
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<LithographDbContext>();
        async Task Reject(string message, FormattableString sql)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(sql, OpeningCt));
            Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
            Assert.Equal(message, ex.MessageText);
        }
        await Reject("Missing employee opening", $"""
            INSERT INTO finance.salary_advances(id,employee_id,recorder_employee_id,movement_id)
            SELECT gen_random_uuid(),employee_id,recorder_employee_id,NULL FROM finance.salary_advances
            """);
        await Reject("Missing employee opening", $"""
            INSERT INTO finance.approved_reimbursements(id,employee_id,amount,currency,actor_user_id,recorded_at,contribution_id)
            SELECT gen_random_uuid(),employee_id,amount,currency,actor_user_id,recorded_at,NULL FROM finance.approved_reimbursements
            """);
        await Reject("Missing employee opening", $"""
            INSERT INTO finance.expense_advances(id,employee_id,amount,currency,actor_user_id,recorded_at,account_id,idempotency_key,business_on)
            SELECT gen_random_uuid(),employee_id,amount,currency,actor_user_id,recorded_at,NULL,gen_random_uuid(),business_on
              FROM finance.expense_advances
            """);
        await Reject("Opening amount is below effective settlements.", $"""
            WITH correction AS (
                INSERT INTO finance.opening_revisions
                    (id,revision,previous_id,action,starting_on,draft,reason,actor_user_id,idempotency_key,recorded_at)
                SELECT gen_random_uuid(),revision+1,id,'correct',starting_on,draft,'Capacity probe',actor_user_id,gen_random_uuid(),now()
                FROM finance.opening_revisions WHERE revision=2 RETURNING id
            )
            INSERT INTO finance.opening_facts
                (id,revision_id,previous_id,source_id,kind,reference,business_on,amount,lender)
            SELECT gen_random_uuid(),c.id,f.id,f.source_id,f.kind,f.reference,f.business_on,89999,f.lender
            FROM finance.opening_facts f CROSS JOIN correction c WHERE f.id={loan}
            """);
        Assert.Equal(2, await db.OpeningRevisions.CountAsync(OpeningCt));
        Assert.Equal(1, await MovementCountAsync());
    }

    [Fact]
    public async Task FinancialOpening_EmployeesAndLoans_SettleIndependentlyAndMatchM9()
    {
        await fixture.ResetAsync();
        using var client = await DirectorClientAsync();
        var draft = await EmployeeExample(client);
        var posted = await OpenAll(client, draft);
        var cash = Source(posted, "Desk count").SourceId;
        var bank = Source(posted, "Bank statement").SourceId;
        var employee = draft.Employees![0].EmployeeId;
        var august = Source(posted, "August arrears").SourceId;
        var september = Source(posted, "September arrears").SourceId;
        var expense = Source(posted, "Held cash").SourceId;
        var reimbursement = Source(posted, "Travel voucher").SourceId;
        var advance = Source(posted, "Wage advance").SourceId;
        var loan = Source(posted, "Contract A").SourceId;
        Assert.Equal(0, await MovementCountAsync());
        Assert.Equal("300000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal("1200000", await AccountBalanceAsync(client, "City"));
        Assert.Equal(0, await FinanceCountAsync("finance.personal_contributions"));
        var purchase = posted.Documents.Single(d => d.Reference == "Board invoice");
        var applied = await OpeningResponse<ExpenseAdvanceApplicationResponse>(AuthClient.PostAsync(client,
            "/api/finance/expense-advances/applications", new
            {
                advanceId = expense, purchaseId = purchase.OwnerId, amount = "30000", idempotencyKey = Guid.NewGuid(),
            }));
        Assert.Equal(("20000", "60000"), (applied.Held, applied.PayableRemaining));
        var application = new ApplySalaryAdvance(september, "25000", Guid.NewGuid(), "40000", "180000");
        var path = $"/api/finance/salary-advances/{advance}/applications";
        var receipt = await OpeningResponse<ApplicationReceipt>(AuthClient.PostAsync(client, path, application));
        Assert.Equal(("15000", "155000"), (receipt.Unapplied, receipt.RemainingDue));
        Assert.Equal(receipt, await OpeningResponse<ApplicationReceipt>(AuthClient.PostAsync(client, path, application)));
        Assert.Equal(0, await MovementCountAsync());
        var returned = await OpeningResponse<ExpenseAdvanceReturnResponse>(AuthClient.PostAsync(client,
            "/api/finance/expense-advances/returns", new
            {
                advanceId = expense, accountId = cash, amount = "5000", businessOn = AllocationDay, idempotencyKey = Guid.NewGuid(),
            }));
        Assert.Equal("15000", returned.Held);
        var payout = new ReimbursementPayoutInput(Guid.NewGuid(), reimbursement, cash, "10000", AllocationDay);
        var paid = await OpeningResponse<ReimbursementReceipt>(AuthClient.PostAsync(client, PayoutPath, payout));
        Assert.Equal("20000", paid.Reimbursement.Remaining);
        var wages = new RecordSalaryPayment(employee, cash, "120000", AllocationDay, Guid.NewGuid());
        var salary = await OpeningResponse<SalaryPaymentReceipt>(AuthClient.PostAsync(client, WagePath, wages));
        Assert.Contains(salary.Allocations, a => a.PeriodId == august && a.Amount == "50000" && a.Remaining == "0");
        Assert.Contains(salary.Allocations, a => a.PeriodId == september && a.Amount == "70000" && a.Remaining == "85000");
        var payment = LoanPayment(loan, bank, "110000", "100000", "10000");
        var first = await OpeningResponse<LoanReceipt>(AuthClient.PostAsync(client, LoanPath, payment));
        Assert.Equal(first, await OpeningResponse<LoanReceipt>(AuthClient.PostAsync(client, LoanPath, payment)));
        Assert.Equal(first, await client.GetFromJsonAsync<LoanReceipt>($"{LoanPath}/recoveries/{payment.IdempotencyKey}", OpeningCt));
        await OpeningResponse<LoanReceipt>(AuthClient.PostAsync(client, LoanPath, LoanPayment(loan, bank, "5000", null, "5000")));
        var loans = await client.GetFromJsonAsync<LoanBalance[]>(LoanPath + "/loans", OpeningCt);
        Assert.Equal("600000", loans!.Single(l => l.LoanId == loan).RemainingPrincipal);
        Assert.Equal("100000", loans!.Single(l => l.Reference == "Contract B").RemainingPrincipal);
        var after = await OpeningResult(await client.GetAsync(OpeningPath, OpeningCt));
        Assert.Equal(posted.Totals, after.Totals);
        Assert.Equal(85000m, Source(after, "September arrears").Remaining);
        Assert.Equal(15000m, Source(after, "Wage advance").Remaining);
        Assert.Equal(15000m, Source(after, "Held cash").Remaining);
        Assert.Equal(20000m, Source(after, "Travel voucher").Remaining);
        Assert.Equal(600000m, Source(after, "Contract A").Remaining);
        Assert.Equal("175000", await AccountBalanceAsync(client, "Desk"));
        Assert.Equal("1085000", await AccountBalanceAsync(client, "City"));
        var checks = $"/api/finance/accounts/{bank}/balance-checks";
        var preview = await OpeningResponse<BalanceReview>(AuthClient.PostAsync(client, checks + "/preview",
            new PreviewBalanceCheck(PaymentDate, "1085000")));
        Assert.Equal("0", preview.Difference);
        var saved = await OpeningResponse<SavedObservation>(AuthClient.PostAsync(client, checks,
            new SaveBalanceCheck(PaymentDate, preview.Observed, preview.ReviewedLedger, preview.ReviewToken, Guid.NewGuid())));
        Assert.Equal("1085000", saved.ReviewedLedger);
        Assert.Equal(5, await MovementCountAsync());
        foreach (var (reference, amount) in new[] { ("Wage advance", 24999), ("September arrears", 94999),
            ("Travel voucher", 9999), ("Held cash", 34999), ("Contract A", 99999) })
        {
            var invalid = new CorrectOpening(Guid.NewGuid(), 2, Source(after, reference).FactId, amount, "Rechecked source", true);
            Assert.Equal(HttpStatusCode.BadRequest, (await AuthClient.PostAsync(client, OpeningPath + "/corrections", invalid)).StatusCode);
        }
        Assert.Equal(2, await FinanceCountAsync("finance.opening_revisions"));
        Assert.Equal(5, await MovementCountAsync());
    }
}
