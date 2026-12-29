using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class EmployeeBufferDefaultTests
{
    private static readonly DateOnly Date = RestDayTestFixtures.Date;

    private static Employee EmployeeWithTightBufferDefault() => new()
    {
        Pin = 1001,
        LastName = "Cruz",
        FirstName = "Juan",
        ClockInBufferBeforeHours = 0.25m,
        ClockInBufferAfterHours = 0.25m,
        ClockOutBufferBeforeHours = 0.25m,
        ClockOutBufferAfterHours = 0.25m,
    };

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
    public void Normal_no_employee_default_set_falls_back_to_policy_default()
    {
        // Same employee shape as every other test class's fixture (no buffer
        // fields set) -- a punch an hour early is well within
        // DefaultPolicy's own wide ClockInBufferBefore (2h), so it should
        // still match as a clock-in.
        var employee = RestDayTestFixtures.Employee();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(7, 0)), // 1h early
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
    }

    [Test]
    public void Normal_employee_default_set_narrows_the_search_window()
    {
        // The employee's own tight (15-minute) default takes priority over
        // the policy's wide one -- an hour-early punch that would have
        // matched under the policy default now falls outside the employee's
        // own window, so it's never picked up as the clock-in at all.
        var employee = EmployeeWithTightBufferDefault();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(7, 0)), // 1h early -- outside the 15-min employee window
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // Only the 4:00 PM clock-out was found within its own (also tight)
        // window -- the 7:00 AM punch matched nothing, so this is Partial,
        // not Complete.
        summary.Status.Should().Be(PunchStatus.Partial);
        summary.ClockIn.Should().BeNull();
        summary.ClockOut.Should().NotBeNull();
    }

    [Test]
    public void Normal_employee_default_set_still_matches_a_punch_inside_its_own_window()
    {
        // Same tight employee default as above, but the clock-in punch is
        // only 10 minutes early -- inside the employee's own 15-minute
        // window -- so it's still picked up normally.
        var employee = EmployeeWithTightBufferDefault();
        var schedule = NormalSchedule(employee);
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(7, 50)), // 10 min early
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(7, 50));
    }

    [Test]
    public void Normal_per_day_override_takes_priority_over_employee_default()
    {
        // ScheduleEntry's own per-day override (2h, matching the policy
        // default's own width here just for a round number) sits above the
        // employee's tight 15-minute default in priority -- the same
        // hour-early punch that Normal_EmployeeDefaultSet_NarrowsTheSearchWindow
        // showed getting excluded is picked back up once this day explicitly
        // widens its own window past the employee default.
        var employee = EmployeeWithTightBufferDefault();
        var schedule = NormalSchedule(employee);
        schedule.ClockInBufferBeforeHours = 2.0m;
        schedule.ClockInBufferAfterHours = 2.0m;

        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(7, 0)), // 1h early
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(7, 0));
    }

    [Test]
    public void Rest_day_windowed_mode_also_honors_the_employee_default()
    {
        var employee = EmployeeWithTightBufferDefault();
        var schedule = new ScheduleEntry
        {
            EmployeeId = employee.Pin,
            Employee = employee,
            ScheduleType = ScheduleType.RestDay,
            Date = Date,
            TimeIn = new TimeOnly(8, 0),
            WorkTimeHours = 8m,
        };
        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(7, 0)), // 1h early -- outside the 15-min employee window
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // RestDay only recognizes a duty when *both* sides are found -- one
        // side missing (same as this case) reports zero WorkedHours, same as an
        // unscheduled Rest Day, even though ClockOut/ClockIn stay unset on the
        // summary the same way Partial's own two fields do for Normal above.
        summary.Status.Should().Be(PunchStatus.RestDay);
        summary.WorkedHours.Should().Be(0.0m);
    }
}
