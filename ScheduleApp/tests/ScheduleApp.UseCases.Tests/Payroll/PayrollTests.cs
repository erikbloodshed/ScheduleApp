using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Payroll;

/// <summary>IPayrollQueries and IPayrollEditor: a period's pay from its schedule and punches, and the lines entered for it.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PayrollTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Has June's month end, so SSS is taken in it.
    private static readonly DateOnly From = new(2026, 6, 16);
    private static readonly DateOnly To = new(2026, 6, 30);

    // Two days of 8 hours at 800 a day, the punches on the dot.
    private async Task<ServiceProvider> TwoDaysAsync()
    {
        var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IEmployeeEditor>(admin).SaveAsync(
            new(new() { Pin = 7, LastName = "Cruz", FirstName = "Juan", DailyRate = 800m, DefaultSss = 100m, DefaultPhilHealth = 50m }, null), Cancellation);
        await UseCase<IScheduleEditor>(admin).ApplyAsync(
            new([7], [From, From.AddDays(1)], new() { ScheduleType = ScheduleType.Normal, TimeIn = new(8, 0), WorkTimeHours = 8m }), Cancellation);
        await UseCase<IPunchEditor>(admin).ImportFileAsync(
            new([.. new[] { From, From.AddDays(1) }.SelectMany(d => new PunchFileLine[] { new(7, d.ToDateTime(new(8, 0)), 0), new(7, d.ToDateTime(new(16, 0)), 1) })]), Cancellation);
        return admin;
    }

    [Test]
    public async Task Two_whole_days_are_paid_with_the_cutoffs_usual_deductions()
    {
        using var admin = await TwoDaysAsync();

        var slip = await UseCase<IPayrollQueries>(admin).GetPayslipAsync(7, From, To, Cancellation);

        slip.Days.Should().HaveCount(2);
        (slip.Result.TotalGrossPay, slip.Result.NetPay).Should().Be((1600m, 1500m), "SSS is on the cutoff with a month end, and PhilHealth on the other");
        (await UseCase<IPayrollQueries>(admin).ComputeAsync(new(From, To, [7, 99]), Cancellation)).Should().ContainSingle("99 is nobody's")
            .Which.NetPay.Should().Be(1500m, "the usual lines are entered once");
    }

    [Test]
    public async Task A_line_changed_or_added_is_in_the_pay_and_a_single_amount_is_one_a_period()
    {
        using var admin = await TwoDaysAsync();
        var editor = UseCase<IPayrollEditor>(admin);
        PayrollLineRequest Sss(decimal amount) => new(null, 0, 7, From, To, PayrollAdjustmentType.SSS, amount, null);
        await UseCase<IPayrollQueries>(admin).GetPayslipAsync(7, From, To, Cancellation);

        var first = await editor.SaveLineAsync(Sss(120m), Cancellation);
        (await editor.SaveLineAsync(Sss(130m), Cancellation)).Should().Be(first);
        await editor.SaveLineAsync(new(Guid.NewGuid(), 0, 7, From, To, PayrollAdjustmentType.Charge, 70m, "Uniform"), Cancellation);

        (await UseCase<IPayrollQueries>(admin).GetPayslipAsync(7, From, To, Cancellation)).Result.NetPay.Should().Be(1400m);
    }

    [Test]
    public async Task A_line_isnt_moved_to_someone_else()
    {
        using var admin = await TwoDaysAsync();
        var editor = UseCase<IPayrollEditor>(admin);
        var line = await editor.SaveLineAsync(new(null, 0, 7, From, To, PayrollAdjustmentType.Charge, 70m, "Uniform"), Cancellation);

        var moving = () => editor.SaveLineAsync(new(null, line, 8, From, To, PayrollAdjustmentType.Charge, 70m, "Uniform"), Cancellation);
        var negative = () => editor.SaveLineAsync(new(null, line, 7, From, To, PayrollAdjustmentType.Charge, -70m, "Uniform"), Cancellation);

        await moving.Should().ThrowAsync<BusinessRuleException>();
        await negative.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task Who_has_no_right_to_payroll_sees_none_and_who_may_only_see_it_enters_none()
    {
        using var admin = await TwoDaysAsync();
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Attendance, edit: true), Right(AccessArea.Employees)]));
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Payroll)]));

        var seeing = () => UseCase<IPayrollQueries>(clerk).GetPayslipAsync(7, From, To, Cancellation);
        var entering = () => UseCase<IPayrollEditor>(viewer).SaveLineAsync(new(null, 0, 7, From, To, PayrollAdjustmentType.Charge, 1m, "x"), Cancellation);

        await seeing.Should().ThrowAsync<NoRightException>();
        await entering.Should().ThrowAsync<NoRightException>();
        (await UseCase<IPayrollQueries>(viewer).GetPayslipAsync(7, From, To, Cancellation)).Result.NetPay.Should().Be(1500m);
    }

    [Test]
    public async Task A_group_keeps_its_period_and_who_is_in_it()
    {
        using var admin = await TwoDaysAsync();
        var editor = UseCase<IPayrollEditor>(admin);

        var id = await editor.CreateGroupAsync(new(null, "June B", From, To, [7]), Cancellation);
        var nobody = () => editor.CreateGroupAsync(new(null, "Empty", From, To, []), Cancellation);

        await nobody.Should().ThrowAsync<BusinessRuleException>().WithMessage("Select at least one employee.");
        var group = (await UseCase<IPayrollQueries>(admin).ListGroupsAsync(Cancellation)).Should().ContainSingle().Subject;
        (group.Id, group.Label, group.From, group.To, group.CreatedBy).Should().Be((id, "June B", From, To, "admin (test)"));
        group.Pins.Should().Equal(7);
    }

    [Test]
    public void The_usual_lines_say_what_entered_them() => UsualLines.EnteredBy.Should().Be("Employee default");
}
