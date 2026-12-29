using Tinapayan.Shared.Setup;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup;

/// <summary>How setup starts on a PC, from what's installed there.</summary>
public enum SetupStart
{
    FirstInstall,

    /// <summary>An older ScheduleApp is installed: it's updated, asking nothing.</summary>
    Update,

    /// <summary>This setup is installed: run again, it offers what it can change.</summary>
    Change,
    Uninstall,

    /// <summary>A newer ScheduleApp is installed: left alone.</summary>
    Newer,
}

/// <summary>What setup asks next.</summary>
public enum SetupQuestion
{
    /// <summary>A workstation, or the server's PC.</summary>
    Role,

    /// <summary>What to change, on a PC with this setup installed.</summary>
    Change,

    /// <summary>Which ScheduleApp Server the app reaches: found on the network, or typed, and checked.</summary>
    Server,

    /// <summary>The port ScheduleApp Server takes the punch clocks' uploads on.</summary>
    ClockPort,

    /// <summary>The postgres account's password, where someone else installed PostgreSQL.</summary>
    PostgresPassword,

    /// <summary>The summary of what setup will do, to go ahead with.</summary>
    Confirm,
}

/// <summary>What was answered so far.</summary>
public sealed record SetupAnswers
{
    public PcRole? Role { get; init; }

    public SetupAction? Change { get; init; }

    /// <summary>The ScheduleApp Server chosen, as it was checked; one that didn't answer is taken only with <see cref="InstallAnyway"/>.</summary>
    public ServerCheck? Server { get; init; }

    public bool InstallAnyway { get; init; }

    /// <summary>The app trusts the checked server's certificate from the start, rather than asking at its first sign-in.</summary>
    public bool TrustCertificate { get; init; } = true;

    /// <summary>The punch clocks' port, 0 for none; null leaves it as it is.</summary>
    public int? ClockPort { get; init; }

    public string? PostgresPassword { get; init; }

    /// <summary>PostgreSQL took the typed password, on its port.</summary>
    public bool PostgresPasswordChecked { get; init; }

    public bool Confirmed { get; init; }
}

/// <summary>What a run with nobody to ask was given on its command line, for IT.</summary>
/// <param name="Role">"server" or "workstation" (--server, --workstation), or null.</param>
public sealed record UnattendedRequest(bool Uninstall, bool Repair, string? Role, string? ServerAddress, string? ServerFingerprint, string? PostgresPassword, string? ClockPort = null);

/// <summary>
/// What setup asks and decides on a PC (docs/adr/0026), without the terminal: how it starts from what's installed,
/// what it asks next, what it says, and what's chosen in the end, which <see cref="InstallPlanRules"/> makes a plan of.
/// ScheduleApp.Setup asks the questions; a run for IT takes them from its command line.
/// </summary>
public sealed class SetupFlow(Machine machine, bool uninstall, InstallIdentity identity)
{
    public Machine Machine { get; } = machine;

    // An older ScheduleApp is updated, its data copied aside and brought up by setup; this setup's own version run again
    // offers changes.
    public SetupStart Start { get; } = uninstall ? SetupStart.Uninstall
        : machine.InstalledVersion is null ? SetupStart.FirstInstall
        : machine.InstalledComparedWithSetup() switch
        {
            > 0 => SetupStart.Newer,
            < 0 => SetupStart.Update,
            _ => machine.SetupInstalled ? SetupStart.Change : SetupStart.Update,
        };

    public SetupAction Action(SetupAnswers answers) => Start switch
    {
        SetupStart.Update => SetupAction.Update,
        SetupStart.Change => answers.Change ?? SetupAction.Repair,
        SetupStart.Uninstall => SetupAction.Uninstall,
        _ => SetupAction.Install,
    };

    /// <summary>The PC's role once setup is done.</summary>
    public PcRole RoleAfter(SetupAnswers answers) =>
        SetupPlanRules.RoleAfter(Machine, Action(answers), answers.Role ?? PcRole.Workstation);

    public SetupNeeds Needs(SetupAnswers answers) => SetupPlanRules.Needs(Machine, RoleAfter(answers));

    /// <summary>What setup run again offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
        Machine.InstalledRole == PcRole.Server
            ? [SetupAction.ChangeClockPort, SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall]
            : [SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall];

    /// <summary>Setup asks which ScheduleApp Server the app on this PC reaches.</summary>
    public bool AsksServer(SetupAnswers answers) => Action(answers) switch
    {
        SetupAction.Install => RoleAfter(answers) == PcRole.Workstation,
        SetupAction.ChangeAddress or SetupAction.RemoveServer => true,
        _ => false,
    };

    /// <summary>Setup asks for the postgres password: someone else installed PostgreSQL here (docs/adr/0026).</summary>
    public bool AsksPostgresPassword(SetupAnswers answers) =>
        Action(answers) is SetupAction.Install or SetupAction.Update or SetupAction.AddServer && Needs(answers).AsksPassword;

    /// <summary>What's to be asked next, or null when setup has all it needs, or nothing to do (<see cref="SetupStart.Newer"/>).</summary>
    public SetupQuestion? Next(SetupAnswers answers)
    {
        if (Start == SetupStart.Newer)
        {
            return null;
        }

        if (Start == SetupStart.FirstInstall && answers.Role is null)
        {
            return SetupQuestion.Role;
        }

        if (Start == SetupStart.Change && answers.Change is null)
        {
            return SetupQuestion.Change;
        }

        if (AsksServer(answers) && !(answers.Server is { Answered: true } || (answers.Server is not null && answers.InstallAnyway)))
        {
            return SetupQuestion.Server;
        }

        if (Action(answers) == SetupAction.ChangeClockPort && answers.ClockPort is null)
        {
            return SetupQuestion.ClockPort;
        }

        if (AsksPostgresPassword(answers)
            && (answers.PostgresPassword is not { Length: > 0 } || (Needs(answers).Password == PasswordSource.Ask && !answers.PostgresPasswordChecked)))
        {
            return SetupQuestion.PostgresPassword;
        }

        return answers.Confirmed ? null : SetupQuestion.Confirm;
    }

    public string UpdateText => Machine.InstalledComparedWithSetup() == 0
        ? $"ScheduleApp {Machine.SetupVersion} is installed on this PC. Setup puts it back as this setup has it, keeping its settings."
        : $"ScheduleApp {Machine.InstalledVersion} is installed on this PC. Setup updates it to {Machine.SetupVersion}, keeping its settings"
          + (Machine.InstalledRole == PcRole.Server ? ", ScheduleApp Server and the shop's data." : " and the server it reaches.");

    public string NewerText =>
        $"ScheduleApp {Machine.InstalledVersion} is installed on this PC, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.";

    public string RoleNowText => Machine.InstalledRole == PcRole.Server
        ? "This PC is the server's PC: it has ScheduleApp Server and the shop's data. "
          + (Machine.ClockPort == 0 ? "It takes no uploads from the punch clocks." : $"The punch clocks send to its port {Machine.ClockPort}.")
        : $"This PC is a workstation. Its app reaches ScheduleApp Server at {Machine.ServerAddress ?? ServerAddressRules.OnThisPc}.";

    /// <summary>What a choice of setup run again is called, and what it does.</summary>
    public static (string Title, string Detail) Describe(SetupAction action) => action switch
    {
        SetupAction.AddServer => ("Make this PC the server's PC", "ScheduleApp Server, PostgreSQL 19 and pgAdmin come onto this PC, and the shop's data is kept here."),
        SetupAction.RemoveServer => ("Stop being the server's PC", "ScheduleApp Server is taken off this PC; the shop's data stays in PostgreSQL, and the app reaches the new server's PC."),
        SetupAction.ChangeAddress => ("Change the server's address", "The app on this PC reaches ScheduleApp Server on another PC."),
        SetupAction.ChangeClockPort => ("Change the punch clocks' port", "ScheduleApp Server takes the clocks' punches on the port they send to, or takes none."),
        SetupAction.Repair => ("Repair", "Every file of ScheduleApp put back as installed, its settings kept."),
        SetupAction.Uninstall => ("Uninstall", "ScheduleApp goes. PostgreSQL, .NET and the shop's data stay."),
        _ => (action.ToString(), ""),
    };

    /// <summary>The checked server's version isn't this setup's: the app and ScheduleApp Server work together on one version.</summary>
    public string? VersionNote(ServerCheck? server) =>
        server is { Answered: true, Version: { } version } && Version.TryParse(version, out var theirs)
        && Version.TryParse(Machine.SetupVersion, out var mine) && theirs != mine
            ? theirs < mine
                ? $"That ScheduleApp Server is version {version}, older than this setup's {Machine.SetupVersion}: update the server's PC to {Machine.SetupVersion} too."
                : $"That ScheduleApp Server is version {version}, newer than this setup's {Machine.SetupVersion}: install version {version}'s setup here instead."
            : null;

    /// <summary>Another PC answers as ScheduleApp Server already, and this one is to be the server's.</summary>
    public string? OtherServerNote(PcRole? role, IReadOnlyList<ServerCheck> found) =>
        role == PcRole.Server && found.FirstOrDefault(server => server.Answered && !IsThisPc(server.Name)) is { } other
            ? $"ScheduleApp Server already answers on {other.Name}. A shop has one server's PC: choose this only to move the server here."
            : null;

    /// <summary>The one server found, other than this PC, which a workstation takes without asking twice.</summary>
    public ServerCheck? OnlyServer(IReadOnlyList<ServerCheck> found) =>
        found.Where(server => server.Answered && !IsThisPc(server.Name)).ToList() is [var only] ? only : null;

    /// <summary>
    /// A run with nobody to ask (docs/adr/0026): what the questions would have asked comes from the command line, or from
    /// what's installed. Whatever it lacks stops it before anything changes, saying which (setup ends with 1603).
    /// </summary>
    public string? Unattended(UnattendedRequest request, out SetupAnswers answers)
    {
        answers = new SetupAnswers { Confirmed = true };
        PcRole? given = null;
        if (request.Role is { Length: > 0 } named)
        {
            given = string.Equals(named, "server", StringComparison.OrdinalIgnoreCase) ? PcRole.Server
                : string.Equals(named, "workstation", StringComparison.OrdinalIgnoreCase) ? PcRole.Workstation
                : null;
            if (given is null)
            {
                return $"\"{named}\" isn't a role: give --server or --workstation <the server's PC>.";
            }
        }

        if (Start == SetupStart.Newer)
        {
            return NewerText;
        }

        // What to do: a repair, a change of role on a PC with this setup, an update, or a first install as the role given.
        if (Start == SetupStart.Change)
        {
            answers = answers with
            {
                Change = given is { } wanted && wanted != Machine.InstalledRole
                    ? wanted == PcRole.Server ? SetupAction.AddServer : SetupAction.RemoveServer
                    : request.ServerAddress is { Length: > 0 } && Machine.InstalledRole == PcRole.Workstation ? SetupAction.ChangeAddress
                    : request is { ClockPort: not null, Repair: false } && Machine.InstalledRole == PcRole.Server ? SetupAction.ChangeClockPort
                    : SetupAction.Repair,
            };
        }
        else if (Start == SetupStart.FirstInstall)
        {
            answers = answers with { Role = given ?? PcRole.Workstation };
        }

        if (request.ClockPort is { } wantedPort)
        {
            if (!ServerPortRules.TryReadClockPort(wantedPort, identity.Port, out var clockPort, out var refused))
            {
                return $"--clock-port {wantedPort}: {refused}";
            }

            if (RoleAfter(answers) != PcRole.Server)
            {
                return "--clock-port is the server's PC's: give it with --server.";
            }

            answers = answers with { ClockPort = clockPort };
        }

        // The server's address: the one given, or, on a workstation, the one installed. A workstation's first one must be given.
        if (request.ServerAddress is { Length: > 0 } typed)
        {
            if (!ServerAddressRules.TryNormalize(typed, out var address, out var problem))
            {
                return $"--workstation {typed}: {problem}";
            }

            answers = answers with { Server = new ServerCheck(address, ServerCheck.NameIn(address), null, request.ServerFingerprint, null) };
        }
        else if (AsksServer(answers))
        {
            return "A workstation needs ScheduleApp Server's address: give --workstation <the server's PC>, such as --workstation office-pc.";
        }

        if (AsksPostgresPassword(answers))
        {
            if (request.PostgresPassword is not { Length: > 0 } password)
            {
                return "PostgreSQL 19 was installed on this PC by someone else: give its postgres account's password, --postgres-password.";
            }

            if (PostgresInstallRules.PasswordProblem(password) is { } problem)
            {
                return problem;
            }

            answers = answers with { PostgresPassword = password };
        }

        return null;
    }

    /// <summary>
    /// What's chosen in the end, for the plan: the address the app reaches and the fingerprint it trusts, the postgres
    /// password (made here where setup installs PostgreSQL), whether PostgreSQL's port is taken where setup is to install
    /// it.
    /// </summary>
    public InstallChoices Choose(SetupAnswers answers, ISetupHost host)
    {
        var action = Action(answers);
        var role = RoleAfter(answers);
        var needs = Needs(answers);
        var database = SetupPlanRules.DatabaseAfter(Machine, identity);
        var installsPostgres = SetupPlanRules.InstallsPrerequisite(needs, action, SetupPackages.PostgreSql);
        var server = role == PcRole.Server;

        // The address the app on this PC reaches: its own on the server's PC, the one chosen, or the one it has.
        var chosen = answers.Server?.Address;
        var onThisPc = ServerAddressRules.ForPc("localhost", identity.Port);
        var address = server ? onThisPc : chosen ?? Machine.ServerAddress ?? onThisPc;
        var fingerprint = chosen is not null
            ? answers.Server is { Answered: true } && answers.TrustCertificate ? answers.Server.Fingerprint : null
            : ServerAddressRules.Same(address, Machine.ServerAddress ?? "") ? Machine.ServerFingerprint : null;

        var clockPort = answers.ClockPort ?? Machine.ClockPort;
        return new InstallChoices
        {
            ServerAddress = address,
            ServerFingerprint = server ? null : fingerprint,
            Database = database,
            ClockPort = clockPort,
            PasswordSource = needs.Password,
            PostgresPassword = needs.Password switch
            {
                PasswordSource.Generate when installsPostgres => PasswordGenerator.New(),
                PasswordSource.Ask or PasswordSource.AskUnchecked => answers.PostgresPassword,
                _ => null,
            },
            PostgresPortTaken = installsPostgres && !host.IsPortFree(PostgresPortRules.Default),
            ServerPortTaken = server ? PortsWanted(clockPort).Where(port => !host.IsPortFree(port)).Select(port => (int?)port).FirstOrDefault() : null,
        };
    }

    // The ports the server is to listen on that it doesn't already: with no service here, both.
    private IEnumerable<int> PortsWanted(int clockPort)
    {
        if (!Machine.HasServer)
        {
            yield return identity.Port;
        }

        if (clockPort != 0 && (!Machine.HasServer || clockPort != Machine.ClockPort))
        {
            yield return clockPort;
        }
    }

    private bool IsThisPc(string name) =>
        string.Equals(name, Machine.ComputerName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase);
}
