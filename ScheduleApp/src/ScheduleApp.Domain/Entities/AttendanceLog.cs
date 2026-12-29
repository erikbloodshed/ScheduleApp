using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A punch as a punch clock recorded it. Its <see cref="EmployeeId"/> is the clock's, which may be no employee's Pin yet. The
/// same employee, time and type is kept once, however often it's sent.
/// </summary>
public sealed class AttendanceLog
{
    public const int DeviceSerialNumberMaxLength = 50;

    public int Id { get; set; }

    public int EmployeeId { get; set; }

    /// <summary>When it was made, by the clock: local time.</summary>
    public DateTime Timestamp { get; set; }

    /// <summary>What the clock says it was (PunchTypeLabel). Shown, never used: which punch pairs with which goes by the time.</summary>
    public int PunchType { get; set; }

    public AttendanceLogSource Source { get; set; } = AttendanceLogSource.File;

    /// <summary>The clock that recorded it, when it's known.</summary>
    public string? DeviceSerialNumber { get; set; }

    /// <summary>When it was kept here.</summary>
    public DateTime ImportedAt { get; set; }

    /// <summary>For a manual entry among the punches (<see cref="ManualAttendanceLog.ToAttendanceLog"/>) alone: never kept here.</summary>
    public string? Reason { get; set; }

    /// <inheritdoc cref="Reason"/>
    public string? EnteredBy { get; set; }
}
