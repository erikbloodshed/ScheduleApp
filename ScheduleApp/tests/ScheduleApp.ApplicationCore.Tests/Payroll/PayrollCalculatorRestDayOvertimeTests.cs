using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorRestDayOvertimeTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, RestDay=30%, RestDayOT=30%

    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);

    private static PayrollResult RunWithRestDayHours(Employee employee, decimal workedHours)
    {
        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours)));

        return PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);
    }

    [Test]
    public void Exactly_eight_hours_stays_on_the_first_tier()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var result = RunWithRestDayHours(employee, workedHours: 8);

        // 144.230769... * 1.30m * 8.00m = 1,500.00m exactly -- the boundary hour itself
        // belongs to the first tier, so nothing spills into the overtime one.
        result.ComputedGrossPay[3].Amount.Should().Be(1500.00m);

        // No "+ OT" segment: the label only splits when a second tier actually
        // contributed, so an ordinary 8-hour Rest Day reads exactly as it always did.
        result.ComputedGrossPay[3].Label.Should().Be("Rest Day Pay (8.00H)");
    }

    [Test]
    public void Half_an_hour_past_eight_prices_only_that_half_hour_at_the_overtime_tier()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var result = RunWithRestDayHours(employee, workedHours: 8.5m);

        //   first 8.0mh : 144.230769... * 1.30m        * 8.00m = 1,500.000m
        //   next  0.5mh : 144.230769... * 1.30m * 1.30m * 0.50m =   121.875m
        //                                                      ----------
        //                                                      1,621.875m
        //
        // Which rounds to 1,621.87m, NOT the 1,621.88m that midpoint would give under
        // exact arithmetic. 15,000/13/8 doesn't terminate in decimal, so the real
        // intermediate is a hair under 1,621.875m and never reaches the midpoint
        // MidpointRounding.AwayFromZero would round up. Worth pinning precisely
        // because it's the one place these tiers can land on a half-centavo at all
        // (a whole-hour split always ends in .00/.25/.50/.75), and because it
        // demonstrates the calculator's rounding contract: round once, at the end,
        // off full-precision intermediates -- rounding hourlyRate to 2dp first would
        // give a different, wronger answer here.
        result.RestDayHours.Should().Be(8.50m);
        result.ComputedGrossPay[3].Amount.Should().Be(1621.87m);
        result.ComputedGrossPay[3].Label.Should().Be("Rest Day Pay (8.00H + 0.50H OT)");
    }

    [Test]
    public void Eleven_hours_splits_eight_and_three()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var result = RunWithRestDayHours(employee, workedHours: 11);

        //   first 8h : 144.230769... * 1.30m        * 8.00m = 1,500.00m
        //   next  3h : 144.230769... * 1.30m * 1.30m * 3.00m =   731.25m
        //                                                   ---------
        //                                                    2,231.25m
        result.RestDayHours.Should().Be(11.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(2231.25m);
        result.ComputedGrossPay[3].Label.Should().Be("Rest Day Pay (8.00H + 3.00H OT)");
    }

    [Test]
    public void Employee_override_wins_over_the_policy_default()
    {
        // 50% rather than the policy's 30% -- so 150% on the first tier and
        // 150% * 1.30m = 195% on the second. The overtime percentage itself has no
        // per-employee tier (see PayrollPolicy.RestDayOvertimeRatePercentage), so
        // only the base premium moves.
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.50m);

        var result = RunWithRestDayHours(employee, workedHours: 11);

        //   first 8h : 144.230769... * 1.50m        * 8.00m = 1,730.769230...
        //   next  3h : 144.230769... * 1.50m * 1.30m * 3.00m =   843.750000m
        //                                                   --------------
        //                                                    2,574.52m (rounded once, at the end)
        result.ComputedGrossPay[3].Amount.Should().Be(2574.52m);
    }

    [Test]
    public void No_employee_override_inherits_the_policy_default()
    {
        var employee = MonthlyEmployee();
        employee.RestDayWorkPremiumPercentage.Should().BeNull();

        var result = RunWithRestDayHours(employee, workedHours: 8);

        result.ComputedGrossPay[3].Amount.Should().Be(1500.00m);
    }

    [Test]
    public void Explicit_zero_override_still_means_straight_time()
    {
        // The other side of the same contract: 0 is now a real, expressible choice
        // that means "no premium at all", distinct from null's "inherit". Nothing in
        // the app writes it today (the dialog leaves the box blank), but the column
        // can hold it, so it should behave predictably rather than being quietly
        // treated as unset.
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0m);

        var result = RunWithRestDayHours(employee, workedHours: 8);

        // 144.230769... * 1.00m * 8.00m = 1,153.85m (rounded).
        result.ComputedGrossPay[3].Amount.Should().Be(1153.85m);
    }

    [Test]
    public void Daily_rated_employee_gets_both_tiers_too()
    {
        // Rest Day Pay was never gated behind Pay Type (a Daily-rated employee can
        // be called in on a Rest Day just as easily), and neither is the split --
        // this is the Daily-rated counterpart to ElevenHours_SplitsEightAndThree
        // above, on a rate that divides evenly so the arithmetic is checkable at a
        // glance: 800.00m / 8 = 100.00m per hour, no repeating decimal in sight.
        var employee = new Employee
        {
            Pin = 2002,
            LastName = "Santos",
            FirstName = "Maria",
            EmployeeType = EmployeeType.Daily,
            DailyRate = 800.00m,
            QualifiesForRestDayPay = true,
        };

        var result = RunWithRestDayHours(employee, workedHours: 11);

        //   first 8h : 100.00m * 1.30m        * 8.00m = 1,040.00m
        //   next  3h : 100.00m * 1.30m * 1.30m * 3.00m =   507.00m
        //                                            ---------
        //                                             1,547.00m
        result.ComputedGrossPay[3].Amount.Should().Be(1547.00m);
        result.ComputedGrossPay[3].Label.Should().Be("Rest Day Pay (8.00H + 3.00H OT)");
    }

    [Test]
    public void Night_diff_on_a_long_rest_day_stays_on_the_first_tier_rate()
    {
        // The documented simplification in PayrollCalculator's Night Diff block:
        // AttendanceSummary carries only a total NightDiffHours, with nothing saying
        // which of those hours fell past the eighth, so all of them price at the
        // 130% first-tier rate even on a day that reached the 169% tier. Pinned here
        // so the choice is visible as a decision rather than rediscovered as a
        // surprise -- if per-tier night-diff allocation is ever wanted, this is the
        // test that should fail and be rewritten.
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s =>
            {
                MakeRestDay(s, workedHours: 11);
                s.NightDiffHours = 2; // both of them past the eighth hour, in practice
            }));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // 144.230769... * 1.30m * 2.00m * 0.10m = 37.50m -- the same figure an 8-hour
        // Rest Day would produce, not 144.230769... * 1.69m * 2.00m * 0.10m = 48.75.
        result.ComputedGrossPay[2].Amount.Should().Be(37.50m);
    }

    [Test]
    public void Ordinary_workday_night_diff_is_unaffected()
    {
        // Guard on the other half of the ndBaseRate change: only a RestDay day
        // switches base. A Normal day's Night Diff must still be taken against the
        // plain hourly rate, or every ordinary night shift in the app silently got a
        // 30% raise alongside this feature.
        var employee = MonthlyEmployee();

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 5), s =>
            {
                s.ScheduleType = ScheduleType.Normal;
                s.Status = PunchStatus.Complete;
                s.NightDiffHours = 2;
            }));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // 144.230769... * 2.00m * 0.10m = 28.85m (rounded) -- base rate, no 1.30.
        result.ComputedGrossPay[2].Amount.Should().Be(28.85m);
    }
}
