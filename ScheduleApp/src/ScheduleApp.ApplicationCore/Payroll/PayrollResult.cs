using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Payroll;

/// <summary>A worked-out line of a payslip: what it's called, with the days or hours it's for, and its pesos.</summary>
/// <param name="Waived">Shown, and left out of the total: the undertime of a period someone chose to disregard.</param>
/// <param name="SupportsWaiver">Whether it can be disregarded.</param>
public sealed record PayrollLineItem(string Label, decimal Amount, bool Waived = false, bool SupportsWaiver = false);

/// <summary>The entered lines of one type, in one period.</summary>
public sealed record PayrollAdjustmentGroup(PayrollAdjustmentType Type, IReadOnlyList<PayrollAdjustment> Adjustments)
{
    public decimal Subtotal => Adjustments.Sum(a => a.Amount);

    /// <summary>The one amount of a type that has one; null when there's none yet, and for the itemised types.</summary>
    public decimal? SingleValueAmount => Type.IsSingleValue() && Adjustments.Count > 0 ? Adjustments[0].Amount : null;
}

/// <summary>One employee's pay for one period, line by line (<see cref="PayrollCalculator"/>). Worked out each time it's asked for, never kept.</summary>
public sealed record PayrollResult
{
    /// <summary>The employee's Pin.</summary>
    public required int EmployeeId { get; init; }

    public required string EmployeeName { get; init; }

    public required DateOnly PeriodStart { get; init; }

    public required DateOnly PeriodEnd { get; init; }

    /// <summary>Basic pay, overtime and night differential, at 0 too; and rest day pay, for an employee who's paid it.</summary>
    public required IReadOnlyList<PayrollLineItem> ComputedGrossPay { get; init; }

    /// <summary>The undertime, but for an employee exempt from it.</summary>
    public required IReadOnlyList<PayrollLineItem> ComputedDeductions { get; init; }

    /// <summary>The days basic pay is for.</summary>
    public required int WorkDays { get; init; }

    /// <summary>
    /// The period's days with no schedule at all. One paid by the month is paid for them, so a day off left unscheduled is
    /// overpaid: the screens say how many there are.
    /// </summary>
    public required int UnscheduledDayCount { get; init; }

    public required decimal OvertimeHours { get; init; }

    public required decimal NightDiffHours { get; init; }

    /// <summary>The rest day hours worked, whether or not the employee is paid for them.</summary>
    public required decimal RestDayHours { get; init; }

    /// <summary>What was paid for them: 0 for an employee who isn't.</summary>
    public required decimal RestDayPayAmount { get; init; }

    /// <summary>What the period's holidays come to, which the Premium Pay line starts from. Not in the totals by itself.</summary>
    public required decimal HolidayPayAmount { get; init; }

    /// <summary>The holidays it's for, worked or not.</summary>
    public required int HolidayPaidDays { get; init; }

    /// <summary>Whether the period's holidays come to something the payslip hasn't: the employee isn't given Premium Pay.</summary>
    public bool IsHolidayPayLeftOut => HolidayPayAmount > 0 && GrossPayAdjustmentGroups.All(g => g.Type != PayrollAdjustmentType.PremiumHoliday);

    /// <summary>The hours short of the schedule, whether or not they're deducted.</summary>
    public required decimal UndertimeHours { get; init; }

    public required decimal UndertimePayAmount { get; init; }

    /// <summary>Whether they're left out of the deductions: disregarded for the period, or the employee exempt.</summary>
    public required bool UndertimeWaived { get; init; }

    public required IReadOnlyList<PayrollAdjustmentGroup> GrossPayAdjustmentGroups { get; init; }

    public required IReadOnlyList<PayrollAdjustmentGroup> DeductionAdjustmentGroups { get; init; }

    public required decimal NetPayRoundingMultiple { get; init; }

    public decimal TotalGrossPay => ComputedGrossPay.Sum(line => line.Amount) + GrossPayAdjustmentGroups.Sum(g => g.Subtotal);

    public decimal TotalDeductions =>
        ComputedDeductions.Where(line => !line.Waived).Sum(line => line.Amount) + DeductionAdjustmentGroups.Sum(g => g.Subtotal);

    /// <summary>
    /// Gross less deductions, to the nearest <see cref="PayrollPolicy.NetPayRoundingMultiple"/>: the one figure it rounds, so
    /// the lines above it always add up to their totals.
    /// </summary>
    public decimal NetPay
    {
        get
        {
            var net = TotalGrossPay - TotalDeductions;
            return NetPayRoundingMultiple > 0 ? Math.Round(net / NetPayRoundingMultiple, 0, MidpointRounding.AwayFromZero) * NetPayRoundingMultiple : net;
        }
    }
}
