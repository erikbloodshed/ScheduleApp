using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Presentation.Settings;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>Settings → Attendance: how punches are matched to a schedule, and what counts from them.</summary>
public sealed class AttendanceSettingsState(ISettingsEditor settings, ILogger logger) : SettingsFormState(logger)
{
    public AttendancePolicy Policy { get; private set => RaiseAndSetIfChanged(ref field, value); } = new();

    protected override object Fields =>
        ((Policy.ClockInBufferBefore, Policy.ClockInBufferAfter, Policy.ClockOutBufferBefore, Policy.ClockOutBufferAfter),
         (Policy.FlexibleSegmentClockInBuffer, Policy.FlexibleSegmentClockOutBuffer, Policy.FlexibleMinimumBreakGap, Policy.DuplicatePunchMinutes, Policy.FlexibleOvernightMaxHours),
         (Policy.ClockOutGracePeriod, Policy.LateInEarlyOutGraceMinutes, Policy.CapEarlyClockIn, Policy.StrictOvertimeFromShiftEnd),
         (Policy.NightDiffStart, Policy.NightDiffEnd, Policy.UseExcelFormula, Policy.DefaultWorkTimeHours));

    protected override async Task ReadAsync() => Policy = await settings.GetAttendanceAsync(CancellationToken.None);

    // When it was saved goes with the next Save, which another PC's Save in between has refused.
    protected override async Task WriteAsync()
    {
        await settings.SaveAttendanceAsync(Policy, CancellationToken.None);
        Policy.UpdatedAt = (await settings.GetAttendanceAsync(CancellationToken.None)).UpdatedAt;
        SuccessMessage = "Attendance settings saved.";
    }
}

/// <summary>Settings → Payroll: what hours are worth.</summary>
public sealed class PayrollSettingsState(ISettingsEditor settings, ILogger logger) : SettingsFormState(logger)
{
    public PayrollPolicy Policy { get; private set => RaiseAndSetIfChanged(ref field, value); } = new();

    protected override object Fields =>
        ((Policy.StandardHoursPerDay, Policy.OvertimeRatePercentage, Policy.NightDiffRatePercentage, Policy.RestDayPremiumPercentage),
         (Policy.RestDayOvertimeRatePercentage, Policy.HolidayPremiumPercentage, Policy.SpecialDayPremiumPercentage, Policy.SpecialDayOnRestDayPremiumPercentage),
         (Policy.NetPayRoundingMultiple, Policy.CompanyName));

    protected override async Task ReadAsync() => Policy = await settings.GetPayrollAsync(CancellationToken.None);

    protected override async Task WriteAsync()
    {
        await settings.SavePayrollAsync(Policy, CancellationToken.None);
        Policy.UpdatedAt = (await settings.GetPayrollAsync(CancellationToken.None)).UpdatedAt;
        SuccessMessage = "Payroll settings saved.";
    }
}

/// <summary>Settings → Punch Clock: the clock the server fetches punches from, for one that doesn't send its own.</summary>
public sealed class PunchClockSettingsState(ISettingsEditor settings, ILogger logger) : SettingsFormState(logger)
{
    public PunchClockSettings Clock { get; private set => RaiseAndSetIfChanged(ref field, value); } = new();

    protected override object Fields => (Clock.Address, Clock.Port, Clock.CommKey, Clock.Transport);

    protected override async Task ReadAsync() => Clock = await settings.GetPunchClockAsync(CancellationToken.None);

    protected override async Task WriteAsync()
    {
        await settings.SavePunchClockAsync(Clock, CancellationToken.None);
        Clock.UpdatedAt = (await settings.GetPunchClockAsync(CancellationToken.None)).UpdatedAt;
        SuccessMessage = "Punch clock saved.";
    }
}
