using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.UseCases.Employees;

/// <summary>
/// An employee as every screen's tree lists them, and what a new schedule day of theirs starts from. No pay: that's
/// <see cref="EmployeeDetail"/>'s, which needs the right to Employees.
/// </summary>
public sealed record EmployeeListItem(
    int Id, int Pin, string LastName, string FirstName, int? DepartmentId, bool IsBlacklisted, EmployeeDefaults Defaults)
{
    /// <summary>"Cruz, Juan", as every list and report has it.</summary>
    public string DisplayName => $"{LastName}, {FirstName}";

    internal static EmployeeListItem Of(Employee e) =>
        new(e.Id, e.Pin, e.LastName, e.FirstName, e.DepartmentId, e.IsBlacklisted, new(
            e.QualifiesForOvertime, e.QualifiesForNightDiff, e.ApplyOvertimeRatePercentageByDefault, e.QualifiesForRestDayPay, e.DefaultLeaveIsPaid,
            e.DefaultWorkTimeHours, e.ClockInBufferBeforeHours, e.ClockInBufferAfterHours, e.ClockOutBufferBeforeHours, e.ClockOutBufferAfterHours));
}

/// <summary>What a day's own answers fall back on; null for the policy's.</summary>
public sealed record EmployeeDefaults(
    bool QualifiesForOvertime,
    bool QualifiesForNightDiff,
    bool ApplyOvertimeRatePercentage,
    bool QualifiesForRestDayPay,
    bool LeaveIsPaid,
    decimal? WorkTimeHours,
    decimal? ClockInBufferBeforeHours,
    decimal? ClockInBufferAfterHours,
    decimal? ClockOutBufferBeforeHours,
    decimal? ClockOutBufferAfterHours);

/// <summary>An employee as the Employees page edits them; a new one has Id 0. Each is <see cref="Employee"/>'s of the same name.</summary>
public sealed record EmployeeDetail
{
    public int Id { get; init; }
    public int Pin { get; init; }
    public string LastName { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public int? DepartmentId { get; init; }
    public bool IsBlacklisted { get; init; }
    public bool QualifiesForOvertime { get; init; } = true;
    public bool QualifiesForNightDiff { get; init; } = true;
    public bool ApplyOvertimeRatePercentageByDefault { get; init; } = true;
    public bool QualifiesForRestDayPay { get; init; }
    public bool QualifiesForPremiumPay { get; init; }
    public bool ExemptFromUndertimeDeduction { get; init; }
    public bool DefaultLeaveIsPaid { get; init; }
    public EmployeeType EmployeeType { get; init; }
    public decimal DailyRate { get; init; }
    public decimal MonthlyRate { get; init; }
    public decimal? RestDayWorkPremiumPercentage { get; init; }
    public decimal? HolidayPremiumPercentage { get; init; }
    public decimal? DefaultWorkTimeHours { get; init; }
    public decimal? ClockInBufferBeforeHours { get; init; }
    public decimal? ClockInBufferAfterHours { get; init; }
    public decimal? ClockOutBufferBeforeHours { get; init; }
    public decimal? ClockOutBufferAfterHours { get; init; }
    public decimal DefaultSss { get; init; }
    public decimal DefaultPhilHealth { get; init; }
    public decimal DefaultPagIbig { get; init; }
    public decimal DefaultPremiumPay { get; init; }
    public decimal DefaultAllowance { get; init; }
    public decimal DefaultCashAdvance { get; init; }
    public DateTime? UpdatedAt { get; init; }

    internal static EmployeeDetail Of(Employee e) => new()
    {
        Id = e.Id,
        Pin = e.Pin,
        LastName = e.LastName,
        FirstName = e.FirstName,
        DepartmentId = e.DepartmentId,
        IsBlacklisted = e.IsBlacklisted,
        QualifiesForOvertime = e.QualifiesForOvertime,
        QualifiesForNightDiff = e.QualifiesForNightDiff,
        ApplyOvertimeRatePercentageByDefault = e.ApplyOvertimeRatePercentageByDefault,
        QualifiesForRestDayPay = e.QualifiesForRestDayPay,
        QualifiesForPremiumPay = e.QualifiesForPremiumPay,
        ExemptFromUndertimeDeduction = e.ExemptFromUndertimeDeduction,
        DefaultLeaveIsPaid = e.DefaultLeaveIsPaid,
        EmployeeType = e.EmployeeType,
        DailyRate = e.DailyRate,
        MonthlyRate = e.MonthlyRate,
        RestDayWorkPremiumPercentage = e.RestDayWorkPremiumPercentage,
        HolidayPremiumPercentage = e.HolidayPremiumPercentage,
        DefaultWorkTimeHours = e.DefaultWorkTimeHours,
        ClockInBufferBeforeHours = e.ClockInBufferBeforeHours,
        ClockInBufferAfterHours = e.ClockInBufferAfterHours,
        ClockOutBufferBeforeHours = e.ClockOutBufferBeforeHours,
        ClockOutBufferAfterHours = e.ClockOutBufferAfterHours,
        DefaultSss = e.DefaultSss,
        DefaultPhilHealth = e.DefaultPhilHealth,
        DefaultPagIbig = e.DefaultPagIbig,
        DefaultPremiumPay = e.DefaultPremiumPay,
        DefaultAllowance = e.DefaultAllowance,
        DefaultCashAdvance = e.DefaultCashAdvance,
        UpdatedAt = e.UpdatedAt,
    };

    /// <summary>Everything typed, onto <paramref name="e"/>: all but its Id, its blacklisting and when it was saved.</summary>
    internal void ApplyTo(Employee e)
    {
        e.Pin = Pin;
        e.LastName = LastName;
        e.FirstName = FirstName;
        e.DepartmentId = DepartmentId;
        e.QualifiesForOvertime = QualifiesForOvertime;
        e.QualifiesForNightDiff = QualifiesForNightDiff;
        e.ApplyOvertimeRatePercentageByDefault = ApplyOvertimeRatePercentageByDefault;
        e.QualifiesForRestDayPay = QualifiesForRestDayPay;
        e.QualifiesForPremiumPay = QualifiesForPremiumPay;
        e.ExemptFromUndertimeDeduction = ExemptFromUndertimeDeduction;
        e.DefaultLeaveIsPaid = DefaultLeaveIsPaid;
        e.EmployeeType = EmployeeType;
        e.DailyRate = DailyRate;
        e.MonthlyRate = MonthlyRate;
        e.RestDayWorkPremiumPercentage = RestDayWorkPremiumPercentage;
        e.HolidayPremiumPercentage = HolidayPremiumPercentage;
        e.DefaultWorkTimeHours = DefaultWorkTimeHours;
        e.ClockInBufferBeforeHours = ClockInBufferBeforeHours;
        e.ClockInBufferAfterHours = ClockInBufferAfterHours;
        e.ClockOutBufferBeforeHours = ClockOutBufferBeforeHours;
        e.ClockOutBufferAfterHours = ClockOutBufferAfterHours;
        e.DefaultSss = DefaultSss;
        e.DefaultPhilHealth = DefaultPhilHealth;
        e.DefaultPagIbig = DefaultPagIbig;
        e.DefaultPremiumPay = DefaultPremiumPay;
        e.DefaultAllowance = DefaultAllowance;
        e.DefaultCashAdvance = DefaultCashAdvance;
    }
}

/// <param name="OpenedSavedAt">When the record was saved as the form took it (SavedVersionRules); null for a new one.</param>
public sealed record EmployeeSaveRequest(EmployeeDetail Employee, DateTime? OpenedSavedAt);

public sealed record BlacklistRequest(bool IsBlacklisted);

/// <summary>A row of an employee workbook. What the workbook leaves blank is null, and leaves a saved employee's as it is.</summary>
public sealed record EmployeeImportRow(
    int Pin,
    string LastName,
    string FirstName,
    string? Department = null,
    decimal? DailyRate = null,
    bool? QualifiesForOvertime = null,
    bool? ApplyOvertimeRatePercentage = null,
    bool? QualifiesForNightDiff = null,
    decimal? Sss = null,
    decimal? PhilHealth = null,
    decimal? PagIbig = null,
    bool? LeaveIsPaid = null);

public sealed record EmployeeImportRequest(IReadOnlyList<EmployeeImportRow> Rows);

/// <summary>A department, in the order of the exported schedule's sheets; a new one has Id 0.</summary>
public sealed record DepartmentDetail(int Id, string Name);
