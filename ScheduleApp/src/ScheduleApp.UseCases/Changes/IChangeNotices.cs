namespace ScheduleApp.UseCases.Changes;

/// <summary>
/// What the app hears of ScheduleApp Server's changes (docs/adr/0005): every change another app (or this one) made, and the line
/// coming back after a break, when a screen reloads whatever it shows, since it may have missed something meanwhile.
/// Raised on whichever thread the connection hears it.
/// </summary>
public interface IChangeNotices
{
    event Action<ChangeArea, long>? Changed;

    event Action? Reconnected;
}
