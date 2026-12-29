using System.Globalization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>
/// One employee's pay for one period, from their attendance and the lines entered for them (docs/payroll-policy.md, which this
/// wins over where they differ). It reads and writes nothing: the same attendance always gives the same pay.
/// </summary>
/// <remarks>
/// Each day's hours are rounded to 2 decimals before anything is worked out from them, and each line's pesos once, at the
/// end: the hours on a payslip times their rate are then its pesos, which anyone can check by hand.
/// </remarks>
public static class PayrollCalculator
{
    /// <summary>
    /// The days half a month is taken to have, whatever the calendar says: half the monthly rate, over these less the rest
    /// days among them, is a day's pay.
    /// </summary>
    public const int NominalPeriodDays = 15;

    /// <param name="summaries">
    /// The attendance: anyone's, over any days. Only this employee's within the period is paid; the days before it, back to
    /// <see cref="AttendanceFrom"/>, tell whether a holiday not worked is.
    /// </param>
    /// <param name="adjustments">The entered lines: likewise, only this employee's of exactly this period.</param>
    /// <param name="undertimeWaived">Whether someone chose to disregard this period's undertime.</param>
    /// <param name="holidays">The period's holidays, and those of the <see cref="HolidayPay.DaysLookedBack"/> days before it.</param>
    public static PayrollResult Calculate(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        IReadOnlyList<PayrollAdjustment> adjustments,
        DateOnly periodStart,
        DateOnly periodEnd,
        bool undertimeWaived = false,
        IReadOnlyCollection<Holiday>? holidays = null)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(adjustments);
        if (periodEnd < periodStart)
        {
            throw new ArgumentException($"periodEnd ({periodEnd}) is before periodStart ({periodStart}).", nameof(periodEnd));
        }

        var days = PayDay.ListOf(employee, summaries, periodStart, periodEnd);
        var rates = PayRates.Of(employee, policy, days, periodStart);
        var (basicPay, workDays) = BasicPay(employee, rates, days, periodStart);
        var hours = HourlyPay.Of(days, rates, policy);
        var (holidayPay, holidayDays) = CalculateHolidayPay(employee, policy, summaries, periodStart, periodEnd, holidays);

        List<PayrollLineItem> gross =
        [
            new($"Basic Pay ({workDays}D)", PayRounding.Pesos(basicPay)),
            new($"Overtime ({Text(hours.Overtime)}H)", PayRounding.Pesos(hours.OvertimePay)),
            new($"Night Diff ({Text(hours.NightDiff)}H)", PayRounding.Pesos(hours.NightDiffPay)),
        ];

        // Not at 0, as the three above are: an employee who isn't paid for rest days has no such line.
        if (employee.QualifiesForRestDayPay)
        {
            gross.Add(new(RestDayLabel(hours), PayRounding.Pesos(hours.RestDayPay)));
        }

        var undertimeExcluded = undertimeWaived || employee.ExemptFromUndertimeDeduction;
        var undertimePay = PayRounding.Pesos(rates.Hourly * hours.Undertime);
        List<PayrollLineItem> deductions = [];
        if (!employee.ExemptFromUndertimeDeduction)
        {
            deductions.Add(new($"Undertime ({Text(hours.Undertime)}H){(undertimeExcluded ? ", Excluded" : "")}", undertimePay, undertimeExcluded, SupportsWaiver: true));
        }

        var groups = GroupsOf(employee, adjustments, periodStart, periodEnd);
        return new PayrollResult
        {
            EmployeeId = employee.Pin,
            EmployeeName = employee.DisplayName,
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            ComputedGrossPay = gross,
            ComputedDeductions = deductions,
            WorkDays = workDays,
            UnscheduledDayCount = periodEnd.DayNumber - periodStart.DayNumber + 1 - days.Count,
            OvertimeHours = hours.Overtime,
            NightDiffHours = hours.NightDiff,
            RestDayHours = hours.RestDay,
            RestDayPayAmount = employee.QualifiesForRestDayPay ? PayRounding.Pesos(hours.RestDayPay) : 0m,
            HolidayPayAmount = holidayPay,
            HolidayPaidDays = holidayDays,
            UndertimeHours = hours.Undertime,
            UndertimePayAmount = undertimePay,
            UndertimeWaived = undertimeExcluded,
            GrossPayAdjustmentGroups = [.. groups.Where(g => !g.Type.IsDeduction())],
            DeductionAdjustmentGroups = [.. groups.Where(g => g.Type.IsDeduction())],
            NetPayRoundingMultiple = policy.NetPayRoundingMultiple,
        };
    }

    /// <summary>
    /// What the period's holidays come to, and how many are paid (<see cref="HolidayPay"/>): what the Premium Pay line starts from,
    /// so it's asked before the rest of the pay is worked out.
    /// </summary>
    public static (decimal HolidayPayAmount, int HolidayPaidDays) CalculateHolidayPay(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        DateOnly periodStart,
        DateOnly periodEnd,
        IReadOnlyCollection<Holiday>? holidays)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(summaries);
        if (holidays is not { Count: > 0 })
        {
            return (0m, 0);
        }

        var days = PayDay.ListOf(employee, summaries, periodStart, periodEnd);
        var known = PayDay.ListOf(employee, summaries, HolidaysFrom(periodStart), periodEnd);
        return HolidayPay.Of(employee, policy, PayRates.Of(employee, policy, days, periodStart), days, known, holidays, periodStart, periodEnd);
    }

    /// <summary>The first day whose holidays bear on a period's pay.</summary>
    public static DateOnly HolidaysFrom(DateOnly periodStart) => periodStart.AddDays(-HolidayPay.DaysLookedBack);

    /// <summary>
    /// The first day whose attendance bears on a period's pay: its own, or an earlier one when a regular holiday near its start
    /// is paid by the workday before.
    /// </summary>
    public static DateOnly AttendanceFrom(DateOnly periodStart, DateOnly periodEnd, IReadOnlyCollection<Holiday> holidays)
    {
        List<DateOnly> regular = [.. holidays.Where(h => h.Kind == HolidayKind.Regular && h.Date >= periodStart && h.Date <= periodEnd).Select(h => h.Date)];
        return regular.Count > 0 && HolidaysFrom(regular.Min()) is var before && before < periodStart ? before : periodStart;
    }

    internal static DateOnly NominalEnd(DateOnly periodStart) => periodStart.AddDays(NominalPeriodDays - 1);

    internal static decimal OvertimePremium(AttendanceSummary row, PayrollPolicy policy) =>
        row.ApplyOvertimeRatePercentage ? row.OvertimeRatePercentageOverride ?? policy.OvertimeRatePercentage : 0m;

    internal static decimal NightDiffPremium(AttendanceSummary row, PayrollPolicy policy) => row.NightDiffRatePercentageOverride ?? policy.NightDiffRatePercentage;

    /// <summary>A rest day's hours past the standard day, which is where the law counts its overtime from, however long the duty was scheduled for.</summary>
    internal static decimal RestDayOvertimeHours(AttendanceSummary row, PayrollPolicy policy) =>
        Math.Max(PayRounding.Hours(row.WorkedHours) - policy.StandardHoursPerDay, 0m);

    /// <summary>
    /// By the day, the daily rate for each day credited. By the month, half the rate over the nominal days, for those days
    /// less the ones not credited among them, and more for any credited past them, such as the 31st: one past them not
    /// credited takes nothing off.
    /// </summary>
    private static (decimal Pay, int Days) BasicPay(Employee employee, PayRates rates, List<PayDay> days, DateOnly periodStart)
    {
        if (employee.EmployeeType != EmployeeType.Monthly)
        {
            // No rate yet is no days either, so the days and the pesos beside them agree.
            var credited = employee.DailyRate > 0 ? days.Count(d => d.IsCredited(employee)) : 0;
            return (employee.DailyRate * credited, credited);
        }

        var nominalEnd = NominalEnd(periodStart);
        var paid = rates.Divisor
            - days.Count(d => d.Date <= nominalEnd && d.Status != PunchStatus.RestDay && !d.IsCredited(employee))
            + days.Count(d => d.Date > nominalEnd && d.IsCredited(employee));
        return (rates.Daily * paid, paid);
    }

    private static List<PayrollAdjustmentGroup> GroupsOf(
        Employee employee, IReadOnlyList<PayrollAdjustment> adjustments, DateOnly periodStart, DateOnly periodEnd)
    {
        var ofType = adjustments
            .Where(a => a.EmployeeId == employee.Pin && a.PeriodStart == periodStart && a.PeriodEnd == periodEnd)
            .ToLookup(a => a.Type);

        // One without the right to premium pay has no such line; an amount kept from before is left where it is.
        return [.. Enum.GetValues<PayrollAdjustmentType>()
            .Where(type => type != PayrollAdjustmentType.PremiumHoliday || employee.QualifiesForPremiumPay)
            .Select(type => new PayrollAdjustmentGroup(type, [.. ofType[type]]))];
    }

    /// <summary>The two rest day tiers apart when there are two, as each has its own rate.</summary>
    private static string RestDayLabel(HourlyPay hours) => hours.RestDayOvertime > 0
        ? $"Rest Day Pay ({Text(hours.RestDay - hours.RestDayOvertime)}H + {Text(hours.RestDayOvertime)}H OT)"
        : $"Rest Day Pay ({Text(hours.RestDay)}H)";

    private static string Text(decimal hours) => hours.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>The period's hours of each kind, and their pesos before rounding: each day at its own rates.</summary>
    private sealed record HourlyPay(
        decimal Undertime, decimal Overtime, decimal OvertimePay, decimal NightDiff, decimal NightDiffPay,
        decimal RestDay, decimal RestDayOvertime, decimal RestDayPay)
    {
        public static HourlyPay Of(List<PayDay> days, PayRates rates, PayrollPolicy policy)
        {
            var sum = new HourlyPay(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);
            foreach (var row in days.SelectMany(d => d.Rows))
            {
                var isRestDay = row.ScheduleType == ScheduleType.RestDay;
                var restDay = isRestDay ? PayRounding.Hours(row.WorkedHours) : 0m;
                var restDayOvertime = isRestDay ? RestDayOvertimeHours(row, policy) : 0m;
                sum = new(
                    sum.Undertime + PayRounding.Hours(row.RemainHours),
                    sum.Overtime + PayRounding.Hours(row.OvertimeHours),
                    sum.OvertimePay + (rates.Hourly * PayRounding.Hours(row.OvertimeHours) * (1 + OvertimePremium(row, policy))),
                    sum.NightDiff + PayRounding.Hours(row.NightDiffHours),

                    // Night differential is on the rate in force: a rest day's, at its first tier, as the attendance doesn't
                    // say which of the night's hours were past the eighth.
                    sum.NightDiffPay + ((isRestDay ? rates.RestDay : rates.Hourly) * PayRounding.Hours(row.NightDiffHours) * NightDiffPremium(row, policy)),
                    sum.RestDay + restDay,
                    sum.RestDayOvertime + restDayOvertime,
                    sum.RestDayPay + (rates.RestDay * (restDay - restDayOvertime)) + (rates.RestDay * (1 + policy.RestDayOvertimeRatePercentage) * restDayOvertime));
            }

            return sum;
        }
    }
}
