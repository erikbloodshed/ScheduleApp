using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IHolidayRepository"/>
public sealed class HolidayRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IHolidayRepository
{
    public Task<IReadOnlyList<Holiday>> ListAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<Holiday>>(
            async db => await db.Holidays.AsNoTracking().OrderBy(h => h.Date).ToListAsync(cancellationToken), cancellationToken);

    public Task<IReadOnlyList<DateOnly>> ListDatesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<DateOnly>>(
            async db => await db.Holidays.Where(h => h.Date >= from && h.Date <= to).OrderBy(h => h.Date).Select(h => h.Date).ToListAsync(cancellationToken),
            cancellationToken);

    public Task<Holiday?> FindByDateAsync(DateOnly date, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => db.Holidays.AsNoTracking().SingleOrDefaultAsync(h => h.Date == date, cancellationToken), cancellationToken);

    public async Task<int> SaveAsync(Holiday holiday, CancellationToken cancellationToken)
    {
        if (holiday.Id != 0)
        {
            var saved = await dbContextFactory.WriteAsync(
                db => db.Holidays.Where(h => h.Id == holiday.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(h => h.Date, holiday.Date).SetProperty(h => h.Name, holiday.Name), cancellationToken),
                cancellationToken);
            return saved == 0 ? 0 : holiday.Id;
        }

        await dbContextFactory.WriteAsync(db => Task.FromResult(db.Holidays.Add(holiday)), cancellationToken);
        return holiday.Id;
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.Holidays.Where(h => h.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);
}
