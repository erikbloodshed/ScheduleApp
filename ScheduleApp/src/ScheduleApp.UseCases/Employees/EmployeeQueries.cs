using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Employees;

/// <summary>The employees and departments, to pick from and to edit.</summary>
public interface IEmployeeQueries
{
    /// <summary>By name, for anyone signed in; those who have left only when asked for.</summary>
    Task<IReadOnlyList<EmployeeListItem>> ListAsync(bool withBlacklisted, CancellationToken cancellationToken);

    /// <summary>In the order of the exported schedule's sheets, for anyone signed in.</summary>
    Task<IReadOnlyList<DepartmentDetail>> ListDepartmentsAsync(CancellationToken cancellationToken);

    /// <summary>One employee with their pay, for who may see Employees.</summary>
    Task<EmployeeDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IEmployeeQueries"/>
internal sealed class EmployeeQueries(IEmployeeRepository employees, IDepartmentRepository departments, ICurrentUser current) : IEmployeeQueries
{
    public const string GoneText = "That employee isn't there any more. They may have been deleted on another PC.";

    public async Task<IReadOnlyList<EmployeeListItem>> ListAsync(bool withBlacklisted, CancellationToken cancellationToken)
    {
        _ = current.User;
        return [.. (await employees.ListAsync(withBlacklisted, cancellationToken)).Select(EmployeeListItem.Of)];
    }

    public async Task<IReadOnlyList<DepartmentDetail>> ListDepartmentsAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return [.. (await departments.ListAsync(cancellationToken)).Select(d => new DepartmentDetail(d.Id, d.Name))];
    }

    public async Task<EmployeeDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Employees);
        return EmployeeDetail.Of(await employees.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText));
    }
}
