namespace ScheduleApp.Domain.Entities;

/// <summary>
/// How punches are matched to a schedule and what counts from them (Settings → Attendance): one row at most
/// (<see cref="SingletonId"/>), for every PC; no row reads as these defaults.
/// </summary>
public sealed class AttendancePolicy
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    /// <summary>
    /// How many hours before a normal shift's start a punch still counts as its clock-in. An employee's own, and a day's own,
    /// win over it (NormalBufferResolver).
    /// </summary>
    public decimal ClockInBufferBefore { get; set; } = 2.0m;

    /// <summary>The same, after its start.</summary>
    public decimal ClockInBufferAfter { get; set; } = 2.0m;

    /// <summary>The same, before its end, for its clock-out.</summary>
    public decimal ClockOutBufferBefore { get; set; } = 6.0m;

    /// <summary>The same, after its end.</summary>
    public decimal ClockOutBufferAfter { get; set; } = 6.0m;

    /// <summary>How many hours either side of a split shift's window's start a punch counts as its clock-in; a window's own wins.</summary>
    public decimal FlexibleSegmentClockInBuffer { get; set; } = 1.0m;

    /// <summary>The same, about its end.</summary>
    public decimal FlexibleSegmentClockOutBuffer { get; set; } = 1.0m;

    /// <summary>
    /// The shortest break, in hours, between two stretches of a flexible day: a shorter one is no break, and the two are one.
    /// </summary>
    public decimal FlexibleMinimumBreakGap { get; set; } = 1.0m;

    /// <summary>
    /// Two punches of a flexible day less than this many minutes apart are one tap recorded twice; 0 for never. Apart from
    /// <see cref="FlexibleMinimumBreakGap"/>, which is about breaks.
    /// </summary>
    public decimal DuplicatePunchMinutes { get; set; } = 5.0m;

    /// <summary>
    /// How many hours past its last clock-in a flexible day may reach over midnight for its clock-out; 0 ends every one at
    /// midnight.
    /// </summary>
    public decimal FlexibleOvernightMaxHours { get; set; } = 12.0m;

    /// <summary>A clock-out no more than this many hours after a shift's end isn't overtime; a later one is, in full.</summary>
    public decimal ClockOutGracePeriod { get; set; } = 0.5m;

    /// <summary>A clock-in late, or a clock-out early, by no more than this many minutes is on time; by more, all of it counts.</summary>
    public decimal LateInEarlyOutGraceMinutes { get; set; } = 5.0m;

    /// <summary>Whether time before the scheduled start is left out.</summary>
    public bool CapEarlyClockIn { get; set; } = true;

    /// <summary>Whether overtime counts from the shift's end, rather than from the hours worked over it.</summary>
    public bool StrictOvertimeFromShiftEnd { get; set; } = true;

    /// <summary>When the night starts for the night differential: 10 PM to 6 AM by law.</summary>
    public TimeOnly NightDiffStart { get; set; } = new(22, 0);

    /// <summary>And when it ends: the next day's, when it isn't after the start.</summary>
    public TimeOnly NightDiffEnd { get; set; } = new(6, 0);

    /// <summary>Whether an exported summary has formulas that work the figures out again, or the figures alone.</summary>
    public bool UseExcelFormula { get; set; } = true;

    /// <summary>The hours a new day starts at in the schedule's dialog; an employee's own wins.</summary>
    public decimal DefaultWorkTimeHours { get; set; } = 10.0m;

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }
}
