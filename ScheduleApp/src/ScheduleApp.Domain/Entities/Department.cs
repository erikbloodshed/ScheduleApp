namespace ScheduleApp.Domain.Entities;

/// <summary>A department, such as Back Office or Production: a group of the employee tree, and a sheet of the exported schedule.</summary>
public sealed class Department
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Its place among the exported schedule's sheets.</summary>
    public int SortOrder { get; set; }

    public List<Employee> Employees { get; set; } = [];
}
