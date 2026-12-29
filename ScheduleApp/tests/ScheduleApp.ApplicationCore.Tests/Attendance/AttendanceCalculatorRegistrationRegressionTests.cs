using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class AttendanceCalculatorRegistrationRegressionTests
{
    [Test]
    public void Normal_schedule_type_still_routes_to_single_window_strategy_and_computes_as_before()
    {
        var employee = new Employee
        {
            Pin = 1001,
            LastName = "Cruz",
            FirstName = "Juan",
        };

        var schedule = new ScheduleEntry
        {
            EmployeeId = employee.Pin,
            Employee = employee,
            ScheduleType = ScheduleType.Normal,
            Date = RestDayTestFixtures.Date,
            TimeIn = new TimeOnly(8, 0),
            WorkTimeHours = 8m, // scheduled TimeOut = 4:00 PM
        };

        var punches = new List<AttendanceLog>
        {
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(8, 0)),
            RestDayTestFixtures.Punch(employee.Pin, new TimeOnly(16, 0)),
        };

        var result = AttendanceCalculator.CalculateShift(schedule, punches, RestDayTestFixtures.DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.ScheduleType.Should().Be(ScheduleType.Normal);
        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().Be(8.0m);
        summary.OvertimeHours.Should().Be(0.0m);
        summary.RemainHours.Should().Be(0.0m);
    }
}
