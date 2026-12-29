namespace ScheduleApp.Domain.Entities;

/// <summary>
/// One of a split shift's windows, such as 05:00 to 09:00: a day has any number, which don't overlap. One whose end isn't
/// after its start ends the next day.
/// </summary>
public sealed class FlexibleSegment
{
    public int Id { get; set; }

    public int ScheduleEntryId { get; set; }

    public ScheduleEntry? ScheduleEntry { get; set; }

    public TimeOnly TimeIn { get; set; }

    public TimeOnly TimeOut { get; set; }

    /// <summary>Whether it ends the day after its entry's <see cref="ScheduleEntry.Date"/>.</summary>
    public bool CrossesMidnight => TimeOut <= TimeIn;

    /// <summary>How many hours either side of its start a punch counts as its clock-in; null for the policy's.</summary>
    public decimal? ClockInBufferHours { get; set; }

    /// <summary>The same, about its end, for its clock-out.</summary>
    public decimal? ClockOutBufferHours { get; set; }
}
