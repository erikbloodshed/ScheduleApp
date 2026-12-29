using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>The punches one scheduled day may take: those from <paramref name="From"/> to just before <paramref name="Until"/>.</summary>
public sealed record PunchAllocation(List<AttendanceLog> Punches, DateTime From, DateTime Until)
{
    /// <summary>
    /// The windows cut to what the day may take, and none for one with nothing left: the pairing's editor greys the punches
    /// that are the day before's or after's by these.
    /// </summary>
    public IReadOnlyList<PunchWindow> Clip(IReadOnlyList<PunchWindow> windows)
    {
        var last = Until == DateTime.MaxValue ? Until : Until.AddTicks(-1);
        return [.. windows
            .Select(w => new PunchWindow(w.Start < From ? From : w.Start, w.End > last ? last : w.End))
            .Where(w => w.Start <= w.End)];
    }
}

/// <summary>
/// Shares one employee's punches among their scheduled days, so that one two days could both take is one's alone: without it,
/// a night shift and the morning shift after it each take the other's punch.
/// </summary>
/// <remarks>
/// The days are put in order, and where two next to each other reach for the same time, one line is drawn: the earlier takes
/// what's before it, and the later the rest.
/// <list type="bullet">
/// <item>Between two with scheduled times, halfway from the one's end to the other's start: each punch is the nearer's.</item>
/// <item>Beside a flexible day, which has no such times, the scheduled one keeps the punch nearest its own end, or its start,
/// and the flexible day has all that's past it.</item>
/// <item>A flexible day that ends after midnight (<see cref="FlexibleDayPunches.FindOvernightClose"/>) keeps that punch, unless
/// the next day's scheduled window is open by then, or its pairing set by hand has it: then it ends at midnight.</item>
/// </list>
/// </remarks>
public static class PunchAllocator
{
    /// <param name="employeeEntries">One employee's days, with those either side of the ones wanted, as they reach for the same punches.</param>
    /// <param name="employeePunches">The employee's punches, in any order.</param>
    /// <param name="pairingFor">A day's pairing set by hand, which keeps its punches from the day before.</param>
    public static IReadOnlyDictionary<ScheduleEntry, PunchAllocation> Allocate(
        IEnumerable<ScheduleEntry> employeeEntries,
        IEnumerable<AttendanceLog> employeePunches,
        AttendancePolicy policy,
        Func<ScheduleEntry, DayPunchPairing?>? pairingFor = null)
    {
        var punches = employeePunches as List<AttendanceLog> ?? [.. employeePunches];
        Dictionary<ScheduleEntry, PunchAllocation> allocations = [];
        List<Claimant> claimants = [];
        foreach (var entry in employeeEntries)
        {
            var windows = PunchCandidateWindows.For(entry, policy);
            if (PunchCandidateWindows.Bounds(windows) is { } reach)
            {
                claimants.Add(new(entry, windows, reach, PunchCandidateWindows.ScheduledSpan(entry, policy)));
            }
            else
            {
                allocations[entry] = new(punches, DateTime.MinValue, DateTime.MaxValue);
            }
        }

        claimants = [.. claimants.OrderBy(c => c.Reach.Start).ThenBy(c => c.Entry.Date)];
        for (var i = 0; i + 1 < claimants.Count; i++)
        {
            Settle(claimants[i], claimants[i + 1], punches, policy, pairingFor);
        }

        foreach (var claimant in claimants)
        {
            var hasAll = claimant.From == DateTime.MinValue && claimant.Until == DateTime.MaxValue;
            allocations[claimant.Entry] = new(hasAll ? punches : [.. punches.Where(claimant.Sees)], claimant.From, claimant.Until);
        }

        return allocations;
    }

    /// <summary>
    /// Where the calculation does look for the day's punches, given its share: a flexible day's window up to the punch after
    /// midnight that ends it, and all of them cut to the share.
    /// </summary>
    public static IReadOnlyList<PunchWindow> EffectiveWindows(ScheduleEntry schedule, PunchAllocation allocation, AttendancePolicy policy)
    {
        var windows = PunchCandidateWindows.For(schedule, policy);
        if (schedule.ScheduleType == ScheduleType.Flexible && FlexibleDayPunches.FindOvernightClose(schedule, allocation.Punches, policy) is { } close)
        {
            windows = [windows[0] with { End = close.Timestamp }];
        }

        return allocation.Clip(windows);
    }

    /// <summary>Draws the line between two days next to each other, when they need one. The earlier's own start is settled by then.</summary>
    private static void Settle(
        Claimant earlier, Claimant later, List<AttendanceLog> punches, AttendancePolicy policy, Func<ScheduleEntry, DayPunchPairing?>? pairingFor)
    {
        if (earlier.Entry.ScheduleType == ScheduleType.Flexible
            && FlexibleDayPunches.FindOvernightClose(earlier.Entry, punches.Where(earlier.Sees), policy) is { } close
            && close.Timestamp >= later.Reach.Start)
        {
            if (later.Entry.ScheduleType == ScheduleType.Flexible && !Has(pairingFor?.Invoke(later.Entry), close))
            {
                earlier.Until = close.Timestamp.AddTicks(1);
                later.From = Later(later.From, earlier.Until);
                return;
            }

            earlier.Until = earlier.Reach.End.AddTicks(1);
        }

        if (earlier.Reach.End >= later.Reach.Start)
        {
            var line = LineBetween(earlier, later, punches);
            earlier.Until = Earlier(earlier.Until, line);
            later.From = Later(later.From, line);
        }
    }

    /// <summary>Where the earlier of two days that reach for the same time stops, and the later starts: always within that time.</summary>
    private static DateTime LineBetween(Claimant earlier, Claimant later, List<AttendanceLog> punches)
    {
        var first = later.Reach.Start;
        var last = earlier.Reach.End.AddTicks(1);
        switch (earlier.Scheduled, later.Scheduled)
        {
            case ({ } shift, { } next):
                return Later(first, Earlier(last, shift.End + ((next.Start - shift.End) / 2)));

            // The shift's own clock-out, when it's in the time both reach for: or else the shift was over before it.
            case ({ } shift, null):
                var nearestEnd = punches.Where(p => earlier.Sees(p) && PunchCandidateWindows.IsCandidate(p, earlier.Windows))
                    .MinBy(p => (p.Timestamp - shift.End).Duration());
                return nearestEnd is not null && nearestEnd.Timestamp >= first ? nearestEnd.Timestamp.AddTicks(1) : first;

            case (null, { } shift):
                var nearestStart = punches.Where(p => PunchCandidateWindows.IsCandidate(p, later.Windows))
                    .MinBy(p => (p.Timestamp - shift.Start).Duration());
                return nearestStart is not null && nearestStart.Timestamp < last ? nearestStart.Timestamp : last;

            // Two flexible days, the earlier restricted to a time past midnight: it keeps what it was given.
            default:
                return last;
        }
    }

    private static DateTime Earlier(DateTime a, DateTime b) => a < b ? a : b;

    private static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;

    private static bool Has(DayPunchPairing? pairing, AttendanceLog punch) =>
        pairing is not null && pairing.Slots.Any(s => PunchKey.Of(s) == PunchKey.Of(punch));

    /// <param name="reach">The one stretch that has all of its windows.</param>
    /// <param name="scheduled">When its work is scheduled from and to; null for a flexible day.</param>
    private sealed class Claimant(ScheduleEntry entry, IReadOnlyList<PunchWindow> windows, PunchWindow reach, (DateTime Start, DateTime End)? scheduled)
    {
        public ScheduleEntry Entry { get; } = entry;

        public IReadOnlyList<PunchWindow> Windows { get; } = windows;

        public PunchWindow Reach { get; } = reach;

        public (DateTime Start, DateTime End)? Scheduled { get; } = scheduled;

        public DateTime From { get; set; } = DateTime.MinValue;

        public DateTime Until { get; set; } = DateTime.MaxValue;

        public bool Sees(AttendanceLog punch) => punch.Timestamp >= From && punch.Timestamp < Until;
    }
}
