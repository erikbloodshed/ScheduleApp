using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Models;

namespace ScheduleApp.Attendance;

/// <summary>What a Flexible day's punches come to before any pairing happens.
/// <see cref="DayPunches"/> is every punch the day considers, in timestamp order
/// -- the ones inside its search window plus <see cref="OvernightClose"/> when
/// there is one. <see cref="EffectivePunches"/> is that list with the duplicates
/// taken out (see <see cref="FlexibleDayPunches.Normalize"/>), which is what the
/// default time-order pairing runs over.</summary>
public sealed record FlexibleDaySelection(
    IReadOnlyList<AttendanceLog> DayPunches,
    IReadOnlyList<AttendanceLog> EffectivePunches,
    AttendanceLog? OvernightClose);

/// <summary>
/// The single definition of "which punches belong to this Flexible day" -- the
/// half of the calculation that comes before <see cref="FlexiblePairingBuilder"/>
/// decides which of them go together. Shared by FlexibleShiftCalculationStrategy,
/// OverriddenFlexibleShiftCalculationStrategy, PunchAllocator, and the Desktop Day
/// Punch Pairing editor's launcher, for the same reason the pairing rule itself is
/// shared: a second copy would be free to disagree about which punches count.
/// </summary>
public static class FlexibleDayPunches
{
    /// <summary>
    /// The day's punches out of <paramref name="employeePunches"/> (any order, any
    /// days): everything inside <see cref="FlexiblePairingBuilder.SearchWindow"/>,
    /// plus the one punch after midnight that closes a still-open clock-in when
    /// <see cref="FindOvernightClose"/> finds one.
    /// </summary>
    public static FlexibleDaySelection Select(
        ScheduleEntry schedule, IEnumerable<AttendanceLog> employeePunches, AttendancePolicy policy)
    {
        var (searchStart, searchEnd) = FlexiblePairingBuilder.SearchWindow(schedule);

        // Materialized once: this is walked for the day's own punches and, when
        // the day ends on an open clock-in, again for what follows midnight.
        var allPunches = employeePunches as IReadOnlyCollection<AttendanceLog> ?? [.. employeePunches];

        var dayPunches = allPunches
            .Where(p => p.Timestamp >= searchStart && p.Timestamp <= searchEnd)
            .OrderBy(p => p.Timestamp)
            .ToList();
        var effectivePunches = Normalize(dayPunches, policy);

        if (FindOvernightClose(schedule, effectivePunches, allPunches, searchEnd, policy) is not { } close)
            return new FlexibleDaySelection(dayPunches, effectivePunches, null);

        List<AttendanceLog> closedDayPunches = [.. dayPunches, close];
        var closedEffectivePunches = Normalize(closedDayPunches, policy);

        // Only taken when it actually closes the day. A punch a minute or two past
        // midnight, right after the open clock-in, normalizes straight back out as
        // a double tap -- borrowing it from the next day would then cost that day a
        // punch and fix nothing here.
        return closedEffectivePunches.Count % 2 == 0
            ? new FlexibleDaySelection(closedDayPunches, closedEffectivePunches, close)
            : new FlexibleDaySelection(dayPunches, effectivePunches, null);
    }

    /// <summary>
    /// The punch after midnight that closes this day's still-open clock-in, or null.
    /// An unrestricted Flexible day used to stop dead at midnight, so someone who
    /// clocked in at 8 PM and out at 1 AM got two broken days: an unpaired 8 PM on
    /// this one, and a 1 AM "clock-in" on the next that shifted every pair after it.
    ///
    /// Deliberately narrow, since taking a punch from the next day is only right
    /// when the evidence is on this one:
    /// - the day has no RestrictedTimeOut (one that does already says exactly where
    ///   it ends, past midnight or not);
    /// - its punches, duplicates removed, end on an open clock-in -- an odd count;
    /// - the very next punch falls within
    ///   <see cref="AttendancePolicy.FlexibleOvernightMaxHours"/> of that clock-in;
    /// - and that punch sits nearer to the open clock-in than to whatever was
    ///   punched after it. A 1 AM punch five hours after an 8 PM clock-in, with
    ///   nothing else until that evening, is the end of this day; a 6:30 AM punch
    ///   eleven hours after a 7 PM one, followed by a noon punch, is the start of
    ///   the next -- the clock-out here was simply forgotten, and the day should
    ///   stay Partial and say so.
    ///
    /// What this can't see is the next day's *schedule* -- a scheduled window the
    /// punch falls in, or a saved pairing that names it. PunchAllocator settles
    /// those, by withholding the punch from this day's list before the calculation
    /// ever runs.
    /// </summary>
    public static AttendanceLog? FindOvernightClose(
        ScheduleEntry schedule, IEnumerable<AttendanceLog> employeePunches, AttendancePolicy policy) =>
        Select(schedule, employeePunches, policy).OvernightClose;

    private static AttendanceLog? FindOvernightClose(
        ScheduleEntry schedule,
        List<AttendanceLog> effectivePunches,
        IReadOnlyCollection<AttendanceLog> allPunches,
        DateTime searchEnd,
        AttendancePolicy policy)
    {
        if (policy.FlexibleOvernightMaxHours <= 0 || schedule.RestrictedTimeOut is not null)
            return null;
        if (effectivePunches.Count % 2 == 0)
            return null; // nothing open -- includes a day with no punches at all

        var openedAt = effectivePunches[^1].Timestamp;
        var reach = TimeSpan.FromHours(policy.FlexibleOvernightMaxHours);

        // Twice the reach is as far as this ever needs to look: the close is at
        // most one reach away, and a following punch further than that from the
        // close can't be the nearer of the two.
        var following = allPunches
            .Where(p => p.Timestamp > searchEnd && p.Timestamp <= openedAt + reach + reach)
            .OrderBy(p => p.Timestamp)
            .ToList();
        if (following.Count == 0 || following[0].Timestamp > openedAt + reach)
            return null;

        var close = following[0];

        // A second tap of the close itself isn't "what was punched after it".
        var duplicateWindow = TimeSpan.FromMinutes(policy.DuplicatePunchMinutes);
        var next = following.Skip(1).FirstOrDefault(p => p.Timestamp - close.Timestamp >= duplicateWindow);
        if (next is not null && close.Timestamp - openedAt >= next.Timestamp - close.Timestamp)
            return null;

        return close;
    }

    /// <summary>
    /// Takes the duplicates out of one day's punches, in three passes.
    /// <paramref name="orderedDayPunches"/> must already be sorted by timestamp.
    ///
    /// 1. Device over manual. A manual entry within
    ///    <see cref="AttendancePolicy.DuplicatePunchMinutes"/> of a device punch is
    ///    the same physical clock event recorded twice (the device eventually
    ///    synced a punch someone had already hand-typed) and is dropped in favor of
    ///    the device one. Decided per punch, not for the whole day: a manual entry
    ///    that isn't that close to any device punch is a genuine gap-filler (the
    ///    employee forgot to badge back in after lunch) and stays, whatever else
    ///    the device recorded that day.
    ///
    /// 2. No work interval shorter than that same threshold. Walking the day in
    ///    in/out order, a "clock-out" that close behind its clock-in isn't one --
    ///    it's a second tap of the clock-in, and it goes. This is the pass that
    ///    doesn't care whether the count is odd: (8:00, 8:01, 17:00, 17:01) is an
    ///    even four punches that used to pair off as two one-minute "shifts" with
    ///    the real nine hours between them counted as the break. Only the in-&gt;out
    ///    direction is touched; a short out-&gt;in gap is a short break, which the
    ///    merge pass in <see cref="FlexiblePairingBuilder.BuildDefault"/> already
    ///    folds away.
    ///
    /// 3. Odd-count normalization. An odd count means one extra tap snuck in
    ///    somewhere, so the single smallest gap between any two ADJACENT punches is
    ///    found; if it's under <see cref="AttendancePolicy.FlexibleMinimumBreakGap"/>
    ///    (the wider figure is safe here -- the odd count is itself the evidence),
    ///    one of that pair is the duplicate:
    ///      (8:30, 8:38, 17:43)                -> drop 8:38  -> (8:30, 17:43)
    ///      (8:30, 17:33, 17:45)               -> drop 17:33 -> (8:30, 17:45)
    ///      (8:00, 12:00, 12:05, 13:00, 17:00) -> drop 12:05 -> (8:00, 12:00, 13:00, 17:00)
    ///    Which one: a manual entry beside a device punch loses, same preference as
    ///    pass 1. Otherwise whichever of the pair has the SMALLER gap to its OTHER
    ///    neighbor is the one sitting in a pocket of noise -- 12:00 is 4h from 8:00,
    ///    12:05 is only 55m from 13:00, so 12:05 goes. The day's very first/last
    ///    punch has no other neighbor on that side, which counts as an infinite gap,
    ///    so an edge punch is never the one dropped by that comparison. Checked
    ///    once: dropping a single punch flips odd to even. If the smallest gap isn't
    ///    under the threshold the count stays odd and the last punch is left
    ///    unpaired (Partial) -- this resolves a duplicate tap, not every reason for
    ///    an odd count.
    /// </summary>
    public static List<AttendanceLog> Normalize(
        IReadOnlyList<AttendanceLog> orderedDayPunches, AttendancePolicy policy)
    {
        var duplicateWindow = TimeSpan.FromMinutes(policy.DuplicatePunchMinutes);

        var devicePunches = orderedDayPunches.Where(p => p.Source != AttendanceLogSource.Manual).ToList();
        var candidates = orderedDayPunches
            .Where(p => p.Source != AttendanceLogSource.Manual
                || !devicePunches.Any(d => (d.Timestamp - p.Timestamp).Duration() < duplicateWindow))
            .ToList();

        var effectivePunches = new List<AttendanceLog>(candidates.Count);
        for (int i = 0; i < candidates.Count;)
        {
            effectivePunches.Add(candidates[i]); // clock-in

            // Each follow-up tap is measured against the one before it, so a run
            // of three or four taps collapses as a whole.
            int next = i + 1;
            while (next < candidates.Count
                   && candidates[next].Timestamp - candidates[next - 1].Timestamp < duplicateWindow)
            {
                next++;
            }

            if (next < candidates.Count)
                effectivePunches.Add(candidates[next]); // clock-out
            i = next + 1;
        }

        if (effectivePunches.Count % 2 != 0 && effectivePunches.Count >= 3)
        {
            int minGapIndex = 0;
            double minGapHours = double.MaxValue;
            for (int i = 0; i + 1 < effectivePunches.Count; i++)
            {
                double gapHours = (effectivePunches[i + 1].Timestamp - effectivePunches[i].Timestamp).TotalHours;
                if (gapHours < minGapHours)
                {
                    minGapHours = gapHours;
                    minGapIndex = i;
                }
            }

            if (minGapHours < policy.FlexibleMinimumBreakGap)
            {
                int left = minGapIndex;
                int right = minGapIndex + 1;

                bool leftIsManual = effectivePunches[left].Source == AttendanceLogSource.Manual;
                bool rightIsManual = effectivePunches[right].Source == AttendanceLogSource.Manual;

                if (leftIsManual != rightIsManual)
                {
                    effectivePunches.RemoveAt(leftIsManual ? left : right);
                }
                else
                {
                    double leftOtherGap = left > 0
                        ? (effectivePunches[left].Timestamp - effectivePunches[left - 1].Timestamp).TotalHours
                        : double.MaxValue; // left is the day's first punch -- never drop it
                    double rightOtherGap = right < effectivePunches.Count - 1
                        ? (effectivePunches[right + 1].Timestamp - effectivePunches[right].Timestamp).TotalHours
                        : double.MaxValue; // right is the day's last punch -- never drop it

                    effectivePunches.RemoveAt(leftOtherGap >= rightOtherGap ? right : left);
                }
            }
        }

        return effectivePunches;
    }
}
