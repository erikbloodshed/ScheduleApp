using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A punch someone typed in, for one the clock hasn't got. Kept apart from the clocks' punches, which stay what the clocks
/// said, and used only where the clock has none: it never takes a punch's place (PunchMatching).
/// </summary>
public sealed class ManualAttendanceLog
{
    public const int ReasonMaxLength = 500;
    public const int EnteredByMaxLength = 100;

    public int Id { get; set; }

    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }

    public DateTime Timestamp { get; set; }

    /// <summary>0 for a clock-in, 1 for a clock-out.</summary>
    public int PunchType { get; set; }

    /// <summary>Why the clock hasn't got it. Required, and shown wherever the entry is.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Who typed it in: the signed-in user's full name.</summary>
    public string EnteredBy { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>It as one of the punches, for the rules and the lists that take both: its <see cref="AttendanceLog.Id"/> is this one's.</summary>
    public AttendanceLog ToAttendanceLog() => new()
    {
        Id = Id,
        EmployeeId = EmployeeId,
        Timestamp = Timestamp,
        PunchType = PunchType,
        Source = AttendanceLogSource.Manual,
        ImportedAt = CreatedAt,
        Reason = Reason,
        EnteredBy = EnteredBy,
    };
}
