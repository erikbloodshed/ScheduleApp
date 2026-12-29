using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IEmployeeRepository"/>
public sealed class EmployeeRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IEmployeeRepository
{
    public Task<IReadOnlyList<Employee>> ListAsync(bool withBlacklisted, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<Employee>>(
            async db => await Read(db).Where(e => withBlacklisted || !e.IsBlacklisted)
                .OrderBy(e => e.LastName).ThenBy(e => e.FirstName).ThenBy(e => e.Pin).ToListAsync(cancellationToken),
            cancellationToken);

    public Task<IReadOnlyList<Employee>> ListByPinsAsync(IReadOnlyCollection<int> pins, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<Employee>>(
            async db => await Read(db).Where(e => pins.Contains(e.Pin))
                .OrderBy(e => e.LastName).ThenBy(e => e.FirstName).ThenBy(e => e.Pin).ToListAsync(cancellationToken),
            cancellationToken);

    public Task<Employee?> FindAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => Read(db).SingleOrDefaultAsync(e => e.Id == id, cancellationToken), cancellationToken);

    public Task<Employee?> FindByPinAsync(int pin, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => Read(db).SingleOrDefaultAsync(e => e.Pin == pin, cancellationToken), cancellationToken);

    public async Task<int> SaveAsync(Employee employee, CancellationToken cancellationToken)
    {
        await dbContextFactory.WriteAsync(
            db =>
            {
                employee.UpdatedAt = db.LocalNow();
                db.Entry(employee).State = employee.Id == 0 ? EntityState.Added : EntityState.Modified;
                return Task.FromResult(0);
            },
            cancellationToken);
        return employee.Id;
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.Employees.Where(e => e.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    private static IQueryable<Employee> Read(ScheduleAppDbContext db) => db.Employees.AsNoTracking().Include(e => e.Department);
}
