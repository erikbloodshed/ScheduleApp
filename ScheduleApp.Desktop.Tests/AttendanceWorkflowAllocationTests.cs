using NSubstitute;
using ScheduleApp.Attendance;
using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Enums;
using ScheduleApp.Core.Models;
using ScheduleApp.Data.Repositories;
using Xunit;

namespace ScheduleApp.Desktop.Tests;

/// <summary>A whole attendance run over days whose schedule entries reach for the same
/// punches -- that AttendanceWorkflowService hands each entry its own share (see
/// PunchAllocator) rather than the employee's whole list. The allocation rules themselves
/// are covered in ScheduleApp.Attendance.Tests; this is the wiring.</summary>
public class AttendanceWorkflowAllocationTests
{
    private static readonly DateOnly Day1 = new(2026, 9, 16);
    private static readonly DateOnly Day2 = Day1.AddDays(1);
    private static readonly DateOnly Day3 = Day1.AddDays(2);
    private static readonly Employee Cruz = TestRoster.Employee(3, "Cruz");

    private readonly IScheduleRepository _schedules = Substitute.For<IScheduleRepository>();
    private readonly IAttendanceLogRepository _logs = Substitute.For<IAttendanceLogRepository>();
    private readonly IManualAttendanceLogRepository _manualLogs = Substitute.For<IManualAttendanceLogRepository>();
    private readonly IDayPunchPairingRepository _pairings = Substitute.For<IDayPunchPairingRepository>();
    private int _nextPunchId = 1;

    private static ScheduleEntry Entry(DateOnly date, ScheduleType type, int? startHour = null, decimal hours = 8m) => new()
    {
        EmployeeId = Cruz.Pin,
        Employee = Cruz,
        Date = date,
        ScheduleType = type,
        TimeIn = startHour is { } hour ? new TimeOnly(hour, 0) : null,
        WorkTimeHours = hours,
    };

    private AttendanceLog Punch(DateOnly date, int hour, int minute) => new()
    {
        Id = _nextPunchId++,
        EmployeeId = Cruz.Pin,
        Timestamp = date.ToDateTime(new TimeOnly(hour, minute)),
        Source = AttendanceLogSource.File,
    };

    private Task<AttendanceRunResult> RunAsync(List<ScheduleEntry> entries, List<AttendanceLog> punches)
    {
        _schedules.GetEmployeesByPinsAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new List<Employee> { Cruz }));
        _schedules.GetScheduleEntriesForPeriodAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<IReadOnlyCollection<int>?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(entries));
        _logs.GetLogsAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<IReadOnlyCollection<int>?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(punches));
        _manualLogs.GetLogsAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(), Arg.Any<IReadOnlyCollection<int>?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new List<ManualAttendanceLog>()));
        _pairings.GetForRangeAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<IReadOnlyCollection<int>?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new List<DayPunchPairing>()));

        var service = new AttendanceWorkflowService(_schedules, _logs, _manualLogs, _pairings, new AttendancePolicy());
        return service.RunAsync(Day1, Day3, [Cruz.Pin]);
    }

    [Fact]
    public async Task A_night_shift_and_the_morning_shift_after_it_each_keep_their_own_punches()
    {
        var result = await RunAsync(
            [Entry(Day1, ScheduleType.Normal, 22), Entry(Day2, ScheduleType.Normal, 8, 9m)],
            [Punch(Day1, 22, 0), Punch(Day2, 6, 2), Punch(Day2, 7, 55), Punch(Day2, 17, 0)]);

        var night = result.Summaries.Single(s => s.ShiftDate == Day1);
        var morning = result.Summaries.Single(s => s.ShiftDate == Day2);

        Assert.Equal((PunchStatus.Complete, new TimeOnly(6, 2), 0.0), (night.Status, night.ClockOut, night.OvertimeHours));
        Assert.Equal((PunchStatus.Complete, new TimeOnly(7, 55)), (morning.Status, morning.ClockIn));
        Assert.Empty(result.OrphanedPunches);
        Assert.Empty(result.UnscheduledPunches);
    }

    [Fact]
    public async Task A_flexible_day_that_runs_past_midnight_is_one_day()
    {
        var result = await RunAsync(
            [Entry(Day1, ScheduleType.Flexible), Entry(Day2, ScheduleType.Flexible)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0), Punch(Day2, 9, 0), Punch(Day2, 18, 0)]);

        var first = result.Summaries.Single(s => s.ShiftDate == Day1);
        var second = result.Summaries.Single(s => s.ShiftDate == Day2);

        Assert.Equal((PunchStatus.Complete, 5.0), (first.Status, first.WorkedHours));
        Assert.Equal((PunchStatus.Complete, new TimeOnly(9, 0), 9.0), (second.Status, second.ClockIn, second.WorkedHours));
        Assert.Empty(result.OrphanedPunches);
        Assert.Empty(result.UnscheduledPunches);
    }
}
