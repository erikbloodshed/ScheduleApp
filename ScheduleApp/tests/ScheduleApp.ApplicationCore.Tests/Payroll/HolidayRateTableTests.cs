using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

/// <summary>
/// The rate table of DOLE's Handbook on Workers' Statutory Monetary Benefits ("Guide Computations for Holiday Pay, Premium Pay,
/// Overtime Pay, and Night Shift Differential"), a row to a test case: what the whole payslip pays for the day, not the
/// holiday's part alone.
/// </summary>
public class HolidayRateTableTests
{
    private const decimal DailyRate = 800m;
    private const decimal HourlyRate = 100m;
    private static readonly DateOnly Day = new(2026, 8, 7);

    [Test]
    [Arguments(null, false, 100, 125)]
    [Arguments(null, true, 130, 169)]
    [Arguments(HolidayKind.Special, false, 130, 169)]
    [Arguments(HolidayKind.Special, true, 150, 195)]
    [Arguments(HolidayKind.Regular, false, 200, 260)]
    [Arguments(HolidayKind.Regular, true, 260, 338)]
    public void Each_day_pays_the_laws_rate(HolidayKind? kind, bool isRestDay, int firstEightPercent, int overtimePercent)
    {
        var (firstEight, overtime) = (firstEightPercent / 100m, overtimePercent / 100m);
        PaidFor(kind, isRestDay, overtimeHours: 0m, nightHours: 0m).Should().Be(DailyRate * firstEight);
        PaidFor(kind, isRestDay, overtimeHours: 2m, nightHours: 0m).Should().Be((DailyRate * firstEight) + (HourlyRate * 2m * overtime));

        // Night hours are 10% more of the day's own rate.
        PaidFor(kind, isRestDay, overtimeHours: 0m, nightHours: 4m).Should().Be((DailyRate * firstEight) + (HourlyRate * 4m * firstEight * 0.10m));
    }

    [Test]
    public void A_premium_the_day_has_of_its_own_is_its_overtimes_on_a_holiday_too()
    {
        PaidFor(HolidayKind.Regular, isRestDay: false, 2m, 0m, d => d.OvertimeRatePercentageOverride = 0.50m).Should().Be(1600m + (200m * 2.00m * 1.50m));
        PaidFor(HolidayKind.Regular, isRestDay: false, 2m, 0m, d => d.ApplyOvertimeRatePercentage = false).Should().Be(1600m + (200m * 2.00m));
    }

    [Test]
    public void An_employees_own_rest_day_premium_above_the_special_days_stands() =>
        PaidFor(HolidayKind.Special, isRestDay: true, 0m, 0m, ownRestDayPremium: 0.75m).Should().Be(DailyRate * 1.75m);

    /// <summary>What a period of the one day pays someone paid by the day, with the Premium Pay line as it starts.</summary>
    private static decimal PaidFor(
        HolidayKind? kind, bool isRestDay, decimal overtimeHours, decimal nightHours, Action<AttendanceSummary>? configure = null, decimal? ownRestDayPremium = null)
    {
        Employee employee = new()
        {
            Pin = 7, LastName = "Reyes", FirstName = "Ana", EmployeeType = EmployeeType.Daily, DailyRate = DailyRate,
            QualifiesForPremiumPay = true, QualifiesForRestDayPay = true, RestDayWorkPremiumPercentage = ownRestDayPremium,
        };
        var days = BuildDays(employee.Pin, Day, Day, (Day, day =>
        {
            day.NightDiffHours = nightHours;
            if (isRestDay)
            {
                MakeRestDay(day, 8m + overtimeHours);
            }
            else
            {
                (day.WorkedHours, day.OvertimeHours) = (8m, overtimeHours);
            }

            configure?.Invoke(day);
        }));
        List<Holiday> holidays = kind is { } listed ? [new() { Date = Day, Kind = listed }] : [];
        var lines = UsualLines.ChangesFor(employee, new(), days, [], Day, Day, holidays);
        return PayrollCalculator.Calculate(employee, new(), days, lines, Day, Day, holidays: holidays).TotalGrossPay;
    }
}
