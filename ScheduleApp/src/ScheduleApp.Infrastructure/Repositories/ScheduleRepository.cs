using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IScheduleRepository"/>
public sealed class ScheduleRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IScheduleRepository
{
    public Task<IReadOnlyList<ScheduleEntry>> ListAsync(
        DateOnly from, DateOnly to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<ScheduleEntry>>(
            async db =>
            {
                var entries = db.ScheduleEntries.AsNoTrackingWithIdentityResolution().Where(e => e.Date >= from && e.Date <= to);
                if (pins is not null)
                {
                    entries = entries.Where(e => pins.Contains(e.EmployeeId));
                }

                return await entries
                    .Include(e => e.FlexibleSegments.OrderBy(s => s.TimeIn))
                    .Include(e => e.Employee!).ThenInclude(e => e.Department)
                    .OrderBy(e => e.Date).ThenBy(e => e.EmployeeId)
                    .ToListAsync(cancellationToken);
            },
            cancellationToken);

    public Task ReplaceAsync(IReadOnlyCollection<ScheduleEntry> entries, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                foreach (var ofEmployee in entries.GroupBy(e => e.EmployeeId))
                {
                    var dates = ofEmployee.Select(e => e.Date).ToList();
                    await db.ScheduleEntries.Where(e => e.EmployeeId == ofEmployee.Key && dates.Contains(e.Date)).ExecuteDeleteAsync(cancellationToken);
                }

                foreach (var entry in entries)
                {
                    // Only the day and its windows: the employee is there already.
                    entry.Id = 0;
                    entry.Employee = null;
                    foreach (var segment in entry.FlexibleSegments)
                    {
                        segment.Id = 0;
                        segment.ScheduleEntryId = 0;
                    }
                }

                db.ScheduleEntries.AddRange(entries);
                return 0;
            },
            cancellationToken);

    public Task<int> ClearAsync(IReadOnlyCollection<int> pins, IReadOnlyCollection<DateOnly> dates, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            db => db.ScheduleEntries.Where(e => pins.Contains(e.EmployeeId) && dates.Contains(e.Date)).ExecuteDeleteAsync(cancellationToken),
            cancellationToken);
}
