using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The scheduled days: one at most for each employee and date.</summary>
public interface IScheduleRepository
{
    /// <summary>
    /// The days from one date to another, by date, each with its windows and its employee, whose department they have too.
    /// </summary>
    /// <param name="pins">Whose; null for everyone's.</param>
    Task<IReadOnlyList<ScheduleEntry>> ListAsync(DateOnly from, DateOnly to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken);

    /// <summary>Keeps these days, each in place of what its employee had that date.</summary>
    Task ReplaceAsync(IReadOnlyCollection<ScheduleEntry> entries, CancellationToken cancellationToken);

    /// <summary>Leaves these employees with no schedule on these dates; how many days that took away.</summary>
    Task<int> ClearAsync(IReadOnlyCollection<int> pins, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken);
}
