using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

/// <summary>UsualLines: what a period starts with from the employee's usual amounts, until someone types over it.</summary>
public class UsualLinesTests
{
    private static readonly (DateOnly From, DateOnly To) First = (new(2026, 6, 1), new(2026, 6, 15));

    private static readonly (DateOnly From, DateOnly To) Second = (new(2026, 6, 16), new(2026, 6, 30));

    private static Employee Juan() => new() { Pin = 7, DefaultSss = 500m, DefaultPhilHealth = 250m, DefaultPagIbig = 200m, DefaultAllowance = 100m };

    private static IReadOnlyList<PayrollAdjustment> Lines(Employee employee, (DateOnly From, DateOnly To) period, params PayrollAdjustment[] saved) =>
        UsualLines.ChangesFor(employee, new(), [], saved, period.From, period.To, []);

    private static decimal? AmountOf(IReadOnlyList<PayrollAdjustment> lines, PayrollAdjustmentType type) => lines.SingleOrDefault(l => l.Type == type)?.Amount;

    [Test]
    public void SSS_is_withheld_at_the_months_end_and_the_others_at_its_start()
    {
        var (first, second) = (Lines(Juan(), First), Lines(Juan(), Second));

        (AmountOf(first, PayrollAdjustmentType.SSS), AmountOf(first, PayrollAdjustmentType.PhilHealth), AmountOf(first, PayrollAdjustmentType.PagIbig)).Should().Be((0m, 250m, 200m));
        (AmountOf(second, PayrollAdjustmentType.SSS), AmountOf(second, PayrollAdjustmentType.PhilHealth), AmountOf(second, PayrollAdjustmentType.PagIbig)).Should().Be((500m, 0m, 0m));
        (AmountOf(first, PayrollAdjustmentType.Allowance), AmountOf(second, PayrollAdjustmentType.Allowance)).Should().Be((100m, 100m));
    }

    [Test]
    public void A_whole_month_withholds_them_all()
    {
        var lines = Lines(Juan(), (First.From, Second.To));

        (AmountOf(lines, PayrollAdjustmentType.SSS), AmountOf(lines, PayrollAdjustmentType.PhilHealth)).Should().Be((500m, 250m));
    }

    [Test]
    public void Someone_not_enrolled_has_no_line_for_it() =>
        Lines(new() { Pin = 7 }, Second).Select(l => l.Type).Should().NotContain([PayrollAdjustmentType.SSS, PayrollAdjustmentType.PhilHealth, PayrollAdjustmentType.PagIbig]);

    [Test]
    public void A_line_follows_the_employee_until_someone_types_over_it()
    {
        PayrollAdjustment Saved(string enteredBy) => new() { Id = 3, EmployeeId = 7, Type = PayrollAdjustmentType.SSS, Amount = 450m, Description = "SSS", EnteredBy = enteredBy };

        var followed = Lines(Juan(), Second, Saved(UsualLines.EnteredBy)).Single(l => l.Type == PayrollAdjustmentType.SSS);
        (followed.Id, followed.Amount).Should().Be((3, 500m));

        Lines(Juan(), Second, Saved("Ana")).Should().NotContain(l => l.Type == PayrollAdjustmentType.SSS);
    }
}
