namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>
/// One outcome for a day, whose split shift may have several: every count of days, on a screen or a report or in the pay,
/// goes through this, so they agree.
/// </summary>
public static class AttendanceDayStatus
{
    /// <summary>Each employee's each day's.</summary>
    public static IEnumerable<PunchStatus> ByDay(IEnumerable<AttendanceSummary> summaries) =>
        summaries.GroupBy(s => (s.EmployeeId, s.ShiftDate)).Select(g => Resolve(g.Select(s => s.Status)));

    /// <summary>What they all are, or Partial when they aren't alike: something happened that day, and not all of it.</summary>
    public static PunchStatus Resolve(IEnumerable<PunchStatus> statuses)
    {
        var distinct = statuses.Distinct().Take(2).ToList();
        return distinct.Count switch
        {
            0 => PunchStatus.Absent,
            1 => distinct[0],
            _ => PunchStatus.Partial,
        };
    }
}
