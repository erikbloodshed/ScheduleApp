using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>A flexible day's punches, before they're paired.</summary>
/// <param name="DayPunches">All of them in time order, <paramref name="OvernightClose"/> last.</param>
/// <param name="EffectivePunches">The same, less the second taps: what's paired by time.</param>
/// <param name="OvernightClose">The one after midnight that ends the day; null for none.</param>
public sealed record FlexibleDaySelection(
    IReadOnlyList<AttendanceLog> DayPunches, IReadOnlyList<AttendanceLog> EffectivePunches, AttendanceLog? OvernightClose);

/// <summary>Which punches are a flexible day's, before <see cref="FlexiblePairingBuilder"/> says which go together.</summary>
public static class FlexibleDayPunches
{
    /// <summary>
    /// Midnight to midnight, or from and to the day's restricted times: up to the next day's, when it isn't after the first. A
    /// punch outside isn't the day's at all.
    /// </summary>
    public static PunchWindow SearchWindow(ScheduleEntry schedule)
    {
        var endsNextDay = schedule.RestrictedTimeOut <= schedule.RestrictedTimeIn;
        return new(
            schedule.Date.ToDateTime(schedule.RestrictedTimeIn ?? TimeOnly.MinValue),
            (endsNextDay ? schedule.Date.AddDays(1) : schedule.Date).ToDateTime(schedule.RestrictedTimeOut ?? TimeOnly.MaxValue));
    }

    /// <summary>The day's, out of an employee's punches in any order: those in its window, and the one after midnight that ends it.</summary>
    public static FlexibleDaySelection Select(ScheduleEntry schedule, IEnumerable<AttendanceLog> employeePunches, AttendancePolicy policy)
    {
        var window = SearchWindow(schedule);
        var all = employeePunches as IReadOnlyCollection<AttendanceLog> ?? [.. employeePunches];
        List<AttendanceLog> day = [.. all.Where(p => window.Contains(p.Timestamp)).OrderBy(p => p.Timestamp)];
        var effective = Normalize(day, policy);
        if (CloseAfter(schedule, effective, all, window.End, policy) is { } close)
        {
            // Only when it does end the day: one that's a second tap of the open clock-in would cost the next day a punch and
            // mend nothing.
            List<AttendanceLog> closed = [.. day, close];
            var closedEffective = Normalize(closed, policy);
            if (closedEffective.Count % 2 == 0)
            {
                return new(closed, closedEffective, close);
            }
        }

        return new(day, effective, null);
    }

    /// <summary>
    /// The punch after midnight that ends a day whose last clock-in is still open: 1 AM, for one who came at 8 PM. It's the
    /// very next punch, within <see cref="AttendancePolicy.FlexibleOvernightMaxHours"/>, and nearer to that clock-in than to
    /// the punch after it: 6:30 AM with one at noon, after 7 PM, starts the next day, and the clock-out was forgotten. A day
    /// with a restricted end has said where it ends. What the next day's schedule has to say is <see cref="PunchAllocator"/>'s.
    /// </summary>
    public static AttendanceLog? FindOvernightClose(ScheduleEntry schedule, IEnumerable<AttendanceLog> employeePunches, AttendancePolicy policy) =>
        Select(schedule, employeePunches, policy).OvernightClose;

    private static AttendanceLog? CloseAfter(
        ScheduleEntry schedule, List<AttendanceLog> effective, IReadOnlyCollection<AttendanceLog> all, DateTime dayEnds, AttendancePolicy policy)
    {
        if (policy.FlexibleOvernightMaxHours <= 0 || schedule.RestrictedTimeOut is not null || effective.Count % 2 == 0)
        {
            return null;
        }

        // Twice the reach: a punch further from the close than that can't be the nearer of the two.
        var opened = effective[^1].Timestamp;
        var reach = Hours.Span(policy.FlexibleOvernightMaxHours);
        var following = all.Where(p => p.Timestamp > dayEnds && p.Timestamp <= opened + reach + reach).OrderBy(p => p.Timestamp).ToList();
        if (following.Count == 0 || following[0].Timestamp > opened + reach)
        {
            return null;
        }

        // A second tap of the close isn't the punch after it.
        var close = following[0];
        var next = following.Skip(1).FirstOrDefault(p => p.Timestamp - close.Timestamp >= Hours.Minutes(policy.DuplicatePunchMinutes));
        return next is not null && close.Timestamp - opened >= next.Timestamp - close.Timestamp ? null : close;
    }

    /// <summary>
    /// A day's punches less the second taps, in three passes: a manual entry within
    /// <see cref="AttendancePolicy.DuplicatePunchMinutes"/> of a clock's punch is that punch, typed in before the clock sent
    /// it; a clock-out that soon after its clock-in is the clock-in again; and an odd count that's left has one tap too many
    /// (<see cref="WithoutOddTap"/>).
    /// </summary>
    /// <param name="orderedDayPunches">In time order.</param>
    public static List<AttendanceLog> Normalize(IReadOnlyList<AttendanceLog> orderedDayPunches, AttendancePolicy policy)
    {
        var tapAgain = Hours.Minutes(policy.DuplicatePunchMinutes);
        var recorded = orderedDayPunches.Where(p => p.Source != AttendanceLogSource.Manual).ToList();
        var candidates = orderedDayPunches
            .Where(p => p.Source != AttendanceLogSource.Manual || !recorded.Any(r => (r.Timestamp - p.Timestamp).Duration() < tapAgain))
            .ToList();

        List<AttendanceLog> effective = new(candidates.Count);
        for (var i = 0; i < candidates.Count;)
        {
            effective.Add(candidates[i]);

            // Each tap by the one before it, so three or four in a row are one.
            var next = i + 1;
            while (next < candidates.Count && candidates[next].Timestamp - candidates[next - 1].Timestamp < tapAgain)
            {
                next++;
            }

            if (next < candidates.Count)
            {
                effective.Add(candidates[next]);
            }

            i = next + 1;
        }

        return effective.Count % 2 != 0 && effective.Count >= 3 ? WithoutOddTap(effective, policy) : effective;
    }

    /// <summary>
    /// Three or more punches and an odd one: of the two nearest each other, one is a second tap, when they're less than
    /// <see cref="AttendancePolicy.FlexibleMinimumBreakGap"/> apart. A manual entry beside a clock's punch goes; or else the
    /// one nearer its other neighbour, which the day's first and last don't have and so stay. Of 8:00, 12:00, 12:05, 13:00
    /// and 17:00, that's 12:05. Further apart, the count stays odd, and the day Partial.
    /// </summary>
    private static List<AttendanceLog> WithoutOddTap(List<AttendanceLog> punches, AttendancePolicy policy)
    {
        var left = Enumerable.Range(0, punches.Count - 1).MinBy(i => GapAfter(i));
        if (Hours.Of(GapAfter(left)) >= policy.FlexibleMinimumBreakGap)
        {
            return punches;
        }

        var right = left + 1;
        var leftIsManual = punches[left].Source == AttendanceLogSource.Manual;
        var rightIsManual = punches[right].Source == AttendanceLogSource.Manual;
        var dropsRight = leftIsManual != rightIsManual ? rightIsManual : GapAfter(left - 1) >= GapAfter(right);
        punches.RemoveAt(dropsRight ? right : left);
        return punches;

        TimeSpan GapAfter(int index) => index < 0 || index + 1 >= punches.Count
            ? TimeSpan.MaxValue
            : punches[index + 1].Timestamp - punches[index].Timestamp;
    }
}
