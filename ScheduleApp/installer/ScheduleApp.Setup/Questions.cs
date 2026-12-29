using System.Globalization;
using Spectre.Console;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Terminal;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup;

/// <summary>
/// What setup asks, in the terminal (docs/adr/0026), in the order <see cref="SetupFlow.Next"/> says: the PC's role, what
/// to change, which ScheduleApp Server (found on the network or typed, checked, its fingerprint shown to compare), the postgres
/// password where someone else installed PostgreSQL (checked as it's typed), and what setup will do, to go ahead with.
/// </summary>
internal sealed class Questions(SetupFlow flow, IServerLookup servers, IPostgresPasswordCheck postgres, Func<SetupAnswers, InstallPlan> planFor, int serverPort)
{
    private const string Workstation = "A workstation: the app, reaching ScheduleApp Server on the server's PC";
    private const string ServersPc = "The server's PC: ScheduleApp Server, PostgreSQL 19 with pgAdmin, and the app (the shop's data is kept here)";
    private const string Another = "Another PC, by its name";

    private IReadOnlyList<ServerCheck>? found;

    /// <summary>The answers, or null when setup was told not to go ahead.</summary>
    public async Task<SetupAnswers?> AskAsync(CancellationToken ct)
    {
        var answers = new SetupAnswers();
        while (flow.Next(answers) is { } question)
        {
            answers = question switch
            {
                SetupQuestion.Role => await RoleAsync(answers, ct),
                SetupQuestion.Change => Change(answers),
                SetupQuestion.Server => await ServerAsync(answers, ct),
                SetupQuestion.ClockPort => ClockPort(answers),
                SetupQuestion.PostgresPassword => await PostgresPasswordAsync(answers, ct),
                _ => Confirm(answers) ? answers with { Confirmed = true } : null!,
            };
            if (answers is null)
            {
                return null;
            }
        }

        return answers;
    }

    private async Task<SetupAnswers> RoleAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("What is this PC in the shop?");
        Terminal.Note("A shop has one server's PC, which keeps the shop's data, and any number of workstations.");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().AddChoices(Workstation, ServersPc));
        Terminal.Log($"   chose: {choice}");
        var role = choice == ServersPc ? PcRole.Server : PcRole.Workstation;
        return await TakesRoleAsync(role, ct) ? answers with { Role = role } : answers;
    }

    // A second server's PC is one too many, unless the server is moving: said before it's taken.
    private async Task<bool> TakesRoleAsync(PcRole role, CancellationToken ct)
    {
        if (role != PcRole.Server || flow.OtherServerNote(role, await FoundAsync(ct)) is not { } note)
        {
            return true;
        }

        Terminal.Problem(note);
        return AnsiConsole.Confirm("   Make this PC the server's PC all the same?", defaultValue: false);
    }

    private SetupAnswers Change(SetupAnswers answers)
    {
        Terminal.Part("ScheduleApp is installed on this PC");
        Terminal.Note(flow.RoleNowText);
        var choices = flow.ChangeOptions.ToDictionary(action => $"{SetupFlow.Describe(action).Title}: {SetupFlow.Describe(action).Detail}");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   What's to change?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Change = choices[choice] };
    }

    private async Task<SetupAnswers> ServerAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("Which ScheduleApp Server does this PC use?");
        var answered = (await FoundAsync(ct)).Where(server => server.Answered).ToList();
        ServerCheck check;
        if (flow.OnlyServer(answered) is { } only && AnsiConsole.Confirm($"   Use {only.Label}, at {only.Address}?"))
        {
            check = only;
        }
        else
        {
            var labels = answered.ToDictionary(server => $"{server.Label}, at {server.Address}");
            var choice = labels.Count == 0
                ? Another
                : AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   These answered on the shop's network:").AddChoices([.. labels.Keys, Another]));
            if (choice != Another)
            {
                check = labels[choice];
            }
            else
            {
                if (labels.Count == 0)
                {
                    Terminal.Note("No ScheduleApp Server answered on the shop's network.");
                }

                var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The server's PC's name (office-pc) or its address:")
                    .Validate(text => ServerAddressRules.TryNormalize(text, out _, out var problem) ? ValidationResult.Success() : ValidationResult.Error(Markup.Escape(problem!))));
                ServerAddressRules.TryNormalize(typed, out var address, out _);
                check = await AnsiConsole.Status().StartAsync(Markup.Escape($"Checking {address}…"), _ => servers.CheckAsync(address!, null, ct));
            }
        }

        Terminal.Log($"   chose: {check.Address}");
        if (!check.Answered)
        {
            Terminal.Problem(check.Problem!);
            return AnsiConsole.Confirm("   Install anyway? The app will reach ScheduleApp Server at this address once it answers.", defaultValue: false)
                ? answers with { Server = check, InstallAnyway = true }
                : answers;
        }

        Terminal.Line($"{check.Label}", "answered");
        if (flow.VersionNote(check) is { } note)
        {
            Terminal.Problem(note);
        }

        Terminal.Note("Its certificate's fingerprint, as Settings → Server Certificate shows it on the server's PC:");
        Terminal.Note(check.Fingerprint ?? "");
        var trust = AnsiConsole.Confirm("   Trust this certificate? (Otherwise the app shows it at its first sign-in.)", defaultValue: true);
        return answers with { Server = check, TrustCertificate = trust };
    }

    private SetupAnswers ClockPort(SetupAnswers answers)
    {
        Terminal.Part("The punch clocks' port");
        Terminal.Note("The clocks send their punches to this PC, on the port in each clock's menu (8080 on the earlier ScheduleApp's).");
        Terminal.Note("Bring the earlier ScheduleApp's data over first: it's copied into an empty database alone.");
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The port, or 0 to take no uploads:")
            .DefaultValue((flow.Machine.ClockPort == 0 ? 8080 : flow.Machine.ClockPort).ToString(CultureInfo.InvariantCulture))
            .Validate(text => ServerPortRules.TryReadClockPort(text, serverPort, out _, out var problem) ? ValidationResult.Success() : ValidationResult.Error(Markup.Escape(problem!))));
        ServerPortRules.TryReadClockPort(typed, serverPort, out var port, out _);
        Terminal.Log($"   chose: {port}");
        return answers with { ClockPort = port };
    }

    private async Task<SetupAnswers> PostgresPasswordAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("PostgreSQL's postgres password");
        Terminal.Note("PostgreSQL 19 was installed on this PC before. Setup needs its postgres account's password, chosen when it was");
        Terminal.Note("installed, once: it's kept for this PC's administrators alone, so no setup asks for it again.");
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The postgres account's password:").Secret()
            .Validate(text => PostgresInstallRules.PasswordProblem(text) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success()));
        if (flow.Needs(answers).Password == PasswordSource.AskUnchecked)
        {
            return answers with { PostgresPassword = typed };
        }

        var result = await AnsiConsole.Status().StartAsync("Checking it with PostgreSQL…", _ => postgres.CheckAsync(flow.Machine.PostgresFolder, typed, ct));
        if (!result.Right)
        {
            Terminal.Problem(result.Problem ?? "PostgreSQL refused it.");
            return answers;
        }

        Terminal.Line("PostgreSQL took it", "right");
        return answers with { PostgresPassword = typed, PostgresPasswordChecked = true };
    }

    private bool Confirm(SetupAnswers answers)
    {
        var plan = planFor(answers);
        Terminal.Part("Setup will");
        foreach (var prerequisite in plan.Prerequisites)
        {
            Terminal.Line(prerequisite.Title);
        }

        foreach (var step in plan.Steps)
        {
            Terminal.Line(step.Title);
        }

        if (plan.Choices.PasswordSource == PasswordSource.Generate && plan.Prerequisites.Any(step => step.Package == SetupPackages.PostgreSql))
        {
            Terminal.Note("Setup makes PostgreSQL's postgres password, keeps it for this PC's administrators, and shows it at the end.");
        }

        Terminal.Note("If anything fails, setup puts ScheduleApp and the shop's data back as they were.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }

    private async Task<IReadOnlyList<ServerCheck>> FoundAsync(CancellationToken ct) =>
        found ??= await AnsiConsole.Status().StartAsync("Looking for ScheduleApp Server on the shop's network…", _ => servers.FindAsync(ct));
}
