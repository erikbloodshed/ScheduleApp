namespace Tinapayan.Shared.Setup;

/// <summary>What setup does to the PC, chosen as it asks or given on its command line.</summary>
public enum SetupAction
{
    /// <summary>A first install.</summary>
    Install,

    /// <summary>A newer the app over the one installed, its database and API kept.</summary>
    Update,

    /// <summary>The PC runs the app's API too, for the shop's other apps.</summary>
    AddApi,

    /// <summary>The app's API is taken off the PC; the app and its database stay.</summary>
    RemoveApi,

    /// <summary>Every file of the app put back as installed.</summary>
    Repair,

    Uninstall,

    /// <summary>The shop's other PCs let open the app's data in this PC's database, over the shop's network.</summary>
    LetOtherPcsIn,

    /// <summary>They're let in no more.</summary>
    KeepOtherPcsOut,
}

/// <summary>What an install is to have, as it's chosen, for what it needs.</summary>
/// <param name="Api">This PC runs the app's API.</param>
/// <param name="MakesSection"><see cref="SetupPlanRules.MakesSection"/>: the database, or the app's section of it, is to be made.</param>
/// <param name="OtherPc">The database is another PC's.</param>
/// <param name="ChangesOtherPcs">This PC's is to be opened to the shop's other PCs, or closed to them.</param>
public sealed record SetupWants(bool Api, bool MakesSection, bool OtherPc = false, bool ChangesOtherPcs = false);

/// <summary>Where the postgres account's password comes from (the repository's docs/adr/0003).</summary>
public enum PasswordSource
{
    /// <summary>None is needed: PostgreSQL is set up for the app, as this Windows user, and for the app's API if it's wanted.</summary>
    None,

    /// <summary>The one kept on this PC, by an earlier setup; also for PostgreSQL installed again.</summary>
    Kept,

    /// <summary>PostgreSQL isn't installed: setup makes the password, keeps it, then installs PostgreSQL with it.</summary>
    Generate,

    /// <summary>PostgreSQL was installed by someone else: asked once, checked against it, then kept.</summary>
    Ask,

    /// <summary>
    /// PostgreSQL 19 was uninstalled but its data folder left, which keeps the password it had: asked, and checked only
    /// once PostgreSQL is installed again on that folder.
    /// </summary>
    AskUnchecked,
}

/// <summary>What the PC lacks for the app (and the app's API, if it's wanted), and where PostgreSQL's password comes from.</summary>
public sealed record SetupNeeds(
    bool WebView2,
    bool DotNetRuntime,
    bool AspNetCoreRuntime,
    bool PostgreSql,
    PasswordSource Password)
{
    /// <summary>PostgreSQL's command-line tools are missing, on a PC that opens another's database and needs no server.</summary>
    public bool PostgreSqlTools { get; init; }

    /// <summary>Whether setup asks for the password.</summary>
    public bool AsksPassword => Password is PasswordSource.Ask or PasswordSource.AskUnchecked;

    /// <summary>The prerequisites missing, in the order they're installed.</summary>
    public IReadOnlyList<string> Prerequisites =>
    [
        .. WebView2 ? [SetupPackages.WebView2] : Array.Empty<string>(),
        .. DotNetRuntime ? [SetupPackages.DotNetRuntime] : Array.Empty<string>(),
        .. AspNetCoreRuntime ? [SetupPackages.AspNetCoreRuntime] : Array.Empty<string>(),
        .. PostgreSql ? [SetupPackages.PostgreSql] : Array.Empty<string>(),
        .. PostgreSqlTools ? [SetupPackages.PostgreSqlTools] : Array.Empty<string>(),
    ];
}

/// <summary>
/// What setup does, from what the PC has and what was chosen (the repository's docs/adr/0003): the prerequisites it installs, what it sets
/// up in PostgreSQL, and whether the postgres password is asked, made or kept.
/// </summary>
public static class SetupPlanRules
{
    /// <summary>
    /// What the PC lacks to run the app as <paramref name="wants"/> has it, and where postgres's password comes from for
    /// <paramref name="action"/>: nowhere on a PC that opens another's database, which makes nothing in it, unless its own is closed to the shop's other PCs.
    /// </summary>
    public static SetupNeeds Needs(Machine machine, SetupAction action, SetupWants wants) => new(
        WebView2: !machine.WebView2,
        DotNetRuntime: !machine.DotNetRuntime,
        AspNetCoreRuntime: wants.Api && !machine.AspNetCoreRuntime,
        PostgreSql: !wants.OtherPc && !machine.PostgresInstalled,
        Password: wants is { OtherPc: true, ChangesOtherPcs: false } ? PasswordSource.None : PasswordFor(machine, action, wants))
    {
        PostgreSqlTools = wants.OtherPc && machine.PostgresToolsFolder is null,
    };

    /// <summary>
    /// The database and the app's section in it are to be made, as postgres (the repository's docs/adr/0004): on a first
    /// install, on an update that moves the app into the database the shop's apps share, or with PostgreSQL installed again.
    /// An app that still has a database of its own makes that itself, as it opens.
    /// </summary>
    public static bool MakesSection(Machine machine, SetupAction action, InstallIdentity identity, string database) =>
        identity.EarlierDatabase is not null
        && action switch
        {
            SetupAction.Install => true,
            SetupAction.Update => !machine.PostgresInstalled || (identity.IsShared(database) && machine.DatabaseName != database),
            SetupAction.AddApi => !machine.PostgresInstalled,
            _ => false,
        };

    /// <summary>
    /// The app's role is to be made, and its password put in the installing user's pgpass.conf: PostgreSQL is being
    /// installed (again), with no role in it yet, or a first install's user has none. An update by a user with none leaves
    /// the database to the app as it opens, as the role is there (made by another Windows user, whose password it keeps),
    /// and setup asks no postgres password for it (the repository's docs/adr/0003).
    /// </summary>
    public static bool SetsUpDatabase(Machine machine, SetupAction action) =>
        !machine.PostgresInstalled || (action == SetupAction.Install && !machine.RolePasswordKnown);

    /// <summary>The app's API's role and settings are to be made: it isn't set up, or PostgreSQL is being installed (again).</summary>
    public static bool SetsUpApi(Machine machine) => !machine.PostgresInstalled || !machine.ApiConfigured;

    /// <summary>
    /// The API's role is to be let read the app's section: it or the section is being made, or the API is added to a PC that
    /// had it before, its role and settings still there, whose data may have moved while it was off.
    /// </summary>
    public static bool LetsApiRead(Machine machine, SetupAction action, bool makesSection) =>
        makesSection || SetsUpApi(machine) || action == SetupAction.AddApi;

    // The postgres account is needed to make a role: where nothing's left to make, none is asked.
    private static PasswordSource PasswordFor(Machine machine, SetupAction action, SetupWants wants) =>
        action is SetupAction.Repair or SetupAction.RemoveApi or SetupAction.Uninstall
        || !(wants.ChangesOtherPcs || SetsUpDatabase(machine, action) || wants.MakesSection
             || (wants.Api && LetsApiRead(machine, action, wants.MakesSection))) ? PasswordSource.None
        : machine.PostgresPasswordKept ? PasswordSource.Kept
        : machine.PostgresInstalled ? PasswordSource.Ask
        : machine.PostgresDataLeft ? PasswordSource.AskUnchecked
        : PasswordSource.Generate;

    /// <summary>Whether the PC runs the app's API once an action is done.</summary>
    public static bool ApiAfter(Machine machine, SetupAction action, bool chosen) => action switch
    {
        SetupAction.Install => chosen,
        SetupAction.AddApi => true,
        SetupAction.RemoveApi => false,
        _ => machine.HasApi,
    };

    /// <summary>
    /// Whether a prerequisite is installed by this action: one the PC lacks, by an action that installs. Setup never
    /// uninstalls one (the repository's docs/adr/0003).
    /// </summary>
    public static bool InstallsPrerequisite(SetupNeeds needs, SetupAction action, string packageId) =>
        action is SetupAction.Install or SetupAction.Update or SetupAction.AddApi && needs.Prerequisites.Contains(packageId);

    /// <summary>A typed database's name as it's taken: trimmed and lower-cased, as the app takes one (DatabaseNameRules).</summary>
    public static string CleanDatabaseName(string typed) => typed.Trim().ToLowerInvariant();

    /// <summary>
    /// The ends the app's backups give their scratch databases (a restore's, a restore's set-aside, a proof's), as the app's
    /// DatabaseNameRules has them: Setup.Tests checks the two lists are the same.
    /// </summary>
    public static IReadOnlyList<string> ScratchSuffixes { get; } = ["_restoring", "_replaced", "_proving"];

    /// <summary>The starts of the tests' and the benchmarks' databases, which the app's lists leave out: as DatabaseNameRules's.</summary>
    public static IReadOnlyList<string> TestPrefixes(AppDescription app) => [$"{app.Role}_test_", $"{app.Role}_bench_"];

    /// <summary>
    /// Whether a name is the one setup gives the copy of the shop's database it keeps while it updates
    /// (&lt;database&gt;_setup_&lt;date&gt;_&lt;time&gt;, CopyDatabaseStep's), which the app's lists leave out as
    /// DatabaseNameRules.IsSetupCopy has it: Setup.Tests checks the two agree.
    /// </summary>
    public static bool IsSetupCopy(string name)
    {
        // _setup_, then the date and time it was made: yyyyMMdd_HHmmss, 22 characters in all.
        if (name.Length < 22)
        {
            return false;
        }

        var end = name.AsSpan(name.Length - 22);
        return end.StartsWith("_setup_", StringComparison.OrdinalIgnoreCase) && !end[7..15].ContainsAnyExceptInRange('0', '9')
            && end[15] == '_' && !end[16..].ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>
    /// Why a database's name (<see cref="CleanDatabaseName"/>) can't be taken, or null when it can, as the app's own rule
    /// has it (DatabaseNameRules): lower-case letters, digits and _, not starting with a digit, at most 49, none of
    /// PostgreSQL's own, and none the app's backups or tests keep for themselves.
    /// </summary>
    public static string? DatabaseNameProblem(AppDescription app, string name) =>
        name.Length == 0 ? "Type the database's name."
        : name.Length > 49 ? "A database's name is at most 49 letters long."
        : !name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') || char.IsAsciiDigit(name[0])
            ? "A database's name is lower-case letters, digits and _ only, and doesn't start with a digit."
        : name is "postgres" or "template0" or "template1" ? $"{name} is PostgreSQL's own database."
        : ScratchSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal))
            ? $"{name} is a name the app's backups keep for their own copies: choose another."
        : IsSetupCopy(name) ? $"{name} is a name setup keeps for the copy it makes while it updates: choose another."
        : TestPrefixes(app).Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
            ? $"{name} starts as the app's tests' databases do, which the app keeps out of its lists: choose another."
        : null;
}
