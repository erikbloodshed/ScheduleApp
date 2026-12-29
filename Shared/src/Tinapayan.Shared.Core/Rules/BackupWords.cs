namespace Tinapayan.Shared.Core.Rules;

/// <summary>What an app says of a backup or a database that isn't its own, or is from a later version of it.</summary>
/// <param name="App">The app's name, as the staff know it.</param>
public sealed record BackupWords(string App)
{
    /// <summary>A backup that restored but holds no record of the app's updates: it isn't the app's data.</summary>
    public string ProvedNotThisAppsText { get; } = $"It restored, but it holds none of {App}'s data.";

    public string NotThisAppsText { get; } = $"That backup isn't of {App}'s data, so it wasn't restored. Nothing has changed.";

    public string LaterVersionText { get; } =
        $"That backup was made by a later version of {App}, so this version can't use it. Nothing has changed: update the app, then restore it.";

    /// <summary>The app's own database has an update this copy doesn't know: another PC's newer copy updated it.</summary>
    public string DatabaseFromLaterVersionText { get; } =
        $"The database has been updated by a newer version of {App} than this one, so this copy can't open it. Nothing was changed: install the newer version on this PC.";

    /// <summary>The database the app is set to use has tables but none of the app's updates: someone else's.</summary>
    public string DatabaseNotThisAppsText { get; } =
        $"The database the app is set to use isn't {App}'s, so the app left it alone. Check the database named in the app's settings.";
}

/// <summary>
/// The oldest update (migration) a database must have already for this version to bring it up to date, as one without it
/// holds data that only an update since retired carried over, and what's said of one that hasn't it.
/// </summary>
/// <param name="BackupText">What's said of a backup too old to restore.</param>
/// <param name="DatabaseText">What's said of the app's own database, too old to open.</param>
public sealed record OldestUpdatable(string Update, string BackupText, string DatabaseText);
