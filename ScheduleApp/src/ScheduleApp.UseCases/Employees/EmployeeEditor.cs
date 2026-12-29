using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Employees;

/// <summary>Adding, changing and removing employees and departments, for who may change Employees.</summary>
public interface IEmployeeEditor
{
    /// <summary>Adds or saves an employee; their id. A saved one's Employee ID can't change: their schedule and punches are kept by it.</summary>
    Task<int> SaveAsync(EmployeeSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Marks someone as having left, or as back.</summary>
    Task SetBlacklistedAsync(int id, bool isBlacklisted, CancellationToken cancellationToken);

    /// <summary>Deletes them with their schedule. Their punches and payroll lines stay.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>Adds and changes the employees of a workbook, by Employee ID, all of them or none; how many rows there were.</summary>
    Task<int> ImportAsync(EmployeeImportRequest request, CancellationToken cancellationToken);

    /// <summary>Adds a department, or renames one; its id.</summary>
    Task<int> SaveDepartmentAsync(DepartmentDetail department, CancellationToken cancellationToken);

    /// <summary>Deletes a department; its employees are then in none.</summary>
    Task DeleteDepartmentAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IEmployeeEditor"/>
internal sealed class EmployeeEditor(
    IUnitOfWork unitOfWork, IEmployeeRepository employees, IDepartmentRepository departments, ICurrentUser current, IChangeFeed changes) : IEmployeeEditor
{
    public const string PinStaysText = "An Employee ID can't be changed: their schedule and punches are kept by it. Add them under the new one instead.";

    public async Task<int> SaveAsync(EmployeeSaveRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        var typed = request.Employee;
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                var employee = typed.Id == 0 ? new Employee() : await FindAsync(typed.Id, cancellationToken);
                if (typed.Id != 0)
                {
                    SavedVersionRules.EnsureNotSavedSince(employee.DisplayName, employee.UpdatedAt, request.OpenedSavedAt);
                    if (typed.Pin != employee.Pin)
                    {
                        throw new BusinessRuleException(PinStaysText);
                    }
                }

                if (typed.DepartmentId is { } departmentId && await departments.FindAsync(departmentId, cancellationToken) is null)
                {
                    throw new BusinessRuleException("That department isn't there any more. Select another.");
                }

                typed.ApplyTo(employee);
                EmployeeRules.Normalize(employee);
                if (await employees.FindByPinAsync(employee.Pin, cancellationToken) is { } holder && holder.Id != employee.Id)
                {
                    throw new BusinessRuleException(EmployeeRules.TakenText(employee.Pin));
                }

                return await employees.SaveAsync(employee, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Employees, id);
        return id;
    }

    public async Task SetBlacklistedAsync(int id, bool isBlacklisted, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        await unitOfWork.RunAsync(
            async () =>
            {
                var employee = await FindAsync(id, cancellationToken);
                employee.IsBlacklisted = isBlacklisted;
                return await employees.SaveAsync(employee, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Employees, id);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        await employees.DeleteAsync(id, cancellationToken);
        changes.Published(ChangeArea.Employees, id);
        changes.Published(ChangeArea.Schedule, 0);
    }

    public async Task<int> ImportAsync(EmployeeImportRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        if (request.Rows.GroupBy(r => r.Pin).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new BusinessRuleException($"Employee ID {twice.Key} is there twice.");
        }

        await unitOfWork.RunAsync(
            async () =>
            {
                var saved = (await employees.ListByPinsAsync([.. request.Rows.Select(r => r.Pin)], cancellationToken)).ToDictionary(e => e.Pin);
                foreach (var row in request.Rows)
                {
                    var employee = saved.GetValueOrDefault(row.Pin) ?? new Employee { Pin = row.Pin };
                    Apply(row, employee);
                    if (!string.IsNullOrWhiteSpace(row.Department))
                    {
                        employee.DepartmentId = await DepartmentNamedAsync(row.Department, cancellationToken);
                    }

                    EmployeeRules.Normalize(employee);
                    await employees.SaveAsync(employee, cancellationToken);
                }

                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Employees, 0);
        return request.Rows.Count;
    }

    public async Task<int> SaveDepartmentAsync(DepartmentDetail department, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        var name = TextRules.Required(department.Name, Department.NameMaxLength, "the department's name");
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                if (await departments.FindByNameAsync(name, cancellationToken) is { } holder && holder.Id != department.Id)
                {
                    throw new BusinessRuleException($"There's already a department named {holder.Name}.");
                }

                var saved = department.Id == 0
                    ? new Department()
                    : await departments.FindAsync(department.Id, cancellationToken)
                        ?? throw new BusinessRuleException("That department isn't there any more. It may have been deleted on another PC.");
                saved.Name = name;
                return await departments.SaveAsync(saved, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Employees, 0);
        return id;
    }

    public async Task DeleteDepartmentAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
        await departments.DeleteAsync(id, cancellationToken);
        changes.Published(ChangeArea.Employees, 0);
    }

    private async Task<Employee> FindAsync(int id, CancellationToken cancellationToken) =>
        await employees.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(EmployeeQueries.GoneText);

    private async Task<int> DepartmentNamedAsync(string name, CancellationToken cancellationToken)
    {
        var stored = TextRules.Required(name, Department.NameMaxLength, "the department's name");
        return await departments.FindByNameAsync(stored, cancellationToken) is { } found
            ? found.Id
            : await departments.SaveAsync(new Department { Name = stored }, cancellationToken);
    }

    private static void Apply(EmployeeImportRow row, Employee employee)
    {
        employee.LastName = row.LastName;
        employee.FirstName = row.FirstName;
        employee.DailyRate = row.DailyRate ?? employee.DailyRate;
        employee.QualifiesForOvertime = row.QualifiesForOvertime ?? employee.QualifiesForOvertime;
        employee.ApplyOvertimeRatePercentageByDefault = row.ApplyOvertimeRatePercentage ?? employee.ApplyOvertimeRatePercentageByDefault;
        employee.QualifiesForNightDiff = row.QualifiesForNightDiff ?? employee.QualifiesForNightDiff;
        employee.DefaultSss = row.Sss ?? employee.DefaultSss;
        employee.DefaultPhilHealth = row.PhilHealth ?? employee.DefaultPhilHealth;
        employee.DefaultPagIbig = row.PagIbig ?? employee.DefaultPagIbig;
        employee.DefaultLeaveIsPaid = row.LeaveIsPaid ?? employee.DefaultLeaveIsPaid;
    }
}
