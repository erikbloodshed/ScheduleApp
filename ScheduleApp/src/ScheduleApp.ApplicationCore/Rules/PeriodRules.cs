using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>A period of days asked for: it runs forwards, and isn't so long that working it out would hold everyone up.</summary>
public static class PeriodRules
{
    /// <summary>A little over a year: a year's report, with the days about it.</summary>
    public const int MaxDays = 400;

    public static void EnsureValid(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The period ends before it starts.");
        }

        if (to.DayNumber - from.DayNumber >= MaxDays)
        {
            throw new BusinessRuleException($"A period is {MaxDays} days at most.");
        }
    }
}
