using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class FlexibleShiftManualPunchTests
{
    private static readonly DateOnly Date = new(2026, 8, 20);
    private static readonly AttendancePolicy DefaultPolicy = new(); // FlexibleMinimumBreakGap = 1.0mh

    private static Employee Employee(int pin = 1001) => new()
    {
        Pin = pin,
        LastName = "Cruz",
        FirstName = "Juan",
    };

    private static ScheduleEntry FlexibleSchedule(
        Employee employee,
        decimal? workTimeHours,
        TimeOnly? restrictedTimeIn = null,
        TimeOnly? restrictedTimeOut = null) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.Flexible,
        Date = Date,
        WorkTimeHours = workTimeHours,
        RestrictedTimeIn = restrictedTimeIn,
        RestrictedTimeOut = restrictedTimeOut,
    };

    private static AttendanceLog DevicePunch(int employeeId, TimeOnly timeOfDay) => new()
    {
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.File,
    };

    private static AttendanceLog ManualPunch(int employeeId, TimeOnly timeOfDay) => new()
    {
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.Manual,
        Reason = "Forgot to badge in",
        EnteredBy = "Test Fixture",
    };

    [Test]
    public void Manual_punch_far_from_device_punch_is_kept_and_pairs_instead_of_being_discarded()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(
            employee,
            workTimeHours: 9.0m,
            restrictedTimeIn: new TimeOnly(6, 0),
            restrictedTimeOut: new TimeOnly(20, 0));

        var punches = new List<AttendanceLog>
        {
            ManualPunch(employee.Pin, new TimeOnly(8, 0)),
            DevicePunch(employee.Pin, new TimeOnly(17, 26)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // Both punches paired: 8:00 AM (manual) -> 5:26 PM (device) = 9h26m.
        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 0));
        summary.ClockInIsManual.Should().BeTrue();
        summary.ClockOut.Should().Be(new TimeOnly(17, 26));
        summary.ClockOutIsManual.Should().BeFalse();
        summary.WorkedHours.Should().BeApproximately(9.0m + 26.0m / 60.0m, 0.0005m);
        summary.RemainHours.Should().Be(0.0m);
        (summary.OvertimeHours > 0).Should().BeTrue();

        // Both punches actually used -- nothing left unclaimed.
        result.ClaimedPunches.Count.Should().Be(2);
        result.UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Manual_punch_minutes_from_device_punch_is_still_treated_as_a_duplicate_and_dropped()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var manualIn = ManualPunch(employee.Pin, new TimeOnly(8, 0));
        var deviceInDuplicate = DevicePunch(employee.Pin, new TimeOnly(8, 2)); // 2 min later -- same event
        var deviceOut = DevicePunch(employee.Pin, new TimeOnly(17, 0));

        List<AttendanceLog> punches = [manualIn, deviceInDuplicate, deviceOut];

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 2)); // device punch wins, not the manual duplicate
        summary.ClockInIsManual.Should().BeFalse();
        result.ClaimedPunches.Count.Should().Be(2);

        // The duplicate manual punch is reported back, not silently gone.
        var unclaimed = result.UnclaimedPunches.Should().ContainSingle().Which;
        unclaimed.Should().BeSameAs(manualIn);
    }

    [Test]
    public void Manual_only_day_all_manual_punches_used()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            ManualPunch(employee.Pin, new TimeOnly(8, 0)),
            ManualPunch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().Be(8.0m);
        result.ClaimedPunches.Count.Should().Be(2);
        result.UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Device_only_day_unaffected_by_the_fix()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);
        var punches = new List<AttendanceLog>
        {
            DevicePunch(employee.Pin, new TimeOnly(8, 0)),
            DevicePunch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().Be(8.0m);
        result.ClaimedPunches.Count.Should().Be(2);
        result.UnclaimedPunches.Should().BeEmpty();
    }
}
