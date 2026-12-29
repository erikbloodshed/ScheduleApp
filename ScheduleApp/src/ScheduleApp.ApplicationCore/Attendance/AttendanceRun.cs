using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>Everyone's attendance over a period.</summary>
/// <param name="Summaries">Each scheduled day's.</param>
/// <param name="Punches">Every punch of the period, the manual entries among them.</param>
/// <param name="OrphanedPunches">Those near a schedule that it didn't use: a second tap, or a manual entry a clock's punch wins over.</param>
/// <param name="UnscheduledPunches">Those near no schedule at all, some of them under an ID that's no employee's.</param>
public sealed record AttendanceRunResult(
    IReadOnlyList<AttendanceSummary> Summaries,
    IReadOnlyList<AttendanceLog> Punches,
    IReadOnlyList<AttendanceLog> OrphanedPunches,
    IReadOnlyList<AttendanceLog> UnscheduledPunches);

/// <summary>
/// Works out a period's attendance: each employee's punches shared among their days (<see cref="PunchAllocator"/>), each day
/// from its share (<see cref="AttendanceCalculator"/>), and what's left over. The days and punches either side of the period
/// are needed too, as they reach into it: <see cref="ScheduleRange"/>, <see cref="PunchRange"/> and
/// <see cref="PairingRange"/> say how far, and nothing outside the period is in the result.
/// </summary>
public static class AttendanceRun
{
    /// <summary>The days whose schedule is needed: enough for a night shift from the day before, and the widest search window.</summary>
    public static (DateOnly From, DateOnly To) ScheduleRange(DateOnly periodStart, DateOnly periodEnd, AttendancePolicy policy)
    {
        var days = (int)Math.Ceiling(WidestBufferOf(policy) / 24) + 1;
        return (periodStart.AddDays(-days), periodEnd.AddDays(days));
    }

    /// <summary>
    /// The time whose punches are needed: the widest search window past the days either side, all of the day before's punches
    /// too, as they say whether it ends after midnight.
    /// </summary>
    /// <param name="entries">The schedule over <see cref="ScheduleRange"/>, whose own windows may be wider than the policy's.</param>
    public static (DateTime From, DateTime To) PunchRange(
        DateOnly periodStart, DateOnly periodEnd, IEnumerable<ScheduleEntry> entries, AttendancePolicy policy)
    {
        var widest = Domain.Time.Hours.Span(entries.Select(e => WidestBufferOf(e, policy)).Append(WidestBufferOf(policy)).Max());
        return (periodStart.AddDays(-1).ToDateTime(TimeOnly.MinValue) - widest, periodEnd.AddDays(1).ToDateTime(TimeOnly.MaxValue) + widest);
    }

    /// <summary>The days whose pairing set by hand is needed: the period's, and the next, which may keep a punch from the last.</summary>
    public static (DateOnly From, DateOnly To) PairingRange(DateOnly periodStart, DateOnly periodEnd) => (periodStart, periodEnd.AddDays(1));

    /// <param name="entries">The schedule over <see cref="ScheduleRange"/>, each with its employee.</param>
    /// <param name="punches">The punches over <see cref="PunchRange"/>, the manual entries among them.</param>
    /// <param name="pairings">Those set by hand over <see cref="PairingRange"/>.</param>
    public static AttendanceRunResult Calculate(
        IReadOnlyList<ScheduleEntry> entries,
        IEnumerable<AttendanceLog> punches,
        IEnumerable<DayPunchPairing> pairings,
        AttendancePolicy policy,
        DateOnly periodStart,
        DateOnly periodEnd)
    {
        var all = punches.OrderBy(p => p.Timestamp).ToList();
        var punchesOf = all.GroupBy(p => p.EmployeeId).ToDictionary(g => g.Key, g => g.ToList());
        var pairingOf = pairings.ToDictionary(p => (p.EmployeeId, p.Date));
        Dictionary<ScheduleEntry, PunchAllocation> shares = [];
        foreach (var days in entries.GroupBy(e => e.EmployeeId))
        {
            foreach (var (entry, share) in PunchAllocator.Allocate(days, punchesOf.GetValueOrDefault(days.Key, []), policy, PairingFor))
            {
                shares[entry] = share;
            }
        }

        List<AttendanceSummary> summaries = [];
        HashSet<AttendanceLog> orphaned = [];
        HashSet<AttendanceLog> considered = [];
        foreach (var entry in entries)
        {
            var result = AttendanceCalculator.CalculateShift(entry, shares[entry].Punches, policy, PairingFor(entry));
            if (entry.Date >= periodStart && entry.Date <= periodEnd)
            {
                summaries.AddRange(result.Summaries);
            }

            considered.UnionWith(result.ClaimedPunches);
            considered.UnionWith(result.UnclaimedPunches);
            orphaned.UnionWith(result.UnclaimedPunches);
        }

        var inPeriod = all.Where(p => DateOnly.FromDateTime(p.Timestamp) >= periodStart && DateOnly.FromDateTime(p.Timestamp) <= periodEnd).ToList();
        return new(summaries, inPeriod, [.. inPeriod.Where(orphaned.Contains)], [.. inPeriod.Where(p => !considered.Contains(p))]);

        DayPunchPairing? PairingFor(ScheduleEntry entry) =>
            entry.ScheduleType == ScheduleType.Flexible ? pairingOf.GetValueOrDefault((entry.EmployeeId, entry.Date)) : null;
    }

    private static decimal WidestBufferOf(AttendancePolicy policy) => new[]
    {
        policy.ClockInBufferBefore, policy.ClockInBufferAfter, policy.ClockOutBufferBefore, policy.ClockOutBufferAfter,
        policy.FlexibleSegmentClockInBuffer, policy.FlexibleSegmentClockOutBuffer,
    }.Max();

    private static decimal WidestBufferOf(ScheduleEntry entry, AttendancePolicy policy)
    {
        var (inBefore, inAfter, outBefore, outAfter) = PunchCandidateWindows.BuffersOf(entry, policy);
        return entry.FlexibleSegments.SelectMany(s => new[] { s.ClockInBufferHours ?? 0, s.ClockOutBufferHours ?? 0 })
            .Concat([inBefore, inAfter, outBefore, outAfter]).Max();
    }
}
