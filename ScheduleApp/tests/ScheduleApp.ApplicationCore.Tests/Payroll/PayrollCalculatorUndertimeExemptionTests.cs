using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorUndertimeExemptionTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, OT=25%

    private static readonly DateOnly Start = new(2026, 8, 1);
    private static readonly DateOnly End = new(2026, 8, 15);
    private static readonly DateOnly UndertimeDay = new(2026, 8, 5);
    private static readonly DateOnly OvertimeDay = new(2026, 8, 6);

    private static Employee DailyEmployee(bool exempt) => new()
    {
        Pin = 3001,
        LastName = "Reyes",
        FirstName = "Ana",
        EmployeeType = EmployeeType.Daily,
        DailyRate = 800.00m,
        ExemptFromUndertimeDeduction = exempt,
    };

    private static PayrollResult Run(Employee employee, bool undertimeWaived = false)
    {
        var summaries = BuildDays(employee.Pin, Start, End,
            (UndertimeDay, s => s.RemainHours = 2),
            (OvertimeDay, s => s.OvertimeHours = 1));

        return PayrollCalculator.Calculate(employee, Policy, summaries, [], Start, End, undertimeWaived);
    }

    [Test]
    public void Normal_employee_undertime_deducts_from_total()
    {
        // Baseline -- the pre-existing behaviour every unexempted employee (the
        // default; ExemptFromUndertimeDeduction is false unless explicitly turned
        // on) still gets, unchanged by this feature existing at all.
        var employee = DailyEmployee(exempt: false);
        var result = Run(employee);

        // 100.00m * 2 = 200.00m
        result.UndertimeHours.Should().Be(2.00m);
        result.ComputedDeductions[0].Amount.Should().Be(200.00m);
        result.ComputedDeductions[0].Waived.Should().BeFalse();
        result.ComputedDeductions[0].SupportsWaiver.Should().BeTrue();
        result.ComputedDeductions[0].Label.Should().Be("Undertime (2.00H)");
        result.TotalDeductions.Should().Be(200.00m);
    }

    [Test]
    public void Exempt_employee_omits_the_line_entirely()
    {
        // The core of the feature: no "Undertime" line at all for this employee --
        // not present-with-Waived-true (this test's own name until the Payroll
        // Summary was asked to stop surfacing it for exempt employees at all), the
        // same "omit rather than show excluded" treatment Rest Day Pay gets from
        // QualifiesForRestDayPay (see PayrollCalculatorPayEligibilityFlagsTests).
        // That also means there's no per-period Exclude/Include toggle to show --
        // trivially true of an empty list, so no separate assertion for it.
        var employee = DailyEmployee(exempt: true);
        var result = Run(employee);

        result.ComputedDeductions.Should().BeEmpty();

        // The figures themselves are still computed and available off
        // PayrollResult directly, same as the non-exempt case above -- only
        // whether they're shown as a line (and whether they count) differs.
        result.UndertimeHours.Should().Be(2.00m);
        result.UndertimePayAmount.Should().Be(200.00m);
        result.UndertimeWaived.Should().BeTrue();

        // The 200.00m that reduced NormalEmployee's total above simply isn't
        // subtracted here -- this employee's Net Pay is 200.00m higher for the
        // same hours worked.
        result.TotalDeductions.Should().Be(0.00m);
    }

    [Test]
    public void Exempt_employee_stays_excluded_even_with_the_per_period_waiver_off()
    {
        // undertimeWaived: false -- nobody has touched this period's own manual
        // waiver toggle (IPayrollUndertimeWaiverRepository). The employee-level
        // flag alone must still omit/exclude the deduction; this is the regression
        // guard for the OR, not a replace, in PayrollCalculator.Calculate.
        var employee = DailyEmployee(exempt: true);
        var result = Run(employee, undertimeWaived: false);

        result.ComputedDeductions.Should().BeEmpty();
        result.UndertimeWaived.Should().BeTrue();
        result.TotalDeductions.Should().Be(0.00m);
    }

    [Test]
    public void Non_exempt_employee_manual_waiver_still_works_normally()
    {
        // The other regression guard: ORing in employee.ExemptFromUndertimeDeduction
        // must not disturb the pre-existing per-period manual waiver for an ordinary
        // employee who simply had this one period's Undertime disregarded by hand.
        var employee = DailyEmployee(exempt: false);
        var result = Run(employee, undertimeWaived: true);

        result.ComputedDeductions[0].Waived.Should().BeTrue();
        result.ComputedDeductions[0].SupportsWaiver.Should().BeTrue();
        result.TotalDeductions.Should().Be(0.00m);
    }

    [Test]
    public void Exempt_employee_overtime_beyond_scheduled_hours_still_pays_normally()
    {
        // The other half of what this employee is opted into: exceeding the day's
        // scheduled Work Time is still Overtime, identical to any other employee --
        // only the shortfall side (Undertime) is affected by the flag.
        var exemptResult = Run(DailyEmployee(exempt: true));
        var normalResult = Run(DailyEmployee(exempt: false));

        // 100.00m * 1 * 1.25m = 125.00m
        exemptResult.ComputedGrossPay[1].Amount.Should().Be(125.00m);
        exemptResult.ComputedGrossPay[1].Amount.Should().Be(normalResult.ComputedGrossPay[1].Amount);
    }

    [Test]
    public void Exempt_employee_basic_pay_stays_full_regardless_of_shortfall()
    {
        // Basic Pay was already a flat DailyRate per credited day before this
        // feature existed -- Undertime is a wholly separate deduction line (see
        // PayrollCalculator.BasicPayForDay). Pinned here since it's the other half
        // of "always get their full salary" the feature request itself described,
        // even though nothing about Basic Pay's own computation actually changed
        // to make it true.
        var employee = DailyEmployee(exempt: true);
        var result = Run(employee);

        // All 15 days resolve to PunchStatus.Complete -- RemainHours/OvertimeHours
        // don't change a day's Status -- so all 15 are credited: 800.00m * 15.
        result.ComputedGrossPay[0].Amount.Should().Be(12000.00m);
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (15D)");
    }
}
