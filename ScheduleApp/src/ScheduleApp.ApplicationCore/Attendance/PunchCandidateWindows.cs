using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>A stretch of time punches are looked for in, both ends included.</summary>
public readonly record struct PunchWindow(DateTime Start, DateTime End)
{
    public bool Contains(DateTime timestamp) => timestamp >= Start && timestamp <= End;

    /// <summary>So many hours before and after a time.</summary>
    internal static PunchWindow About(DateTime time, decimal hoursBefore, decimal hoursAfter) =>
        new(time - Hours.Span(hoursBefore), time + Hours.Span(hoursAfter));
}

/// <summary>
/// Where a scheduled day looks for its punches: about its start and its end, about each of a split shift's windows', or over a
/// flexible day. Leave, business and a rest day with no hours look nowhere. The calculation and the pairing's editor both ask
/// here, so what the editor greys out is what the calculation leaves out.
/// </summary>
public static class PunchCandidateWindows
{
    /// <summary>Every window, in no order, and which may overlap; none for a day that looks for no punch.</summary>
    public static IReadOnlyList<PunchWindow> For(ScheduleEntry schedule, AttendancePolicy policy) => schedule.ScheduleType switch
    {
        ScheduleType.Leave or ScheduleType.OfficialBusiness => [],
        ScheduleType.Flexible => [FlexibleDayPunches.SearchWindow(schedule)],
        ScheduleType.SplitShift => [.. ForSegments(schedule, policy).SelectMany(s => new[] { s.In, s.Out })],
        _ => SingleWindow(schedule, policy) is { } single ? [single.In, single.Out] : [],
    };

    public static bool IsCandidate(AttendanceLog punch, IReadOnlyList<PunchWindow> windows) => windows.Any(w => w.Contains(punch.Timestamp));

    /// <summary>The one stretch that has them all: past the day itself, for a night shift. Null for none.</summary>
    public static PunchWindow? Bounds(IReadOnlyList<PunchWindow> windows) =>
        windows.Count == 0 ? null : new(windows.Min(w => w.Start), windows.Max(w => w.End));

    /// <summary>When the day's work is scheduled from and to; null for a day with no such times, a flexible one included.</summary>
    internal static (DateTime Start, DateTime End)? ScheduledSpan(ScheduleEntry schedule, AttendancePolicy policy)
    {
        switch (schedule.ScheduleType)
        {
            case ScheduleType.Leave or ScheduleType.OfficialBusiness or ScheduleType.Flexible:
                return null;
            case ScheduleType.SplitShift:
                var segments = ForSegments(schedule, policy);
                return segments.Count == 0 ? null : (segments.Min(s => s.SegmentStart), segments.Max(s => s.SegmentEnd));
            default:
                return SingleWindow(schedule, policy) is { } single ? (single.TargetTimeIn, single.TargetTimeOut) : null;
        }
    }

    /// <summary>
    /// How far either side of a normal shift's start and end a punch counts, each of the four by itself: the day's own, or else
    /// the employee's, or else the policy's.
    /// </summary>
    internal static (decimal InBefore, decimal InAfter, decimal OutBefore, decimal OutAfter) BuffersOf(ScheduleEntry schedule, AttendancePolicy policy) =>
        (schedule.ClockInBufferBeforeHours ?? schedule.Employee?.ClockInBufferBeforeHours ?? policy.ClockInBufferBefore,
         schedule.ClockInBufferAfterHours ?? schedule.Employee?.ClockInBufferAfterHours ?? policy.ClockInBufferAfter,
         schedule.ClockOutBufferBeforeHours ?? schedule.Employee?.ClockOutBufferBeforeHours ?? policy.ClockOutBufferBefore,
         schedule.ClockOutBufferAfterHours ?? schedule.Employee?.ClockOutBufferAfterHours ?? policy.ClockOutBufferAfter);

    /// <summary>A normal shift's, and a rest day's with hours; null when there's no start or no hours.</summary>
    internal static SingleWindowBounds? SingleWindow(ScheduleEntry schedule, AttendancePolicy policy)
    {
        if (schedule is not { TimeIn: { } timeIn, TimeOut: { } timeOut })
        {
            return null;
        }

        var start = schedule.Date.ToDateTime(timeIn);
        var end = (schedule.CrossesMidnight ? schedule.Date.AddDays(1) : schedule.Date).ToDateTime(timeOut);
        var buffers = BuffersOf(schedule, policy);
        return new(start, end, PunchWindow.About(start, buffers.InBefore, buffers.InAfter), PunchWindow.About(end, buffers.OutBefore, buffers.OutAfter));
    }

    /// <summary>
    /// A split shift's windows in time order. Where the search for one's end would reach the search for the next one's start,
    /// the two meet halfway, so no punch is both.
    /// </summary>
    internal static IReadOnlyList<SegmentWindowBounds> ForSegments(ScheduleEntry schedule, AttendancePolicy policy)
    {
        List<SegmentWindowBounds> bounds = [];
        foreach (var segment in schedule.FlexibleSegments.OrderBy(s => s.TimeIn))
        {
            var inBuffer = segment.ClockInBufferHours ?? policy.FlexibleSegmentClockInBuffer;
            var outBuffer = segment.ClockOutBufferHours ?? policy.FlexibleSegmentClockOutBuffer;
            var start = schedule.Date.ToDateTime(segment.TimeIn);
            var end = (segment.CrossesMidnight ? schedule.Date.AddDays(1) : schedule.Date).ToDateTime(segment.TimeOut);
            var next = new SegmentWindowBounds(start, end, PunchWindow.About(start, inBuffer, inBuffer), PunchWindow.About(end, outBuffer, outBuffer));
            if (bounds.Count > 0 && bounds[^1].Out.End > next.In.Start)
            {
                var halfway = next.In.Start + ((bounds[^1].Out.End - next.In.Start) / 2);
                bounds[^1] = bounds[^1] with { Out = bounds[^1].Out with { End = halfway } };
                next = next with { In = next.In with { Start = halfway } };
            }

            bounds.Add(next);
        }

        return bounds;
    }

    internal readonly record struct SingleWindowBounds(DateTime TargetTimeIn, DateTime TargetTimeOut, PunchWindow In, PunchWindow Out);

    internal readonly record struct SegmentWindowBounds(DateTime SegmentStart, DateTime SegmentEnd, PunchWindow In, PunchWindow Out);
}
