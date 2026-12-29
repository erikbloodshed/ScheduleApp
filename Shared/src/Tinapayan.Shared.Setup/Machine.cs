namespace Tinapayan.Shared.Setup;

/// <summary>
/// What setup found on this PC before asking anything (the repository's docs/adr/0003): what's installed of the app and its
/// prerequisites, what an earlier setup or the MSI left in the registry, and what the Windows user installing has.
/// </summary>
public record Machine
{
    /// <summary>This setup's version, 1.0.&lt;commits&gt;.</summary>
    public string SetupVersion { get; init; } = "1.0.0";

    /// <summary>the app's version installed, by a setup or by the MSI alone, or null when it isn't installed.</summary>
    public string? InstalledVersion { get; init; }

    /// <summary>This setup is the one installed (its Apps &amp; features entry): run again, or from that entry's Modify.</summary>
    public bool SetupInstalled { get; init; }

    /// <summary>
    /// The product code of the app's MSI, where the installer from before this setup put it there: setup takes its
    /// place once, putting it back from Windows' copy of it if anything fails.
    /// </summary>
    public string? MsiProductCode { get; init; }

    /// <summary>The app's API's (or other service's) Windows service is on this PC, whatever installed it.</summary>
    public bool HasApi { get; init; }

    /// <summary>
    /// The app's API is set up: its settings hold a key and the role it reads as, and its pgpass.conf that role's
    /// password (the app's own script's, or setup's), so nothing is made again.
    /// </summary>
    public bool ApiConfigured { get; init; }

    /// <summary>The database installed for the app and the app's API (HKLM\Software\&lt;app&gt;, DatabaseName), if any.</summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// The PC whose database the app installed here opens (HKLM\Software\&lt;app&gt;, DatabaseServer), or null when it's this
    /// one's own.
    /// </summary>
    public string? DatabaseServer { get; init; }

    /// <summary>PostgreSQL on this PC lets the app in from the shop's other PCs (<see cref="NetworkAccessRules"/>).</summary>
    public bool LetsOtherPcsIn { get; init; }

    /// <summary>
    /// It does so by the line the app's script wrote before setup did it (<see cref="NetworkAccessRules.LetsInByScript"/>),
    /// which names the database the app had to itself: an update lets them into the one it has now.
    /// </summary>
    public bool LetsOtherPcsInByScript { get; init; }

    /// <summary>This PC's name, as the shop's other PCs reach it.</summary>
    public string Name { get; init; } = Environment.MachineName;

    /// <summary>What else it's reached by: its full name on the network, and its addresses.</summary>
    public IReadOnlyCollection<string> OtherNames { get; init; } = [];

    /// <summary>
    /// The Windows user installing has the app's role's password in their own pgpass.conf (Setup-Database.ps1's,
    /// or an earlier setup's): the app opens as them, and setup brings the database up to date as them.
    /// </summary>
    public bool RolePasswordKnown { get; init; }

    /// <summary>The postgres account's password is kept on this PC (PostgresPasswordKept), by an earlier setup.</summary>
    public bool PostgresPasswordKept { get; init; }

    /// <summary>PostgreSQL 19's folder, or null when it isn't installed.</summary>
    public string? PostgresFolder { get; init; }

    /// <summary>
    /// The folder of PostgreSQL 19's command-line tools (psql, pg_dump), which a PC that opens another's database has without
    /// the server, or null when they aren't installed.
    /// </summary>
    public string? PostgresToolsFolder { get; init; }

    /// <summary>The port PostgreSQL 19 listens on (<see cref="PostgresPortRules.ListeningPort"/>), or null when it can't be told.</summary>
    public int? PostgresPort { get; init; }

    /// <summary>PostgreSQL 19 isn't installed, but a data folder an uninstall left is: its old password still holds.</summary>
    public bool PostgresDataLeft { get; init; }

    public bool DotNetRuntime { get; init; }

    public bool AspNetCoreRuntime { get; init; }

    public bool WebView2 { get; init; }

    public bool PostgresInstalled => PostgresFolder is { Length: > 0 };

    /// <summary>How the version installed compares with this setup's: below 0 older, 0 the same, above 0 newer.</summary>
    public int InstalledComparedWithSetup() =>
        InstalledVersion is { } installed && Version.TryParse(installed, out var mine) && Version.TryParse(SetupVersion, out var setup)
            ? mine.CompareTo(setup)
            : -1;
}
