using System.Globalization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Application.Modules.Finance;
using Lithograph.Application.Modules.Purchasing;
using Lithograph.Domain.Modules.Finance;
using Lithograph.Domain.Modules.People;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

public sealed partial class SalaryPeriodAdministration
{
    public Task<SalaryLookupPage<SalaryEmployeeOption>> ListEmployeesAsync(
        Caller actor, string? search, int page, int pageSize, CancellationToken token) =>
        EmployeeOptions(actor, SalaryAccess.Prepare, search, page, pageSize, token);

    public Task<SalaryLookupPage<SalaryEmployeeOption>> RecipientsAsync(
        Caller actor, string? search, int page, int pageSize, CancellationToken token) =>
        EmployeeOptions(actor, SalaryAccess.RecordAdvance, search, page, pageSize, token);

    private Task<SalaryLookupPage<SalaryEmployeeOption>> EmployeeOptions(
        Caller actor, string action, string? search, int page, int pageSize, CancellationToken token) =>
        runner.ReadSnapshotAsync(async ct =>
        {
            var verified = await RequireAccess(actor, action, ct);
            var list = PurchasingValidation.CleanPage(search, page, pageSize);
            var employees = ActiveEmployees(list.Pattern);
            if (verified.HasValue) employees = employees.Where(e => e.Id != verified.Value);
            var total = await employees.CountAsync(ct);
            var items = await employees.OrderBy(e => e.FullName).ThenBy(e => e.Id)
                .Skip(Offset(page, pageSize, total)).Take(pageSize)
                .Select(e => new SalaryEmployeeOption(e.Id, e.FullName)).ToListAsync(ct);
            return new SalaryLookupPage<SalaryEmployeeOption>(items, page, pageSize, total);
        }, token);

    public Task<SalaryLookupPage<SalaryPeriodOption>> ListPeriodsAsync(
        Caller actor, string? search, string? month, int page, int pageSize, CancellationToken token) =>
        runner.ReadSnapshotAsync(async ct =>
        {
            await RequireAccess(actor, SalaryAccess.View, ct);
            var list = PurchasingValidation.CleanPage(search, page, pageSize);
            var periods = db.SalaryPeriods.AsNoTracking();
            if (month is not null)
            {
                if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
                    throw RequestException.Validation("month", "Select a calendar month (YYYY-MM).");
                periods = periods.Where(p => p.Month == first);
            }

            var matches = from p in periods
                          join e in ActiveEmployees(list.Pattern) on p.EmployeeId equals e.Id
                          select new { p.Id, p.EmployeeId, e.FullName, p.Month };
            var total = await matches.CountAsync(ct);
            var rows = await matches.OrderBy(r => r.FullName).ThenBy(r => r.EmployeeId).ThenByDescending(r => r.Month)
                .Skip(Offset(page, pageSize, total)).Take(pageSize)
                .Select(r => new { r.Id, r.EmployeeId, r.FullName, r.Month, Approved = db.SalaryObligations.Any(o => o.PeriodId == r.Id) })
                .ToListAsync(ct);
            var items = rows.Select(r => new SalaryPeriodOption(r.Id, r.EmployeeId, r.FullName,
                r.Month.ToString("yyyy-MM", CultureInfo.InvariantCulture), r.Approved ? "approved" : "draft")).ToArray();
            return new SalaryLookupPage<SalaryPeriodOption>(items, page, pageSize, total);
        }, token);

    private IQueryable<Employee> ActiveEmployees(string? pattern)
    {
        var employees = db.Employees.AsNoTracking().Where(e => e.IsActive);
        return pattern is null ? employees : employees.Where(e => EF.Functions.ILike(e.FullName, pattern, "\\"));
    }

    // Even int.MaxValue is a valid (empty) page; don't wrap a large offset back to page one.
    private static int Offset(int page, int pageSize, int total) => (int)Math.Min(((long)page - 1) * pageSize, total);
}
