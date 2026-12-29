namespace Tinapayan.Shared.Setup.All;

/// <summary>An app on this PC beside the setup carried for it.</summary>
internal enum AppState
{
    NotInstalled,
    Older,
    Same,

    /// <summary>A newer one is installed than this setup has: left alone.</summary>
    Newer,
}

/// <summary>An app's setup, and the version of the app installed on this PC, if any.</summary>
internal sealed record AppHere(AppSetup Setup, string? Installed)
{
    public string Name => Setup.App.Name;

    public AppState State => Installed is null ? AppState.NotInstalled
        : new Machine { SetupVersion = Setup.Version, InstalledVersion = Installed }.InstalledComparedWithSetup() switch
        {
            < 0 => AppState.Older,
            0 => AppState.Same,
            _ => AppState.Newer,
        };

    /// <summary>What's installed of it, as it's said.</summary>
    public string Said => State switch
    {
        AppState.NotInstalled => "not installed",
        AppState.Older => $"{Installed}, this setup has {Setup.Version}",
        AppState.Same => $"{Installed}, up to date",
        _ => $"{Installed}, newer than this setup's {Setup.Version}: left alone",
    };

    /// <summary>What its setup does here, as it's chosen from and confirmed.</summary>
    public string Doing => State switch
    {
        AppState.NotInstalled => $"Install {Name} {Setup.Version} ({Setup.App.About})",
        AppState.Older => $"Update {Name} from {Installed} to {Setup.Version}",
        _ => $"Change or repair {Name} {Setup.Version}",
    };
}

/// <summary>How an app's setup ended, from its exit code.</summary>
internal sealed record AppOutcome(AppHere App, int Code)
{
    // Ctrl+C while a setup asks ends it at once, with nothing of the app's changed yet.
    private const int StoppedByCtrlC = unchecked((int)0xC000013A);

    public bool Done => Code is ExitCodes.Success or ExitCodes.RestartNeeded;

    public bool Cancelled => Code is ExitCodes.Cancelled or StoppedByCtrlC;

    public string Said => Done
        ? App.State switch
        {
            AppState.NotInstalled => $"{App.Setup.Version} installed",
            AppState.Older => $"updated to {App.Setup.Version}",
            _ => "done",
        }
        : Cancelled ? "cancelled" : "failed";
}

/// <summary>
/// What the setup of all the apps decides (the repository's docs/adr/0012), without the terminal: which it offers and which
/// it has chosen to begin with, when it asks where the data is, what each app's own setup is told, and one exit code for them all.
/// </summary>
internal sealed class AllAppsFlow(IReadOnlyList<AppHere> apps)
{
    public IReadOnlyList<AppHere> Apps { get; } = apps;

    public IReadOnlyList<AppHere> Offered { get; } = [.. apps.Where(app => app.State != AppState.Newer)];

    /// <summary>
    /// Chosen to begin with: on a PC with none of the apps, all of them; on one with some, those to update, as each of the
    /// shop's PCs has the apps of its own department.
    /// </summary>
    public IReadOnlyList<AppHere> ChosenFirst { get; } =
        apps.All(app => app.State == AppState.NotInstalled) ? apps : [.. apps.Where(app => app.State == AppState.Older)];

    /// <summary>The apps named on the command line, in the order they're installed; what's wrong with them, if anything.</summary>
    public string? Named(IReadOnlyList<string> names, out IReadOnlyList<AppHere> chosen)
    {
        chosen = [.. Apps.Where(app => names.Contains(app.Name, StringComparer.OrdinalIgnoreCase))];
        return names.FirstOrDefault(name => !Apps.Any(app => string.Equals(app.Name, name, StringComparison.OrdinalIgnoreCase))) is { } unknown
                ? $"\"{unknown}\" isn't one of the apps: {string.Join(", ", Apps.Select(app => app.Name))}."
            : chosen.FirstOrDefault(app => app.State == AppState.Newer) is { } newer
                ? $"{newer.Name} {newer.Installed} is installed on this PC, newer than this setup's {newer.Setup.Version}: leave it out."
            : null;
    }

    /// <summary>Where the data is, is asked once, for the apps new to this PC: the others know.</summary>
    public static bool AsksPlace(IReadOnlyList<AppHere> chosen) => chosen.Any(app => app.State == AppState.NotInstalled);

    /// <summary>What an app's own setup is run with.</summary>
    public static IReadOnlyList<string> Arguments(AppHere app, DataPlace? place, AllAppsOptions options) =>
    [
        "--one-of-several",
        .. app.State == AppState.NotInstalled && place is not null ? app.Setup.App.Switches(place) : [],
        .. options.Yes ? ["--yes"] : Array.Empty<string>(),
        .. options.PostgresPassword is { } password ? ["--postgres-password", password] : Array.Empty<string>(),
        .. options.TestInstance is { } test ? ["--test-instance", test] : Array.Empty<string>(),
    ];

    /// <summary>One exit code for them all: the worst of theirs.</summary>
    public static int ExitCode(IReadOnlyList<AppOutcome> outcomes) =>
        outcomes.Any(outcome => !outcome.Done && !outcome.Cancelled) ? ExitCodes.Failed
        : outcomes.Any(outcome => outcome.Cancelled) ? ExitCodes.Cancelled
        : outcomes.Any(outcome => outcome.Code == ExitCodes.RestartNeeded) ? ExitCodes.RestartNeeded
        : ExitCodes.Success;
}
