using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

internal static class RestDayTestFixtures
{
    public static readonly DateOnly Date = new(2026, 8, 9);

    public static readonly AttendancePolicy DefaultPolicy = new();

    public static Employee Employee(
        int pin = 1001,
        bool qualifiesForNightDiff = true) => new()
    {
        Pin = pin,
        LastName = "Cruz",
        FirstName = "Juan",
        QualifiesForNightDiff = qualifiesForNightDiff,
    };

    public static ScheduleEntry RestDaySchedule(
        Employee employee,
        TimeOnly? timeIn = null,
        decimal? workTimeHours = null,
        bool? nightDiffEligibleOverride = null) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.RestDay,
        Date = Date,
        TimeIn = timeIn,
        WorkTimeHours = workTimeHours,
        NightDiffEligibleOverride = nightDiffEligibleOverride,
    };

    public static AttendanceLog Punch(int employeeId, TimeOnly timeOfDay) => new()
    {
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.File,
    };
}
