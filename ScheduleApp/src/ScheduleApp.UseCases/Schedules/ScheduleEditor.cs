using System.Globalization;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Schedules;

/// <summary>Scheduling days and clearing them, for who may change the schedule.</summary>
public interface IScheduleEditor
{
    /// <summary>Schedules the days, all of them or none; how many that was.</summary>
    Task<int> ApplyAsync(ScheduleApplyRequest request, CancellationToken cancellationToken);

    /// <summary>Leaves the days with no schedule; how many had one.</summary>
    Task<int> ClearAsync(ScheduleClearRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Schedules a workbook's days, all of them or none, adding the employees and departments that aren't here yet, which
    /// needs the right to change Employees too; how many days that was.
    /// </summary>
    Task<int> ImportAsync(ScheduleImportRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IScheduleEditor"/>
internal sealed class ScheduleEditor(
    IUnitOfWork unitOfWork,
    IScheduleRepository schedule,
    IEmployeeRepository employees,
    IDepartmentRepository departments,
    ICurrentUser current,
    IChangeFeed changes) : IScheduleEditor
{
    public async Task<int> ApplyAsync(ScheduleApplyRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Schedule);
        List<int> pins = [.. request.Pins.Distinct()];
        List<DateOnly> dates = [.. request.Dates.Distinct()];
        EnsureSomething(pins, dates);
        var shape = ScheduleRules.Shape(request.Shape.ToEntry());
        await unitOfWork.RunAsync(
            async () =>
            {
                var known = await employees.ListByPinsAsync(pins, cancellationToken);
                if (known.Count < pins.Count)
                {
                    throw new BusinessRuleException("One of those employees isn't there any more. They may have been deleted on another PC.");
                }

                ScheduleRules.EnsureMayWorkRestDay(shape, known);
                await schedule.ReplaceAsync([.. pins.SelectMany(pin => dates.Select(date => ScheduleRules.For(shape, pin, date)))], cancellationToken);
                return true;
            },
            cancellationToken);
        Publish(pins);
        return pins.Count * dates.Count;
    }

    public async Task<int> ClearAsync(ScheduleClearRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Schedule);
        EnsureSomething(request.Pins, request.Dates);
        var cleared = await schedule.ClearAsync(request.Pins, request.Dates, cancellationToken);
        Publish(request.Pins);
        return cleared;
    }

    public async Task<int> ImportAsync(ScheduleImportRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Schedule);
        List<int> pins = [];
        var added = false;
        var count = await unitOfWork.RunAsync(
            async () =>
            {
                var bySheet = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
                foreach (var department in await departments.ListAsync(cancellationToken))
                {
                    bySheet.TryAdd(SheetNames.Of(department.Name), department.Id);
                }

                bySheet.TryAdd(SheetNames.Unassigned, null);
                var known = (await employees.ListAsync(withBlacklisted: true, cancellationToken)).ToList();
                Dictionary<(int Pin, DateOnly Date), ScheduleEntry> days = [];
                foreach (var row in request.Employees)
                {
                    if (!bySheet.TryGetValue(row.Sheet, out var departmentId))
                    {
                        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
                        departmentId = await departments.SaveAsync(
                            new Department { Name = TextRules.Required(row.Sheet, Department.NameMaxLength, "the department's name") }, cancellationToken);
                        bySheet[row.Sheet] = departmentId;
                        added = true;
                    }

                    var employee = Match(known, row, departmentId);
                    if (employee is null)
                    {
                        AccessRules.EnsureCanEdit(current.User, AccessArea.Employees);
                        employee = new Employee { Pin = row.Pin, LastName = row.LastName, FirstName = row.FirstName, DepartmentId = departmentId };
                        EmployeeRules.Normalize(employee);
                        await employees.SaveAsync(employee, cancellationToken);
                        known.Add(employee);
                        added = true;
                    }

                    pins.Add(employee.Pin);
                    foreach (var day in row.Days)
                    {
                        // A date there twice is what its last row says.
                        days[(employee.Pin, day.Date)] = ScheduleRules.For(ShapeOf(row, day), employee.Pin, day.Date);
                    }
                }

                await schedule.ReplaceAsync([.. days.Values], cancellationToken);
                return days.Count;
            },
            cancellationToken);
        if (added)
        {
            changes.Published(ChangeArea.Employees, 0);
        }

        Publish(pins);
        return count;
    }

    // By their Employee ID, or else by name in their department, as someone enrolled again under another ID is.
    private static Employee? Match(List<Employee> known, ScheduleImportEmployee row, int? departmentId)
    {
        if (known.Find(e => e.Pin == row.Pin) is { } holder)
        {
            return holder.DepartmentId == departmentId
                ? holder
                : throw new BusinessRuleException(
                    $"Employee ID {row.Pin} is {holder.DisplayName}'s, who is in {holder.Department?.Name ?? "no department"}, not {row.Sheet}.");
        }

        return departmentId is null
            ? null
            : known.Find(e => e.DepartmentId == departmentId
                && string.Equals(e.LastName, row.LastName.Trim(), StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.FirstName, row.FirstName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static ScheduleEntry ShapeOf(ScheduleImportEmployee row, ImportedDay day)
    {
        try
        {
            return ScheduleRules.Shape(day.Shape.ToEntry());
        }
        catch (BusinessRuleException refused)
        {
            throw new BusinessRuleException(
                $"{row.LastName}, {row.FirstName} ({row.Pin}) on {day.Date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}: {refused.Message}");
        }
    }

    private static void EnsureSomething(IReadOnlyCollection<int> pins, IReadOnlyCollection<DateOnly> dates)
    {
        if (pins.Count == 0)
        {
            throw new BusinessRuleException("Select an employee first.");
        }

        if (dates.Count == 0)
        {
            throw new BusinessRuleException("Select one or more days first.");
        }
    }

    private void Publish(IReadOnlyCollection<int> pins) =>
        changes.Published(ChangeArea.Schedule, pins.Distinct().Count() == 1 ? pins.First() : 0);
}
