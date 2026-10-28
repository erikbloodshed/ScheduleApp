using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Enums;
using ScheduleApp.Core.Models;

namespace ScheduleApp.Attendance;

/// <summary>
/// Used for every Flexible ScheduleEntry: an employee can clock in and out any
/// number of times during the day, and WorkTimeHours means the day's required
/// total, not a shift length to measure lateness against. Three steps, each with
/// one shared definition:
///
/// 1. Which punches are the day's -- <see cref="FlexibleDayPunches.Select"/>.
///    Everything inside the search boundary, the one punch after midnight that
///    closes a still-open clock-in (see
///    <see cref="FlexibleDayPunches.FindOvernightClose"/>), and then the
///    duplicates taken out again (see <see cref="FlexibleDayPunches.Normalize"/>:
///    a manual entry shadowing a device punch, a second tap of a clock-in, the
///    extra tap behind an odd count).
/// 2. Which of them go together -- <see cref="FlexiblePairingBuilder.BuildDefault"/>.
///    Sorted and paired off sequentially (1st=in, 2nd=out, 3rd=in, ...). Two
///    adjacent pairs only count as separate work intervals if the gap between
///    the first pair's clock-out and the second pair's clock-in is at least
///    AttendancePolicy.FlexibleMinimumBreakGap -- e.g. paired_punch(x,y),
///    gap(&gt;=1h), paired_punch(a,b). A shorter gap is too brief to be a real
///    break and the two pairs are merged into one continuous interval instead of
///    being reported as two.
/// 3. What that's worth -- <see cref="FlexibleWorkedHours.Populate"/>. Worked
///    hours is the sum of each resulting (possibly merged) interval's duration,
///    compared against the day's single WorkTimeHours target.
///
/// Always yields exactly one AttendanceSummary for the day -- unlike
/// SplitShiftCalculationStrategy, which yields one per segment.
///
/// ScheduleEntry.RestrictedTimeIn/RestrictedTimeOut optionally bound *when*
/// punches are allowed, as a single (TimeIn, TimeOut) window for the day (see
/// ScheduleEntry's own doc comment). Both null (the common case) means no
/// restriction at all. Both are hard search-boundary filters: a punch outside
/// the window is excluded from the day outright, so it can never appear as
/// ClockIn/ClockOut, get paired, or contribute to a merged interval -- see
/// <see cref="FlexiblePairingBuilder.SearchWindow"/>, including for the
/// crosses-midnight convention (a RestrictedTimeOut at or before
/// RestrictedTimeIn ends on the calendar day after schedule.Date).
///
/// A manually-entered punch (AttendanceLogSource.Manual, see
/// ManualAttendanceLog) is treated as a fallback only, but that preference is
/// decided per-punch, not for the whole day -- see
/// <see cref="FlexibleDayPunches.Normalize"/>. Unlike
/// CalculateSegment/SingleWindowShiftCalculationStrategy (see PunchMatching),
/// there's no fixed clock-in/clock-out slot here to match a punch against, so
/// duplicate detection is purely "how close in time."
/// </summary>
internal sealed class FlexibleShiftCalculationStrategy : IShiftCalculationStrategy
{
    public ShiftCalculationResult Calculate(
        ScheduleEntry schedule,
        List<AttendanceLog> employeePunches,
        AttendancePolicy policy)
    {
        var summary = new AttendanceSummary
        {
            EmployeeId = schedule.Employee?.Pin ?? schedule.EmployeeId,
            EmployeeName = schedule.Employee?.DisplayName ?? "Unknown",
            Department = schedule.Employee?.Department?.Name ?? "(Unassigned)",
            ShiftDate = schedule.Date,
            ScheduleType = ScheduleType.Flexible,
            Span = schedule.WorkTimeHours,
        };

        // HasScheduledWindow stays false below -- this is still a
        // merge-of-arbitrary-pairs shape, not a single clean window, so
        // there's no scheduled CheckOut to show alongside it. Exposing
        // RestrictedTimeIn through CheckIn regardless gives
        // AttendanceExcelExporter something to display next to ClockIn for
        // export visibility -- see the ScheduleTimeRefactor Phase 5 notes.
        if (schedule.RestrictedTimeIn is { } restrictedTimeInForDisplay)
        {
            summary.CheckIn = restrictedTimeInForDisplay;
        }

        var selection = FlexibleDayPunches.Select(schedule, employeePunches, policy);
        var effectivePunches = selection.EffectivePunches;

        // Every punch actually used (paired off, merged away as too short a
        // break, or the odd trailing one) is claimed; a punch the day considered
        // and then dropped as a duplicate is reported back as Unclaimed rather
        // than silently discarded. A punch outside the search boundary never
        // enters DayPunches in the first place, so it isn't part of either list
        // for this schedule entry at all (it can still surface as
        // Orphaned/Unscheduled via a different schedule entry, or as Unscheduled
        // if nothing claims/considers it).
        var unclaimed = selection.DayPunches.Except(effectivePunches).ToList();

        if (effectivePunches.Count == 0)
        {
            summary.Status = PunchStatus.Absent;
            return new ShiftCalculationResult
            {
                Summaries = [summary],
                ClaimedPunches = [],
                UnclaimedPunches = unclaimed,
            };
        }

        // An odd count leaves the last punch unpaired, which is what makes the
        // day Partial -- by this point that only happens when neither the
        // normalization nor a punch after midnight could account for it.
        var pairing = FlexiblePairingBuilder.BuildDefault(effectivePunches, policy.FlexibleMinimumBreakGap);

        FlexibleWorkedHours.Populate(summary, pairing, schedule, policy, effectivePunches);

        return new ShiftCalculationResult
        {
            Summaries = [summary],
            ClaimedPunches = [.. effectivePunches],
            UnclaimedPunches = unclaimed,
        };
    }
}
