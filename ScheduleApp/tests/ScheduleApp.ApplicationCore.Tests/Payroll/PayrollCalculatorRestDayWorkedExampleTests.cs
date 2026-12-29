using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorRestDayWorkedExampleTests
{
    private static readonly PayrollPolicy Policy = new();

    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);

    [Test]
    public void Aug_1_to_15_base_example_two_rest_days_one_absence()
    {
        var employee = MonthlyEmployee();

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // divisor = 15 - 2 = 13; uncreditedDays = 1 (Aug 7), so basicPayDays =
        // 13 - 1 = 12; effectiveDailyRate = 15,000/13 = 1,153.8462m; basicPay =
        // 1,153.8462m * 12 = 13,846.15.
        result.ComputedGrossPay[0].Amount.Should().Be(13846.15m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (12D)");
        result.WorkDays.Should().Be(12); // divisor(13) - uncreditedDays(1)
        result.RestDayHours.Should().Be(0.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(0.00m); // Rest Day Pay, both unworked
        result.UnscheduledDayCount.Should().Be(0);
    }

    [Test]
    public void One_rest_day_worked_at_thirty_percent_premium_pays_exactly_1500_for_eight_hours()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours: 8)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        result.RestDayHours.Should().Be(8.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(1500.00m);

        // Rest Day Pay is additional, not a substitute for Basic Pay -- Aug 9
        // still counts toward restDays/the divisor exactly like an unworked
        // Rest Day would, so Basic Pay is unaffected by it being worked.
        result.ComputedGrossPay[0].Amount.Should().Be(13846.15m);
    }

    [Test]
    public void Rest_day_with_one_unpaired_punch_earns_nothing()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours: 0)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        result.RestDayHours.Should().Be(0.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(0.00m);
    }

    [Test]
    public void Rest_day_worked_into_the_night_adds_a_separate_night_diff_line()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s =>
            {
                MakeRestDay(s, workedHours: 8);
                s.NightDiffHours = 2; // 2 of the 8 worked hours fall in the Night Diff window
            }),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        result.NightDiffHours.Should().Be(2.00m);
        result.ComputedGrossPay[2].Amount.Should().Be(37.50m);
        result.RestDayHours.Should().Be(8.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(1500.00m);
    }

    [Test]
    public void Rest_day_worked_past_eight_hours_pays_the_overtime_tier_on_the_excess()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours: 11)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        result.RestDayHours.Should().Be(11.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(2231.25m);

        // The label carries the split so the two tiers can be multiplied back out
        // by hand from what's printed on the payslip.
        result.ComputedGrossPay[3].Label.Should().Be("Rest Day Pay (8.00H + 3.00H OT)");
    }

    [Test]
    public void Aug_16_to_31_thirty_one_day_month_day_31_present_earns_a_prorated_excess_day_bonus()
    {
        var employee = MonthlyEmployee();
        var start = new DateOnly(2026, 8, 16);
        var end = new DateOnly(2026, 8, 31); // 16 real calendar days

        var summaries = BuildDays(employee.Pin, start, end,
            (new DateOnly(2026, 8, 16), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 23), s => MakeRestDay(s)));
            // Aug 31 is left at BuildDays' default: plain Complete, not RestDay.

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], start, end);

        // Confirmed company policy (superseding the original assumption 9
        // framing, which paid a flat rate regardless of real period length):
        // the divisor still assumes a nominal 15 days -- only the 2 Sundays
        // inside the first 15 of those 16 days count toward it -- but Aug 31,
        // being a real calendar day beyond that nominal window that was
        // actually worked, adds one to basicPayDays: 13 - 0 + 1 = 14. Basic
        // Pay is that count times effectiveDailyRate (15,000/13 =
        // 1,153.846154m): 1,153.846154m * 14 = 16,153.846154m -> 16,153.85.
        result.ComputedGrossPay[0].Amount.Should().Be(16153.85m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (14D)");
        result.WorkDays.Should().Be(14); // divisor(13) - uncreditedDays(0) + excessCreditedDays(1)
    }

    [Test]
    public void Aug_16_to_31_thirty_one_day_month_day_31_absent_forfeits_only_its_own_bonus_no_further_deduction()
    {
        var employee = MonthlyEmployee();
        var start = new DateOnly(2026, 8, 16);
        var end = new DateOnly(2026, 8, 31);

        var summaries = BuildDays(employee.Pin, start, end,
            (new DateOnly(2026, 8, 16), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 23), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 31), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], start, end);

        // Confirmed policy: an excess day (beyond the nominal 15-day window)
        // that's Absent instead of worked is neutral -- it simply doesn't add
        // to basicPayDays the way the present-and-credited version of this
        // test does above, but it does NOT additionally subtract from it the
        // way an absence *within* the nominal window would. So basicPayDays
        // stays exactly divisor (13), and this period -- despite Aug 31 being
        // Absent -- still pays the same flat 15,000.00m a fully-attended
        // nominal-15-day period would.
        result.ComputedGrossPay[0].Amount.Should().Be(15000.00m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (13D)");
        result.WorkDays.Should().Be(13); // divisor(13) - uncreditedDays(0) + excessCreditedDays(0)
    }

    [Test]
    public void Aug_16_to_31_thirty_one_day_month_day_31_absent_holiday_excess_day_never_special_cased_by_holiday_pay()
    {
        // Same setup as Day31AbsentForfeitsOnlyItsOwnBonusNoFurtherDeduction
        // above, plus Aug 31 -- the excess day itself -- also listed as a
        // Holiday. CalculateHolidayPay's own day loop asks only "is this
        // ShiftDate in holidayDates", with no nominal-vs-excess branch of its
        // own (unlike Basic Pay's separate excessCreditedDays/uncreditedDays
        // split above), so a Holiday landing on day 16 of this 16-real-day
        // period is handled identically to one landing anywhere inside the
        // nominal 15-day window -- confirmed here rather than assumed, and
        // pinned as a permanent regression check so it can't regress
        // silently.
        var employee = MonthlyEmployee();
        var start = new DateOnly(2026, 8, 16);
        var end = new DateOnly(2026, 8, 31);
        var excessDayHoliday = new DateOnly(2026, 8, 31);

        var summaries = BuildDays(employee.Pin, start, end,
            (new DateOnly(2026, 8, 16), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 23), s => MakeRestDay(s)),
            (excessDayHoliday, MakeAbsent));

        var result = PayrollCalculator.Calculate(
            employee, Policy, summaries, [], start, end, holidays: [new() { Date = excessDayHoliday }]);

        // Basic Pay: unchanged from the non-Holiday version of this exact
        // scenario -- an Absent excess day is still neutral, forfeiting only
        // its own bonus, not a further deduction. Nothing about the day also
        // being a listed Holiday feeds back into Basic Pay's own math.
        result.ComputedGrossPay[0].Amount.Should().Be(15000.00m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (13D)");

        // Holiday Pay: Monthly + unworked (Absent, not a credited day) still
        // earns the flat day component (this file's sibling
        // PayrollCalculatorHolidayPayTests class covers that rule on its
        // own) -- same divisor CalculateHolidayPay computes for itself, only
        // the 2 Rest Days inside the nominal 15-day window (Aug 16, Aug 23)
        // count, so divisor = 13 and effectiveDailyRate = 15,000/13 =
        // 1,153.846154m -> 1,153.85m, same figure an unworked Holiday inside
        // the nominal window would earn.
        result.HolidayPayAmount.Should().Be(1153.85m);
        result.HolidayPaidDays.Should().Be(1);
    }

    [Test]
    public void Aug_16_to_31_thirty_one_day_month_nominal_absence_and_excess_bonus_combine_in_one_label()
    {
        var employee = MonthlyEmployee();
        var start = new DateOnly(2026, 8, 16);
        var end = new DateOnly(2026, 8, 31);

        // Aug 20 & Aug 21 are both within the nominal window (<= Aug 30) and
        // Absent -- two ordinary deductions. Aug 31 is beyond the nominal
        // window and Complete -- one excess-day bonus. Deliberately unequal
        // counts (2 vs 1) so the combined result isn't a coincidental wash,
        // unlike an equal-counts case would be.
        var summaries = BuildDays(employee.Pin, start, end,
            (new DateOnly(2026, 8, 16), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 23), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 20), MakeAbsent),
            (new DateOnly(2026, 8, 21), MakeAbsent));
            // Aug 31 left at BuildDays' default: plain Complete.

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], start, end);

        // basicPayDays = divisor(13) - uncreditedDays(2) + excessCreditedDays(1)
        // = 12. effectiveDailyRate = 15,000/13 = 1,153.846154m; basicPay =
        // 1,153.846154m * 12 = 13,846.153846m -> 13,846.15. Both mechanisms --
        // the nominal-window deduction and the excess-window bonus -- apply
        // independently in the same period and both net into the one day
        // count the label shows.
        result.ComputedGrossPay[0].Amount.Should().Be(13846.15m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (12D)");
        result.WorkDays.Should().Be(12); // divisor(13) - uncreditedDays(2) + excessCreditedDays(1)
    }
}
