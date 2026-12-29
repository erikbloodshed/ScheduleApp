using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorShortPeriodTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, OT=25%, ND=10%

    private static readonly DateOnly Start = new(2026, 2, 16);
    private static readonly DateOnly End = new(2026, 2, 28); // 13 real calendar days

    [Test]
    public void Feb_16_to_28_thirteen_day_month_all_days_credited_pays_flat_semi_monthly_rate()
    {
        var employee = MonthlyEmployee();

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 2, 22), s => MakeRestDay(s)));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // divisor = 15 - 1 = 14 (the shorter real period never inflates or
        // shrinks the nominal-15 assumption -- see nominalPeriodEnd's own
        // comment in PayrollCalculator). No uncredited days, so basicPayDays
        // stays exactly divisor (14) and Basic Pay is effectiveDailyRate * 14
        // = the flat semiMonthlyRate -- same "fully attended period" shape
        // the Aug 16-31 present-case test asserts, just with the label's day
        // count (14) now exceeding the real 13-day span instead of falling
        // short of it.
        result.ComputedGrossPay[0].Amount.Should().Be(15000.00m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (14D)");
        result.WorkDays.Should().Be(14); // divisor(14) - uncreditedDays(0)
        result.UnscheduledDayCount.Should().Be(0);
    }

    [Test]
    public void Feb_16_to_28_thirteen_day_month_absence_deducts_at_the_same_nominal_fifteen_divisor_rate()
    {
        var employee = MonthlyEmployee();

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 2, 22), s => MakeRestDay(s)),
            (new DateOnly(2026, 2, 25), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // basicPayDays = divisor(14) - uncreditedDays(1) = 13.
        // effectiveDailyRate = 15,000/14 = 1,071.428571...; basicPay =
        // 1,071.428571... * 13 = 13,928.571428... -> 13,928.57m (rounded
        // once, away-from-zero, same convention as every other Amount).
        // Same effectiveDailyRate a longer period would use for the same
        // divisor -- nothing about the 13-real-day span changes the rate a
        // single absence is deducted at, matching assumption 9's second
        // policy point (already asserted for the Aug 31-absent direction;
        // this is the Feb-short-period side of the same claim).
        result.ComputedGrossPay[0].Amount.Should().Be(13928.57m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (13D)");
        result.WorkDays.Should().Be(13); // divisor(14) - uncreditedDays(1)
        result.UnscheduledDayCount.Should().Be(0);
    }
}
