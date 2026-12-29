using Spectre.Console;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Terminal;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup;

/// <summary>
/// ScheduleApp's setup (docs/adr/0026), a run as every app's has (<see cref="SetupWork"/>): the PC read; the questions
/// asked (or IT's answers taken); the prerequisites installed, for good; then ScheduleApp's own changes as one transaction.
/// </summary>
internal sealed class SetupRun(SetupOptions options) : SetupWork(options)
{
    private readonly SetupOptions options = options;

    protected override async Task<int> ChangeAsync(TransactionRunner runner, PayloadReader payload, string version)
    {
        var (plan, machine, answers, code) = await DecideAsync(version);
        return plan is null ? code : await InstallAsync(runner, payload, plan, machine, answers!, version);
    }

    // The PC read, the questions asked (or IT's answers taken), and the plan made; or why there's nothing to do.
    private async Task<(InstallPlan? Plan, Machine Machine, SetupAnswers? Answers, int Code)> DecideAsync(string version)
    {
        var postgres = new LocalPostgres();
        var machine = (Machine)await KeptPassword.TriedAsync(MachineReader.Read(Identity, version, Ports), Identity.App, postgres, CancellationToken.None);
        Describe(machine, machine.HasServer ? ("ScheduleApp Server", "this PC's") : null);
        var flow = new SetupFlow(machine, options.Uninstall, Identity);
        if (flow.Start == SetupStart.Newer)
        {
            Terminal.End(flow.NewerText, failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        if (flow.Start != SetupStart.Uninstall && ServerSettings.Problem(Identity) is { } unreadable)
        {
            Terminal.End($"{unreadable} Nothing was changed.", failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        if (flow.Start == SetupStart.Update)
        {
            Terminal.Note(flow.UpdateText);
        }

        var servers = new NetworkServerLookup(Identity.Port);
        var host = new Host();
        InstallPlan PlanFor(SetupAnswers answers) =>
            InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, host), Identity);
        var answers = options.Unattended ? await UnattendedAsync(flow) : await new Questions(flow, servers, postgres, PlanFor, Identity.Port).AskAsync(CancellationToken.None);
        if (answers is null)
        {
            Terminal.End("Nothing was changed.");
            return (null, machine, null, options.Unattended ? ExitCodes.Failed : ExitCodes.Cancelled);
        }

        var plan = PlanFor(answers);
        if (ServerPortRules.ProblemFor(machine, plan) is { } problem)
        {
            Terminal.End($"{problem} Nothing was changed.", failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        return (plan, machine, answers, ExitCodes.Success);
    }

    // The app closed, the prerequisites installed for good, then ScheduleApp's own changes as one transaction.
    private async Task<int> InstallAsync(TransactionRunner runner, PayloadReader payload, InstallPlan plan, Machine machine, SetupAnswers answers, string version)
    {
        if (!AppClosed())
        {
            Terminal.End("ScheduleApp is open on this PC. Close it, then run setup again. Nothing was changed.", failed: true);
            return ExitCodes.Cancelled;
        }

        var postgres = new PostgresPassword(plan.Choices.PasswordSource, plan.Choices.PostgresPassword, KeptPassword.FileFor(Identity.App));
        if (await InstallPrerequisitesAsync([.. plan.Prerequisites.Select(step => step.Package!)], payload, postgres) is not { } restart)
        {
            return ExitCodes.Failed;
        }

        if (plan.Prerequisites.Count > 0)
        {
            machine = MachineReader.Read(Identity, version, Ports);
            if (!await PasswordOfItsDataAsync(machine, postgres))
            {
                return ExitCodes.Failed;
            }
        }

        var steps = StepFactory.Build(new StepInputs(plan, machine, Identity, payload, Environment.ProcessPath!));
        var outcome = await TransactionAsync(runner, steps, InstallPlanRules.Heading(plan.Action, machine), version);
        return await EndAsync(outcome, restart, () => DoneAsync(plan, version, answers, postgres));
    }

    // IT's run: its answers from the command line; a typed postgres password checked before anything changes.
    private async Task<SetupAnswers?> UnattendedAsync(SetupFlow flow)
    {
        if (flow.Unattended(options.Request, out var answers) is { } refused)
        {
            Terminal.End(refused, failed: true);
            return null;
        }

        if (answers.PostgresPassword is { } password && flow.Needs(answers).Password == PasswordSource.Ask)
        {
            if (!await PasswordRightAsync(flow.Machine, password))
            {
                return null;
            }

            answers = answers with { PostgresPasswordChecked = true };
        }

        return answers;
    }

    private async Task DoneAsync(InstallPlan plan, string version, SetupAnswers answers, PostgresPassword postgres)
    {
        Terminal.End(plan.Action switch
        {
            SetupAction.Uninstall => "ScheduleApp was removed. PostgreSQL, .NET and the shop's data are still here.",
            SetupAction.Update => $"ScheduleApp was updated to {version}.",
            SetupAction.Repair => "ScheduleApp was repaired.",
            SetupAction.ChangeClockPort => plan.Choices.ClockPort == 0 ? "ScheduleApp Server takes no uploads from the punch clocks." : "ScheduleApp Server takes the punch clocks' uploads.",
            SetupAction.ChangeAddress or SetupAction.RemoveServer => $"The app on this PC reaches ScheduleApp Server at {plan.Choices.ServerAddress}.",
            _ => plan.Role == PcRole.Server ? $"ScheduleApp {version} and ScheduleApp Server are installed, and ScheduleApp Server is running." : $"ScheduleApp {version} is installed.",
        });
        if (plan.Action == SetupAction.Uninstall)
        {
            return;
        }

        if (plan.Role == PcRole.Server)
        {
            Terminal.Note($"The shop's other PCs reach ScheduleApp Server at {ServerAddressRules.ForPc(Environment.MachineName, Identity.Port)}; their setup finds it.");
            if (RegistryPlaces.Values(RegistryRoot.LocalMachine, Identity.RegistryKey)?.FirstOrDefault(value => value.Name == "ServerCertificateFingerprint")?.Text is { } fingerprint)
            {
                Terminal.Note($"Its certificate's fingerprint, for them to compare: {fingerprint}");
            }

            Terminal.Note(plan.Choices.ClockPort == 0
                ? "It takes no punches from the clocks yet. Bring the earlier ScheduleApp's data over first, then run setup again and change the punch clocks' port."
                : $"The punch clocks send their punches to this PC ({Environment.MachineName}), port {plan.Choices.ClockPort}.");
            SayPostgresPassword(postgres);
            if (await OnPublicNetworkAsync())
            {
                Terminal.Problem("Windows takes this PC's network for a Public one, which keeps the shop's other PCs out: set it to Private in Settings → Network & internet.");
            }
        }

        OfferToOpen(answers.Confirmed);
    }

    private async Task<bool> OnPublicNetworkAsync()
    {
        var result = await Ports.Programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-Command", "Get-NetConnectionProfile | ForEach-Object { $_.NetworkCategory }"], null, null, CancellationToken.None);
        return result.Output.Split('\n').Any(line => line.Trim() == "Public");
    }
}
