using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

public interface IDepartmentRepository
{
    /// <summary>In the order of the exported schedule's sheets.</summary>
    Task<IReadOnlyList<Department>> ListAsync(CancellationToken cancellationToken);

    Task<Department?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>The one of that name, ignoring case; null when there's none.</summary>
    Task<Department?> FindByNameAsync(string name, CancellationToken cancellationToken);

    /// <summary>Adds the department after the others, or renames the saved one with its Id; the Id.</summary>
    Task<int> SaveAsync(Department department, CancellationToken cancellationToken);

    /// <summary>Deletes it; its employees are then in none.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
