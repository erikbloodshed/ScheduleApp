namespace ScheduleApp.Domain.Enums;

/// <summary>
/// What the law pays a holiday as (docs/payroll-policy.md, 1.8). A special <i>working</i> day is an ordinary day to it, so it
/// isn't listed at all.
/// </summary>
public enum HolidayKind
{
    /// <summary>Paid even when it isn't worked, and twice over when it is.</summary>
    Regular = 0,

    /// <summary>A special non-working day: no work, no pay, and a premium for who works it.</summary>
    Special = 1,
}
