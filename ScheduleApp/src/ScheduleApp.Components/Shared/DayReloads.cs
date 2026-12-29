using Tinapayan.Shared.Components.Controls;

namespace ScheduleApp.Components.Shared;

/// <summary>
/// Tells a page that shows what other PCs change (<see cref="IReloadsOnChanges"/>) to load again once the day has changed, so an
/// untouched new form on it takes the new day's date (RecordScreenState.KeepNewFormCurrent). The day is looked at each minute
/// rather than waited for: a PC asleep at midnight sees it within a minute of waking.
/// </summary>
public sealed class DayReloads(TimeProvider clock) : IScreenReloads
{
    /// <summary>How often the day is looked at.</summary>
    public static readonly TimeSpan LookEvery = TimeSpan.FromMinutes(1);

    public IDisposable Watch(object screen, Action reload)
    {
        if (screen is not IReloadsOnChanges { ReloadsOn.Count: > 0 })
        {
            return System.Reactive.Disposables.Disposable.Empty;
        }

        var shown = Today();
        return clock.CreateTimer(
            _ =>
            {
                var today = Today();
                if (today != shown)
                {
                    shown = today;
                    reload();
                }
            },
            null, LookEvery, LookEvery);
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
}
