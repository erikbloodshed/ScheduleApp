using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>
/// What a period's holidays add to the other lines, by the Labor Code (Articles 93 and 94, and Book III, Rules III and IV of its
/// implementing rules) and the rate table of DOLE's Handbook on Workers' Statutory Monetary Benefits (docs/payroll-policy.md, 1.8).
/// </summary>
internal static class HolidayPay
{
    /// <summary>How far before a holiday the last workday is looked for. One further back is no workday "immediately preceding" it.</summary>
    public const int DaysLookedBack = 14;

    /// <param name="days">The employee's in the period.</param>
    /// <param name="known">Those and the ones before it, by which a holiday not worked is paid or not.</param>
    /// <param name="holidays">The period's and those before it.</param>
    /// <returns>The pesos, and how many holidays they're for.</returns>
    public static (decimal Pay, int Days) Of(
        Employee employee, PayrollPolicy policy, PayRates rates, List<PayDay> days, List<PayDay> known,
        IReadOnlyCollection<Holiday> holidays, DateOnly periodStart, DateOnly periodEnd)
    {
        var pay = 0m;
        var count = 0;
        foreach (var holiday in holidays.Where(h => h.Date >= periodStart && h.Date <= periodEnd))
        {
            var day = days.Find(d => d.Date == holiday.Date);
            if (day is { IsWorked: true })
            {
                pay += Worked(holiday.Kind, day, employee, policy, rates);
                count++;
            }
            else if (day?.IsCredited(employee) != true && IsPaidUnworked(holiday, day, employee, known, holidays, periodStart))
            {
                pay += rates.Daily;
                count++;
            }
        }

        return (PayRounding.Pesos(pay), count);
    }

    /// <summary>What a day's rate is multiplied by on a holiday, for its first hours: the law's 200%, 260%, 130% and 150% by default.</summary>
    public static decimal FactorOf(HolidayKind kind, bool isRestDay, decimal restDayFactor, Employee employee, PayrollPolicy policy) => (kind, isRestDay) switch
    {
        (HolidayKind.Special, false) => 1 + policy.SpecialDayPremiumPercentage,
        (HolidayKind.Special, true) => 1 + policy.SpecialDayOnRestDayPremiumPercentage,
        _ => (1 + (employee.HolidayPremiumPercentage ?? policy.HolidayPremiumPercentage)) * (isRestDay ? restDayFactor : 1m),
    };

    /// <summary>What the holiday's rate comes to over what basic pay, or rest day pay, overtime and the night differential pay already.</summary>
    private static decimal Worked(HolidayKind kind, PayDay day, Employee employee, PayrollPolicy policy, PayRates rates)
    {
        var isRestDay = day.Status == PunchStatus.RestDay;
        var ordinary = isRestDay ? rates.RestDayFactor : 1m;

        // An employee's own rest day premium may be above the special day's: they aren't paid less for the holiday.
        var factor = Math.Max(FactorOf(kind, isRestDay, rates.RestDayFactor, employee, policy), ordinary);
        var pay = rates.Daily * (factor - ordinary);
        foreach (var row in day.Rows)
        {
            pay += rates.Hourly * PayRounding.Hours(row.NightDiffHours) * PayrollCalculator.NightDiffPremium(row, policy) * (factor - ordinary);
            if (isRestDay)
            {
                pay += rates.Hourly * PayrollCalculator.RestDayOvertimeHours(row, policy) * (1 + policy.RestDayOvertimeRatePercentage) * (factor - ordinary);
            }
            else
            {
                // A premium of the day's own is that day's on a holiday too, and so is having none.
                var premium = !row.ApplyOvertimeRatePercentage ? 0m : row.OvertimeRatePercentageOverride ?? policy.RestDayOvertimeRatePercentage;
                var paid = 1 + PayrollCalculator.OvertimePremium(row, policy);
                pay += rates.Hourly * PayRounding.Hours(row.OvertimeHours) * Math.Max((factor * (1 + premium)) - paid, 0m);
            }
        }

        return pay;
    }

    /// <summary>Whether a holiday that wasn't worked, and that basic pay doesn't pay, is paid a day all the same.</summary>
    private static bool IsPaidUnworked(
        Holiday holiday, PayDay? day, Employee employee, List<PayDay> known, IReadOnlyCollection<Holiday> holidays, DateOnly periodStart) =>
        (employee.EmployeeType, holiday.Kind) switch
        {
            // Their salary is for every day of the month, a special day too, so nothing is taken off it for one.
            (EmployeeType.Monthly, HolidayKind.Special) => day is { Status: not PunchStatus.RestDay } && day.Date <= PayrollCalculator.NominalEnd(periodStart),
            (EmployeeType.Monthly, _) => day is not null,
            (_, HolidayKind.Special) => false,
            _ => WasPresentBefore(holiday.Date, employee, known, holidays),
        };

    /// <summary>
    /// Whether the employee was at work, or on paid leave, on the workday before the holiday. Days off in between aren't
    /// workdays: rest days, days with no schedule, and holidays not worked, so of two in a row, both hang on the day before the first,
    /// and working the first earns the second.
    /// </summary>
    private static bool WasPresentBefore(DateOnly date, Employee employee, List<PayDay> known, IReadOnlyCollection<Holiday> holidays)
    {
        for (var before = date.AddDays(-1); before >= date.AddDays(-DaysLookedBack); before = before.AddDays(-1))
        {
            var day = known.Find(d => d.Date == before);
            if (day is null)
            {
                continue;
            }

            // A punch missing leaves the hours unknown, not that they came.
            if (day.IsWorked || day.IsCredited(employee) || day.Status == PunchStatus.Partial)
            {
                return true;
            }

            if (day.Status != PunchStatus.RestDay && holidays.All(h => h.Date != before))
            {
                return false;
            }
        }

        return false;
    }
}
