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

    /// <param name="summaries">The attendance: anyone's, over any days. Only this employee's within the period is used.</param>
    /// <param name="adjustments">The entered lines: likewise, only this employee's of exactly this period.</param>
    /// <param name="undertimeWaived">Whether someone chose to disregard this period's undertime.</param>
    /// <param name="holidayDates">Every date listed as a holiday.</param>
    public static PayrollResult Calculate(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        IReadOnlyList<PayrollAdjustment> adjustments,
        DateOnly periodStart,
        DateOnly periodEnd,
        bool undertimeWaived = false,
        IReadOnlyCollection<DateOnly>? holidayDates = null)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentNullException.ThrowIfNull(adjustments);
        if (periodEnd < periodStart)
        {
            throw new ArgumentException($"periodEnd ({periodEnd}) is before periodStart ({periodStart}).", nameof(periodEnd));
        }

        var days = DaysOf(employee, summaries, periodStart, periodEnd);
        var rates = PayRates.Of(employee, policy, days, periodStart);
        var (basicPay, workDays) = BasicPay(employee, rates, days, periodStart);
        var hours = HourlyPay.Of(days, rates, policy);
        var (holidayPay, holidayWorkedDays) = HolidayPay(employee, policy, rates, days, holidayDates);

        List<PayrollLineItem> gross =
        [
            new($"Basic Pay ({workDays}D)", Pesos(basicPay)),
            new($"Overtime ({Text(hours.Overtime)}H)", Pesos(hours.OvertimePay)),
            new($"Night Diff ({Text(hours.NightDiff)}H)", Pesos(hours.NightDiffPay)),
        ];

        // Not at 0, as the three above are: an employee who isn't paid for rest days has no such line.
        if (employee.QualifiesForRestDayPay)
        {
            gross.Add(new(RestDayLabel(hours), Pesos(hours.RestDayPay)));
        }

        var undertimeExcluded = undertimeWaived || employee.ExemptFromUndertimeDeduction;
        var undertimePay = Pesos(rates.Hourly * hours.Undertime);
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
            RestDayPayAmount = employee.QualifiesForRestDayPay ? Pesos(hours.RestDayPay) : 0m,
            HolidayPayAmount = holidayPay,
            HolidayWorkedDays = holidayWorkedDays,
            UndertimeHours = hours.Undertime,
            UndertimePayAmount = undertimePay,
            UndertimeWaived = undertimeExcluded,
            GrossPayAdjustmentGroups = [.. groups.Where(g => !g.Type.IsDeduction())],
            DeductionAdjustmentGroups = [.. groups.Where(g => g.Type.IsDeduction())],
            NetPayRoundingMultiple = policy.NetPayRoundingMultiple,
        };
    }

    /// <summary>
    /// What the period's holidays come to, and on how many days: what the Premium Pay line starts from, so it's asked before
    /// the rest of the pay is worked out.
    /// </summary>
    /// <remarks>
    /// A holiday worked, a rest day among them, pays a day's rate times the holiday premium on top of the day's own pay, and
    /// its overtime and night differential over again. One paid by the month has the day's part of a holiday they didn't
    /// work too, unless basic pay pays that day already (business, or paid leave).
    /// </remarks>
    public static (decimal HolidayPayAmount, int HolidayWorkedDays) CalculateHolidayPay(
        Employee employee,
        PayrollPolicy policy,
        IReadOnlyList<AttendanceSummary> summaries,
        DateOnly periodStart,
        DateOnly periodEnd,
        IReadOnlyCollection<DateOnly>? holidayDates)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(summaries);
        var days = DaysOf(employee, summaries, periodStart, periodEnd);
        return HolidayPay(employee, policy, PayRates.Of(employee, policy, days, periodStart), days, holidayDates);
    }

    private static (decimal Pay, int Days) HolidayPay(
        Employee employee, PayrollPolicy policy, PayRates rates, List<PayDay> days, IReadOnlyCollection<DateOnly>? holidayDates)
    {
        if (holidayDates is not { Count: > 0 })
        {
            return (0m, 0);
        }

        var premium = employee.HolidayPremiumPercentage ?? policy.HolidayPremiumPercentage;
        var pay = 0m;
        var count = 0;
        foreach (var day in days.Where(d => holidayDates.Contains(d.Date)))
        {
            // A rest day's status is RestDay whether or not it was worked: its hours say.
            var worked = day.Status == PunchStatus.Complete || (day.Status == PunchStatus.RestDay && day.Rows.Any(r => TwoDecimals(r.WorkedHours) > 0));
            if (!worked && (employee.EmployeeType != EmployeeType.Monthly || IsCredited(day, employee)))
            {
                continue;
            }

            count++;
            pay += rates.Daily * premium;
            if (worked)
            {
                // Both at the plain hourly rate, on a rest day too: what a holiday on a rest day pays waits for holidays to be
                // told apart, regular from special (docs/payroll-policy.md, Part 3).
                pay += day.Rows.Sum(r => OvertimePay(r, rates, policy) + NightDiffPay(r, rates.Hourly, policy));
            }
        }

        return (Pesos(pay), count);
    }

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
            var credited = employee.DailyRate > 0 ? days.Count(d => IsCredited(d, employee)) : 0;
            return (employee.DailyRate * credited, credited);
        }

        var nominalEnd = periodStart.AddDays(NominalPeriodDays - 1);
        var paid = rates.Divisor
            - days.Count(d => d.Date <= nominalEnd && d.Status != PunchStatus.RestDay && !IsCredited(d, employee))
            + days.Count(d => d.Date > nominalEnd && IsCredited(d, employee));
        return (rates.Daily * paid, paid);
    }

    /// <summary>
    /// Whether basic pay pays the day. A day with a punch missing isn't paid, as its hours aren't known, and a rest day isn't
    /// one basic pay is for. A leave day kept from before it was asked whether it's paid goes by the employee's default.
    /// </summary>
    private static bool IsCredited(PayDay day, Employee employee) => day.Status switch
    {
        PunchStatus.Complete or PunchStatus.OfficialBusiness => true,
        PunchStatus.Leave => day.Rows[0].IsPaidLeave ?? employee.DefaultLeaveIsPaid,
        _ => false,
    };

    private static decimal OvertimePay(AttendanceSummary row, PayRates rates, PayrollPolicy policy)
    {
        var premium = row.ApplyOvertimeRatePercentage ? row.OvertimeRatePercentageOverride ?? policy.OvertimeRatePercentage : 0m;
        return rates.Hourly * TwoDecimals(row.OvertimeHours) * (1 + premium);
    }

    private static decimal NightDiffPay(AttendanceSummary row, decimal rate, PayrollPolicy policy) =>
        rate * TwoDecimals(row.NightDiffHours) * (row.NightDiffRatePercentageOverride ?? policy.NightDiffRatePercentage);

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

    /// <summary>The employee's days in the period, a split shift's windows as the one day they are.</summary>
    private static List<PayDay> DaysOf(Employee employee, IReadOnlyList<AttendanceSummary> summaries, DateOnly periodStart, DateOnly periodEnd) =>
        [.. summaries
            .Where(s => s.EmployeeId == employee.Pin && s.ShiftDate >= periodStart && s.ShiftDate <= periodEnd)
            .GroupBy(s => s.ShiftDate)
            .Select(g => new PayDay(g.Key, AttendanceDayStatus.Resolve(g.Select(r => r.Status)), [.. g]))];

    private static string Text(decimal hours) => hours.ToString("0.00", CultureInfo.InvariantCulture);

    private static decimal Pesos(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    private static decimal TwoDecimals(decimal hours) => Math.Round(hours, 2, MidpointRounding.AwayFromZero);

    private sealed record PayDay(DateOnly Date, PunchStatus Status, List<AttendanceSummary> Rows);

    /// <param name="Divisor">The nominal days less the rest days among them.</param>
    /// <param name="Daily">A day's pay: the daily rate, or half the monthly one over <paramref name="Divisor"/>.</param>
    /// <param name="Hourly">It over the policy's standard hours; 0 when the policy has none.</param>
    /// <param name="RestDay">The hourly rate with the rest day premium: 130% by default.</param>
    private sealed record PayRates(int Divisor, decimal Daily, decimal Hourly, decimal RestDay)
    {
        public static PayRates Of(Employee employee, PayrollPolicy policy, List<PayDay> days, DateOnly periodStart)
        {
            var nominalEnd = periodStart.AddDays(NominalPeriodDays - 1);
            var divisor = NominalPeriodDays - days.Count(d => d.Date <= nominalEnd && d.Rows.All(r => r.ScheduleType == ScheduleType.RestDay));
            var daily = employee.EmployeeType != EmployeeType.Monthly ? employee.DailyRate
                : divisor > 0 ? employee.MonthlyRate / 2m / divisor : 0m;
            var hourly = policy.StandardHoursPerDay > 0 ? daily / policy.StandardHoursPerDay : 0m;
            return new(divisor, daily, hourly, hourly * (1 + (employee.RestDayWorkPremiumPercentage ?? policy.RestDayPremiumPercentage)));
        }
    }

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
                var restDay = isRestDay ? TwoDecimals(row.WorkedHours) : 0m;

                // The law counts a rest day's overtime from the standard day, however long the duty was scheduled for.
                var restDayOvertime = Math.Max(restDay - policy.StandardHoursPerDay, 0m);
                sum = new(
                    sum.Undertime + TwoDecimals(row.RemainHours),
                    sum.Overtime + TwoDecimals(row.OvertimeHours),
                    sum.OvertimePay + PayrollCalculator.OvertimePay(row, rates, policy),
                    sum.NightDiff + TwoDecimals(row.NightDiffHours),

                    // Night differential is on the rate in force: a rest day's, at its first tier, as the attendance doesn't
                    // say which of the night's hours were past the eighth.
                    sum.NightDiffPay + PayrollCalculator.NightDiffPay(row, isRestDay ? rates.RestDay : rates.Hourly, policy),
                    sum.RestDay + restDay,
                    sum.RestDayOvertime + restDayOvertime,
                    sum.RestDayPay + (rates.RestDay * (restDay - restDayOvertime)) + (rates.RestDay * (1 + policy.RestDayOvertimeRatePercentage) * restDayOvertime));
            }

            return sum;
        }
    }
}
