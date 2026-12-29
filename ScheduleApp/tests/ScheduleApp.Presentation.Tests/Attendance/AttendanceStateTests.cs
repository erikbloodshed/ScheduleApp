using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Attendance;
using ScheduleApp.Presentation.Tests.Fixtures;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Testing.Screens;

namespace ScheduleApp.Presentation.Tests.Attendance;

/// <summary>The Attendance Summary, and the punches of a day.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class AttendanceStateTests(DatabaseFixture fixture) : ScreenTestBase(fixture)
{
    [Test]
    public Task The_summary_counts_each_status_and_narrows_to_one_or_to_those_chosen() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        var scope = new AttendanceScope(UseCase<IEmployeeQueries>(services), Clock);
        using var state = new AttendanceState(scope, UseCase<IAttendanceQueries>(services), UseCase<ISettingsEditor>(services), PunchDay(services), SignedIn(), Logger) { IsOnShow = true };
        await state.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.Rows.Count == 4, () => $"{state.Rows.Count} {state.ErrorMessage}");
        (state.Counts[PunchStatus.Complete], state.Counts[PunchStatus.Absent]).Should().Be((2, 2));

        state.Status = PunchStatus.Absent;
        state.Rows.Should().HaveCount(2).And.OnlyContain(r => r.EmployeeId == 8);

        state.Status = null;
        scope.Staff.TickPins([7]);
        await Settle.UntilAsync(state, () => state.Rows.Count == 2 && state.Rows.All(r => r.EmployeeId == 7));
    });

    [Test]
    public Task A_punch_moved_to_another_place_is_tried_out_undone_and_saved() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        await UseCase<IScheduleEditor>(services).ApplyAsync(new([7], [Today], new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m }), Cancellation);
        var state = PunchDay(services);
        await state.OpenAsync(7, Today);
        state.MayPair.Should().BeTrue("a flexible day's punches may be paired by hand");
        var clockOut = state.Rows[0].Out!.Value;

        state.Move(clockOut, 1, PairingRole.In);
        (state.IsChanged, state.Rows[0].Out, state.Rows[1].In).Should().Be((true, null, (PunchKey?)clockOut));
        await state.UndoCommand.ExecuteAsync();
        state.IsChanged.Should().BeFalse();

        state.Move(clockOut, 1, PairingRole.In);
        await state.SaveCommand.ExecuteAsync();
        state.ErrorMessage.Should().BeNull();

        var again = PunchDay(services);
        await again.OpenAsync(7, Today);
        (again.Rows[0].Out, again.Rows[1].In).Should().Be((null, (PunchKey?)clockOut));
    });
}
