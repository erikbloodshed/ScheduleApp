using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>A cell of the month: its date, and what the employee picked has on it.</summary>
/// <param name="IsInMonth">Whether it's of the month shown, not one either side filling its weeks.</param>
/// <param name="Shape">What's scheduled; null for nothing.</param>
/// <param name="Holiday">The holiday's name; null for none.</param>
/// <param name="Mark">What its punches came to; null for nothing to say.</param>
/// <param name="HasManualPunch">Whether a manual entry stands in for one of its punches.</param>
public sealed record CalendarDay(DateOnly Date, bool IsInMonth, DayShape? Shape, string? Holiday, PunchStatus? Mark, bool HasManualPunch)
{
    public const int CellsShown = 42;

    /// <summary>The weeks a month is shown in, from a Sunday.</summary>
    public static DateOnly FirstShown(DateOnly month) => new DateOnly(month.Year, month.Month, 1) is var first ? first.AddDays(-(int)first.DayOfWeek) : default;

    /// <summary>
    /// The mark of a day: the worst of its windows', so one with no punches keeps it from reading Complete. Leave has none, its
    /// colour saying it; a rest day has one only once it's been worked.
    /// </summary>
    public static PunchStatus? MarkOf(IEnumerable<AttendanceSummary> day)
    {
        List<AttendanceSummary> rows = [.. day];
        if (rows.Exists(r => r.Status == PunchStatus.RestDay))
        {
            return rows.Exists(r => r.WorkedHours > 0) ? PunchStatus.Complete : null;
        }

        PunchStatus[] worstFirst = [PunchStatus.Absent, PunchStatus.Partial, PunchStatus.Complete, PunchStatus.OfficialBusiness];
        return worstFirst.Where(s => rows.Exists(r => r.Status == s)).Select(s => (PunchStatus?)s).FirstOrDefault();
    }
}
