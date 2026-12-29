using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

public interface IHolidayRepository
{
    /// <summary>By date.</summary>
    Task<IReadOnlyList<Holiday>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The dates among these days that are holidays.</summary>
    Task<IReadOnlyList<DateOnly>> ListDatesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<Holiday?> FindByDateAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>Adds the holiday, or writes over the saved one with its Id; the Id, or 0 when that one is gone.</summary>
    Task<int> SaveAsync(Holiday holiday, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
