using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorPayEligibilityFlagsTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, OT=25%, ND=10%

    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);

    [Test]
    public void Qualifies_for_rest_day_pay_false_omits_the_line_even_when_a_rest_day_was_actually_worked()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        employee.QualifiesForRestDayPay = false;

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours: 8)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End);

        // The line itself: gone, not present-at-zero -- only the three
        // always-shown lines (Basic Pay/Overtime/Night Diff) remain.
        result.ComputedGrossPay.Count.Should().Be(3);
        result.ComputedGrossPay.Should().NotContain(line => line.Label.StartsWith("Rest Day Pay", StringComparison.Ordinal));

        result.RestDayHours.Should().Be(8.00m);
        result.RestDayPayAmount.Should().Be(0.00m);

        // Basic Pay is untouched by this flag, and TotalGrossPay is exactly
        // that figure -- confirming the would-be 1,500.00m Rest Day Pay (see
        // OneRestDayWorkedAtThirtyPercentPremium_PaysExactly1500ForEightHours
        // for the identical scenario, eligible) never reaches the total
        // either, not just the line list.
        result.ComputedGrossPay[0].Amount.Should().Be(13846.15m);
        result.TotalGrossPay.Should().Be(13846.15m);
    }

    [Test]
    public void Qualifies_for_premium_pay_false_omits_the_group_even_with_an_existing_adjustment_row_on_file()
    {
        var employee = MonthlyEmployee();

        employee.QualifiesForRestDayPay = false;

        var summaries = BuildDays(employee.Pin, Start, End); // no overrides -- a plain, fully-attended 15-day period

        var premiumHolidayAdjustment = new PayrollAdjustment
        {
            EmployeeId = employee.Pin,
            PeriodStart = Start,
            PeriodEnd = End,
            Type = PayrollAdjustmentType.PremiumHoliday,
            Amount = 1000.00m,
            Description = "Regular holiday premium",
        };

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [premiumHolidayAdjustment], Start, End);

        result.GrossPayAdjustmentGroups.Should().NotContain(g => g.Type == PayrollAdjustmentType.PremiumHoliday);
        (result.GrossPayAdjustmentGroups.Select(g => g.Type)).Should().Equal([PayrollAdjustmentType.Allowance, PayrollAdjustmentType.Incentive]);

        // The 1,000.00m row is skipped, not silently double-counted or
        // reattributed to another card (the exact failure Bug 2 describes) --
        // TotalGrossPay is just Basic Pay for a plain 15-day period, with
        // nothing from the excluded row folded in anywhere.
        result.ComputedGrossPay[0].Amount.Should().Be(15000.00m);
        result.TotalGrossPay.Should().Be(15000.00m);
    }

    [Test]
    public void Both_flags_true_rest_day_pay_line_and_premium_holiday_group_both_appear_unchanged()
    {
        var employee = MonthlyEmployee(restDayWorkPremiumPercentage: 0.30m);

        // QualifiesForRestDayPay is already true from the builder;
        // QualifiesForPremiumPay is the one flag it doesn't set, so it's
        // flipped on directly here -- same reasoning as case (a) above, just
        // in the true direction.
        employee.QualifiesForPremiumPay = true;

        var summaries = BuildDays(employee.Pin, Start, End,
            (new DateOnly(2026, 8, 2), s => MakeRestDay(s)),
            (new DateOnly(2026, 8, 9), s => MakeRestDay(s, workedHours: 8)),
            (new DateOnly(2026, 8, 7), MakeAbsent));

        var premiumHolidayAdjustment = new PayrollAdjustment
        {
            EmployeeId = employee.Pin,
            PeriodStart = Start,
            PeriodEnd = End,
            Type = PayrollAdjustmentType.PremiumHoliday,
            Amount = 1000.00m,
            Description = "Regular holiday premium",
        };

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [premiumHolidayAdjustment], Start, End);

        // Rest Day Pay line: back to the same 1,500.00m figure
        // OneRestDayWorkedAtThirtyPercentPremium_PaysExactly1500ForEightHours
        // already hand-verifies for this exact scenario -- eligibility being
        // on for both flags at once doesn't perturb either one's own math.
        result.ComputedGrossPay.Count.Should().Be(4);
        result.ComputedGrossPay[3].Amount.Should().Be(1500.00m);
        result.RestDayHours.Should().Be(8.00m);
        result.RestDayPayAmount.Should().Be(1500.00m);

        // Premium Pay group: present, first (PremiumHoliday's own
        // declaration-order position, ahead of Allowance/Incentive), carrying
        // the one row on file as its Subtotal.
        result.GrossPayAdjustmentGroups.Count.Should().Be(3);
        result.GrossPayAdjustmentGroups[0].Type.Should().Be(PayrollAdjustmentType.PremiumHoliday);
        result.GrossPayAdjustmentGroups[0].Subtotal.Should().Be(1000.00m);

        // Everything lands in the total: 13,846.15m Basic Pay + 1,500.00m Rest
        // Day Pay + 1,000.00m Premium Pay, nothing excluded now that both
        // flags are on.
        result.TotalGrossPay.Should().Be(16346.15m);
    }
}
