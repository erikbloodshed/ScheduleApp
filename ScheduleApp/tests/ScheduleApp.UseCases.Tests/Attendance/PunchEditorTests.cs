using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Attendance;

/// <summary>IPunchEditor and IAttendanceQueries: punches brought in and typed in, and a flexible day's pairing.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PunchEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 1);

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new(hour, minute));

    private async Task<ServiceProvider> FlexibleMondayAsync(params PunchFileLine[] punches)
    {
        var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IEmployeeEditor>(admin).SaveAsync(new(new() { Pin = 7, LastName = "Cruz", FirstName = "Juan" }, null), Cancellation);
        await UseCase<IScheduleEditor>(admin).ApplyAsync(new([7], [Monday], new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m }), Cancellation);
        await UseCase<IPunchEditor>(admin).ImportFileAsync(new(punches), Cancellation);
        return admin;
    }

    [Test]
    public async Task A_pairing_set_by_hand_holds_until_its_reset()
    {
        using var admin = await FlexibleMondayAsync(new(7, At(8), 0), new(7, At(12), 1), new(7, At(13), 0), new(7, At(17), 1));
        var (queries, editor) = (UseCase<IAttendanceQueries>(admin), UseCase<IPunchEditor>(admin));
        var opened = await queries.GetPunchDayAsync(7, Monday, Cancellation);
        opened.Places.Should().BeNull("they're paired by time");
        (opened.EmployeeName, opened.Punches.Count).Should().Be(("Cruz, Juan", 4));

        await editor.SavePairingAsync(new(7, Monday, [new(opened.Punches[0].Id, false, 0, PairingRole.In), new(opened.Punches[3].Id, false, 4, PairingRole.Out)]), Cancellation);

        (await queries.GetPunchDayAsync(7, Monday, Cancellation)).Places.Should().Equal(
            new PunchPlace(opened.Punches[0].Id, false, 0, PairingRole.In), new PunchPlace(opened.Punches[3].Id, false, 1, PairingRole.Out));
        await editor.ResetPairingAsync(7, Monday, Cancellation);
        (await queries.GetPunchDayAsync(7, Monday, Cancellation)).Places.Should().BeNull();
    }

    [Test]
    public async Task A_day_that_isnt_flexible_isnt_paired_and_a_day_with_no_schedule_isnt_opened()
    {
        using var admin = await FlexibleMondayAsync();
        await UseCase<IScheduleEditor>(admin).ApplyAsync(new([7], [Monday], new() { ScheduleType = ScheduleType.Leave }), Cancellation);

        var pairing = () => UseCase<IPunchEditor>(admin).SavePairingAsync(new(7, Monday, []), Cancellation);
        var opening = () => UseCase<IAttendanceQueries>(admin).GetPunchDayAsync(7, Monday.AddDays(1), Cancellation);

        await pairing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Jun 1, 2026 isn't a flexible day any more*");
        await opening.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's no schedule on Jun 2, 2026*");
    }

    [Test]
    public async Task A_manual_entry_is_a_known_employees_and_says_who_entered_it()
    {
        using var admin = await FlexibleMondayAsync();
        var editor = UseCase<IPunchEditor>(admin);

        await editor.SaveManualAsync(new(null, 0, 7, At(8), 0, " "), Cancellation);
        var nobodys = () => editor.SaveManualAsync(new(null, 0, 99, At(8), 0, null), Cancellation);
        var import = () => editor.ImportManualAsync(new([new(7, At(17), 1, "", null), new(99, At(17), 1, "", null)]), Cancellation);

        await nobodys.Should().ThrowAsync<BusinessRuleException>();
        await import.Should().ThrowAsync<BusinessRuleException>().WithMessage("Employee ID 99 is nobody's.");
        var kept = (await UseCase<IAttendanceQueries>(admin).ListPunchesAsync(new(Monday, Monday), Cancellation)).Should().ContainSingle().Subject;
        (kept.Source, kept.Reason, kept.EnteredBy).Should().Be((AttendanceLogSource.Manual, "Clock In", "admin (test)"));
    }

    [Test]
    public async Task Who_may_only_see_attendance_changes_none_of_it()
    {
        using var admin = await FlexibleMondayAsync(new PunchFileLine(7, At(8), 0));
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Attendance)]));

        (await UseCase<IAttendanceQueries>(viewer).GetAsync(new(Monday, Monday), Cancellation)).Summaries.Should().NotBeEmpty();
        var entering = () => UseCase<IPunchEditor>(viewer).SaveManualAsync(new(null, 0, 7, At(8), 0, null), Cancellation);
        await entering.Should().ThrowAsync<NoRightException>();
    }
}
