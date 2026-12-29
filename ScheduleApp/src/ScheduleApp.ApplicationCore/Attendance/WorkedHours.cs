using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>The hours of a day's work put on its summary, with what the day or the employee is entitled to of them.</summary>
internal static class WorkedHours
{
    /// <summary>One stretch of work's hours and those of them at night; false, with none set, when it doesn't end after it starts.</summary>
    public static bool Set(AttendanceSummary summary, ScheduleEntry schedule, AttendancePolicy policy, DateTime start, DateTime end)
    {
        if (end <= start)
        {
            return false;
        }

        Set(summary, schedule, policy, [(start, end)]);
        return true;
    }

    /// <summary>The same, of several stretches together.</summary>
    public static void Set(AttendanceSummary summary, ScheduleEntry schedule, AttendancePolicy policy, IReadOnlyList<(DateTime Start, DateTime End)> stretches)
    {
        summary.WorkedDuration = stretches.Aggregate(TimeSpan.Zero, (sum, s) => sum + (s.End - s.Start));
        summary.WorkedHours = Hours.Of(summary.WorkedDuration);
        if (!(schedule.NightDiffEligibleOverride ?? schedule.Employee?.QualifiesForNightDiff ?? true))
        {
            return;
        }

        summary.NightDiffDuration = stretches.Aggregate(TimeSpan.Zero, (sum, s) => sum + AtNight(s.Start, s.End, policy.NightDiffStart, policy.NightDiffEnd));
        summary.NightDiffHours = Hours.Of(summary.NightDiffDuration);
        summary.NightDiffRatePercentageOverride = schedule.NightDiffRatePercentageOverride;
    }

    /// <summary>Overtime, for a day that earns it; less than none is none.</summary>
    public static void SetOvertime(AttendanceSummary summary, ScheduleEntry schedule, decimal hours)
    {
        if (hours <= 0 || !(schedule.OvertimeEligibleOverride ?? schedule.Employee?.QualifiesForOvertime ?? true))
        {
            return;
        }

        summary.OvertimeHours = hours;
        summary.OvertimeDuration = Hours.Span(hours);
        summary.OvertimeRatePercentageOverride = schedule.OvertimeRatePercentageOverride;
        summary.ApplyOvertimeRatePercentage =
            schedule.ApplyOvertimeRatePercentageOverride ?? schedule.Employee?.ApplyOvertimeRatePercentageByDefault ?? true;
    }

    /// <summary>
    /// How much of a stretch is at night. Every night it may meet is looked at, the one before its first day included, as that
    /// one ends in its small hours.
    /// </summary>
    private static TimeSpan AtNight(DateTime start, DateTime end, TimeOnly nightStart, TimeOnly nightEnd)
    {
        var total = TimeSpan.Zero;
        for (var day = DateOnly.FromDateTime(start).AddDays(-1); day <= DateOnly.FromDateTime(end); day = day.AddDays(1))
        {
            var from = day.ToDateTime(nightStart);
            var to = (nightEnd <= nightStart ? day.AddDays(1) : day).ToDateTime(nightEnd);
            var overlap = (end < to ? end : to) - (start > from ? start : from);
            total += overlap > TimeSpan.Zero ? overlap : TimeSpan.Zero;
        }

        return total;
    }
}
