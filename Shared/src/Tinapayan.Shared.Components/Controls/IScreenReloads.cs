namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// What tells the screen showing to read what it shows again, besides its being opened: an app that has such news (a sync from
/// another app, another PC's change) registers one for the page. <see cref="ScreenBase{TState}"/> asks each to watch while it's up.
/// </summary>
public interface IScreenReloads
{
    /// <summary>Calls <paramref name="reload"/>, on any thread, whenever <paramref name="screen"/> (the page's component) should load again, until what's returned is disposed. Called while such a load runs, however often, the screen loads once more after it.</summary>
    IDisposable Watch(object screen, Action reload);
}

/// <summary>An app's Settings dialog, which opens over the screens: they load again as it closes. An app whose Settings is a screen of its own has none.</summary>
public interface ISettingsDialog
{
    /// <summary>Whether it's open over the screen.</summary>
    bool IsOpen { get; }

    /// <summary>Raised when the dialog opens, closes or shows another page.</summary>
    event Action? Changed;

    /// <summary>Runs <paramref name="load"/> each time the dialog has closed, until what's returned is disposed.</summary>
    IDisposable OnClosed(Func<Task> load);
}
