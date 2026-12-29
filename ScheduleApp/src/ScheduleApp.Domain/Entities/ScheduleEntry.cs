using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// One employee's schedule for one day. There's one at most for each employee and date: a new one takes its place, so nothing
/// overlaps and nothing has to win. ScheduleRules says which fields each <see cref="Enums.ScheduleType"/> has.
/// </summary>
public sealed class ScheduleEntry
{
    public int Id { get; set; }

    /// <summary>The employee's <see cref="Entities.Employee.Pin"/>, never their Id.</summary>
    public int EmployeeId { get; set; }

    public Employee? Employee { get; set; }

    public ScheduleType ScheduleType { get; set; } = ScheduleType.Normal;

    public DateOnly Date { get; set; }

    /// <summary>
    /// A normal shift's length, or the hours a flexible day or a split shift asks for in all; a business day's or a rest day's
    /// when it has any. Null for leave.
    /// </summary>
    public decimal? WorkTimeHours { get; set; }

    /// <summary>When a normal shift starts, and a business day or a rest day that has hours. Null for the other types.</summary>
    public TimeOnly? TimeIn { get; set; }

    /// <summary>For leave alone: paid or not; null on one kept from before it was asked, which the employee's default answers.</summary>
    public bool? IsPaidLeave { get; set; }

    /// <summary>
    /// A split shift's windows. A flexible day kept from before split shifts were a type of their own may still have some, and
    /// stays as it is until it's scheduled again.
    /// </summary>
    public List<FlexibleSegment> FlexibleSegments { get; set; } = [];

    /// <summary>For a flexible day alone: punches count from this time, when it's given.</summary>
    public TimeOnly? RestrictedTimeIn { get; set; }

    /// <summary>And up to this one: the next day's, when it isn't after <see cref="RestrictedTimeIn"/>.</summary>
    public TimeOnly? RestrictedTimeOut { get; set; }

    /// <summary>This day's own search window before the time in, in hours; null for the employee's, or else the policy's.</summary>
    public decimal? ClockInBufferBeforeHours { get; set; }

    /// <summary>The same, after the time in.</summary>
    public decimal? ClockInBufferAfterHours { get; set; }

    /// <summary>The same, before the time out.</summary>
    public decimal? ClockOutBufferBeforeHours { get; set; }

    /// <summary>The same, after the time out.</summary>
    public decimal? ClockOutBufferAfterHours { get; set; }

    /// <summary>Whether this day earns overtime; null for the employee's own answer.</summary>
    public bool? OvertimeEligibleOverride { get; set; }

    /// <summary>Whether this day earns night differential; null for the employee's own answer.</summary>
    public bool? NightDiffEligibleOverride { get; set; }

    /// <summary>Whether this day's overtime earns the premium; null for the employee's own answer.</summary>
    public bool? ApplyOvertimeRatePercentageOverride { get; set; }

    /// <summary>This day's overtime premium; null for the policy's.</summary>
    public decimal? OvertimeRatePercentageOverride { get; set; }

    /// <summary>This day's night differential; null for the policy's.</summary>
    public decimal? NightDiffRatePercentageOverride { get; set; }

    /// <summary>When a shift with a start and hours ends: worked out, never kept.</summary>
    public TimeOnly? TimeOut => TimeIn is { } timeIn && WorkTimeHours is { } hours ? timeIn.Add(Hours.Span(hours), out _) : null;

    /// <summary>
    /// Whether a shift with one start and its hours ends the next day. Never for a flexible day or a split shift, whose windows
    /// say so themselves.
    /// </summary>
    public bool CrossesMidnight
    {
        get
        {
            if (ScheduleType is not (ScheduleType.Normal or ScheduleType.OfficialBusiness or ScheduleType.RestDay)
                || TimeIn is not { } timeIn || WorkTimeHours is not { } hours)
            {
                return false;
            }

            timeIn.Add(Hours.Span(hours), out var days);
            return days > 0;
        }
    }
}
