namespace ScheduleApp.Domain.Enums;

/// <summary>
/// The parts of ScheduleApp a user's rights are given for (docs/adr/0004): each View, and Edit. Users are the administrators'
/// alone, and take no right of their own.
/// </summary>
public enum AccessArea
{
    Schedule,
    Employees,
    Attendance,
    Payroll,
    PunchClocks,
    Settings,
}
