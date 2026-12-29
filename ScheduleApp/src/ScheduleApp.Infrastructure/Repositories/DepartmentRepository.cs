using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IDepartmentRepository"/>
public sealed class DepartmentRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IDepartmentRepository
{
    public Task<IReadOnlyList<Department>> ListAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<Department>>(
            async db => await db.Departments.AsNoTracking().OrderBy(d => d.SortOrder).ThenBy(d => d.Name).ToListAsync(cancellationToken), cancellationToken);

    public Task<Department?> FindAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken), cancellationToken);

    public Task<Department?> FindByNameAsync(string name, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => db.Departments.AsNoTracking().SingleOrDefaultAsync(d => d.Name == name, cancellationToken), cancellationToken);

    public async Task<int> SaveAsync(Department department, CancellationToken cancellationToken)
    {
        await dbContextFactory.WriteAsync(
            async db =>
            {
                if (department.Id == 0)
                {
                    department.SortOrder = (await db.Departments.MaxAsync(d => (int?)d.SortOrder, cancellationToken) ?? 0) + 1;
                    db.Entry(department).State = EntityState.Added;
                    return 0;
                }

                return await db.Departments.Where(d => d.Id == department.Id)
                    .ExecuteUpdateAsync(set => set.SetProperty(d => d.Name, department.Name), cancellationToken);
            },
            cancellationToken);
        return department.Id;
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.Departments.Where(d => d.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);
}
