using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// Which punch goes with which on one employee's flexible day, as someone set it by hand, in place of pairing them by time.
/// One at most for each employee and date; none is the automatic pairing. A punch that comes later and isn't in it is placed
/// by its time (FlexiblePairingBuilder).
/// </summary>
public sealed class DayPunchPairing
{
    public const int EditedByMaxLength = 100;

    public int Id { get; set; }

    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }

    public DateOnly Date { get; set; }

    public string EditedBy { get; set; } = string.Empty;

    /// <summary>When it was last saved.</summary>
    public DateTime EditedAt { get; set; }

    public List<DayPunchPairingSlot> Slots { get; set; } = [];
}

/// <summary>One punch in its place in a <see cref="DayPunchPairing"/>: the in or the out of one stretch of work.</summary>
public sealed class DayPunchPairingSlot
{
    public int Id { get; set; }

    public int DayPunchPairingId { get; set; }

    /// <summary>The punch's Id: an <see cref="AttendanceLog"/>'s, or a <see cref="ManualAttendanceLog"/>'s when <see cref="IsManualPunch"/>.</summary>
    public int PunchId { get; set; }

    public bool IsManualPunch { get; set; }

    /// <summary>Which stretch of work, from 0 with none left out.</summary>
    public int SegmentIndex { get; set; }

    public PairingRole Role { get; set; }
}
