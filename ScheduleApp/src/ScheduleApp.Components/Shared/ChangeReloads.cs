using System.Reactive.Disposables;
using Tinapayan.Shared.Components.Controls;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Components.Shared;

/// <summary>
/// A page that shows what other PCs change: while it's up it loads again after a change to any of <see cref="ReloadsOn"/>, made
/// on any PC (docs/adr/0005).
/// </summary>
public interface IReloadsOnChanges
{
    IReadOnlyCollection<ChangeArea> ReloadsOn { get; }
}

/// <summary>
/// Tells such a page to load again as the server says a change was made. The line coming back after a break loads it again too,
/// as it may have missed one.
/// <para>
/// One save tells of each thing it changed: a transfer of 20 items sends 22 changes. The page waits <see cref="Gathering"/> from
/// the first, then loads once for all that came meanwhile; one that comes later, or while it loads, loads it again (ScreenBase).
/// </para>
/// </summary>
public sealed class ChangeReloads(IChangeNotices notices, TimeProvider clock) : IScreenReloads
{
    /// <summary>How long a page waits for the rest of a save's changes: longer than they take to come, too short to notice.</summary>
    public static readonly TimeSpan Gathering = TimeSpan.FromMilliseconds(200);

    public IDisposable Watch(object screen, Action reload)
    {
        if (screen is not IReloadsOnChanges { ReloadsOn: { Count: > 0 } areas })
        {
            return Disposable.Empty;
        }

        // Set by the first change, on whichever thread it comes; let go of before the load, so a change during it isn't missed.
        var waiting = 0;
        var timer = clock.CreateTimer(
            _ =>
            {
                Interlocked.Exchange(ref waiting, 0);
                reload();
            },
            null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        notices.Changed += OnChanged;
        notices.Reconnected += LoadSoon;
        return Disposable.Create(() =>
        {
            notices.Changed -= OnChanged;
            notices.Reconnected -= LoadSoon;
            timer.Dispose();
        });

        void OnChanged(ChangeArea area, long id)
        {
            if (areas.Contains(area))
            {
                LoadSoon();
            }
        }

        void LoadSoon()
        {
            if (Interlocked.Exchange(ref waiting, 1) == 0)
            {
                timer.Change(Gathering, Timeout.InfiniteTimeSpan);
            }
        }
    }
}
