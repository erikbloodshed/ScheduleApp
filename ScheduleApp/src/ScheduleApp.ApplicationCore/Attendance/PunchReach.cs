using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>Where a day's punches are looked for, once its neighbours have had their share of them.</summary>
/// <param name="Windows">Where a punch counts as the day's.</param>
/// <param name="Shown">What's shown beside them: the whole date, and as far as the day could have reached without its neighbours.</param>
public sealed record PunchReach(IReadOnlyList<PunchWindow> Windows, PunchWindow Shown)
{
    /// <param name="entries">The employee's days about it, itself among them.</param>
    /// <param name="punches">Their punches over those days.</param>
    /// <param name="pairings">The pairings set by hand over those days.</param>
    public static PunchReach Of(
        ScheduleEntry day, IReadOnlyList<ScheduleEntry> entries, IReadOnlyList<AttendanceLog> punches, IReadOnlyList<DayPunchPairing> pairings, AttendancePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(day);
        var share = PunchAllocator.Allocate(entries, punches, policy, e => pairings.FirstOrDefault(p => p.Date == e.Date))[day];
        var windows = PunchAllocator.EffectiveWindows(day, share, policy);
        var shown = new PunchWindow(day.Date.ToDateTime(TimeOnly.MinValue), day.Date.ToDateTime(TimeOnly.MaxValue));
        foreach (var reach in new[] { PunchCandidateWindows.For(day, policy), windows })
        {
            if (PunchCandidateWindows.Bounds(reach) is { } bounds)
            {
                shown = new(bounds.Start < shown.Start ? bounds.Start : shown.Start, bounds.End > shown.End ? bounds.End : shown.End);
            }
        }

        return new(windows, shown);
    }
}
