using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The employees, each with their department.</summary>
public interface IEmployeeRepository
{
    /// <summary>By name; those who have left only when asked for.</summary>
    Task<IReadOnlyList<Employee>> ListAsync(bool withBlacklisted, CancellationToken cancellationToken);

    /// <summary>Those with these Employee IDs, whether or not they have left; one that's no employee's is left out.</summary>
    Task<IReadOnlyList<Employee>> ListByPinsAsync(IReadOnlyCollection<int> pins, CancellationToken cancellationToken);

    /// <summary>Null when there's none.</summary>
    Task<Employee?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Null when it's nobody's.</summary>
    Task<Employee?> FindByPinAsync(int pin, CancellationToken cancellationToken);

    /// <summary>Adds the employee, or writes over the saved one with its Id; the Id.</summary>
    Task<int> SaveAsync(Employee employee, CancellationToken cancellationToken);

    /// <summary>Deletes them with their schedule. Their punches and payroll lines stay, by their Employee ID.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
