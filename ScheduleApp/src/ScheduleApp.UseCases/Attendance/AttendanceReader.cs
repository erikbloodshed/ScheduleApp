using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.UseCases.Attendance;

/// <summary>Works out a period's attendance from what's saved now: the attendance screens' and the payroll's alike.</summary>
internal sealed class AttendanceReader(IScheduleRepository schedule, IPunchRepository punches, ISettingsRepository settings)
{
    /// <param name="pins">Whose; null for everyone's, and the punches under an ID that's nobody's.</param>
    public async Task<AttendanceRunResult> ReadAsync(DateOnly from, DateOnly to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken)
    {
        var policy = await settings.GetAttendancePolicyAsync(cancellationToken);
        var days = AttendanceRun.ScheduleRange(from, to, policy);
        var entries = await schedule.ListAsync(days.From, days.To, pins, cancellationToken);
        var times = AttendanceRun.PunchRange(from, to, entries, policy);
        var pairingDays = AttendanceRun.PairingRange(from, to);
        return AttendanceRun.Calculate(
            entries,
            await ReadPunchesAsync(times.From, times.To, pins, cancellationToken),
            await punches.ListPairingsAsync(pairingDays.From, pairingDays.To, pins, cancellationToken),
            policy,
            from,
            to);
    }

    /// <summary>The clocks' punches and the manual entries, by time.</summary>
    public async Task<IReadOnlyList<AttendanceLog>> ReadPunchesAsync(
        DateTime from, DateTime to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken)
    {
        var recorded = await punches.ListAsync(from, to, pins, cancellationToken);
        var typed = await punches.ListManualAsync(from, to, pins, cancellationToken);
        return [.. recorded.Concat(typed.Select(m => m.ToAttendanceLog())).OrderBy(p => p.Timestamp)];
    }
}
