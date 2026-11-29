using Lithograph.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lithograph.Infrastructure.Modules.Finance;

internal static class ReimbursementBalances
{
    // A sealed payout movement both spent the money and settled this entitlement.
    // Current reads sum those movements; they never modify the original approval.
    internal static IQueryable<Row> Query(LithographDbContext db) =>
        from r in db.ApprovedReimbursements.AsNoTracking()
        join employee in db.Employees on r.EmployeeId equals employee.Id
        select new Row
        {
            Id = r.Id,
            EmployeeId = r.EmployeeId,
            EmployeeName = employee.FullName,
            ApprovedAt = r.RecordedAt,
            Approved = r.Amount,
            Paid = db.Movements.Where(m => m.ReimbursementId == r.Id).Sum(m => (decimal?)m.Amount) ?? 0m,
        };

    internal sealed class Row
    {
        public Guid Id { get; init; }
        public Guid EmployeeId { get; init; }
        public required string EmployeeName { get; init; }
        public DateTimeOffset ApprovedAt { get; init; }
        public decimal Approved { get; init; }
        public decimal Paid { get; init; }
    }
}
