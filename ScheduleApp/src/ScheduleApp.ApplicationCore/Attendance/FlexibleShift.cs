using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>
/// A flexible day: any number of punches, paired in and out by their time (<see cref="FlexiblePairingBuilder"/>), or as
/// someone set them by hand, against the hours the day asks for.
/// </summary>
public static class FlexibleShift
{
    public static ShiftCalculationResult Calculate(
        ScheduleEntry schedule, List<AttendanceLog> employeePunches, AttendancePolicy policy, DayPunchPairing? pairing)
    {
        var summary = AttendanceSummary.Of(schedule, ScheduleType.Flexible, PunchStatus.Absent);
        summary.Span = schedule.WorkTimeHours;
        summary.CheckIn = schedule.RestrictedTimeIn ?? default;
        var selection = FlexibleDayPunches.Select(schedule, employeePunches, policy);

        // A pairing set by hand has every punch of the day, the second taps too, as whoever set it saw them all.
        var punches = pairing is null ? selection.EffectivePunches : selection.DayPunches;
        if (punches.Count == 0)
        {
            return new([summary], [], [.. selection.DayPunches]);
        }

        var pairs = pairing is null
            ? FlexiblePairingBuilder.BuildDefault(punches, policy.FlexibleMinimumBreakGap)
            : FlexiblePairingBuilder.BuildFromOverride(punches, FlexiblePairingBuilder.PlacesIn(pairing));
        Populate(summary, pairs, schedule, policy, punches);
        List<AttendanceLog> claimed = pairing is null ? [.. punches] : [.. pairs.Pairs.SelectMany(p => new[] { p.In, p.Out })];
        return new([summary], claimed, [.. selection.DayPunches.Except(claimed)]);
    }

    /// <summary>The day's figures on its summary, from its pairs: what the pairing's editor shows as they're moved, too.</summary>
    public static void Populate(
        AttendanceSummary summary, FlexiblePairing pairing, ScheduleEntry schedule, AttendancePolicy policy, IReadOnlyList<AttendanceLog> punches)
    {
        summary.ClockIn = TimeOnly.FromDateTime(punches[0].Timestamp);
        summary.ClockInIsManual = punches[0].Source == AttendanceLogSource.Manual;
        summary.ClockOut = TimeOnly.FromDateTime(punches[^1].Timestamp);
        summary.ClockOutIsManual = punches[^1].Source == AttendanceLogSource.Manual;
        summary.Status = pairing.Pairs.Count > 0 && !pairing.HasUnpairedPunch ? PunchStatus.Complete : PunchStatus.Partial;

        DateTime? opens = schedule.RestrictedTimeIn is { } from && policy.CapEarlyClockIn ? schedule.Date.ToDateTime(from) : null;
        WorkedHours.Set(summary, schedule, policy, [.. pairing.Pairs
            .Select(p => (Start: p.In.Timestamp < opens ? opens.Value : p.In.Timestamp, End: p.Out.Timestamp))
            .Where(s => s.End > s.Start)]);
        if (schedule.WorkTimeHours is not { } required)
        {
            return;
        }

        if (summary.WorkedHours < required)
        {
            summary.RemainHours = required - summary.WorkedHours;
            summary.RemainDuration = Hours.Span(summary.RemainHours);
        }
        else
        {
            WorkedHours.SetOvertime(summary, schedule, summary.WorkedHours - required);
        }
    }
}
