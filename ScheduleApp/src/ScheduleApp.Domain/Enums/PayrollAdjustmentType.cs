namespace ScheduleApp.Domain.Enums;

/// <summary>What a payroll line is, in the order they're shown: the first three are pay, the rest deductions. Kept by name.</summary>
public enum PayrollAdjustmentType
{
    PremiumHoliday = 0,
    Allowance = 1,
    Incentive = 2,
    SSS = 3,
    PhilHealth = 4,
    PagIbig = 5,
    CashAdvance = 6,
    Charge = 7,
}
