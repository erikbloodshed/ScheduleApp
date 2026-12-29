using Tinapayan.Shared.Setup;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup;

/// <summary>What's chosen for an install, once setup has asked all it asks.</summary>
public sealed record InstallChoices
{
    /// <summary>The address the app on this PC reaches ScheduleApp Server at: its own on the server's PC.</summary>
    public string ServerAddress { get; init; } = ServerAddressRules.OnThisPc;

    /// <summary>The server certificate's fingerprint the app trusts from the start, or null for it to ask.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>The database ScheduleApp Server keeps the shop's data in.</summary>
    public string Database { get; init; } = ScheduleAppInstall.Shop.Database;

    /// <summary>The port ScheduleApp Server takes the punch clocks' uploads on (docs/adr/0018), 0 for none.</summary>
    public int ClockPort { get; init; }

    public PasswordSource PasswordSource { get; init; }

    /// <summary>The postgres password setup made, or the one typed; null when it's kept, or none is needed.</summary>
    public string? PostgresPassword { get; init; }

    /// <summary>Setup is to install PostgreSQL, and something on this PC listens on its port, 5432, already.</summary>
    public bool PostgresPortTaken { get; init; }

    /// <summary>A port ScheduleApp Server is to listen on, its own or the punch clocks', that something on this PC holds already.</summary>
    public int? ServerPortTaken { get; init; }
}

/// <summary>What a step of an install does; ScheduleApp.Setup has the step that does each.</summary>
public enum StepKind
{
    /// <summary>Before the transaction, and kept whatever happens after: a prerequisite installed (its id in <see cref="PlannedStep.Package"/>).</summary>
    InstallPrerequisite,

    /// <summary>Setup's copy of itself, which Apps &amp; features runs to change or remove ScheduleApp, and which rolls back.</summary>
    CacheSetup,

    /// <summary>The new version unpacked beside the installed one, each file checked.</summary>
    StageFiles,
    StopService,

    /// <summary>The shop's database copied aside, to put back if the update fails.</summary>
    CopyDatabase,

    /// <summary>ScheduleApp Server set up in PostgreSQL: its role and database, settings, password file, certificate, data folder.</summary>
    SetUpServer,

    /// <summary>The database brought up to the new version by the new ScheduleApp Server (--update-database).</summary>
    UpdateDatabase,

    /// <summary>The punch clocks' port in the settings of a server set up already.</summary>
    ClockPort,

    /// <summary>The new version swapped in for the installed one.</summary>
    SwapFolder,
    RemoveFolder,

    /// <summary>installation.ini beside the app, and the install's registry values: the server's address and fingerprint.</summary>
    Settings,
    RemoveSettings,
    Shortcuts,
    RemoveShortcuts,
    UninstallEntry,
    RemoveUninstallEntry,

    /// <summary>ScheduleApp Server's Windows service, made or set as it should be, and its backups' folder kept for it and administrators.</summary>
    Service,
    RemoveService,
    FirewallRules,
    RemoveFirewallRules,
    StartService,

    /// <summary>ScheduleApp Server answers /status with the new version: the last check before the install is kept.</summary>
    CheckServer,
    RemoveCachedSetup,
}

/// <summary>A step of the plan, with what the terminal says of it.</summary>
public sealed record PlannedStep(StepKind Kind, string Title, string? Package = null);

/// <summary>
/// An install worked out (docs/adr/0026): the prerequisites installed first, for good, then the steps of the transaction
/// that's put back as a whole if anything fails.
/// </summary>
public sealed record InstallPlan(
    SetupAction Action,
    PcRole Role,
    InstallChoices Choices,
    IReadOnlyList<PlannedStep> Prerequisites,
    IReadOnlyList<PlannedStep> Steps);

/// <summary>
/// The steps of an install, in their order (docs/adr/0026), from what the PC has and what was chosen. The new version is
/// unpacked and the database brought up to it before the installed version is swapped out; ScheduleApp Server is started and
/// checked last, and the install kept only once it answers with its new version.
/// </summary>
public static class InstallPlanRules
{
    public static InstallPlan For(Machine machine, SetupAction action, PcRole role, InstallChoices choices, InstallIdentity identity)
    {
        var needs = SetupPlanRules.Needs(machine, role);
        var prerequisites = needs.Prerequisites
            .Where(id => SetupPlanRules.InstallsPrerequisite(needs, action, id))
            .Select(id => new PlannedStep(StepKind.InstallPrerequisite, $"Installing the {SetupPackages.NameOf(id)}", id))
            .ToList();
        return new InstallPlan(action, role, choices, prerequisites, [.. Steps(machine, action, role, needs, choices, identity)]);
    }

    private static IEnumerable<PlannedStep> Steps(Machine machine, SetupAction action, PcRole role, SetupNeeds needs, InstallChoices choices, InstallIdentity identity)
    {
        var server = role == PcRole.Server;
        var version = machine.SetupVersion;
        switch (action)
        {
            case SetupAction.Uninstall:
                if (machine.HasServer)
                {
                    yield return Step(StepKind.StopService, "Stopping ScheduleApp Server");
                    yield return Step(StepKind.RemoveService, "Removing ScheduleApp Server's Windows service");
                    yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rules");
                }

                yield return Step(StepKind.RemoveFolder, "Removing ScheduleApp's files");
                yield return Step(StepKind.RemoveShortcuts, "Removing its shortcuts");
                yield return Step(StepKind.RemoveSettings, "Removing its settings");
                yield return Step(StepKind.RemoveUninstallEntry, "Removing its entry in Apps & features");
                yield return Step(StepKind.RemoveCachedSetup, "Removing setup's copy of itself");
                yield break;

            case SetupAction.ChangeAddress:
                yield return Step(StepKind.Settings, $"Pointing the app at ScheduleApp Server on {ServerCheck.NameIn(choices.ServerAddress)}");
                yield break;

            case SetupAction.ChangeClockPort:
                yield return Step(StepKind.StopService, "Stopping ScheduleApp Server");
                yield return ClockPort(choices);
                yield return Firewall(identity, choices);
                yield return Step(StepKind.StartService, "Starting ScheduleApp Server");
                yield return Step(StepKind.CheckServer, $"Checking ScheduleApp Server answers as {version}");
                yield break;

            case SetupAction.RemoveServer:
                yield return Step(StepKind.StopService, "Stopping ScheduleApp Server");
                yield return Step(StepKind.RemoveService, "Removing ScheduleApp Server's Windows service");
                yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rules");
                yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
                yield return Step(StepKind.StageFiles, $"Unpacking ScheduleApp {version}, without ScheduleApp Server");
                yield return Step(StepKind.SwapFolder, $"Putting ScheduleApp {version} in place");
                yield return Step(StepKind.Settings, $"Pointing the app at ScheduleApp Server on {ServerCheck.NameIn(choices.ServerAddress)}");
                yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
                yield break;
        }

        // Install, Update, AddServer, Repair: the new files beside the installed ones; the service made (Windows knows its
        // account, which ScheduleApp Server's folders are given to, only once it's there); the database, where there is one,
        // copied aside and brought up to the new version by the new server; then the swap, the settings, and the server
        // started and checked.
        yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
        yield return Step(StepKind.StageFiles, $"Unpacking ScheduleApp {version}");
        if (machine.HasServer)
        {
            yield return Step(StepKind.StopService, "Stopping ScheduleApp Server");
        }

        if (server)
        {
            yield return Step(StepKind.Service, "ScheduleApp Server as a Windows service");
            var setsUp = action != SetupAction.Repair && (!machine.ServerConfigured || needs.SetupServerAgain);
            if (setsUp)
            {
                yield return Step(StepKind.SetUpServer, "Setting ScheduleApp Server up in PostgreSQL");
            }
            else if (choices.ClockPort != machine.ClockPort)
            {
                yield return ClockPort(choices);
            }

            if (action != SetupAction.Repair)
            {
                yield return Step(StepKind.CopyDatabase, "Copying the shop's data aside, in case the update fails");
                yield return Step(StepKind.UpdateDatabase, "Bringing the shop's data up to this version (a backup first)");
            }
        }

        yield return Step(StepKind.SwapFolder, $"Putting ScheduleApp {version} in place");
        yield return Step(StepKind.Settings, server ? "Its settings" : $"Pointing the app at ScheduleApp Server on {ServerCheck.NameIn(choices.ServerAddress)}");
        yield return Step(StepKind.Shortcuts, "Start menu and Desktop shortcuts");
        yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
        if (server)
        {
            yield return Firewall(identity, choices);
            yield return Step(StepKind.StartService, "Starting ScheduleApp Server");
            yield return Step(StepKind.CheckServer, $"Checking ScheduleApp Server answers as {version}");
        }
    }

    /// <summary>What the transaction is called as it runs, after "::": what it does to ScheduleApp.</summary>
    public static string Heading(SetupAction action, Machine machine) => action switch
    {
        SetupAction.Update => $"Updating ScheduleApp {machine.InstalledVersion} to {machine.SetupVersion}",
        SetupAction.Repair => $"Repairing ScheduleApp {machine.InstalledVersion}",
        SetupAction.Uninstall => $"Removing ScheduleApp {machine.InstalledVersion}",
        SetupAction.AddServer => "Making this PC the server's",
        SetupAction.RemoveServer => "Taking ScheduleApp Server off this PC",
        SetupAction.ChangeClockPort => "Changing the punch clocks' port",
        SetupAction.ChangeAddress => "Pointing the app at another ScheduleApp Server",
        _ => $"Installing ScheduleApp {machine.SetupVersion}",
    };

    private static PlannedStep ClockPort(InstallChoices choices) => Step(StepKind.ClockPort,
        choices.ClockPort == 0 ? "Taking no uploads from the punch clocks" : $"Taking the punch clocks' uploads on port {choices.ClockPort}");

    private static PlannedStep Firewall(InstallIdentity identity, InstallChoices choices) => Step(StepKind.FirewallRules,
        $"Windows Firewall: port {identity.Port} for the shop's other PCs{(choices.ClockPort == 0 ? "" : $", {choices.ClockPort} for the punch clocks")}");

    private static PlannedStep Step(StepKind kind, string title) => new(kind, title);
}
