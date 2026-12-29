using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Server.Tests;

/// <summary>Every use case of the schedule, attendance and payroll over the wire: each goes and comes back as it was sent.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ScheduleWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 1);

    private static readonly DayShape Split = new()
    {
        ScheduleType = ScheduleType.SplitShift, WorkTimeHours = 8m, Windows = [new(new(4, 0), new(8, 0), 0.5m), new(new(13, 0), new(17, 0))], OvertimeEligible = true, OvertimeRatePercentage = 0.3m,
    };

    private async Task<ServiceProvider> OfficeAsync()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        return office;
    }

    [Test]
    public async Task The_staff_go_and_come_back()
    {
        using var office = await OfficeAsync();
        var (editor, queries) = (On<IEmployeeEditor>(office), On<IEmployeeQueries>(office));

        var baking = await editor.SaveDepartmentAsync(new(0, "Baking"), Cancellation);
        var sent = new EmployeeDetail { Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = baking, DailyRate = 645.55m, EmployeeType = EmployeeType.Monthly, ClockInBufferBeforeHours = 1.5m };
        var id = await editor.SaveAsync(new(sent, null), Cancellation);
        await editor.SetBlacklistedAsync(id, true, Cancellation);
        (await editor.ImportAsync(new([new(8, "Diaz", "Eva")]), Cancellation)).Should().Be(1);

        var kept = await queries.GetAsync(id, Cancellation);
        kept.Should().BeEquivalentTo(sent with { Id = id, IsBlacklisted = true, UpdatedAt = kept.UpdatedAt });
        (await queries.ListAsync(false, Cancellation)).Select(e => e.Pin).Should().Equal(8);
        (await queries.ListAsync(true, Cancellation)).Single(e => e.Pin == 7).Defaults.ClockInBufferBeforeHours.Should().Be(1.5m);
        (await queries.ListDepartmentsAsync(Cancellation)).Should().Equal(new DepartmentDetail(baking, "Baking"));
        await editor.DeleteAsync(id, Cancellation);
        await editor.DeleteDepartmentAsync(baking, Cancellation);
        (await queries.ListAsync(true, Cancellation)).Should().ContainSingle();
    }

    [Test]
    public async Task The_schedule_and_the_holidays_go_and_come_back()
    {
        using var office = await OfficeAsync();
        await On<IEmployeeEditor>(office).ImportAsync(new([new(7, "Cruz", "Juan")]), Cancellation);
        var (editor, queries, holidays) = (On<IScheduleEditor>(office), On<IScheduleQueries>(office), On<IHolidayEditor>(office));

        (await editor.ApplyAsync(new([7], [Monday, Monday.AddDays(1)], Split), Cancellation)).Should().Be(2);
        (await editor.ClearAsync(new([7], [Monday.AddDays(1)]), Cancellation)).Should().Be(1);
        (await editor.ImportAsync(new([new("Packing", 8, "Diaz", "Eva", [new(Monday, Split)])]), Cancellation)).Should().Be(1);

        var day = (await queries.ListAsync(new(Monday, Monday.AddDays(6), [7]), Cancellation)).Should().ContainSingle().Subject;
        day.Should().BeEquivalentTo(new ScheduleDay(7, Monday, Split));
        var holiday = await holidays.SaveAsync(new(0, new(2026, 6, 12), "Independence Day", HolidayKind.Special), Cancellation);
        (await holidays.ListAsync(Cancellation)).Should().Equal(new HolidayDetail(holiday, new(2026, 6, 12), "Independence Day", HolidayKind.Special));
        await holidays.DeleteAsync(holiday, Cancellation);
        (await holidays.ListAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task The_attendance_and_its_punches_go_and_come_back()
    {
        using var office = await OfficeAsync();
        await On<IEmployeeEditor>(office).ImportAsync(new([new(7, "Cruz", "Juan")]), Cancellation);
        await On<IScheduleEditor>(office).ApplyAsync(new([7], [Monday], new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m }), Cancellation);
        var (editor, queries) = (On<IPunchEditor>(office), On<IAttendanceQueries>(office));
        var eight = Monday.ToDateTime(new(8, 0));

        (await editor.ImportFileAsync(new([new(7, eight, 0), new(7, eight, 0)]), Cancellation)).Should().Be(new ImportCount(2, 1));
        (await editor.ImportManualAsync(new([new(7, eight.AddHours(4), 1, "Lunch", "Ana")]), Cancellation)).Should().Be(new ImportCount(1, 1));
        var manual = await editor.SaveManualAsync(new(Guid.NewGuid(), 0, 7, eight.AddHours(9), 1, "Forgot"), Cancellation);

        var punches = await queries.ListPunchesAsync(new(Monday, Monday, [7]), Cancellation);
        punches.Select(p => (p.Timestamp, p.Source)).Should().Equal(
            (eight, AttendanceLogSource.File), (eight.AddHours(4), AttendanceLogSource.Manual), (eight.AddHours(9), AttendanceLogSource.Manual));
        await editor.SavePairingAsync(new(7, Monday, [new(punches[0].Id, false, 0, PairingRole.In), new(punches[1].Id, true, 1, PairingRole.Out), new(manual, true, 0, PairingRole.Out)]), Cancellation);
        var day = await queries.GetPunchDayAsync(7, Monday, Cancellation);
        (day.Places!.Count, day.Policy.NightDiffStart, day.Day.Shape.ScheduleType).Should().Be((3, new TimeOnly(22, 0), ScheduleType.Flexible));
        var summary = (await queries.GetAsync(new(Monday, Monday), Cancellation)).Summaries.Should().ContainSingle().Subject;
        summary.WorkedHours.Should().Be(9m);
        await editor.ResetPairingAsync(7, Monday, Cancellation);
        await editor.DeleteManualAsync(manual, Cancellation);
        (await queries.GetPunchDayAsync(7, Monday, Cancellation)).Places.Should().BeNull();
    }

    [Test]
    public async Task The_payroll_goes_and_comes_back_as_the_server_worked_it_out()
    {
        using var office = await OfficeAsync();
        await On<IEmployeeEditor>(office).ImportAsync(new([new(7, "Cruz", "Juan", DailyRate: 800m), new(8, "Diaz", "Eva")]), Cancellation);
        await On<IScheduleEditor>(office).ApplyAsync(new([7], [Monday], new() { ScheduleType = ScheduleType.Normal, TimeIn = new(8, 0), WorkTimeHours = 8m }), Cancellation);
        await On<IPunchEditor>(office).ImportFileAsync(new([new(7, Monday.ToDateTime(new(8, 0)), 0), new(7, Monday.ToDateTime(new(16, 0)), 1)]), Cancellation);
        var (editor, queries) = (On<IPayrollEditor>(office), On<IPayrollQueries>(office));
        var to = Monday.AddDays(14);

        var line = await editor.SaveLineAsync(new(Guid.NewGuid(), 0, 7, Monday, to, PayrollAdjustmentType.Charge, 70.25m, "Uniform"), Cancellation);
        await editor.SetUndertimeAsync(new(7, Monday, to, true), Cancellation);
        var slip = await queries.GetPayslipAsync(7, Monday, to, Cancellation);
        (slip.Result.TotalGrossPay, slip.Result.NetPay, slip.Days.Count).Should().Be((800m, 729.75m, 1));
        await editor.DeleteLineAsync(line, Cancellation);
        (await queries.ComputeAsync(new(Monday, to, [7]), Cancellation)).Single().NetPay.Should().Be(800m);

        var group = await editor.CreateGroupAsync(new(Guid.NewGuid(), "June A", Monday, to, [7]), Cancellation);
        (await editor.AddToGroupAsync(group, new([7, 8]), Cancellation)).Should().Be(1);
        await editor.RemoveFromGroupAsync(group, 7, Cancellation);
        (await queries.ListGroupsAsync(Cancellation)).Single().Pins.Should().Equal(8);
        await editor.DeleteGroupAsync(group, Cancellation);
        (await queries.ListGroupsAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task The_settings_and_the_punch_clocks_go_and_come_back()
    {
        using var office = await OfficeAsync();
        var (settings, clocks) = (On<ISettingsEditor>(office), On<IPunchClocks>(office));

        await settings.SaveAttendanceAsync(new() { DuplicatePunchMinutes = 3.5m }, Cancellation);
        await settings.SavePayrollAsync(new() { CompanyName = "The shop" }, Cancellation);
        await settings.SavePunchClockAsync(new() { Address = "127.0.0.1", Port = 1, CommKey = 9 }, Cancellation);

        (await settings.GetAttendanceAsync(Cancellation)).DuplicatePunchMinutes.Should().Be(3.5m);
        (await settings.GetPayrollAsync(Cancellation)).CompanyName.Should().Be("The shop");
        (await settings.GetPunchClockAsync(Cancellation)).CommKey.Should().Be(9);
        var status = await clocks.GetStatusAsync(Cancellation);
        (status.Address, status.Clocks.Count).Should().Be((null, 0), "this server takes no uploads");
        var sending = () => clocks.SendAsync(new("CJIN1", ClockAction.Check), Cancellation);
        var fetching = () => clocks.FetchAsync(Cancellation);
        await sending.Should().ThrowAsync<BusinessRuleException>().WithMessage("That punch clock hasn't connected*");
        await fetching.Should().ThrowAsync<BusinessRuleException>().WithMessage("The punch clock at 127.0.0.1:1 doesn't answer*");
    }
}
