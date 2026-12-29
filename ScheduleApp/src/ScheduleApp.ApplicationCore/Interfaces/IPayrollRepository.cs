using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>What's entered for the payroll: the lines, the undertime left out, and the payroll groups. The pay itself is never kept.</summary>
public interface IPayrollRepository
{
    /// <summary>These employees' lines of exactly this period, as they were entered.</summary>
    Task<IReadOnlyList<PayrollAdjustment>> ListAdjustmentsAsync(
        IReadOnlyCollection<int> pins, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken);

    Task<PayrollAdjustment?> FindAdjustmentAsync(int id, CancellationToken cancellationToken);

    /// <summary>One employee's line of a type in a period, the first when there are several; null when there's none.</summary>
    Task<PayrollAdjustment?> FindAdjustmentAsync(
        int pin, DateOnly periodStart, DateOnly periodEnd, PayrollAdjustmentType type, CancellationToken cancellationToken);

    /// <summary>Adds the line, or writes over the saved one with its Id, whose first time kept stays; the Id.</summary>
    Task<int> SaveAdjustmentAsync(PayrollAdjustment adjustment, CancellationToken cancellationToken);

    Task AddAdjustmentsAsync(IReadOnlyCollection<PayrollAdjustment> adjustments, CancellationToken cancellationToken);

    Task DeleteAdjustmentAsync(int id, CancellationToken cancellationToken);

    /// <summary>Which of these employees have the period's undertime left out.</summary>
    Task<IReadOnlySet<int>> ListWaivedAsync(IReadOnlyCollection<int> pins, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken);

    Task SetWaivedAsync(int pin, DateOnly periodStart, DateOnly periodEnd, bool waived, CancellationToken cancellationToken);

    /// <summary>The payroll groups, newest first, each with its employees.</summary>
    Task<IReadOnlyList<PayrollRun>> ListRunsAsync(CancellationToken cancellationToken);

    Task<PayrollRun?> FindRunAsync(int id, CancellationToken cancellationToken);

    /// <summary>Adds the group with its employees; its Id.</summary>
    Task<int> AddRunAsync(PayrollRun run, CancellationToken cancellationToken);

    /// <summary>Adds these employees to the group, those already in it left as they are; how many were added.</summary>
    Task<int> AddToRunAsync(int runId, IReadOnlyCollection<int> pins, CancellationToken cancellationToken);

    Task RemoveFromRunAsync(int runId, int pin, CancellationToken cancellationToken);

    /// <summary>Deletes the group. The lines entered for its period stay.</summary>
    Task DeleteRunAsync(int id, CancellationToken cancellationToken);
}
