using System.Text;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup;

/// <summary>What the steps of an install are made from: the plan, the PC as it is now, the install's names, what setup carries.</summary>
/// <param name="SetupExe">Setup's own exe, which the install keeps a copy of.</param>
public sealed record StepInputs(InstallPlan Plan, Machine Machine, InstallIdentity Identity, PayloadReader Payload, string SetupExe);

/// <summary>
/// The transaction's steps for a plan (docs/adr/0026): each planned step made into the steps that do it, with the paths,
/// names and settings of the install's <see cref="InstallIdentity"/>, so a test copy of the server never touches the shop's.
/// </summary>
public static class StepFactory
{
    public static IReadOnlyList<ITransactionStep> Build(StepInputs inputs) => [.. inputs.Plan.Steps.SelectMany(step => Make(inputs, step))];

    private static IEnumerable<ITransactionStep> Make(StepInputs inputs, PlannedStep step) => step.Kind switch
    {
        StepKind.CacheSetup or StepKind.StageFiles or StepKind.SwapFolder or StepKind.RemoveFolder or StepKind.RemoveCachedSetup
            => Files(inputs, step),
        StepKind.Settings or StepKind.RemoveSettings or StepKind.Shortcuts or StepKind.RemoveShortcuts or StepKind.UninstallEntry or StepKind.RemoveUninstallEntry
            => Settings(inputs, step),
        StepKind.SetUpServer or StepKind.CopyDatabase or StepKind.UpdateDatabase => Database(inputs, step),
        _ => Server(inputs, step),
    };

    // The install's files: setup's copy of itself, the new version staged and swapped in, an uninstall's set aside.
    private static IEnumerable<ITransactionStep> Files(StepInputs inputs, PlannedStep step)
    {
        var (plan, _, identity, payload, setupExe) = inputs;
        var version = payload.Manifest.Version;
        switch (step.Kind)
        {
            case StepKind.CacheSetup:
                yield return new CacheSetupStep(identity, version, setupExe, step.Title);
                break;
            case StepKind.StageFiles:
                yield return new StageFilesStep(plan.Role == PcRole.Server ? payload.Source(identity.App.Service!.Folder, Payload.App, Payload.Service, Payload.Scripts) : payload.Source("", Payload.App, Payload.Scripts),
                    identity.StagedFolder, step.Title);
                break;
            case StepKind.SwapFolder:
                yield return new SwapFolderStep(identity.InstallFolder, identity.StagedFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveFolder:
                yield return new RemoveFolderStep(identity.InstallFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveCachedSetup:
                yield return new RemoveCachedSetupStep(Path.GetDirectoryName(CacheSetupStep.CachedExe(identity, version))!, step.Title);
                break;
        }
    }

    // The app's settings, its shortcuts and its entry in Apps & features.
    private static IEnumerable<ITransactionStep> Settings(StepInputs inputs, PlannedStep step)
    {
        var (plan, _, identity, payload, _) = inputs;
        switch (step.Kind)
        {
            case StepKind.Settings:
                yield return new WriteFileStep(Path.Combine(identity.InstallFolder, "installation.ini"), InstallationIni(plan.Choices), step.Title);
                var values = new Dictionary<string, RegistryValueData?>
                {
                    ["ServerAddress"] = RegistryValueData.Of("ServerAddress", plan.Choices.ServerAddress),
                    ["ServerFingerprint"] = plan.Choices.ServerFingerprint is { } fingerprint ? RegistryValueData.Of("ServerFingerprint", fingerprint) : null,
                };
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey, values, removeKey: false, "Its settings in the registry");
                break;
            case StepKind.RemoveSettings:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey,
                    new Dictionary<string, RegistryValueData?> { ["ServerAddress"] = null, ["ServerFingerprint"] = null }, removeKey: false, step.Title);
                break;
            case StepKind.Shortcuts when identity.IsShop:
                foreach (var shortcut in Tinapayan.Shared.Setup.StepFactory.Shortcuts(identity))
                {
                    yield return new ShortcutStep(shortcut, identity.AppExe, identity.InstallFolder, identity.App.About, step.Title);
                }

                break;
            case StepKind.RemoveShortcuts when identity.IsShop:
                foreach (var shortcut in Tinapayan.Shared.Setup.StepFactory.Shortcuts(identity))
                {
                    yield return new RemoveFileStep(shortcut, step.Title);
                }

                break;
            case StepKind.UninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, Tinapayan.Shared.Setup.StepFactory.UninstallEntry(identity, payload.Manifest.Version, payload), removeKey: false, step.Title);
                break;
            case StepKind.RemoveUninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, new Dictionary<string, RegistryValueData?>(), removeKey: true, step.Title);
                break;
        }
    }

    // ScheduleApp Server's set-up in PostgreSQL, and the shop's data copied aside and brought up to the new version.
    private static IEnumerable<ITransactionStep> Database(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, _, _) = inputs;
        var choices = plan.Choices;
        var postgresBin = Path.Combine(machine.PostgresFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL", "19"), "bin");
        var serverRole = new PostgresTarget(postgresBin, PostgresPortRules.Default, identity.ServerRole, Path.Combine(identity.ServiceDataFolder, "pgpass.conf"));
        if (step.Kind == StepKind.SetUpServer
            && choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked && choices.PostgresPassword is { } typed)
        {
            yield return new KeepPostgresPasswordStep(typed, "Keeping the postgres password for this PC's administrators");
        }

        switch (step.Kind)
        {
            case StepKind.SetUpServer:
                yield return new SetUpServerStep(identity, choices.Database, choices.ClockPort, identity.StagedFolder, postgresBin, step.Title);
                break;
            case StepKind.CopyDatabase:
                yield return new CopyServerDatabaseStep(serverRole, choices.Database, plan.Steps.Any(planned => planned.Kind == StepKind.SetUpServer), step.Title);
                break;
            case StepKind.UpdateDatabase:
                yield return new UpdateServerDatabaseStep(identity, identity.StagedFolder, step.Title);
                break;
        }
    }

    // ScheduleApp Server's service, its backups kept for it as soon as Windows knows its account, and its firewall rules.
    private static IEnumerable<ITransactionStep> Server(StepInputs inputs, PlannedStep step)
    {
        var identity = inputs.Identity;
        var clockPort = inputs.Plan.Choices.ClockPort;
        var clockPortNow = inputs.Machine.ClockPort;
        return step.Kind switch
        {
            StepKind.StopService => [new StopServiceStep(identity.ServiceName, step.Title)],
            StepKind.Service =>
            [
                new ServiceStep(Service(identity), step.Title),
                new KeepBackupsStep(identity.BackupsFolder, identity.ServiceName, "Its backups, kept for it and this PC's administrators"),
            ],
            StepKind.RemoveService => [new RemoveServiceStep(identity.ServiceName, step.Title)],
            StepKind.ClockPort => [new ClockPortStep(identity, clockPort, step.Title)],

            // A rule that's there is left as it is, so the clocks' goes first when its port isn't the one it had.
            StepKind.FirewallRules =>
            [
                .. clockPortNow != 0 && clockPortNow != clockPort ? [new RemoveFirewallRulesStep([ClocksRule(identity, clockPortNow)], "The punch clocks' earlier port closed")] : Array.Empty<ITransactionStep>(),
                new FirewallRulesStep(FirewallRules(identity, clockPort), step.Title),
            ],
            StepKind.RemoveFirewallRules => [new RemoveFirewallRulesStep(FirewallRules(identity, clockPortNow), step.Title)],
            StepKind.StartService => [new StartServiceStep(identity.ServiceName, identity.ServiceDataFolder, step.Title)],
            StepKind.CheckServer => [new CheckServerStep(identity, inputs.Payload.Manifest.Version, step.Title)],
            _ => [],
        };
    }

    /// <summary>ScheduleApp Server's service; a test copy's is told its own data folder.</summary>
    public static ServiceConfig Service(InstallIdentity identity) => new(
        identity.ServiceName,
        $"{identity.DisplayName} Server",
        $"The ScheduleApp app on every PC reaches its database through it, on port {identity.Port}, and the punch clocks send their punches to it.",
        $"\"{identity.ServiceExe}\"" + (identity.IsShop ? "" : $" \"--Server:DataFolder={identity.ServiceDataFolder}\""),
        $@"NT SERVICE\{identity.ServiceName}",
        StartsWithWindows: true);

    /// <summary>What the server lets in from the shop's own network: the app, setup's question, and the punch clocks where they've a port.</summary>
    public static IReadOnlyList<FirewallRule> FirewallRules(InstallIdentity identity, int clockPort) =>
    [
        new(identity.FirewallRule, "TCP", identity.Port, "Lets the ScheduleApp app on the shop's other PCs reach ScheduleApp Server."),
        new(identity.DiscoveryFirewallRule, "UDP", identity.Port, "Lets ScheduleApp's setup on the shop's other PCs find ScheduleApp Server."),
        .. clockPort == 0 ? Array.Empty<FirewallRule>() : [ClocksRule(identity, clockPort)],
    ];

    private static FirewallRule ClocksRule(InstallIdentity identity, int port) =>
        new(identity.ClocksFirewallRule, "TCP", port, "Lets the shop's punch clocks send their punches to ScheduleApp Server.");

    /// <summary>The app's settings beside it ([Server] Address and Fingerprint), which it reads over its own.</summary>
    public static byte[] InstallationIni(InstallChoices choices)
    {
        var ini = new StringBuilder("[Server]\r\n").Append("Address=").Append(choices.ServerAddress).Append("\r\n");
        if (choices.ServerFingerprint is { } fingerprint)
        {
            ini.Append("Fingerprint=").Append(fingerprint).Append("\r\n");
        }

        return new UTF8Encoding(false).GetBytes(ini.ToString());
    }
}
