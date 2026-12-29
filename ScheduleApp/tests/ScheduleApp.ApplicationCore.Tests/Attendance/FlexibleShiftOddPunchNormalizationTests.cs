using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class FlexibleShiftOddPunchNormalizationTests
{
    private static readonly DateOnly Date = new(2026, 8, 20);
    private static readonly AttendancePolicy DefaultPolicy = new(); // FlexibleMinimumBreakGap = 1.0mh

    private static Employee Employee(int pin = 1001) => new()
    {
        Pin = pin,
        LastName = "Cruz",
        FirstName = "Juan",
    };

    private static ScheduleEntry FlexibleSchedule(Employee employee, decimal? workTimeHours) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.Flexible,
        Date = Date,
        WorkTimeHours = workTimeHours,
    };

    private static AttendanceLog DevicePunch(int employeeId, TimeOnly timeOfDay) => new()
    {
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.File,
    };

    [Test]
    public void Short_gap_at_start_drops_second_punch_normalizes_to_first_and_last()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            DevicePunch(employee.Pin, new TimeOnly(8, 30)),
            DevicePunch(employee.Pin, new TimeOnly(8, 38)),
            DevicePunch(employee.Pin, new TimeOnly(17, 43)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 30));
        summary.ClockOut.Should().Be(new TimeOnly(17, 43));
        summary.WorkedHours.Should().BeApproximately(9.0m + 13.0m / 60.0m, 0.0005m);

        result.ClaimedPunches.Count.Should().Be(2);
        var unclaimed = result.UnclaimedPunches.Should().ContainSingle().Which;
        TimeOnly.FromDateTime(unclaimed.Timestamp).Should().Be(new TimeOnly(8, 38));
    }

    [Test]
    public void Short_gap_at_end_drops_second_to_last_punch_normalizes_to_first_and_last()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            DevicePunch(employee.Pin, new TimeOnly(8, 30)),
            DevicePunch(employee.Pin, new TimeOnly(17, 33)),
            DevicePunch(employee.Pin, new TimeOnly(17, 45)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 30));
        summary.ClockOut.Should().Be(new TimeOnly(17, 45));
        summary.WorkedHours.Should().BeApproximately(9.0m + 15.0m / 60.0m, 0.0005m);

        result.ClaimedPunches.Count.Should().Be(2);
        var unclaimed = result.UnclaimedPunches.Should().ContainSingle().Which;
        TimeOnly.FromDateTime(unclaimed.Timestamp).Should().Be(new TimeOnly(17, 33));
    }

    [Test]
    public void Short_gap_in_middle_drops_whichever_side_has_the_smaller_other_gap()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            DevicePunch(employee.Pin, new TimeOnly(8, 0)),
            DevicePunch(employee.Pin, new TimeOnly(12, 0)),
            DevicePunch(employee.Pin, new TimeOnly(12, 5)),
            DevicePunch(employee.Pin, new TimeOnly(13, 0)),
            DevicePunch(employee.Pin, new TimeOnly(17, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 0));
        summary.ClockOut.Should().Be(new TimeOnly(17, 0));
        summary.WorkedHours.Should().BeApproximately(8.0m, 0.0005m);

        result.ClaimedPunches.Count.Should().Be(4);
        var unclaimed = result.UnclaimedPunches.Should().ContainSingle().Which;
        TimeOnly.FromDateTime(unclaimed.Timestamp).Should().Be(new TimeOnly(12, 5));
    }

    [Test]
    public void No_gap_under_threshold_falls_back_to_dangling_last_punch()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            DevicePunch(employee.Pin, new TimeOnly(8, 0)),
            DevicePunch(employee.Pin, new TimeOnly(12, 0)),
            DevicePunch(employee.Pin, new TimeOnly(17, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // Unchanged pre-existing behavior: (8:00,12:00) pairs, 17:00 dangles.
        summary.Status.Should().Be(PunchStatus.Partial);
        summary.WorkedHours.Should().BeApproximately(4.0m, 0.0005m);
        result.ClaimedPunches.Count.Should().Be(3);
        result.UnclaimedPunches.Should().BeEmpty();
    }
}
