using System.Globalization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Schedules;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Attendance;

/// <summary>The attendance and the punches behind it, for who may see Attendance.</summary>
public interface IAttendanceQueries
{
    /// <summary>What each scheduled day of a period came to, and the punches it did and didn't use.</summary>
    Task<AttendanceRunResult> GetAsync(AttendanceRequest request, CancellationToken cancellationToken);

    /// <summary>The punches of a period as they were made, the manual entries among them, by time.</summary>
    Task<IReadOnlyList<AttendanceLog>> ListPunchesAsync(AttendanceRequest request, CancellationToken cancellationToken);

    /// <summary>One employee's scheduled day with its punches, for the pairing's editor; refused for a day with no schedule.</summary>
    Task<PunchDay> GetPunchDayAsync(int pin, DateOnly date, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IAttendanceQueries"/>
internal sealed class AttendanceQueries(
    AttendanceReader reader, IScheduleRepository schedule, IPunchRepository punches, ISettingsRepository settings, ICurrentUser current) : IAttendanceQueries
{
    // Far enough either side of a day that its neighbours take their share of the punches between them.
    private const int NeighbourDays = 2;

    public Task<AttendanceRunResult> GetAsync(AttendanceRequest request, CancellationToken cancellationToken)
    {
        EnsureMayAsk(request);
        return reader.ReadAsync(request.From, request.To, request.Pins, cancellationToken);
    }

    public Task<IReadOnlyList<AttendanceLog>> ListPunchesAsync(AttendanceRequest request, CancellationToken cancellationToken)
    {
        EnsureMayAsk(request);
        return reader.ReadPunchesAsync(
            request.From.ToDateTime(TimeOnly.MinValue), request.To.ToDateTime(TimeOnly.MaxValue), request.Pins, cancellationToken);
    }

    public async Task<PunchDay> GetPunchDayAsync(int pin, DateOnly date, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Attendance);
        int[] pins = [pin];
        var (from, to) = (date.AddDays(-NeighbourDays), date.AddDays(NeighbourDays));
        var policy = await settings.GetAttendancePolicyAsync(cancellationToken);
        var entries = await schedule.ListAsync(from, to, pins, cancellationToken);
        var entry = entries.FirstOrDefault(e => e.Date == date)
            ?? throw new BusinessRuleException(
                $"There's no schedule on {date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}, so there are no punches to pair.");
        var nearby = await reader.ReadPunchesAsync(
            from.AddDays(-1).ToDateTime(TimeOnly.MinValue), to.AddDays(1).ToDateTime(TimeOnly.MaxValue), pins, cancellationToken);
        var pairings = await punches.ListPairingsAsync(from, to, pins, cancellationToken);
        var reach = PunchReach.Of(entry, entries, nearby, pairings, policy);
        var day = await reader.ReadAsync(date, date, pins, cancellationToken);
        return new(
            pin,
            entry.Employee?.DisplayName ?? string.Empty,
            new(pin, date, DayShape.Of(entry)),
            [.. nearby.Where(p => reach.Shown.Contains(p.Timestamp))],
            reach.Windows,
            reach.Shown.Start,
            reach.Shown.End,
            PlacesOf(pairings.FirstOrDefault(p => p.Date == date)),
            AttendanceDayStatus.Resolve(day.Summaries.Select(s => s.Status)),
            policy);
    }

    private static IReadOnlyList<PunchPlace>? PlacesOf(DayPunchPairing? pairing) =>
        pairing is null ? null : [.. pairing.Slots.Select(s => new PunchPlace(s.PunchId, s.IsManualPunch, s.SegmentIndex, s.Role))];

    private void EnsureMayAsk(AttendanceRequest request)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Attendance);
        PeriodRules.EnsureValid(request.From, request.To);
    }
}
