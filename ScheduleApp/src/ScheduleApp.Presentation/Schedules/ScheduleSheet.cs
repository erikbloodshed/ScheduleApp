using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>What the schedule's workbook is made of: a sheet a department.</summary>
public sealed record ScheduleSheet(
    DateOnly From, DateOnly To, IReadOnlyList<EmployeeListItem> Employees, IReadOnlyList<DepartmentDetail> Departments, IReadOnlyList<ScheduleDay> Days);
