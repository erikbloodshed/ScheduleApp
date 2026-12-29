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
            employee, policy, summaries, Start, End, [Holiday]);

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
            employee, policy, summaries, Start, End, [Holiday]);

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
            employee, policy, summaries, Start, End, [Holiday]);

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
            employee, policy, summaries, Start, End, [Holiday]);

        amount.Should().Be(0.00m);

        // Still counts as a worked-holiday day for HolidayWorkedDays' own purposes --
        // that count is about whether the day was worked, not how much it paid.
        days.Should().Be(1);
    }

    [Test]
    public void Monthly_unworked_but_still_paid_also_uses_the_premium()
    {
        // The "unworkedButStillPaid" branch (Monthly-rated, listed Holiday not worked
        // at all) shares the same holidayPay += dayRate * holidayPremium line as the
        // worked branch above -- confirming the premium isn't only wired into one of
        // the two call sites.
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 0.50m };
        var employee = MonthlyEmployee(); // MonthlyRate 30,000 -> semiMonthlyRate 15,000
        var summaries = BuildDays(employee.Pin, Start, End, (Holiday, MakeAbsent));

        var (amount, days) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [Holiday]);

        // divisor = 15 (no Rest Days this period); effectiveDailyRate = 15,000/15 =
        // 1,000.00m; amount = 1,000.00m * 0.50m = 500.00.
        amount.Should().Be(500.00m);
        days.Should().Be(1);
    }

    [Test]
    public void Overtime_and_night_diff_copies_are_unaffected_by_the_premium()
    {
        // KNOWN GAP, per PayrollCalculator's own comment: the OT/ND "copies" are
        // deliberately NOT multiplied by holidayPremium -- they stay a flat doubling
        // of the day's ordinary OT/ND pay, same as before this field existed. Pinned
        // here so a future change to that behavior is a deliberate edit to this test,
        // not a silent side effect of some other change.
        var policy = new PayrollPolicy { HolidayPremiumPercentage = 2.00m }; // deliberately not 1.00m
        var employee = MonthlyEmployee();
        var summaries = BuildDays(employee.Pin, Start, End,
            (Holiday, s =>
            {
                s.OvertimeHours = 2.0m;
                s.NightDiffHours = 1.0m;
            }));

        var (amount, _) = PayrollCalculator.CalculateHolidayPay(
            employee, policy, summaries, Start, End, [Holiday]);

        // hourlyRate = effectiveDailyRate(1,000)/8 = 125.00.
        // Day component: 1,000 * 2.00m = 2,000.00m (the premium DOES apply here).
        // otCopy = 125 * 2 * 1.25m = 312.50m; ndCopy = 125 * 1 * 0.10m = 12.50m (premium
        // does NOT apply to either of these).
        // amount = 2,000.00m + 312.50m + 12.50m = 2,325.00.
        amount.Should().Be(2325.00m);
    }
}
