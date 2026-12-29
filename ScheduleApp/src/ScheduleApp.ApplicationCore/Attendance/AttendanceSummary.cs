using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>What came of a scheduled day.</summary>
public enum PunchStatus
{
    /// <summary>Every punch has its pair.</summary>
    Complete,

    /// <summary>A punch has none: the hours aren't known.</summary>
    Partial,

    /// <summary>No punch at all.</summary>
    Absent,

    Leave,

    OfficialBusiness,

    /// <summary>A rest day, worked or not: its hours say which.</summary>
    RestDay,
}

/// <summary>
/// What one employee's scheduled day came to, from its punches (<see cref="AttendanceCalculator"/>): one for the day, or one
/// for each window of a split shift. Worked out each time it's asked for, never kept.
/// </summary>
public sealed class AttendanceSummary
{
    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = string.Empty;

    public string Department { get; set; } = string.Empty;

    public ScheduleType ScheduleType { get; set; } = ScheduleType.Normal;

    /// <summary>Whether <see cref="CheckIn"/> and <see cref="CheckOut"/> are a scheduled start and end. A flexible day has none.</summary>
    public bool HasScheduledWindow { get; set; }

    /// <summary>For leave alone: the day's own answer, null on one kept from before it was asked.</summary>
    public bool? IsPaidLeave { get; set; }

    public DateOnly ShiftDate { get; set; }

    /// <summary>The hours scheduled; null for none.</summary>
    public decimal? Span { get; set; } = 0m;

    /// <summary>The scheduled start; a flexible day's restricted one.</summary>
    public TimeOnly CheckIn { get; set; }

    public TimeOnly CheckOut { get; set; }

    /// <summary>The punch it was matched with; null for none.</summary>
    public TimeOnly? ClockIn { get; set; }

    public TimeOnly? ClockOut { get; set; }

    /// <summary>Whether it's a manual entry, there being no punch.</summary>
    public bool ClockInIsManual { get; set; }

    public bool ClockOutIsManual { get; set; }

    public TimeSpan WorkedDuration { get; set; }

    public TimeSpan LateInDuration { get; set; }

    public TimeSpan EarlyOutDuration { get; set; }

    /// <summary>The time short of the schedule: late in and early out, or what a flexible day lacks of its hours.</summary>
    public TimeSpan RemainDuration { get; set; }

    public TimeSpan OvertimeDuration { get; set; }

    /// <summary>The part of <see cref="WorkedDuration"/> at night, not more besides.</summary>
    public TimeSpan NightDiffDuration { get; set; }

    public decimal WorkedHours { get; set; }

    public decimal RemainHours { get; set; }

    public decimal OvertimeHours { get; set; }

    public decimal NightDiffHours { get; set; }

    /// <summary>The hours worked over the hours scheduled, 1 at most as overtime is apart; null when no hours were scheduled.</summary>
    public decimal? WorkDay => Span is { } span && span > 0 ? Math.Min(WorkedHours / span, 1m) : null;

    /// <summary>The day's own overtime premium; null for the policy's.</summary>
    public decimal? OvertimeRatePercentageOverride { get; set; }

    /// <summary>The day's own night differential; null for the policy's.</summary>
    public decimal? NightDiffRatePercentageOverride { get; set; }

    /// <summary>Whether its overtime earns the premium, or the plain hourly rate.</summary>
    public bool ApplyOvertimeRatePercentage { get; set; } = true;

    public PunchStatus Status { get; set; }

    /// <summary>One of <paramref name="schedule"/>'s, with whose and which day it is.</summary>
    internal static AttendanceSummary Of(ScheduleEntry schedule, ScheduleType type, PunchStatus status = PunchStatus.Complete) => new()
    {
        EmployeeId = schedule.EmployeeId,
        EmployeeName = schedule.Employee?.DisplayName ?? "Unknown",
        Department = schedule.Employee?.Department?.Name ?? "Unassigned",
        ShiftDate = schedule.Date,
        ScheduleType = type,
        Status = status,
    };
}
