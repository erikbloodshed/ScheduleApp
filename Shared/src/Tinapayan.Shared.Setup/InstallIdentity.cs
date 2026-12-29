namespace Tinapayan.Shared.Setup;

/// <summary>
/// Every name an install of an app takes on a PC (the repository's docs/adr/0003): its folders, registry key, Apps &amp;
/// features entry, its API's service and firewall rule, the database it installs by default, and setup's own journal and
/// task. <see cref="Shop"/> is the one the shop's PCs have; <see cref="ForTest"/> is a test copy a developer installs
/// beside it, which can't touch it. The PostgreSQL install and its kept postgres password are the PC's, whichever install
/// uses them, and so are the shop's backups folder and the Windows user's own pgpass.conf, which the app reads wherever
/// it's installed.
/// </summary>
public sealed record InstallIdentity
{
    private InstallIdentity(AppDescription app, string? test)
    {
        App = app;
        Test = test;
        Name = test is null ? app.Name : $"{app.Name}-{test}";
        DisplayName = test is null ? app.Name : $"{app.Name} ({test})";
        ServiceName = app.Service is { } service ? service.ServiceName + test : "";
        Port = (test is null ? app.Service?.Port : app.Service?.TestPort) ?? 0;
        Database = test is null ? app.Database : $"{(app.EarlierDatabase is null ? app.Role : app.Database)}_setup{test.ToLowerInvariant()}";
        EarlierDatabase = app.EarlierDatabase is null || test is null ? app.EarlierDatabase : $"{app.Role}_setup{test.ToLowerInvariant()}";
        ReaderRole = app.Api is null ? "" : test is null ? app.Api.ReaderRole : $"{app.Api.ReaderRole}_{test.ToLowerInvariant()}";
    }

    /// <summary>The shop's install: Program Files\&lt;app&gt;.</summary>
    public static InstallIdentity Shop(AppDescription app) => new(app, null);

    /// <summary>
    /// A test copy, named <paramref name="name"/> (letters and digits): Program Files\&lt;app&gt;-Test, its API's service
    /// and reader role of its own on the test port, and the database tinapayan_setuptest.
    /// </summary>
    public static InstallIdentity ForTest(AppDescription app, string name) =>
        name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit)
            ? throw new ArgumentException("A test copy's name is letters and digits, at most 20.", nameof(name))
            : new InstallIdentity(app, name);

    public AppDescription App { get; }

    /// <summary>The test copy's name, or null for the shop's.</summary>
    public string? Test { get; }

    public bool IsShop => Test is null;

    public string AppName => App.Name;

    /// <summary>What the app's API is called ("Recipe API"); empty for an app with none, of which nothing is said.</summary>
    public string ApiTitle => App.Api?.Title ?? "";

    /// <summary>The app has an API for setup to offer.</summary>
    public bool OffersApi => App.Api is not null;

    /// <summary>The folder and key name: the app's, or &lt;app&gt;-Test.</summary>
    public string Name { get; }

    /// <summary>The name in Apps &amp; features and on the shortcuts.</summary>
    public string DisplayName { get; }

    /// <summary>The app's Windows service: its API's, say.</summary>
    public string ServiceName { get; }

    /// <summary>Its service's port (TCP).</summary>
    public int Port { get; }

    /// <summary>The database a first install gives the app, unless another is chosen: the one the shop's apps share.</summary>
    public string Database { get; }

    /// <summary>The database the app had to itself before, which its data is moved from, or null when it still has its own.</summary>
    public string? EarlierDatabase { get; }

    /// <summary>Whether <paramref name="database"/> is the one the shop's apps share, each in its section: nothing done to the whole of it is this app's to do.</summary>
    public bool IsShared(string database) => EarlierDatabase is not null && database == Database;

    /// <summary>
    /// The role the API reads the database as: setup gives it a new password as it sets the API up, so a test copy has one
    /// of its own, and the shop's API keeps signing in.
    /// </summary>
    public string ReaderRole { get; }

    public string InstallFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);

    /// <summary>The new version, beside the installed one until it's swapped in.</summary>
    public string StagedFolder => InstallFolder + ".new";

    /// <summary>The installed version, set aside while the new one is swapped in, until the install is done.</summary>
    public string AsideFolder => InstallFolder + ".rollback";

    public string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);

    /// <summary>The service's settings (an API's key, the role it reads as) and its role's password.</summary>
    public string ServiceDataFolder => Path.Combine(DataRoot, App.Service?.Folder ?? "");

    /// <summary>Setup's own: its journal, its rollback folder, its logs and its copy of itself.</summary>
    public string SetupFolder => Path.Combine(DataRoot, "Setup");

    public string JournalFile => Path.Combine(SetupFolder, "journal.jsonl");

    public string RollbackFolder => Path.Combine(SetupFolder, "Rollback");

    public string LogsFolder => Path.Combine(SetupFolder, "Logs");

    /// <summary>HKEY_LOCAL_MACHINE's key for the install's settings: the database's name, and the like.</summary>
    public string RegistryKey => $@"Software\{Name}";

    public string UninstallKey => $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{Name}";

    /// <summary>The value in the install's Apps &amp; features entry that says this setup made it.</summary>
    public string SetupMarker => $"{AppName}Setup";

    /// <summary>The service's firewall rule, named as the MSI named it.</summary>
    public string FirewallRule => $"{DisplayName} {App.Service?.Title}";

    /// <summary>The firewall rule for PostgreSQL's port, one for all of the shop's apps let in from its other PCs.</summary>
    /// <summary>The rule the app's Setup-Network.ps1 made for the same port before setup did it.</summary>
    public string EarlierDatabaseFirewallRule => $"{DisplayName} database (PostgreSQL)";

    public string DatabaseFirewallRule => IsShop ? "Tinapayan PostgreSQL" : $"Tinapayan PostgreSQL ({Test})";

    /// <summary>The task that rolls an unfinished install back as Windows starts, as SYSTEM.</summary>
    public string RecoveryTask => $"{Name} setup recovery";

    /// <summary>Held while setup runs, so a second setup waits rather than both changing the PC.</summary>
    public string MutexName => $@"Global\{Name}-Setup";

    /// <summary>The app's setup: &lt;app&gt;-Setup.exe.</summary>
    public string SetupExe => $"{AppName}-Setup.exe";

    /// <summary>The app's executable once installed.</summary>
    public string AppExe => Path.Combine(InstallFolder, App.Exe);

    /// <summary>The service's executable once installed.</summary>
    public string ServiceExe => Path.Combine(InstallFolder, App.Service?.Folder ?? "", App.Service?.Exe ?? "");
}
