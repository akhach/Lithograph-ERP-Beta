using System.Globalization;
using System.Text.Json.Serialization;
using Lithograph.Application.Errors;
using Lithograph.Application.Modules.Access;
using Lithograph.Domain.Modules.Finance;

namespace Lithograph.Application.Modules.Finance;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SalaryComponents(string BasePay, string OvertimeHours, string OvertimeRate, string JobPay, string Bonus, string Deductions)
{
    public void SetInputs(SalaryPeriod period)
    {
        period.BasePay = Component(BasePay, nameof(BasePay));
        period.OvertimeHours = Component(OvertimeHours, nameof(OvertimeHours));
        period.OvertimeRate = Component(OvertimeRate, nameof(OvertimeRate));
        period.JobPay = Component(JobPay, nameof(JobPay));
        period.Bonus = Component(Bonus, nameof(Bonus));
        period.Deductions = Component(Deductions, nameof(Deductions));
    }

    // Decimal.TryParse can succeed by rounding. Only accept a value if its plain decimal
    // representation preserves every input digit (apart from insignificant zeroes).
    private static decimal Component(string text, string field)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 64 ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
            text.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            text.StartsWith('.') || text.EndsWith('.'))
        {
            throw InvalidComponent(field);
        }

        var canonical = text.Contains('.') ? text.TrimEnd('0').TrimEnd('.') : text;
        if (canonical.TrimStart('0') != Text(value).TrimStart('0')) throw InvalidComponent(field);
        return value;
    }

    private static RequestException InvalidComponent(string field) =>
        RequestException.Validation(field, "Enter a nonnegative, exactly representable plain decimal.");

    public static SalaryComponents From(SalaryPeriod p) =>
        new(Text(p.BasePay), Text(p.OvertimeHours), Text(p.OvertimeRate), Text(p.JobPay), Text(p.Bonus), Text(p.Deductions));

    private static string Text(decimal value) => value.ToString("0.############################", CultureInfo.InvariantCulture);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateSalary(Guid EmployeeId, string Month, SalaryComponents Components, Guid IdempotencyKey);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EditSalary(int ExpectedVersion, SalaryComponents Components);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApproveSalary(int ExpectedVersion, Guid IdempotencyKey);

public sealed record SalaryApproval(int ReviewedVersion, string Amount, Guid ActorUserId, Guid ApproverEmployeeId, DateTimeOffset ApprovedAt);
public sealed record SalaryDetail(Guid Id, Guid EmployeeId, string EmployeeName, string Month, int Version, string Status,
    SalaryComponents? Components, string Net, string Currency, SalaryApproval? Approval,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool OpeningArrears = false);

public sealed record SalaryEmployeeOption(Guid EmployeeId, string EmployeeName);
public sealed record SalaryPeriodOption(Guid Id, Guid EmployeeId, string EmployeeName, string Month, string Status);
public sealed record SalaryLookupPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public interface ISalaryPeriods
{
    Task<SalaryLookupPage<SalaryEmployeeOption>> ListEmployeesAsync(Caller actor, string? search, int page, int pageSize, CancellationToken token);
    Task<SalaryLookupPage<SalaryPeriodOption>> ListPeriodsAsync(Caller actor, string? search, string? month, int page, int pageSize, CancellationToken token);
    Task<SalaryDetail> CreateAsync(Caller actor, CreateSalary input, CancellationToken token);
    Task<SalaryDetail> EditAsync(Caller actor, Guid id, EditSalary input, CancellationToken token);
    Task<SalaryDetail> ReadAsync(Caller actor, Guid id, CancellationToken token);
    Task<SalaryDetail> ApproveAsync(Caller actor, Guid id, ApproveSalary input, CancellationToken token);
    Task<SalaryDetail> RecoverAsync(Caller actor, Guid key, bool approval, CancellationToken token);
}
