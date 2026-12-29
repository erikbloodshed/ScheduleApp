using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Enums;
using ScheduleApp.Core.Models;

namespace ScheduleApp.Attendance;

/// <summary>The share of one employee's punches a single schedule entry gets to
/// look at: everything timestamped in [<see cref="From"/>, <see cref="Until"/>).
/// Both ends are wide open (DateTime.MinValue/MaxValue) for the overwhelmingly
/// common entry no neighbour contests anything with.</summary>
public sealed record PunchAllocation(List<AttendanceLog> Punches, DateTime From, DateTime Until)
{
    /// <summary><paramref name="windows"/> cut down to this allocation -- what the
    /// entry's candidate windows actually come to once a neighbour has been given
    /// its share. A window left with nothing is dropped. The Day Punch Pairing
    /// editor greys punches by these rather than by the raw windows, so a punch
    /// that went to the day before or after reads as not counted here.</summary>
    public IReadOnlyList<PunchWindow> Clip(IReadOnlyList<PunchWindow> windows)
    {
        var lastInstant = Until == DateTime.MaxValue ? Until : Until.AddTicks(-1);

        var clipped = new List<PunchWindow>(windows.Count);
        foreach (var window in windows)
        {
            var start = window.Start < From ? From : window.Start;
            var end = window.End > lastInstant ? lastInstant : window.End;
            if (start <= end)
                clipped.Add(new PunchWindow(start, end));
        }

        return clipped;
    }
}

/// <summary>
/// Decides, for one employee, which schedule entry each punch is available to --
/// so that a punch two neighbouring entries could both match is matched by one of
/// them. Every strategy searches the punches it's handed against its own entry's
/// windows and nothing else; handed the employee's whole list, as they all used to
/// be, a night shift followed by a morning shift would each take the other's
/// punch (the night shift's "latest punch in my clock-out window" being the
/// morning arrival, the morning shift's "earliest punch in my clock-in window"
/// being the night shift's departure), and a Flexible day would pair up an
/// overnight shift's clock-out as its own first clock-in.
///
/// The model is deliberately plain: entries are put in order, and wherever two
/// consecutive ones reach for the same stretch of the clock a single boundary is
/// drawn between them. The earlier entry sees only punches before it, the later
/// one only punches from it on. Where the boundary goes:
///
/// - Two entries with scheduled times (Normal, a windowed RestDay, SplitShift):
///   halfway between the earlier one's scheduled end and the later one's
///   scheduled start, so each punch goes to whichever it sits nearer.
/// - A scheduled entry beside a Flexible day, which has no scheduled time to
///   measure against: the scheduled entry keeps the punch nearest its own
///   scheduled end (or start), and the Flexible day gets everything on the other
///   side of that punch.
/// - A Flexible day closing on a punch after midnight (see
///   <see cref="FlexibleDayPunches.FindOvernightClose"/>): just after that punch
///   -- unless the next entry's scheduled window has already opened by then, or
///   the next day's saved pairing names the punch, in which case the Flexible day
///   stops at midnight and the punch stays where it is.
///
/// Nothing here changes what an entry would do with a punch it's given, only
/// which punches it's given. An entry no neighbour overlaps gets the employee's
/// whole list back, untouched and uncopied.
/// </summary>
public static class PunchAllocator
{
    /// <param name="employeeEntries">One employee's schedule entries, any order.
    /// Entries either side of the days actually wanted should be included, since
    /// they're what contests the first and last of those.</param>
    /// <param name="employeePunches">That employee's punches, any order.</param>
    /// <param name="pairingFor">Looks up a day's saved punch pairing, if the caller
    /// has them. Only consulted to stop a punch a person explicitly placed on one
    /// day from being handed to the day before.</param>
    public static IReadOnlyDictionary<ScheduleEntry, PunchAllocation> Allocate(
        IEnumerable<ScheduleEntry> employeeEntries,
        IEnumerable<AttendanceLog> employeePunches,
        AttendancePolicy policy,
        Func<ScheduleEntry, DayPunchPairing?>? pairingFor = null)
    {
        var punches = employeePunches as List<AttendanceLog> ?? [.. employeePunches];
        var allocations = new Dictionary<ScheduleEntry, PunchAllocation>();

        var claimants = new List<Claimant>();
        foreach (var entry in employeeEntries)
        {
            var windows = PunchCandidateWindows.For(entry, policy);
            if (PunchCandidateWindows.Bounds(windows) is { } reach)
            {
                claimants.Add(new Claimant(entry, windows, reach, PunchCandidateWindows.ScheduledSpan(entry, policy)));
            }
            else
            {
                // Leave, Official Business, an unscheduled RestDay: never looks at
                // a punch, so there's nothing to contest and nothing to narrow.
                allocations[entry] = new PunchAllocation(punches, DateTime.MinValue, DateTime.MaxValue);
            }
        }

        claimants.Sort((a, b) =>
        {
            int byStart = a.Reach.Start.CompareTo(b.Reach.Start);
            return byStart != 0 ? byStart : a.Entry.Date.CompareTo(b.Entry.Date);
        });

        for (int i = 0; i + 1 < claimants.Count; i++)
            Settle(claimants[i], claimants[i + 1], punches, policy, pairingFor);

        foreach (var claimant in claimants)
        {
            allocations[claimant.Entry] = claimant.From == DateTime.MinValue && claimant.Until == DateTime.MaxValue
                ? new PunchAllocation(punches, claimant.From, claimant.Until)
                : new PunchAllocation([.. punches.Where(claimant.Sees)], claimant.From, claimant.Until);
        }

        return allocations;
    }

    /// <summary>The windows <paramref name="schedule"/> ends up matching punches in
    /// once <paramref name="allocation"/> is taken into account: its candidate
    /// windows (see <see cref="PunchCandidateWindows.For"/>), stretched to take in
    /// a Flexible day's punch after midnight when it has one, then cut down to the
    /// allocation. This is "what counts" for the Day Punch Pairing editor -- by
    /// construction the same punches the calculation will use, given the same
    /// allocation.</summary>
    public static IReadOnlyList<PunchWindow> EffectiveWindows(
        ScheduleEntry schedule, PunchAllocation allocation, AttendancePolicy policy)
    {
        var windows = PunchCandidateWindows.For(schedule, policy);

        if (schedule.ScheduleType == ScheduleType.Flexible
            && windows.Count == 1
            && FlexibleDayPunches.FindOvernightClose(schedule, allocation.Punches, policy) is { } close)
        {
            windows = [new PunchWindow(windows[0].Start, close.Timestamp)];
        }

        return allocation.Clip(windows);
    }

    /// <summary>Draws the boundary between two consecutive entries, if they need
    /// one. <paramref name="earlier"/>'s own From is already final by the time this
    /// runs -- the pair before it was settled first.</summary>
    private static void Settle(
        Claimant earlier,
        Claimant later,
        List<AttendanceLog> punches,
        AttendancePolicy policy,
        Func<ScheduleEntry, DayPunchPairing?>? pairingFor)
    {
        if (earlier.Entry.ScheduleType == ScheduleType.Flexible
            && FlexibleDayPunches.FindOvernightClose(earlier.Entry, punches.Where(earlier.Sees), policy) is { } close
            && close.Timestamp >= later.Reach.Start)
        {
            // The close lands where the next entry is already looking. A Flexible
            // day gives it up; anything with a scheduled window, or a saved
            // pairing that names the punch, doesn't.
            if (later.Entry.ScheduleType == ScheduleType.Flexible && !Names(pairingFor?.Invoke(later.Entry), close))
            {
                var afterClose = close.Timestamp.AddTicks(1);
                earlier.Until = afterClose;
                if (afterClose > later.From) later.From = afterClose;
                return;
            }

            earlier.Until = earlier.Reach.End.AddTicks(1);
        }

        if (earlier.Reach.End < later.Reach.Start)
            return;

        var boundary = ContestBoundary(earlier, later, punches);
        if (boundary < earlier.Until) earlier.Until = boundary;
        if (boundary > later.From) later.From = boundary;
    }

    /// <summary>Where <paramref name="earlier"/> stops and <paramref name="later"/>
    /// starts, given their reaches overlap. Always within the overlap itself, so
    /// neither entry loses a stretch the other was never going to look at.</summary>
    private static DateTime ContestBoundary(Claimant earlier, Claimant later, List<AttendanceLog> punches)
    {
        var earliest = later.Reach.Start;
        var latest = earlier.Reach.End.AddTicks(1);

        if (earlier.Scheduled is { } earlierShift && later.Scheduled is { } laterShift)
        {
            var midpoint = earlierShift.End + TimeSpan.FromTicks((laterShift.Start - earlierShift.End).Ticks / 2);
            return midpoint < earliest ? earliest : midpoint > latest ? latest : midpoint;
        }

        if (earlier.Scheduled is { } shiftBeforeFlexible)
        {
            // Through the punch nearest the shift's end, if that punch is in the
            // contested stretch at all -- otherwise the shift was over before the
            // Flexible day's window opened, and has no call on anything inside it.
            var nearestEnd = punches
                .Where(p => earlier.Sees(p) && PunchCandidateWindows.IsCandidate(p, earlier.Windows))
                .MinBy(p => (p.Timestamp - shiftBeforeFlexible.End).Duration());
            return nearestEnd is not null && nearestEnd.Timestamp >= earliest
                ? nearestEnd.Timestamp.AddTicks(1)
                : earliest;
        }

        if (later.Scheduled is { } shiftAfterFlexible)
        {
            var nearestStart = punches
                .Where(p => PunchCandidateWindows.IsCandidate(p, later.Windows))
                .MinBy(p => (p.Timestamp - shiftAfterFlexible.Start).Duration());
            return nearestStart is not null && nearestStart.Timestamp < latest
                ? nearestStart.Timestamp
                : latest;
        }

        // Two Flexible days can only overlap when the earlier one's restricted
        // window runs past midnight on purpose; it keeps what it was given.
        return latest;
    }

    private static bool Names(DayPunchPairing? pairing, AttendanceLog punch)
    {
        if (pairing is null)
            return false;

        var key = PunchKey.Of(punch);
        return pairing.Slots.Any(s => s.PunchId == key.PunchId && s.IsManualPunch == key.IsManual);
    }

    private sealed class Claimant(
        ScheduleEntry entry,
        IReadOnlyList<PunchWindow> windows,
        PunchWindow reach,
        (DateTime Start, DateTime End)? scheduled)
    {
        public ScheduleEntry Entry { get; } = entry;
        public IReadOnlyList<PunchWindow> Windows { get; } = windows;

        /// <summary>The smallest span covering every window -- see
        /// <see cref="PunchCandidateWindows.Bounds"/>.</summary>
        public PunchWindow Reach { get; } = reach;

        /// <summary>See <see cref="PunchCandidateWindows.ScheduledSpan"/>; null for
        /// a Flexible day.</summary>
        public (DateTime Start, DateTime End)? Scheduled { get; } = scheduled;

        public DateTime From { get; set; } = DateTime.MinValue;
        public DateTime Until { get; set; } = DateTime.MaxValue;

        public bool Sees(AttendanceLog punch) => punch.Timestamp >= From && punch.Timestamp < Until;
    }
}
