using AwesomeAssertions;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Infrastructure.Repositories;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Persistence;

/// <summary>What's entered for the payroll, and the settings, as they're kept.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PayrollPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly From = new(2026, 6, 1);
    private static readonly DateOnly To = new(2026, 6, 15);

    private PayrollRepository Payroll => new(CreateDbContextFactory());

    private static PayrollAdjustment Line(int pin, PayrollAdjustmentType type, decimal amount, DateOnly? to = null) =>
        new() { EmployeeId = pin, PeriodStart = From, PeriodEnd = to ?? To, Type = type, Amount = amount, Description = "Line", EnteredBy = "Ana" };

    [Test]
    public async Task Lines_are_read_for_exactly_their_period_and_employees()
    {
        await Payroll.AddAdjustmentsAsync(
            [Line(7, PayrollAdjustmentType.SSS, 100.25m), Line(8, PayrollAdjustmentType.Charge, 5m), Line(7, PayrollAdjustmentType.Charge, 9m, To.AddDays(1))], Cancellation);

        var read = (await Payroll.ListAdjustmentsAsync([7], From, To, Cancellation)).Should().ContainSingle().Subject;

        (read.Type, read.Amount).Should().Be((PayrollAdjustmentType.SSS, 100.25m));
        read.Amount = 90m;
        (await Payroll.SaveAdjustmentAsync(read, Cancellation)).Should().Be(read.Id);
        (await Payroll.FindAdjustmentAsync(7, From, To, PayrollAdjustmentType.SSS, Cancellation))!.Amount.Should().Be(90m);
        await Payroll.DeleteAdjustmentAsync(read.Id, Cancellation);
        (await Payroll.FindAdjustmentAsync(read.Id, Cancellation)).Should().BeNull();
    }

    [Test]
    public async Task Undertime_is_left_out_once_however_often_its_asked()
    {
        await Payroll.SetWaivedAsync(7, From, To, waived: true, Cancellation);
        await Payroll.SetWaivedAsync(7, From, To, waived: true, Cancellation);
        (await Payroll.ListWaivedAsync([7, 8], From, To, Cancellation)).Should().BeEquivalentTo([7]);

        await Payroll.SetWaivedAsync(7, From, To, waived: false, Cancellation);
        (await Payroll.ListWaivedAsync([7, 8], From, To, Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_group_takes_each_employee_once_and_goes_with_them()
    {
        var id = await Payroll.AddRunAsync(
            new() { Label = "June A", PeriodStart = From, PeriodEnd = To, CreatedBy = "Ana", Employees = [new() { EmployeeId = 7 }] }, Cancellation);
        var newer = await Payroll.AddRunAsync(new() { Label = "June B", PeriodStart = From, PeriodEnd = To, CreatedBy = "Ana" }, Cancellation);

        (await Payroll.AddToRunAsync(id, [7, 8, 8, 9], Cancellation)).Should().Be(2);
        await Payroll.RemoveFromRunAsync(id, 8, Cancellation);

        (await Payroll.FindRunAsync(id, Cancellation))!.Employees.Select(e => e.EmployeeId).Should().BeEquivalentTo([7, 9]);
        (await Payroll.ListRunsAsync(Cancellation)).Select(r => r.Id).Should().Equal(newer, id);
        await Payroll.DeleteRunAsync(id, Cancellation);
        (await Payroll.ListRunsAsync(Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task The_settings_read_as_their_defaults_until_theyre_saved()
    {
        var settings = new SettingsRepository(CreateDbContextFactory());
        (await settings.GetPayrollPolicyAsync(Cancellation)).Should().BeEquivalentTo(new PayrollPolicy());
        (await settings.GetAttendancePolicyAsync(Cancellation)).Should().BeEquivalentTo(new AttendancePolicy());

        await settings.SaveAsync(new AttendancePolicy { NightDiffStart = new(21, 0), DuplicatePunchMinutes = 3m }, Cancellation);
        await settings.SaveAsync(new PunchClockSettings { Address = "10.0.0.2", CommKey = 5, Transport = PunchClockTransport.Udp }, Cancellation);
        await settings.SaveAsync(new PunchClockSettings { Address = "10.0.0.3", Transport = PunchClockTransport.Udp }, Cancellation);

        var attendance = await settings.GetAttendancePolicyAsync(Cancellation);
        (attendance.NightDiffStart, attendance.DuplicatePunchMinutes, attendance.UpdatedAt.HasValue).Should().Be((new TimeOnly(21, 0), 3m, true));
        var clock = await settings.GetPunchClockAsync(Cancellation);
        (clock.Address, clock.CommKey, clock.Transport).Should().Be(("10.0.0.3", 0, PunchClockTransport.Udp));
    }
}
