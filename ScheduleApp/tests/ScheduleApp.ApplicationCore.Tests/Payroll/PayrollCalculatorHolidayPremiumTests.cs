using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorHolidayPremiumTests
{
    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);
    private static readonly DateOnly Holiday = new(2026, 8, 7);

    private static Employee DailyEmployee(decimal dailyRate = 800.00m, decimal? holidayPremiumPercentage = null) => new()
    {
        Pin = 4004,
        LastName = "Cruz",
        FirstName = "Liza",
        EmployeeType = EmployeeType.Daily,
        DailyRate = dailyRate,
        HolidayPremiumPercentage = holidayPremiumPercentage,
    };

    [Test]
    public void Company_default_at_150_percent_pays_half_a_day_instead_of_a_full_one()
    {
        // PH labor law's actual worked-regular-holiday rate is 200% (the 1.00m default),
        // but nothing stops a company configuring something else -- 0.50m here means a
        // worked holiday pays 150% total (Basic Pay's 100% + this 50%).
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 0.50m };
        var employee = DailyEmployee(); // no employee-level override -- inherits the policy

        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, s => s.Status = PunchStatus.Complete));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        // dayRate(800.00m) * 0.50m = 400.00m -- half a day's bonus, not a full one.
        amount.Should().Be(400.00m);
        days.Should().Be(1);
    }

    [Test]
    public void Employee_override_wins_over_the_policy_default()
    {
        var policy = new PayrollPolicy(); // HolidayPremiumPercentage = 1.00m (default)
        var employee = DailyEmployee(holidayPremiumPercentage: 1.50m); // deliberately not 1.00m

        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, s => s.Status = PunchStatus.Complete));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        // dayRate(800.00m) * 1.50m = 1,200.00m -- the employee's own 150% override, not
        // the policy's 100%.
        amount.Should().Be(1200.00m);
        days.Should().Be(1);
    }

    [Test]
    public void No_employee_override_inherits_the_policy_default()
    {
        // The regression guard for the nullable-means-inherit contract itself: a null
        // override has to fall through to PayrollPolicy.HolidayPremiumPercentage, not
        // to zero. If this ever comes back 800.00m (dayRate * 0, i.e. no bonus at all),
        // the inherit fallback has broken and every unconfigured employee silently
        // stops earning a holiday bonus.
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 0.75m };
        var employee = DailyEmployee();
        employee.HolidayPremiumPercentage.Should().BeNull();

        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, s => s.Status = PunchStatus.Complete));

        var (amount, _) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        // dayRate(800.00m) * 0.75m = 600.00.
        amount.Should().Be(600.00m);
    }

    [Test]
    public void Explicit_zero_override_means_no_holiday_bonus_at_all()
    {
        // The other side of the same contract: 0 is a real, expressible choice distinct
        // from null's "inherit" -- an employee deliberately configured to earn no
        // holiday bonus still gets Basic Pay for the day (BasicPayForDay, untouched by
        // this), just nothing extra here.
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 1.00m };
        var employee = DailyEmployee(holidayPremiumPercentage: 0m);

        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, s => s.Status = PunchStatus.Complete));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        amount.Should().Be(0.00m);

        // Still counts as a worked-holiday day for HolidayWorkedDays' own purposes --
        // that count is about whether the day was worked, not how much it paid.
        days.Should().Be(1);
    }

    [Test]
    public void A_monthly_holiday_not_worked_is_a_days_pay_whatever_the_premium()
    {
        // The premium is for the work: a holiday not worked is paid at 100% by law, and basic pay has taken that day off.
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 0.50m };
        var employee = MonthlyEmployee(); // MonthlyRate 30,000 -> semiMonthlyRate 15,000
        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, MakeAbsent));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        // 15,000 / 15 = 1,000.00 a day.
        amount.Should().Be(1000.00m);
        days.Should().Be(1);
    }

    [Test]
    public void The_premium_is_on_the_days_overtime_and_night_hours_too()
    {
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 2.00m };
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, s => (s.OvertimeHours, s.NightDiffHours) = (2.0m, 1.0m)));

        var (amount, _) = PayrollCalculator.CalculateHolidayPay(employee, policy, summaries, Start, End, [new() { Date = Holiday }]);

        // At 125.00 an hour and three times the day: 2,000.00 for the day; overtime of 300% x 1.30 = 390% less the 125% its own
        // line pays, 125 x 2 x 2.65 = 662.50; and the night hour's 10% of 300% less that of 100%, 125 x 0.20 = 25.00.
        amount.Should().Be(2687.50m);
    }
}
