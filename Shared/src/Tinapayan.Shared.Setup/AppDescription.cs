namespace Tinapayan.Shared.Setup;

/// <summary>
/// An app as its setup installs it (the repository's docs/adr/0003): its names, its exes, its role in PostgreSQL and what
/// it runs as a Windows service on one of the shop's PCs, if anything. Each app's setup fills this in and hands it
/// over; nothing else here knows which app it's installing.
/// </summary>
public sealed record AppDescription
{
    /// <summary>The app's name: its folder in Program Files and ProgramData, its registry key, its setup's exe, its Apps &amp; features entry.</summary>
    public required string Name { get; init; }

    /// <summary>The colour its screens have, which its setup takes in a terminal with colour.</summary>
    public required (byte Red, byte Green, byte Blue) Accent { get; init; }

    /// <summary>What it's for, on its shortcuts.</summary>
    public required string About { get; init; }

    /// <summary>Its exe, in its folder, which also brings the database up to date (--update-database).</summary>
    public required string Exe { get; init; }

    /// <summary>The role it reaches PostgreSQL as, on every PC: its appsettings.json's, and Setup-Database.ps1's.</summary>
    public required string Role { get; init; }

    /// <summary>The database a first install offers: the one the shop's apps share, each in its section.</summary>
    public required string Database { get; init; }

    /// <summary>Its section of the database: the PostgreSQL schema its tables are in (the repository's docs/adr/0002).</summary>
    public required string Section { get; init; }

    /// <summary>
    /// The database it had to itself before the shop's apps shared one, whose data an install moves into the shared one
    /// (the repository's docs/adr/0004); null for an app that still has its own.
    /// </summary>
    public string? EarlierDatabase { get; init; }

    /// <summary>What its staff keep there, as setup says it when it asks for the database's name: "recipes and prices".</summary>
    public required string Keeps { get; init; }

    /// <summary>The upgrade code of the MSI that installed it before this setup did, whose place setup takes.</summary>
    public required string MsiUpgradeCode { get; init; }

    /// <summary>
    /// The folders in ProgramData (and keys in HKLM\Software) where setups from before this one kept the postgres password,
    /// each app's its own: read where the shop's one place hasn't it (<see cref="Windows.KeptPassword"/>).
    /// </summary>
    public IReadOnlyList<string> EarlierPasswordPlaces { get; init; } = [];

    /// <summary>What it runs as a Windows service, its API say, or null when it runs none.</summary>
    public ServiceDescription? Service { get; init; }

    /// <summary>Its read-only API, or null when its service is something else, or it has none.</summary>
    public ApiDescription? Api => Service as ApiDescription;
}

/// <summary>What an app runs as a Windows service on one of the shop's PCs.</summary>
public record ServiceDescription
{
    /// <summary>What it's called, after the app's name: "Recipe API", said as "the Recipe API".</summary>
    public required string Title { get; init; }

    /// <summary>Its Windows service.</summary>
    public required string ServiceName { get; init; }

    /// <summary>The port it listens on (TCP), and a test copy's.</summary>
    public required int Port { get; init; }

    public required int TestPort { get; init; }

    /// <summary>Its folder beside the app, and in the app's ProgramData.</summary>
    public required string Folder { get; init; }

    /// <summary>Its exe, in its folder.</summary>
    public required string Exe { get; init; }
}

/// <summary>An app's read-only API for the shop's other apps, a Windows service on the PC that holds the database.</summary>
public sealed record ApiDescription : ServiceDescription
{
    /// <summary>What it lets the shop's other apps read: "the recipes, prices and costs".</summary>
    public required string Serves { get; init; }

    /// <summary>The app whose settings take its key.</summary>
    public required string ReadBy { get; init; }

    /// <summary>Its settings file, in its data folder.</summary>
    public required string SettingsFile { get; init; }

    /// <summary>The settings' section that holds its key ("Key").</summary>
    public required string SettingsSection { get; init; }

    /// <summary>The field of its /status answer that says the app's version, which setup checks before it keeps an install.</summary>
    public string VersionField { get; init; } = "version";

    /// <summary>The role it reads the database as, which can't write.</summary>
    public required string ReaderRole { get; init; }

    /// <summary>The command line's switches for it: "recipe-api" for --recipe-api and --no-recipe-api.</summary>
    public required string Switch { get; init; }
}
