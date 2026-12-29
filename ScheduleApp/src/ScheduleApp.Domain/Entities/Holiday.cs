namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A date the company treats as a holiday, listed by hand as some of the Philippines' move each year. Every one is treated
/// alike: there's no regular or special kind (docs/payroll-policy.md).
/// </summary>
public sealed class Holiday
{
    public const int NameMaxLength = 200;

    public int Id { get; set; }

    /// <summary>Unique: a date is listed once.</summary>
    public DateOnly Date { get; set; }

    public string Name { get; set; } = string.Empty;
}
