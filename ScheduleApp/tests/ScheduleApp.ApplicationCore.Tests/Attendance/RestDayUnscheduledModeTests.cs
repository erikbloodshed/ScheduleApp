using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Attendance.RestDayTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class RestDayUnscheduledModeTests
{
    [Test]
    public void No_punches_reports_blank_rest_day()
    {
        var employee = Employee();
        var schedule = RestDaySchedule(employee);

        var result = AttendanceCalculator.CalculateShift(schedule, [], DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.ScheduleType.Should().Be(ScheduleType.RestDay);
        summary.Status.Should().Be(PunchStatus.RestDay);
        summary.ClockIn.Should().BeNull();
        summary.ClockOut.Should().BeNull();
        summary.WorkedHours.Should().Be(0.0m);
        summary.NightDiffHours.Should().Be(0.0m);
        summary.OvertimeHours.Should().Be(0.0m);
        summary.RemainHours.Should().Be(0.0m);

        result.ClaimedPunches.Should().BeEmpty();
        result.UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Clean_punch_pairs_still_earns_nothing()
    {
        var employee = Employee();
        var schedule = RestDaySchedule(employee);

        // A textbook 8-5 clock-in/clock-out pair -- exactly what would have
        // earned a full day's Rest Day Duty premium under the old
        // "no schedule = ad-hoc common case" behavior. Left unchecked, none
        // of that applies anymore.
        var punches = new List<AttendanceLog>
        {
            Punch(employee.Pin, new TimeOnly(8, 0)),  // clock in
            Punch(employee.Pin, new TimeOnly(17, 0)), // clock out
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.RestDay);
        summary.ClockIn.Should().BeNull();
        summary.ClockOut.Should().BeNull();
        summary.WorkedHours.Should().Be(0.0m);
        summary.NightDiffHours.Should().Be(0.0m);

        result.ClaimedPunches.Should().BeEmpty();
        result.UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Unpaired_or_messy_punches_also_earn_nothing()
    {
        var employee = Employee();
        var schedule = RestDaySchedule(employee);

        // An odd, dangling punch count -- would have zeroed the day under
        // the old AllPunchesPairCleanly rule too, but for a different
        // reason. Here it's irrelevant: the day never looks at punches
        // regardless of shape.
        var punches = new List<AttendanceLog>
        {
            Punch(employee.Pin, new TimeOnly(8, 0)),
            Punch(employee.Pin, new TimeOnly(12, 0)),
            Punch(employee.Pin, new TimeOnly(13, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().Be(0.0m);
        summary.ClockIn.Should().BeNull();
        summary.ClockOut.Should().BeNull();
        summary.Status.Should().Be(PunchStatus.RestDay);
        result.ClaimedPunches.Should().BeEmpty();
        result.UnclaimedPunches.Should().BeEmpty();
    }
}
