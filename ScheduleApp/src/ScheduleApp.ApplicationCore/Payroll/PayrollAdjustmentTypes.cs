using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>What each kind of payroll line is called, and how it's kept.</summary>
public static class PayrollAdjustmentTypes
{
    public static string ToText(this PayrollAdjustmentType type) => type switch
    {
        PayrollAdjustmentType.PremiumHoliday => "Premium Pay",
        PayrollAdjustmentType.PagIbig => "Pag-IBIG",
        PayrollAdjustmentType.CashAdvance => "Cash Advance",
        PayrollAdjustmentType.Charge => "Charges",
        _ => type.ToString(),
    };

    /// <summary>Whether it comes off the pay rather than adding to it.</summary>
    public static bool IsDeduction(this PayrollAdjustmentType type) =>
        type is not (PayrollAdjustmentType.Allowance or PayrollAdjustmentType.Incentive or PayrollAdjustmentType.PremiumHoliday);

    /// <summary>Whether it's one amount a period, typed in its box, rather than any number of described lines.</summary>
    public static bool IsSingleValue(this PayrollAdjustmentType type) => !type.IsInlineItemized();

    /// <summary>Whether it's any number of lines, each with what it's for.</summary>
    public static bool IsInlineItemized(this PayrollAdjustmentType type) => type is PayrollAdjustmentType.Incentive or PayrollAdjustmentType.Charge;

    /// <summary>
    /// Whether an emptied box is an amount of 0, kept and printed as such. For the contributions no amount is not being
    /// enrolled, and there's no line.
    /// </summary>
    public static bool BlankAmountMeansZero(this PayrollAdjustmentType type) =>
        type is PayrollAdjustmentType.Allowance or PayrollAdjustmentType.PremiumHoliday or PayrollAdjustmentType.CashAdvance;
}
