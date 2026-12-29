using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Attendance.RestDayTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class RestDayWindowedModeTests
{
    private static readonly TimeOnly ScheduledTimeIn = new(8, 0);
    private static readonly decimal ScheduledWorkTimeHours = 8m; // scheduled TimeOut = 4:00 PM

    [Test]
    public void Both_clock_in_and_clock_out_matched_credits_the_full_span_past_the_scheduled_end()
    {
        var employee = Employee();
        var schedule = RestDaySchedule(employee, ScheduledTimeIn, ScheduledWorkTimeHours);

        // Clock-in on time; clock-out at 7 PM -- 3 hours past the scheduled
        // 4 PM end, but still inside the default 6h clock-out buffer
        // (10:00 PM), so it's found and counts as this duty's clock-out.
        var punches = new List<AttendanceLog>
        {
            Punch(employee.Pin, new TimeOnly(8, 0)),
            Punch(employee.Pin, new TimeOnly(19, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.ScheduleType.Should().Be(ScheduleType.RestDay);
        summary.Status.Should().Be(PunchStatus.RestDay);
        summary.HasScheduledWindow.Should().BeTrue();
        summary.CheckIn.Should().Be(new TimeOnly(8, 0));
        summary.CheckOut.Should().Be(new TimeOnly(16, 0));
        summary.ClockIn.Should().Be(new TimeOnly(8, 0));
        summary.ClockOut.Should().Be(new TimeOnly(19, 0));

        summary.WorkedHours.Should().Be(11.0m);
        summary.OvertimeHours.Should().Be(0.0m);
        summary.RemainHours.Should().Be(0.0m);
    }

    [Test]
    public void Only_one_side_matched_earns_nothing_even_though_single_window_strategy_would_report_partial()
    {
        var employee = Employee();
        var schedule = RestDaySchedule(employee, ScheduledTimeIn, ScheduledWorkTimeHours);

        var punches = new List<AttendanceLog>
        {
            Punch(employee.Pin, new TimeOnly(8, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // The scheduled window still shows (it's not a "no schedule" day),
        // but nothing about the punch that was found surfaces on the summary.
        summary.Status.Should().Be(PunchStatus.RestDay);
        summary.HasScheduledWindow.Should().BeTrue();
        summary.CheckIn.Should().Be(new TimeOnly(8, 0));
        summary.CheckOut.Should().Be(new TimeOnly(16, 0));
        summary.ClockIn.Should().BeNull();
        summary.ClockOut.Should().BeNull();
        summary.WorkedHours.Should().Be(0.0m);
        summary.NightDiffHours.Should().Be(0.0m);
        summary.OvertimeHours.Should().Be(0.0m);
        summary.RemainHours.Should().Be(0.0m);
    }
}
