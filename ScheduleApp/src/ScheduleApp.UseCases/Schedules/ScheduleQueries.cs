using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.UseCases.Schedules;

/// <summary>The scheduled days, for who may see the schedule.</summary>
public interface IScheduleQueries
{
    /// <summary>By date.</summary>
    Task<IReadOnlyList<ScheduleDay>> ListAsync(ScheduleRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IScheduleQueries"/>
internal sealed class ScheduleQueries(IScheduleRepository schedule, ICurrentUser current) : IScheduleQueries
{
    public async Task<IReadOnlyList<ScheduleDay>> ListAsync(ScheduleRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Schedule);
        PeriodRules.EnsureValid(request.From, request.To);
        return [.. (await schedule.ListAsync(request.From, request.To, request.Pins, cancellationToken))
            .Select(e => new ScheduleDay(e.EmployeeId, e.Date, DayShape.Of(e)))];
    }
}
