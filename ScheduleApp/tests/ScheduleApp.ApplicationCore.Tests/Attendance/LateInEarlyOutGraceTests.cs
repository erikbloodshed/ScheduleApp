using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class LateInEarlyOutGraceTests
{
    private static readonly DateOnly Date = RestDayTestFixtures.Date;

    [Test]
    public void Default_policy_grace_minutes_is_five()
    {
        new AttendancePolicy().LateInEarlyOutGraceMinutes.Should().Be(5.0m);
    }

    private static ScheduleEntry NormalSchedule(Employee employee) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.Normal,
        Date = Date,
        TimeIn = new TimeOnly(8, 0),
        WorkTimeHours = 8m, // scheduled TimeOut = 4:00 PM
    };

    [Test]
    [Arguments(0)] // exactly on time
    [Arguments(3)] // within the default 5-minute grace
    [Arguments(5)] // exactly at the grace boundary -- still on time
    public void Normal_late_clock_in_within_grace_reports_no_late_in(int minutesLate)
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0).AddMinutes(minutesLate)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.LateInDuration.Should().Be(TimeSpan.Zero);
        summary.RemainHours.Should().Be(0.0m);
    }

    [Test]
    [Arguments(6)]
    [Arguments(20)]
    public void Normal_late_clock_in_past_grace_reports_the_full_difference(int minutesLate)
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0).AddMinutes(minutesLate)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        // The entire difference counts once past the grace period, not just
        // (minutesLate - grace) -- e.g. 6 minutes late reports as 6, not 1.
        summary.LateInDuration.Should().Be(TimeSpan.FromMinutes(minutesLate));
        summary.RemainHours.Should().BeApproximately(minutesLate / 60.0m, 0.0000005m);
    }

    [Test]
    [Arguments(0)]
    [Arguments(3)]
    [Arguments(5)]
    public void Normal_early_clock_out_within_grace_reports_no_early_out(int minutesEarly)
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0).AddMinutes(-minutesEarly)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.EarlyOutDuration.Should().Be(TimeSpan.Zero);
        summary.RemainHours.Should().Be(0.0m);
    }

    [Test]
    [Arguments(6)]
    [Arguments(20)]
    public void Normal_early_clock_out_past_grace_reports_the_full_difference(int minutesEarly)
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0).AddMinutes(-minutesEarly)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.EarlyOutDuration.Should().Be(TimeSpan.FromMinutes(minutesEarly));
        summary.RemainHours.Should().BeApproximately(minutesEarly / 60.0m, 0.0000005m);
    }

    [Test]
    public void Normal_late_in_and_early_out_both_past_grace_remain_is_their_sum()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 10)), // 10 min late
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(15, 45)), // 15 min early
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.LateInDuration.Should().Be(TimeSpan.FromMinutes(10));
        summary.EarlyOutDuration.Should().Be(TimeSpan.FromMinutes(15));
        summary.RemainDuration.Should().Be(TimeSpan.FromMinutes(25));
        summary.RemainHours.Should().BeApproximately(25 / 60.0m, 0.0000005m);
    }

    [Test]
    public void Normal_zero_grace_policy_any_lateness_counts()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 1)), // 1 min late
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var zeroGracePolicy = new AttendancePolicy { LateInEarlyOutGraceMinutes = 0 };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, zeroGracePolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.LateInDuration.Should().Be(TimeSpan.FromMinutes(1));
    }

    private static ScheduleEntry SplitShiftSchedule(Employee employee, TimeOnly segmentIn, TimeOnly segmentOut) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.SplitShift,
        Date = Date,
        FlexibleSegments =
        [
            new() { TimeIn = segmentIn, TimeOut = segmentOut },
        ],
    };

    [Test]
    public void Split_shift_late_clock_in_within_grace_reports_no_late_in()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = SplitShiftSchedule(employee, new TimeOnly(8, 0), new TimeOnly(12, 0));
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 4)), // 4 min late
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(12, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.LateInDuration.Should().Be(TimeSpan.Zero);
    }

    [Test]
    public void Split_shift_late_clock_in_past_grace_reports_the_full_difference()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = SplitShiftSchedule(employee, new TimeOnly(8, 0), new TimeOnly(12, 0));
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 7)), // 7 min late
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(12, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.LateInDuration.Should().Be(TimeSpan.FromMinutes(7));
    }

    [Test]
    public void Split_shift_early_clock_out_within_grace_reports_no_early_out()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = SplitShiftSchedule(employee, new TimeOnly(8, 0), new TimeOnly(12, 0));
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(11, 57)), // 3 min early
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.EarlyOutDuration.Should().Be(TimeSpan.Zero);
    }

    [Test]
    public void Split_shift_early_clock_out_past_grace_reports_the_full_difference()
    {
        var employee = RestDayTestFixtures.Employee();
        var schedule = SplitShiftSchedule(employee, new TimeOnly(8, 0), new TimeOnly(12, 0));
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(11, 53)), // 7 min early
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.EarlyOutDuration.Should().Be(TimeSpan.FromMinutes(7));
    }
}
