namespace ScheduleApp.Domain.Entities;

/// <summary>
/// What hours are worth (Settings → Payroll; docs/payroll-policy.md): one row at most (<see cref="SingletonId"/>), for every PC; no
/// row reads as these defaults. Every premium is what's paid on top: 0.25 is time and a quarter.
/// </summary>
public sealed class PayrollPolicy
{
    public const int SingletonId = 1;
    public const int CompanyNameMaxLength = 200;

    public int Id { get; set; } = SingletonId;

    /// <summary>A day's hours: a daily rate over them is the hourly rate, and a rest day's hours past them are its overtime.</summary>
    public decimal StandardHoursPerDay { get; set; } = 8m;

    /// <summary>Overtime's premium. A day's own wins, and a day may have none.</summary>
    public decimal OvertimeRatePercentage { get; set; } = 0.25m;

    /// <summary>The night differential. A day's own wins.</summary>
    public decimal NightDiffRatePercentage { get; set; } = 0.10m;

    /// <summary>The premium for a rest day worked: 130% by law. An employee's own wins.</summary>
    public decimal RestDayPremiumPercentage { get; set; } = 0.30m;

    /// <summary>
    /// The premium for a rest day's hours past <see cref="StandardHoursPerDay"/>, and for a holiday's overtime, on that day's
    /// rate and not beside it: 1.30 × 1.30 = 169% by law, never 160%, and 2.00 × 1.30 = 260% on a regular holiday.
    /// </summary>
    public decimal RestDayOvertimeRatePercentage { get; set; } = 0.30m;

    /// <summary>The premium for a regular holiday worked: 1.00 pays the day twice, as the law has it. An employee's own wins.</summary>
    public decimal HolidayPremiumPercentage { get; set; } = 1.00m;

    /// <summary>The premium for a special non-working day worked: 130% by law.</summary>
    public decimal SpecialDayPremiumPercentage { get; set; } = 0.30m;

    /// <summary>
    /// The premium for a special non-working day worked that's the employee's rest day too: 150% by law, a figure of its own and
    /// not the two premiums together.
    /// </summary>
    public decimal SpecialDayOnRestDayPremiumPercentage { get; set; } = 0.50m;

    /// <summary>What net pay is rounded to the nearest multiple of: 0.01 leaves it be, and so does 0 or less.</summary>
    public decimal NetPayRoundingMultiple { get; set; } = 0.01m;

    /// <summary>The company's name, as the payslips have it.</summary>
    public string CompanyName { get; set; } = string.Empty;

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }
}
