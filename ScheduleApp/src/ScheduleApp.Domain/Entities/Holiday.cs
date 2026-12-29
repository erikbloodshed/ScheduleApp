using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A date the company treats as a holiday, listed by hand as each year's come by proclamation, some of them in the year itself.
/// </summary>
public sealed class Holiday
{
    public const int NameMaxLength = 200;

    public int Id { get; set; }

    /// <summary>Unique: a date is listed once.</summary>
    public DateOnly Date { get; set; }

    public string Name { get; set; } = string.Empty;

    public HolidayKind Kind { get; set; }
}
