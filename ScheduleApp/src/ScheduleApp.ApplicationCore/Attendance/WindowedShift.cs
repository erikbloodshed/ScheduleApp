using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>
/// The days with a scheduled start and end, whose punches are looked for about each: a normal shift, each window of a split
/// one, and a rest day with hours. The earliest punch in the start's window is the clock-in and the latest in the end's the
/// clock-out, a manual entry only where there's no punch (<see cref="PunchMatching"/>).
/// </summary>
internal static class WindowedShift
{
    public static ShiftCalculationResult CalculateNormal(ScheduleEntry schedule, List<AttendanceLog> punches, AttendancePolicy policy)
    {
        // Kept with no start or hours, which no screen saves: there's nothing to look for.
        if (PunchCandidateWindows.SingleWindow(schedule, policy) is not { } bounds)
        {
            return new([AttendanceSummary.Of(schedule, ScheduleType.Normal, PunchStatus.Absent)], [], []);
        }

        // The clock's seconds are left out: 8:00:59 is on time.
        var shift = new Shift(schedule, ScheduleType.Normal, bounds.TargetTimeIn, bounds.TargetTimeOut, schedule.WorkTimeHours!.Value, WholeMinutes: true);
        var match = PunchMatching.Match(punches, bounds.In, bounds.Out);
        return new([SummaryOf(shift, match, policy)], match.Claimed, match.Unclaimed);
    }

    public static ShiftCalculationResult CalculateSplit(ScheduleEntry schedule, List<AttendanceLog> punches, AttendancePolicy policy)
    {
        var summaries = new List<AttendanceSummary>();
        var claimed = new List<AttendanceLog>();
        var unclaimed = new List<AttendanceLog>();
        foreach (var window in PunchCandidateWindows.ForSegments(schedule, policy))
        {
            var shift = new Shift(schedule, ScheduleType.SplitShift, window.SegmentStart, window.SegmentEnd, Hours.Of(window.SegmentEnd - window.SegmentStart), WholeMinutes: false);
            var match = PunchMatching.Match(punches, window.In, window.Out);
            summaries.Add(SummaryOf(shift, match, policy));
            claimed.AddRange(match.Claimed);
            unclaimed.AddRange(match.Unclaimed);
        }

        return new(summaries, claimed, [.. unclaimed.Distinct().Except(claimed)]);
    }

    /// <summary>
    /// A rest day with no hours looks for no punch: any there are stay unscheduled, for someone to see. One with hours counts
    /// what was worked, both punches being there, and has no late, early or overtime: its overtime is the pay's to tell.
    /// </summary>
    public static ShiftCalculationResult CalculateRestDay(ScheduleEntry schedule, List<AttendanceLog> punches, AttendancePolicy policy)
    {
        var summary = AttendanceSummary.Of(schedule, ScheduleType.RestDay, PunchStatus.RestDay);
        summary.Span = schedule.WorkTimeHours;
        if (PunchCandidateWindows.SingleWindow(schedule, policy) is not { } bounds)
        {
            return new([summary], [], []);
        }

        SetWindow(summary, bounds.TargetTimeIn, bounds.TargetTimeOut);
        var match = PunchMatching.Match(punches, bounds.In, bounds.Out);
        if (match is { In: { } clockIn, Out: { } clockOut })
        {
            SetPunches(summary, match);
            var start = policy.CapEarlyClockIn && clockIn.Timestamp < bounds.TargetTimeIn ? bounds.TargetTimeIn : clockIn.Timestamp;
            WorkedHours.Set(summary, schedule, policy, ToTheMinute(start), ToTheMinute(clockOut.Timestamp));
        }

        return new([summary], match.Claimed, match.Unclaimed);
    }

    private static AttendanceSummary SummaryOf(Shift shift, PunchMatch match, AttendancePolicy policy)
    {
        var summary = AttendanceSummary.Of(shift.Schedule, shift.Type);
        summary.Span = shift.Hours;
        SetWindow(summary, shift.Start, shift.End);
        SetPunches(summary, match);
        if (match is not { In: { } clockIn, Out: { } clockOut })
        {
            summary.Status = match.In is null && match.Out is null ? PunchStatus.Absent : PunchStatus.Partial;
            return summary;
        }

        var start = policy.CapEarlyClockIn && clockIn.Timestamp < shift.Start ? shift.Start : clockIn.Timestamp;
        var graceEnds = shift.End + Hours.Span(policy.ClockOutGracePeriod);
        var end = clockOut.Timestamp >= shift.End && clockOut.Timestamp < graceEnds ? shift.End : clockOut.Timestamp;
        if (shift.WholeMinutes)
        {
            (start, end) = (ToTheMinute(start), ToTheMinute(end));
        }

        if (!WorkedHours.Set(summary, shift.Schedule, policy, start, end))
        {
            return summary;
        }

        // Within the grace it's on time; past it, all of it counts and not only what's over.
        var grace = Hours.Minutes(policy.LateInEarlyOutGraceMinutes);
        summary.LateInDuration = start - shift.Start > grace ? start - shift.Start : TimeSpan.Zero;
        summary.EarlyOutDuration = shift.End - end > grace ? shift.End - end : TimeSpan.Zero;
        summary.RemainDuration = summary.LateInDuration + summary.EarlyOutDuration;
        summary.RemainHours = Hours.Of(summary.RemainDuration);
        if (end >= graceEnds)
        {
            WorkedHours.SetOvertime(summary, shift.Schedule, policy.StrictOvertimeFromShiftEnd ? Hours.Of(end - shift.End) : summary.WorkedHours - shift.Hours);
        }

        return summary;
    }

    private static void SetWindow(AttendanceSummary summary, DateTime start, DateTime end)
    {
        summary.HasScheduledWindow = true;
        summary.CheckIn = TimeOnly.FromDateTime(start);
        summary.CheckOut = TimeOnly.FromDateTime(end);
    }

    private static void SetPunches(AttendanceSummary summary, PunchMatch match)
    {
        summary.ClockIn = TimeOf(match.In, summary.ScheduleType);
        summary.ClockInIsManual = match.In?.Source == AttendanceLogSource.Manual;
        summary.ClockOut = TimeOf(match.Out, summary.ScheduleType);
        summary.ClockOutIsManual = match.Out?.Source == AttendanceLogSource.Manual;
    }

    private static TimeOnly? TimeOf(AttendanceLog? punch, ScheduleType type) =>
        punch is null ? null : TimeOnly.FromDateTime(type == ScheduleType.SplitShift ? punch.Timestamp : ToTheMinute(punch.Timestamp));

    private static DateTime ToTheMinute(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMinute));

    private sealed record Shift(ScheduleEntry Schedule, ScheduleType Type, DateTime Start, DateTime End, decimal Hours, bool WholeMinutes);
}
