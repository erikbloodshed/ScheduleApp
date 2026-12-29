using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>
/// The lines a payroll period starts with, from the employee's usual amounts: the contributions on the cutoff that withholds
/// them, the allowance and the cash advance on every one, and the premium pay the period's holidays come to. One follows the
/// employee until someone types over it; from then on it's theirs.
/// </summary>
public static class UsualLines
{
    /// <summary>Who a line that still follows the employee was entered by.</summary>
    public const string EnteredBy = "Employee default";

    /// <summary>The lines to add, with Id 0, and those to write over, with their amounts as they should be now.</summary>
    /// <param name="summaries">The period's days, this employee's among them, and those before it that a holiday goes by.</param>
    /// <param name="saved">The employee's lines of the period.</param>
    /// <param name="holidays">The period's holidays, and those just before it (<see cref="PayrollCalculator.HolidaysFrom"/>).</param>
    public static IReadOnlyList<PayrollAdjustment> ChangesFor(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        IReadOnlyList<PayrollAdjustment> saved,
        DateOnly periodStart,
        DateOnly periodEnd,
        IReadOnlyCollection<Holiday> holidays)
    {
        ArgumentNullException.ThrowIfNull(employee);
        List<PayrollAdjustment> changes = [];
        foreach (var (type, usual, amount) in AmountsFor(employee, policy, summaries, periodStart, periodEnd, holidays))
        {
            // Someone not enrolled has no line; an allowance of 0 is one, at 0.
            if (usual <= 0 && !type.BlankAmountMeansZero())
            {
                continue;
            }

            var line = saved.FirstOrDefault(a => a.Type == type);
            if (line is null || (line.EnteredBy == EnteredBy && line.Amount != amount))
            {
                changes.Add(new()
                {
                    Id = line?.Id ?? 0,
                    EmployeeId = employee.Pin,
                    PeriodStart = periodStart,
                    PeriodEnd = periodEnd,
                    Type = type,
                    Amount = amount,
                    Description = line?.Description ?? type.ToText(),
                    EnteredBy = EnteredBy,
                });
            }
        }

        return changes;
    }

    /// <summary>Each type's usual amount, and what this period's line should be: 0 on the cutoff that doesn't withhold it.</summary>
    private static IEnumerable<(PayrollAdjustmentType Type, decimal Usual, decimal Amount)> AmountsFor(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        DateOnly periodStart,
        DateOnly periodEnd,
        IReadOnlyCollection<Holiday> holidays)
    {
        var hasMonthStart = periodStart.Day == 1 || FirstOfMonth(periodEnd) >= periodStart;
        var hasMonthEnd = LastOfMonth(periodStart) <= periodEnd || LastOfMonth(periodEnd) == periodEnd;
        yield return (PayrollAdjustmentType.SSS, employee.DefaultSss, hasMonthEnd ? employee.DefaultSss : 0m);
        yield return (PayrollAdjustmentType.PhilHealth, employee.DefaultPhilHealth, hasMonthStart ? employee.DefaultPhilHealth : 0m);
        yield return (PayrollAdjustmentType.PagIbig, employee.DefaultPagIbig, hasMonthStart ? employee.DefaultPagIbig : 0m);
        if (employee.QualifiesForPremiumPay)
        {
            yield return (
                PayrollAdjustmentType.PremiumHoliday,
                employee.DefaultPremiumPay,
                holidays.All(h => h.Date < periodStart || h.Date > periodEnd)
                    ? employee.DefaultPremiumPay
                    : PayrollCalculator.CalculateHolidayPay(employee, policy, summaries, periodStart, periodEnd, holidays).HolidayPayAmount);
        }

        yield return (PayrollAdjustmentType.Allowance, employee.DefaultAllowance, employee.DefaultAllowance);
        yield return (PayrollAdjustmentType.CashAdvance, employee.DefaultCashAdvance, employee.DefaultCashAdvance);
    }

    private static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static DateOnly LastOfMonth(DateOnly date) => new(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
}
