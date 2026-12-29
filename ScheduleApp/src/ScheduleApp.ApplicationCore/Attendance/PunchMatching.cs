using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>A shift's clock-in and clock-out, either missing, and the punches in its windows that are neither.</summary>
internal sealed record PunchMatch(AttendanceLog? In, AttendanceLog? Out, List<AttendanceLog> Unclaimed)
{
    public List<AttendanceLog> Claimed => [.. new[] { In, Out }.OfType<AttendanceLog>()];
}

/// <summary>
/// Which punches are a shift's: the earliest in the start's window, and the latest in the end's that isn't the same one. A
/// punch of a clock's wins over a manual entry, wherever in the window each is: an entry is for a punch that isn't there.
/// </summary>
internal static class PunchMatching
{
    public static PunchMatch Match(List<AttendanceLog> punches, PunchWindow start, PunchWindow end)
    {
        var clockIn = Preferred(punches.Where(p => start.Contains(p.Timestamp)))?.MinBy(p => p.Timestamp);
        var clockOut = Preferred(punches.Where(p => end.Contains(p.Timestamp) && p != clockIn))?.MaxBy(p => p.Timestamp);
        var unclaimed = punches.Where(p => start.Contains(p.Timestamp)).Concat(punches.Where(p => end.Contains(p.Timestamp)))
            .Distinct().Where(p => p != clockIn && p != clockOut);
        return new(clockIn, clockOut, [.. unclaimed]);
    }

    private static List<AttendanceLog>? Preferred(IEnumerable<AttendanceLog> candidates)
    {
        var all = candidates.ToList();
        var recorded = all.Where(p => p.Source != AttendanceLogSource.Manual).ToList();
        return recorded.Count > 0 ? recorded : all.Count > 0 ? all : null;
    }
}
