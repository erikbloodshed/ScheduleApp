using System.Globalization;
using System.Text;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup;

/// <summary>What the steps of an install are made from: the plan, the PC as it is now, the install's names, what setup carries.</summary>
/// <param name="SetupExe">Setup's own exe, which the install keeps a copy of.</param>
/// <param name="UserPassFile">The Windows user installing's pgpass.conf (<see cref="AppRole.UserPassFile"/>; a test's own file in Setup.Tests).</param>
public sealed record StepInputs(InstallPlan Plan, Machine Machine, InstallIdentity Identity, PayloadReader Payload, string SetupExe, string UserPassFile);

/// <summary>
/// The transaction's steps for a plan (the repository's docs/adr/0003): each planned step made into the steps that do it, with the paths,
/// names and settings of the install's <see cref="InstallIdentity"/>, so a test copy never touches the shop's.
/// </summary>
public static class StepFactory
{
    public const string Publisher = "Tinapayan Festival Bakeshoppe";

    public static IReadOnlyList<ITransactionStep> Build(StepInputs inputs)
    {
        var steps = new List<ITransactionStep>();

        // Asked as the app's API is checked, once the steps on the database have run.
        bool DatabaseLeftToApp() => steps.OfType<AsAppRoleStep>().Any(step => step.Skipped || step.Step is UpdateDatabaseStep { LeftToApp: true });
        foreach (var step in inputs.Plan.Steps)
        {
            steps.AddRange(Make(inputs, step, DatabaseLeftToApp));
        }

        return steps;
    }

    private static IEnumerable<ITransactionStep> Make(StepInputs inputs, PlannedStep step, Func<bool> databaseLeftToApp) => step.Kind switch
    {
        StepKind.CacheSetup or StepKind.StageFiles or StepKind.SwapFolder or StepKind.RemoveFolder or StepKind.RemoveCachedSetup or StepKind.RemoveMsi
            => Files(inputs, step),
        StepKind.Settings or StepKind.RemoveSettings or StepKind.Shortcuts or StepKind.RemoveShortcuts or StepKind.UninstallEntry or StepKind.RemoveUninstallEntry
            => Settings(inputs, step),
        StepKind.KeepOtherPcsPassword or StepKind.LetOtherPcsIn or StepKind.KeepOtherPcsOut => Network(inputs, step),
        StepKind.KeepPostgresPassword or StepKind.SetUpDatabase or StepKind.MakeSection or StepKind.SetUpApi or StepKind.ReaderAccess
            or StepKind.CopyDatabase or StepKind.UpdateDatabase
            => Database(inputs, step),
        _ => Api(inputs, step, databaseLeftToApp),
    };

    // The install's files: setup's copy of itself, the new version staged and swapped in, the MSI's taken over, an uninstall's set aside.
    private static IEnumerable<ITransactionStep> Files(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, payload, setupExe, _) = inputs;
        var version = payload.Manifest.Version;
        switch (step.Kind)
        {
            case StepKind.CacheSetup:
                yield return new CacheSetupStep(identity, version, setupExe, step.Title);
                break;
            case StepKind.StageFiles:
                yield return new StageFilesStep(plan.Choices.Api ? payload.Source(identity.App.Api!.Folder, Payload.App, Payload.Service, Payload.Scripts) : payload.Source("", Payload.App, Payload.Scripts),
                    identity.StagedFolder, step.Title);
                break;
            case StepKind.RemoveMsi:
                yield return new RemoveMsiStep(identity.App.MsiUpgradeCode, MsiProperties(machine), step.Title);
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

    // The database's name beside the app and the app's API and in HKLM, the shortcuts and the entry in Apps & features.
    private static IEnumerable<ITransactionStep> Settings(StepInputs inputs, PlannedStep step)
    {
        var (plan, _, identity, payload, _, _) = inputs;
        switch (step.Kind)
        {
            case StepKind.Settings:
                yield return new WriteFileStep(Path.Combine(identity.InstallFolder, InstallationIniName), InstallationIni(plan.Choices.Database, plan.Choices.MoveFrom, plan.Choices.Server), step.Title);
                if (plan.Choices.Api)
                {
                    yield return new WriteFileStep(Path.Combine(Path.GetDirectoryName(identity.ServiceExe)!, InstallationIniName), InstallationIni(plan.Choices.Database), step.Title);
                }

                var values = new Dictionary<string, RegistryValueData?>
                {
                    [MachineReader.DatabaseNameValue] = RegistryValueData.Of(MachineReader.DatabaseNameValue, plan.Choices.Database),
                    [MachineReader.DatabaseServerValue] = plan.Choices.Server is { } server ? RegistryValueData.Of(MachineReader.DatabaseServerValue, server) : null,
                };
                if (plan.Choices is { MakesSection: true, MoveFrom: not null })
                {
                    values[DataMovedByValue] = RegistryValueData.Of(DataMovedByValue, payload.Manifest.Version);
                }

                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey, values, removeKey: false, "Its settings in the registry");
                break;
            case StepKind.RemoveSettings:
                // The PC's kept postgres password stays (PostgresPasswordKept): PostgreSQL stays too.
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey,
                    new Dictionary<string, RegistryValueData?> { [MachineReader.DatabaseNameValue] = null, [MachineReader.DatabaseServerValue] = null, [DataMovedByValue] = null }, removeKey: false, step.Title);
                break;
            case StepKind.Shortcuts when identity.IsShop:
                foreach (var shortcut in Shortcuts(identity))
                {
                    yield return new ShortcutStep(shortcut, identity.AppExe, identity.InstallFolder, identity.App.About, step.Title);
                }

                break;
            case StepKind.RemoveShortcuts when identity.IsShop:
                foreach (var shortcut in Shortcuts(identity))
                {
                    yield return new RemoveFileStep(shortcut, step.Title);
                }

                break;
            case StepKind.UninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, UninstallEntry(identity, payload.Manifest.Version, payload), removeKey: false, step.Title);
                break;
            case StepKind.RemoveUninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, new Dictionary<string, RegistryValueData?>(), removeKey: true, step.Title);
                break;
        }
    }

    // PostgreSQL set up for the app and the app's API, and the shop's database copied aside and brought up to the new
    // version, each as the app's role only where the user installing has its password.
    private static IEnumerable<ITransactionStep> Database(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, _, _, userPassFile) = inputs;
        var bin = Bin(machine.PostgresFolder);
        var superuser = Superuser(inputs);
        var appRole = new PostgresTarget(bin, PostgresPortRules.Default, identity.App.Role, userPassFile);
        switch (step.Kind)
        {
            case StepKind.KeepPostgresPassword when plan.Choices.PostgresPassword is { } typed:
                yield return new KeepPostgresPasswordStep(typed, step.Title);
                break;
            case StepKind.SetUpDatabase:
                yield return new SetUpDatabaseStep(identity.App.Role, superuser, userPassFile, step.Title);
                break;
            case StepKind.MakeSection:
                yield return new MakeSectionStep(superuser, plan.Choices.Database, identity.IsShared(plan.Choices.Database), identity.App.Section, identity.App.Role, step.Title);
                break;
            case StepKind.SetUpApi:
                yield return new SetUpApiStep(identity, superuser, step.Title);
                break;
            case StepKind.ReaderAccess:
                yield return new ReaderAccessStep(superuser, plan.Choices.Database, identity.App.Section, identity.App.Role, identity.ReaderRole, step.Title);
                break;
            case StepKind.CopyDatabase:
                yield return new AsAppRoleStep(identity.IsShared(plan.Choices.Database)
                    ? new CopySectionStep(appRole, plan.Choices.Database, identity.App.Section, step.Title)
                    : new CopyDatabaseStep(appRole, plan.Choices.Database, step.Title), identity.App.Role, userPassFile);
                break;
            case StepKind.UpdateDatabase:
                yield return new AsAppRoleStep(
                    new UpdateDatabaseStep(identity.App, identity.StagedFolder, appRole, plan.Choices.Database, plan.Choices.MoveFrom, step.Title), identity.App.Role, userPassFile);
                break;
        }
    }

    // postgres, on this PC, its password the one kept, or the one typed, once it's kept.
    private static PostgresTarget Superuser(StepInputs inputs) => new(Bin(inputs.Machine.PostgresFolder), PostgresPortRules.Default, "postgres",
        inputs.Plan.Choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked ? KeptPassword.NewFile : KeptPassword.FileFor(inputs.Identity.App));

    private static string Bin(string? postgresFolder) =>
        Path.Combine(postgresFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL", "19"), "bin");

    // Another PC's database opened from this one, or this one's let open to the others (the repository's docs/adr/0005).
    private static IEnumerable<ITransactionStep> Network(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, _, _, userPassFile) = inputs;
        var access = new NetworkAccess(Superuser(inputs), identity.App.Role, MachineReader.PostgresService,
            new FirewallRule(identity.DatabaseFirewallRule, "TCP", PostgresPortRules.Default, "Lets the shop's apps on its other PCs open their data in this PC's PostgreSQL, encrypted."),
            new FirewallRule(identity.EarlierDatabaseFirewallRule, "TCP", PostgresPortRules.Default, $"Lets {identity.AppName} on the shop's other PCs open its data in this PC's PostgreSQL."));
        ITransactionStep? made = step.Kind switch
        {
            StepKind.KeepOtherPcsPassword when plan.Choices is { Server: { } server, RolePassword: { } password } => new KeepOtherPcsPasswordStep(
                new PostgresTarget(Bin(machine.PostgresToolsFolder), PostgresPortRules.Default, identity.App.Role, userPassFile, server), plan.Choices.Database, password, step.Title),
            StepKind.LetOtherPcsIn => new LetOtherPcsInStep(access, step.Title),
            StepKind.KeepOtherPcsOut => new KeepOtherPcsOutStep(access, step.Title),
            _ => null,
        };
        return made is null ? [] : [made];
    }

    // The app's API's service and its firewall rule.
    private static IEnumerable<ITransactionStep> Api(StepInputs inputs, PlannedStep step, Func<bool> databaseLeftToApp)
    {
        var identity = inputs.Identity;
        ITransactionStep? made = step.Kind switch
        {
            StepKind.StopService => new StopServiceStep(identity.ServiceName, step.Title),
            StepKind.Service => new ServiceStep(Service(identity), step.Title),
            StepKind.RemoveService => new RemoveServiceStep(identity.ServiceName, step.Title),
            StepKind.FirewallRules => new FirewallRulesStep(FirewallRules(identity), step.Title),
            StepKind.RemoveFirewallRules => new RemoveFirewallRulesStep(FirewallRules(identity), step.Title),
            StepKind.StartService => new StartServiceStep(identity.ServiceName, identity.ServiceDataFolder, step.Title),
            StepKind.CheckApi => new CheckApiStep(identity, inputs.Payload.Manifest.Version, databaseLeftToApp, step.Title),
            _ => null,
        };
        return made is null ? [] : [made];
    }

    /// <summary>The app's API's service as the MSI set it (the repository's docs/adr/0003); a test copy's told its own data folder.</summary>
    public static ServiceConfig Service(InstallIdentity identity) => new(
        identity.ServiceName,
        $"{identity.DisplayName} {identity.ApiTitle}",
        $"Serves {identity.AppName}'s {identity.App.Api!.Serves}, read-only, to the shop's other apps on port {identity.Port.ToString(CultureInfo.InvariantCulture)}.",
        $"\"{identity.ServiceExe}\"" + (identity.IsShop ? "" : $" --data-folder \"{identity.ServiceDataFolder}\""),
        $@"NT SERVICE\{identity.ServiceName}",
        StartsWithWindows: true);

    /// <summary>Its rule, as the MSI made it: TCP on its port, from the local subnet, on private networks.</summary>
    public static IReadOnlyList<FirewallRule> FirewallRules(InstallIdentity identity) =>
    [
        new(identity.FirewallRule, "TCP", identity.Port, $"Lets the shop's other apps, on its other PCs, read the {identity.App.Api!.Serves} from the {identity.AppName} {identity.ApiTitle}."),
    ];

    /// <summary>The settings beside the app and the app's API, which they read over their own appsettings.json (InstallationSettings).</summary>
    public const string InstallationIniName = "installation.ini";

    /// <summary>
    /// The registry value naming the version whose install moved the data into the database the apps share: Undo-Update.ps1
    /// goes back to the database it was moved from only from that one, as a later update's undoing would lose what was saved since.
    /// </summary>
    public const string DataMovedByValue = "DataMovedBy";

    /// <summary>
    /// [Database] Name=, the database the app and the app's API open on this PC, and the app's alone: MoveFrom=, the one it
    /// had to itself, which it moves its data from as it opens where setup left that to it; and Server=, the PC the database
    /// is on where that's another one.
    /// </summary>
    public static byte[] InstallationIni(string database, string? moveFrom = null, string? server = null) =>
        new UTF8Encoding(false).GetBytes($"[Database]\r\nName={database}\r\n"
            + (moveFrom is null ? "" : $"MoveFrom={moveFrom}\r\n") + (server is null ? "" : $"Server={server}\r\n"));

    // The database's name the MSI had, and the PC it's on, so a rollback puts it back with them.
    private static Dictionary<string, string> MsiProperties(Machine machine) =>
        new[] { ("DATABASENAME", machine.DatabaseName), ("DATABASESERVER", machine.DatabaseServer) }
            .Where(property => property.Item2 is { Length: > 0 })
            .ToDictionary(property => property.Item1, property => property.Item2!);

    public static string[] Shortcuts(InstallIdentity identity) =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), identity.DisplayName + ".lnk"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), identity.DisplayName + ".lnk"),
    ];

    /// <summary>The install's entry in Apps &amp; features: Modify and Uninstall run setup's copy of itself.</summary>
    public static Dictionary<string, RegistryValueData?> UninstallEntry(InstallIdentity identity, string version, PayloadReader payload)
    {
        var cached = CacheSetupStep.CachedExe(identity, version);
        var instance = identity.IsShop ? "" : $" --test-instance {identity.Test}";
        var kilobytes = (int)Math.Min(int.MaxValue, payload.Manifest.Files.Where(file => file.Part != Payload.Prerequisites).Sum(file => file.Length) / 1024);
        return new Dictionary<string, RegistryValueData?>
        {
            ["DisplayName"] = RegistryValueData.Of("DisplayName", identity.DisplayName),
            ["DisplayVersion"] = RegistryValueData.Of("DisplayVersion", version),
            ["Publisher"] = RegistryValueData.Of("Publisher", Publisher),
            ["DisplayIcon"] = RegistryValueData.Of("DisplayIcon", identity.AppExe),
            ["InstallLocation"] = RegistryValueData.Of("InstallLocation", identity.InstallFolder),
            ["UninstallString"] = RegistryValueData.Of("UninstallString", $"\"{cached}\" --uninstall{instance}"),
            ["QuietUninstallString"] = RegistryValueData.Of("QuietUninstallString", $"\"{cached}\" --uninstall --yes{instance}"),
            ["ModifyPath"] = RegistryValueData.Of("ModifyPath", $"\"{cached}\"{instance}"),
            ["NoRepair"] = RegistryValueData.Of("NoRepair", 1),
            ["EstimatedSize"] = RegistryValueData.Of("EstimatedSize", kilobytes),
            [identity.SetupMarker] = RegistryValueData.Of(identity.SetupMarker, 1),
        };
    }
}
