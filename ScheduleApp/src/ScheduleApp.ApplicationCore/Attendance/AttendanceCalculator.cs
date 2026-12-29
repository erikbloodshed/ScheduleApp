using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>What came of a day, and which punches it took.</summary>
/// <param name="Summaries">One, or a split shift's one for each window.</param>
/// <param name="ClaimedPunches">The punches it's worked out from.</param>
/// <param name="UnclaimedPunches">Those within its reach it didn't use: a second tap, or a manual entry a punch wins over.</param>
public sealed record ShiftCalculationResult(
    List<AttendanceSummary> Summaries, List<AttendanceLog> ClaimedPunches, List<AttendanceLog> UnclaimedPunches);

/// <summary>What one employee's scheduled day comes to, from the punches it may take (<see cref="PunchAllocator"/>).</summary>
public static class AttendanceCalculator
{
    /// <param name="pairing">The day's pairing set by hand, which a flexible day alone goes by; null for the automatic one.</param>
    public static ShiftCalculationResult CalculateShift(
        ScheduleEntry schedule, List<AttendanceLog> employeePunches, AttendancePolicy policy, DayPunchPairing? pairing = null) =>
        schedule.ScheduleType switch
        {
            ScheduleType.Leave => Leave(schedule),
            ScheduleType.OfficialBusiness => OfficialBusiness(schedule),
            ScheduleType.Flexible => FlexibleShift.Calculate(schedule, employeePunches, policy, pairing),
            ScheduleType.SplitShift => WindowedShift.CalculateSplit(schedule, employeePunches, policy),
            ScheduleType.RestDay => WindowedShift.CalculateRestDay(schedule, employeePunches, policy),
            _ => WindowedShift.CalculateNormal(schedule, employeePunches, policy),
        };

    private static ShiftCalculationResult Leave(ScheduleEntry schedule)
    {
        var summary = AttendanceSummary.Of(schedule, ScheduleType.Leave, PunchStatus.Leave);
        summary.IsPaidLeave = schedule.IsPaidLeave;
        return new([summary], [], []);
    }

    /// <summary>Its hours, when it has any, are worked as scheduled, and never at night: it's no work on the clock.</summary>
    private static ShiftCalculationResult OfficialBusiness(ScheduleEntry schedule)
    {
        var summary = AttendanceSummary.Of(schedule, ScheduleType.OfficialBusiness, PunchStatus.OfficialBusiness);
        summary.Span = null;
        if (schedule is { TimeIn: { } timeIn, TimeOut: { } timeOut, WorkTimeHours: { } hours })
        {
            summary.HasScheduledWindow = true;
            summary.CheckIn = timeIn;
            summary.CheckOut = timeOut;
            summary.ClockIn = timeIn;
            summary.ClockOut = timeOut;
            summary.Span = hours;
            summary.WorkedHours = hours;
            summary.WorkedDuration = Domain.Time.Hours.Span(hours);
        }

        return new([summary], [], []);
    }
}
