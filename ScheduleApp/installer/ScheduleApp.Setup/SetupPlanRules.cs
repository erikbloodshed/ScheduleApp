using Tinapayan.Shared.Setup;

namespace ScheduleApp.Setup;

/// <summary>What setup does to the PC, chosen as it asks or given on its command line.</summary>
public enum SetupAction
{
    /// <summary>A first install.</summary>
    Install,

    /// <summary>A newer ScheduleApp over the one installed, its role and server kept.</summary>
    Update,

    /// <summary>The PC becomes the server's: ScheduleApp Server, and PostgreSQL if it hasn't got it.</summary>
    AddServer,

    /// <summary>ScheduleApp Server is taken off the PC; the shop's data stays in PostgreSQL.</summary>
    RemoveServer,

    /// <summary>The app on a workstation is pointed at another ScheduleApp Server.</summary>
    ChangeAddress,

    /// <summary>ScheduleApp Server takes the punch clocks' uploads on another port, or on none (docs/adr/0018).</summary>
    ChangeClockPort,

    /// <summary>Every file of ScheduleApp put back as installed.</summary>
    Repair,

    Uninstall,
}

/// <summary>What the PC lacks for its role, and where PostgreSQL's password comes from.</summary>
/// <param name="SetupServerAgain">
/// ScheduleApp Server was set up here, but PostgreSQL is gone: it's installed again and ScheduleApp Server set up in it again.
/// </param>
public sealed record SetupNeeds(
    bool WebView2,
    bool DotNetRuntime,
    bool AspNetCoreRuntime,
    bool PostgreSql,
    PasswordSource Password,
    bool SetupServerAgain)
{
    /// <summary>Whether setup asks for the password.</summary>
    public bool AsksPassword => Password is PasswordSource.Ask or PasswordSource.AskUnchecked;

    /// <summary>The prerequisites missing, in the order they're installed.</summary>
    public IReadOnlyList<string> Prerequisites =>
    [
        .. WebView2 ? [SetupPackages.WebView2] : Array.Empty<string>(),
        .. DotNetRuntime ? [SetupPackages.DotNetRuntime] : Array.Empty<string>(),
        .. AspNetCoreRuntime ? [SetupPackages.AspNetCoreRuntime] : Array.Empty<string>(),
        .. PostgreSql ? [SetupPackages.PostgreSql] : Array.Empty<string>(),
    ];
}

/// <summary>
/// What setup does, from what the PC has and what was chosen (docs/adr/0026): the prerequisites it installs, and
/// whether the postgres password is asked, made or kept.
/// </summary>
public static class SetupPlanRules
{
    /// <summary>The database ScheduleApp Server keeps the shop's data in: the one its settings name, once it's set up.</summary>
    public static string DatabaseAfter(Machine machine, InstallIdentity identity) =>
        machine is { ServerConfigured: true, DatabaseName: { } chosen } ? chosen : identity.Database;

    /// <summary>What the PC lacks to be <paramref name="role"/>, and where postgres's password comes from.</summary>
    public static SetupNeeds Needs(Machine machine, PcRole role)
    {
        var server = role == PcRole.Server;
        var postgres = server && !machine.PostgresInstalled;
        return new SetupNeeds(
            WebView2: !machine.WebView2,
            DotNetRuntime: !machine.DotNetRuntime,
            AspNetCoreRuntime: server && !machine.AspNetCoreRuntime,
            PostgreSql: postgres,
            Password: PasswordFor(machine, server),
            SetupServerAgain: postgres && machine.ServerConfigured);
    }

    private static PasswordSource PasswordFor(Machine machine, bool server) =>
        (server, machine.PostgresInstalled) switch
        {
            (false, _) => PasswordSource.None,
            (true, true) when machine.ServerConfigured => PasswordSource.None,
            (true, _) when machine.PostgresPasswordKept => PasswordSource.Kept,
            (true, true) => PasswordSource.Ask,
            (true, false) when machine.PostgresDataLeft => PasswordSource.AskUnchecked,
            (true, false) => PasswordSource.Generate,
        };

    /// <summary>The role an action leaves the PC in.</summary>
    public static PcRole RoleAfter(Machine machine, SetupAction action, PcRole chosen) => action switch
    {
        SetupAction.Install => chosen,
        SetupAction.AddServer => PcRole.Server,
        SetupAction.RemoveServer or SetupAction.ChangeAddress => PcRole.Workstation,
        _ => machine.InstalledRole,
    };

    /// <summary>
    /// Whether a prerequisite is installed by this action: one the PC lacks for its role, by an action that installs.
    /// Setup never uninstalls one (docs/adr/0026).
    /// </summary>
    public static bool InstallsPrerequisite(SetupNeeds needs, SetupAction action, string packageId) =>
        action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer && needs.Prerequisites.Contains(packageId);
}
