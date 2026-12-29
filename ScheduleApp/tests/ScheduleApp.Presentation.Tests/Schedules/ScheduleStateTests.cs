using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.Presentation.Tests.Fixtures;
using ScheduleApp.UseCases.Schedules;
using Tinapayan.Shared.Testing.Screens;

namespace ScheduleApp.Presentation.Tests.Schedules;

/// <summary>The Schedule screen: a month of the employee picked, and what's done to the days picked in it.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ScheduleStateTests(DatabaseFixture fixture) : ScreenTestBase(fixture)
{
    private static DayShape? ShapeOn(ScheduleState state, DateOnly date) => state.Days.Single(d => d.Date == date).Shape;

    [Test]
    public Task The_month_of_the_employee_picked_shows_each_day_and_what_its_punches_came_to() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Schedule(services);
        await state.LoadCommand.ExecuteAsync();

        state.Days.Should().HaveCount(CalendarDay.CellsShown);
        state.Days.Should().OnlyContain(d => d.Shape == null, "no one is picked yet");

        state.Staff.Pick(state.Staff.Employees.Single(e => e.Pin == 7));
        await Settle.UntilAsync(state, () => state.Days.Count(d => d.Shape is not null) == 2);
        state.Days.Single(d => d.Date == Today).Mark.Should().Be(PunchStatus.Complete);

        state.Staff.Pick(state.Staff.Employees.Single(e => e.Pin == 8));
        await Settle.UntilAsync(state, () => state.Days.Single(d => d.Date == Today).Mark == PunchStatus.Absent);
    });

    [Test]
    public Task Days_are_picked_by_a_click_with_Ctrl_and_with_Shift() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Schedule(services);

        state.Select(new(2026, 6, 3), isCtrl: false, isShift: false);
        state.Select(new(2026, 6, 5), isCtrl: true, isShift: false);
        state.SelectedDates.Select(d => d.Day).Should().Equal(3, 5);

        state.Select(new(2026, 6, 3), isCtrl: true, isShift: false);
        state.SelectedDates.Select(d => d.Day).Should().Equal(5);

        state.Select(new(2026, 6, 5), isCtrl: false, isShift: false);
        state.Select(new(2026, 6, 2), isCtrl: false, isShift: true);
        state.SelectedDates.Select(d => d.Day).Should().Equal(2, 3, 4, 5);

        state.SelectForMenu(new(2026, 6, 4));
        state.SelectedDates.Should().HaveCount(4, "it's one of them");
        state.SelectForMenu(new(2026, 6, 9));
        state.SelectedDates.Select(d => d.Day).Should().Equal(9);

        await state.NextMonthCommand.ExecuteAsync();
        state.SelectedDates.Should().BeEmpty();
    });

    [Test]
    public Task A_schedule_set_goes_to_all_those_ticked() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Schedule(services);
        await state.LoadCommand.ExecuteAsync();
        state.SetCommand.CanExecute(null).Should().BeFalse("no one is chosen, and no day");
        state.Staff.TickPins([7, 8]);
        state.SelectRange(new(2026, 6, 22), new(2026, 6, 23));

        await state.SetCommand.ExecuteAsync(ScheduleType.Normal);
        state.Applying!.Day = state.Applying.Day with { TimeIn = new(9, 0), WorkTimeHours = 9m };
        await state.ApplyCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Applying.Should().BeNull();
        state.SuccessMessage.Should().Be("Normal set for 2 days of 2 employees.");
        var saved = await UseCase<IScheduleQueries>(services).ListAsync(new(new(2026, 6, 22), new(2026, 6, 30)), Cancellation);
        saved.Should().HaveCount(4).And.OnlyContain(d => d.Shape.TimeIn == new TimeOnly(9, 0) && d.Shape.WorkTimeHours == 9m);
    });

    [Test]
    public Task The_day_picked_is_edited_from_what_it_has_given_leave_and_removed() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Schedule(services);
        await state.LoadCommand.ExecuteAsync();
        state.Staff.Pick(state.Staff.Employees.Single(e => e.Pin == 7));
        await Settle.UntilAsync(state, () => ShapeOn(state, Today) is not null);
        state.Select(Today, isCtrl: false, isShift: false);
        state.SelectionHasSchedule.Should().BeTrue();

        await state.SetCommand.ExecuteAsync(null);
        (state.Applying!.IsEdit, state.Applying.Day.TimeIn, state.Applying.Day.WorkTimeHours).Should().Be((true, (TimeOnly?)new TimeOnly(8, 0), (decimal?)8m));
        await state.CancelApplyCommand.ExecuteAsync();

        await state.LeaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => ShapeOn(state, Today) is { ScheduleType: ScheduleType.Leave, IsPaidLeave: true });

        var asked = string.Empty;
        state.ConfirmDelete.RegisterHandler(i =>
        {
            asked = i.Input;
            i.SetOutput(true);
        });
        await state.ClearCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => ShapeOn(state, Today) is null);
        asked.Should().Be("Remove the schedule for 1 selected day?");
    });

    [Test]
    public Task Someone_who_only_views_the_schedule_changes_nothing_and_sees_no_marks() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Schedule(services, SignedIn(new UseCases.Accounts.AreaRight(AccessArea.Schedule, true, false)));
        await state.LoadCommand.ExecuteAsync();
        state.Staff.Pick(state.Staff.Employees.Single(e => e.Pin == 7));
        await Settle.UntilAsync(state, () => ShapeOn(state, Today) is not null);
        state.Select(Today, isCtrl: false, isShift: false);

        (state.SetCommand.CanExecute(null), state.ClearCommand.CanExecute(), state.PunchesCommand.CanExecute()).Should().Be((false, false, false));
        state.Days.Should().OnlyContain(d => d.Mark == null);
    });
}
