using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>One of an employee's scheduled days, a split shift's windows as the one day they are.</summary>
internal sealed record PayDay(DateOnly Date, PunchStatus Status, IReadOnlyList<AttendanceSummary> Rows)
{
    /// <summary>Whether its hours are known to have been worked. A rest day's status is RestDay either way: its hours say.</summary>
    public bool IsWorked => Status == PunchStatus.Complete || (Status == PunchStatus.RestDay && Rows.Any(r => PayRounding.Hours(r.WorkedHours) > 0));

    /// <summary>
    /// Whether basic pay pays the day. A day with a punch missing isn't paid, as its hours aren't known, and a rest day isn't
    /// one basic pay is for. A leave day kept from before it was asked whether it's paid goes by the employee's default.
    /// </summary>
    public bool IsCredited(Employee employee) => Status switch
    {
        PunchStatus.Complete or PunchStatus.OfficialBusiness => true,
        PunchStatus.Leave => Rows[0].IsPaidLeave ?? employee.DefaultLeaveIsPaid,
        _ => false,
    };

    /// <summary>The employee's among <paramref name="summaries"/>, on these days.</summary>
    public static List<PayDay> ListOf(Employee employee, IEnumerable<AttendanceSummary> summaries, DateOnly from, DateOnly to) =>
        [.. summaries
            .Where(s => s.EmployeeId == employee.Pin && s.ShiftDate >= from && s.ShiftDate <= to)
            .GroupBy(s => s.ShiftDate)
            .Select(g => new PayDay(g.Key, AttendanceDayStatus.Resolve(g.Select(r => r.Status)), [.. g]))];
}

/// <param name="Divisor">The nominal days less the rest days among them.</param>
/// <param name="Daily">A day's pay: the daily rate, or half the monthly one over <paramref name="Divisor"/>.</param>
/// <param name="Hourly">It over the policy's standard hours; 0 when the policy has none.</param>
/// <param name="RestDayFactor">What a rest day pays, over the plain rate: 1.30 by default.</param>
internal sealed record PayRates(int Divisor, decimal Daily, decimal Hourly, decimal RestDayFactor)
{
    /// <summary>The hourly rate of a rest day.</summary>
    public decimal RestDay => Hourly * RestDayFactor;

    public static PayRates Of(Employee employee, PayrollPolicy policy, List<PayDay> days, DateOnly periodStart)
    {
        var nominalEnd = PayrollCalculator.NominalEnd(periodStart);
        var divisor = PayrollCalculator.NominalPeriodDays - days.Count(d => d.Date <= nominalEnd && d.Rows.All(r => r.ScheduleType == ScheduleType.RestDay));
        var daily = employee.EmployeeType != EmployeeType.Monthly ? employee.DailyRate
            : divisor > 0 ? employee.MonthlyRate / 2m / divisor : 0m;
        var hourly = policy.StandardHoursPerDay > 0 ? daily / policy.StandardHoursPerDay : 0m;
        return new(divisor, daily, hourly, 1 + (employee.RestDayWorkPremiumPercentage ?? policy.RestDayPremiumPercentage));
    }
}

/// <summary>The payroll's two roundings, both with a half away from zero: a day's hours before anything is worked out from them, and a line's pesos at its end.</summary>
internal static class PayRounding
{
    public static decimal Pesos(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static decimal Hours(decimal hours) => Math.Round(hours, 2, MidpointRounding.AwayFromZero);
}
