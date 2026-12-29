using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// Someone who is scheduled, clocks in and is paid. Their <see cref="Pin"/>, the ID they're enrolled under on the punch
/// clocks, is what their schedule, punches and payroll lines are kept by, under the name EmployeeId, never <see cref="Id"/>.
/// </summary>
public sealed class Employee
{
    public const int NameMaxLength = 100;

    public int Id { get; set; }

    public string LastName { get; set; } = string.Empty;

    public string FirstName { get; set; } = string.Empty;

    /// <summary>Their Employee ID: assigned on the punch clock before they're added here, so it's required, and unique.</summary>
    public int Pin { get; set; }

    /// <summary>Null when they're in no department yet.</summary>
    public int? DepartmentId { get; set; }

    public Department? Department { get; set; }

    /// <summary>
    /// Someone who has left: kept, never deleted, so their schedule, punches and pay stay, and out of every list to pick from
    /// but the Employees page's.
    /// </summary>
    public bool IsBlacklisted { get; set; }

    /// <summary>
    /// Whether hours over their schedule count as overtime: false for the managers and supervisors Labor Code Art. 82
    /// exempts. A day may say otherwise (<see cref="ScheduleEntry.OvertimeEligibleOverride"/>).
    /// </summary>
    public bool QualifiesForOvertime { get; set; } = true;

    /// <summary>Whether hours at night earn night differential, apart from overtime. A day may say otherwise.</summary>
    public bool QualifiesForNightDiff { get; set; } = true;

    /// <summary>Whether their overtime earns the premium, or is paid at the plain hourly rate. A day may say otherwise.</summary>
    public bool ApplyOvertimeRatePercentageByDefault { get; set; } = true;

    /// <summary>Which of the two rates below pays them.</summary>
    public EmployeeType EmployeeType { get; set; } = EmployeeType.Daily;

    /// <summary>Pesos a day, for one paid by the day; 0 pays nothing until it's set.</summary>
    public decimal DailyRate { get; set; }

    /// <summary>Pesos a month, for one paid by the month: half of it a period, over the period's nominal 15 days less rest days.</summary>
    public decimal MonthlyRate { get; set; }

    /// <summary>
    /// How many hours before the scheduled time in a punch still counts as this shift's, for this employee: null for the
    /// policy's. A day's own wins over it.
    /// </summary>
    public decimal? ClockInBufferBeforeHours { get; set; }

    /// <summary>The same, after the scheduled time in.</summary>
    public decimal? ClockInBufferAfterHours { get; set; }

    /// <summary>The same, before the scheduled time out.</summary>
    public decimal? ClockOutBufferBeforeHours { get; set; }

    /// <summary>The same, after the scheduled time out.</summary>
    public decimal? ClockOutBufferAfterHours { get; set; }

    /// <summary>The hours a new day of theirs starts at in the schedule's dialog; null for the company's. No more than a start.</summary>
    public decimal? DefaultWorkTimeHours { get; set; }

    /// <summary>
    /// Never deducted for hours short of the schedule: their payslip has no Undertime line at all. Hours over it are still
    /// overtime.
    /// </summary>
    public bool ExemptFromUndertimeDeduction { get; set; }

    /// <summary>
    /// The premium for a rest day worked, over the plain rate (0.30 for 130%); null for the policy's. Matters only with
    /// <see cref="QualifiesForRestDayPay"/>.
    /// </summary>
    public decimal? RestDayWorkPremiumPercentage { get; set; }

    /// <summary>Whether a rest day worked is paid at all, and may be given hours in the schedule. Given to an employee, never assumed.</summary>
    public bool QualifiesForRestDayPay { get; set; }

    /// <summary>Whether a new leave day of theirs starts as paid; the day's own <see cref="ScheduleEntry.IsPaidLeave"/> wins.</summary>
    public bool DefaultLeaveIsPaid { get; set; }

    /// <summary>
    /// Their usual SSS contribution, which a payroll period starts with when it's the cutoff that withholds it; 0 for one not
    /// enrolled.
    /// </summary>
    public decimal DefaultSss { get; set; }

    /// <summary>The same, for PhilHealth.</summary>
    public decimal DefaultPhilHealth { get; set; }

    /// <summary>The same, for Pag-IBIG.</summary>
    public decimal DefaultPagIbig { get; set; }

    /// <summary>
    /// The premium for a regular holiday, over the day's own pay (1.00 for a day more); null for the policy's. Matters only with
    /// <see cref="QualifiesForPremiumPay"/>.
    /// </summary>
    public decimal? HolidayPremiumPercentage { get; set; }

    /// <summary>Whether they have a Premium Pay line at all. Given to an employee, never assumed.</summary>
    public bool QualifiesForPremiumPay { get; set; }

    /// <summary>Their usual Premium Pay, which every payroll period starts with, at 0 too.</summary>
    public decimal DefaultPremiumPay { get; set; }

    /// <summary>The same, for the allowance.</summary>
    public decimal DefaultAllowance { get; set; }

    /// <summary>The same, for the cash advance.</summary>
    public decimal DefaultCashAdvance { get; set; }

    /// <summary>When it was last saved, local time: what a form's Save sends back (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }

    public List<ScheduleEntry> ScheduleEntries { get; set; } = [];

    /// <summary>"Cruz, Juan", as every list and report has it.</summary>
    public string DisplayName => $"{LastName}, {FirstName}";
}
