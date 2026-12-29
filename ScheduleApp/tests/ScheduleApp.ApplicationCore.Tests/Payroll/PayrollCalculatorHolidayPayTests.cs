using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorHolidayPayTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, OT=25%, ND=10%
    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);
    private static readonly DateOnly Holiday = new(2026, 8, 7);

    private static Employee DailyEmployee(decimal dailyRate = 800.00m) => new()
    {
        Pin = 3003,
        LastName = "Reyes",
        FirstName = "Ana",
        EmployeeType = EmployeeType.Daily,
        DailyRate = dailyRate,
    };

    [Test]
    public void Monthly_absent_on_holiday_still_earns_the_flat_day_component()
    {
        var employee = MonthlyEmployee(); // MonthlyRate 30,000 -> semiMonthlyRate 15,000
        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, MakeAbsent));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // divisor = 15 (no Rest Days this period); effectiveDailyRate = 15,000/15 = 1,000.00.
        // Basic Pay's own uncreditedDays deduction docks this same 1,000.00m for the
        // Aug 7 absence -- this premium is what puts it back, netting the employee
        // their full pay for the holiday despite not working it.
        amount.Should().Be(1000.00m);
        days.Should().Be(1);
    }

    [Test]
    public void Monthly_unpaid_leave_on_holiday_still_earns_the_flat_day_component()
    {
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s => { s.Status = PunchStatus.Leave; s.IsPaidLeave = false; }));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        amount.Should().Be(1000.00m);
        days.Should().Be(1);
    }

    [Test]
    public void Monthly_paid_leave_on_holiday_earns_nothing_extra_basic_pay_already_covers_the_day()
    {
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s => { s.Status = PunchStatus.Leave; s.IsPaidLeave = true; }));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // Unchanged from before this feature: Basic Pay already pays this day in
        // full (paid Leave is a credited day), so no second payment here.
        amount.Should().Be(0.00m);
        days.Should().Be(0);
    }

    [Test]
    public void Monthly_official_business_on_holiday_earns_nothing_extra_basic_pay_already_covers_the_day()
    {
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s => s.Status = PunchStatus.OfficialBusiness));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        amount.Should().Be(0.00m);
        days.Should().Be(0);
    }

    [Test]
    public void Daily_rated_absent_on_holiday_still_earns_nothing_no_work_no_holiday_pay()
    {
        var employee = DailyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, MakeAbsent));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // Daily-rated is deliberately unchanged by this feature -- still strictly
        // no work, no Holiday Pay.
        amount.Should().Be(0.00m);
        days.Should().Be(0);
    }

    [Test]
    public void Monthly_unworked_rest_day_holiday_still_earns_the_flat_day_component()
    {
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s => MakeRestDay(s)));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // The Rest Day itself drops the divisor to 14 (15 - 1), so
        // effectiveDailyRate = 15,000/14 = 1,071.428571... -> 1,071.43m rounded.
        // An unworked Rest Day was never paid by Basic Pay to begin with, so this
        // premium is the employee's only pay for the date -- matching a plain
        // unworked-holiday day's worth of pay.
        amount.Should().Be(1071.43m);
        days.Should().Be(1);
    }

    [Test]
    public void Worked_rest_day_holiday_now_stacks_with_holiday_pay_both_employee_types()
    {
        var employee = DailyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s => MakeRestDay(s, workedHours: 8)));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // Previously excluded entirely ("no stacking" with Rest Day Pay) -- now
        // pays the flat day component same as any other worked holiday, on top of
        // whatever Rest Day Pay Calculate's own per-day loop separately credits
        // for the same duty.
        amount.Should().Be(800.00m);
        days.Should().Be(1);
    }

    [Test]
    public void Monthly_complete_holiday_with_overtime_and_night_diff_unchanged_regression()
    {
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s =>
            {
                s.OvertimeHours = 2.0m;
                s.NightDiffHours = 1.0m;
            }));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, Policy, summaries, Start, End, [Holiday]);

        // hourlyRate = effectiveDailyRate(1,000)/8 = 125.00.
        // otCopy = 125 * 2 * 1.25m = 312.50m; ndCopy = 125 * 1 * 0.10m = 12.50.
        // amount = dayRate(1,000) + 312.50m + 12.50m = 1,325.00.
        amount.Should().Be(1325.00m);
        days.Should().Be(1);
    }
}
