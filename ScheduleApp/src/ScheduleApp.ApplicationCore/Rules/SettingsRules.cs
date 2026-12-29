using ScheduleApp.Domain.Entities;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>The settings every PC shares, as they're kept.</summary>
public static class SettingsRules
{
    private const int MinutesInADay = 24 * 60;

    public static void Normalize(AttendancePolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policy.ClockInBufferBefore = Hours(policy.ClockInBufferBefore, "the clock-in buffer before the time in");
        policy.ClockInBufferAfter = Hours(policy.ClockInBufferAfter, "the clock-in buffer after the time in");
        policy.ClockOutBufferBefore = Hours(policy.ClockOutBufferBefore, "the clock-out buffer before the time out");
        policy.ClockOutBufferAfter = Hours(policy.ClockOutBufferAfter, "the clock-out buffer after the time out");
        policy.FlexibleSegmentClockInBuffer = Hours(policy.FlexibleSegmentClockInBuffer, "a split shift window's clock-in buffer");
        policy.FlexibleSegmentClockOutBuffer = Hours(policy.FlexibleSegmentClockOutBuffer, "a split shift window's clock-out buffer");
        policy.FlexibleMinimumBreakGap = Hours(policy.FlexibleMinimumBreakGap, "the shortest break");
        policy.FlexibleOvernightMaxHours = Hours(policy.FlexibleOvernightMaxHours, "a flexible day's overnight reach");
        policy.ClockOutGracePeriod = Hours(policy.ClockOutGracePeriod, "the clock-out grace period");
        policy.DuplicatePunchMinutes = Minutes(policy.DuplicatePunchMinutes, "the duplicate punch window");
        policy.LateInEarlyOutGraceMinutes = Minutes(policy.LateInEarlyOutGraceMinutes, "the late in and early out grace period");
        policy.DefaultWorkTimeHours = NumberRules.Positive(policy.DefaultWorkTimeHours, "the default work time", NumberRules.HoursInADay);
    }

    public static void Normalize(PayrollPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policy.StandardHoursPerDay = NumberRules.Positive(policy.StandardHoursPerDay, "the standard hours per day", NumberRules.HoursInADay);
        policy.OvertimeRatePercentage = NumberRules.NotNegative(policy.OvertimeRatePercentage, "the overtime premium");
        policy.NightDiffRatePercentage = NumberRules.NotNegative(policy.NightDiffRatePercentage, "the night differential");
        policy.RestDayPremiumPercentage = NumberRules.NotNegative(policy.RestDayPremiumPercentage, "the rest day premium");
        policy.RestDayOvertimeRatePercentage = NumberRules.NotNegative(policy.RestDayOvertimeRatePercentage, "the rest day and holiday overtime premium");
        policy.HolidayPremiumPercentage = NumberRules.NotNegative(policy.HolidayPremiumPercentage, "the regular holiday premium");
        policy.SpecialDayPremiumPercentage = NumberRules.NotNegative(policy.SpecialDayPremiumPercentage, "the special day premium");
        policy.SpecialDayOnRestDayPremiumPercentage = NumberRules.NotNegative(policy.SpecialDayOnRestDayPremiumPercentage, "the premium of a special day on a rest day");
        policy.NetPayRoundingMultiple = NumberRules.Positive(policy.NetPayRoundingMultiple, "the net pay rounding");
        policy.CompanyName = TextRules.Required(policy.CompanyName, PayrollPolicy.CompanyNameMaxLength, "the company's name to print on the payslips");
    }

    public static void Normalize(PunchClockSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Address = TextRules.Optional(settings.Address, PunchClockSettings.AddressMaxLength, "the punch clock's address") ?? string.Empty;
        if (settings.Port is <= 0 or > ushort.MaxValue)
        {
            throw new BusinessRuleException($"The punch clock's port is a number from 1 to {ushort.MaxValue}.");
        }

        if (settings.CommKey < 0)
        {
            throw new BusinessRuleException("The comm key is a whole number, 0 for none.");
        }
    }

    private static decimal Hours(decimal hours, string what) => NumberRules.NotNegative(hours, what, NumberRules.HoursInADay);

    private static decimal Minutes(decimal minutes, string what) => NumberRules.NotNegative(minutes, what, MinutesInADay);
}
