using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// A line of an employee's pay for one period that isn't worked out from their attendance: an allowance, a cash advance, a
/// contribution. It belongs to its period alone and carries nothing over. A type kept as a single amount has one line at most
/// (PayrollAdjustmentTypes.IsSingleValue).
/// </summary>
public sealed class PayrollAdjustment
{
    public const int DescriptionMaxLength = 500;
    public const int EnteredByMaxLength = 100;

    public int Id { get; set; }

    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public PayrollAdjustmentType Type { get; set; }

    public decimal Amount { get; set; }

    /// <summary>What an itemised line is for ("Uniform", "Loan 2/5").</summary>
    public string Description { get; set; } = string.Empty;

    public string EnteredBy { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}

/// <summary>An employee's undertime of one period, left out of their deductions: there for one left out, and not there otherwise.</summary>
public sealed class PayrollUndertimeWaiver
{
    public int Id { get; set; }

    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// A payroll group: a period and who's paid in it, kept to be opened again. It keeps no figures: they're worked out from the
/// attendance each time, so a correction made since shows.
/// </summary>
public sealed class PayrollRun
{
    public const int LabelMaxLength = 200;
    public const int CreatedByMaxLength = 100;

    public int Id { get; set; }

    public string Label { get; set; } = string.Empty;

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public DateTime CreatedAt { get; set; }

    public string CreatedBy { get; set; } = string.Empty;

    public List<PayrollRunEmployee> Employees { get; set; } = [];
}

/// <summary>One employee of a <see cref="PayrollRun"/>.</summary>
public sealed class PayrollRunEmployee
{
    public int Id { get; set; }

    public int PayrollRunId { get; set; }

    /// <summary>The employee's Pin.</summary>
    public int EmployeeId { get; set; }
}
