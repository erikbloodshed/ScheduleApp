using Tinapayan.Shared.Presentation.Screens;

namespace ScheduleApp.Presentation.Shared;

/// <summary>The period a report or a payroll is for: the half month a pay is for to start with, and by steps of one.</summary>
public sealed class PeriodPart : ObservableState
{
    public PeriodPart(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        (From, To) = HalfMonthOf(DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        PreviousCommand = ScreenCommand.Of(() => Set(HalfMonthOf(HalfMonthOf(From).From.AddDays(-1))));
        NextCommand = ScreenCommand.Of(() => Set(HalfMonthOf(HalfMonthOf(From).To.AddDays(1))));
    }

    /// <summary>Raised once either end has changed, or both.</summary>
    public event Action? Changed;

    public ScreenCommand PreviousCommand { get; }

    public ScreenCommand NextCommand { get; }

    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    /// <summary>A first day after the last takes the last along with it, and the other way round.</summary>
    public void SetFrom(DateOnly from) => Set((from, To < from ? from : To));

    /// <inheritdoc cref="SetFrom"/>
    public void SetTo(DateOnly to) => Set((From > to ? to : From, to));

    public void Set((DateOnly From, DateOnly To) period)
    {
        if (period == (From, To))
        {
            return;
        }

        (From, To) = period;
        RaisePropertyChanged(nameof(From));
        Changed?.Invoke();
    }

    /// <summary>The 1st to the 15th, or the 16th to the month's end.</summary>
    public static (DateOnly From, DateOnly To) HalfMonthOf(DateOnly date) => date.Day < 16
        ? (new(date.Year, date.Month, 1), new(date.Year, date.Month, 15))
        : (new(date.Year, date.Month, 16), new DateOnly(date.Year, date.Month, 1).AddMonths(1).AddDays(-1));
}
