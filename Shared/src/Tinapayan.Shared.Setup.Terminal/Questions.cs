using Spectre.Console;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// What setup asks, in the terminal (the repository's docs/adr/0003), in the order <see cref="SetupFlow.Next"/> says: on a first install
/// where the database is, its name, and whether this PC runs the app's API, or the app's password on the PC that holds it; run again, what to change; the postgres password where
/// someone else installed PostgreSQL (checked as it's typed); and what setup will do, to go ahead with.
/// </summary>
internal sealed class Questions(SetupFlow flow, IPostgresPasswordCheck postgres, Func<SetupAnswers, InstallPlan> planFor)
{
    /// <summary>The answers, from those there are already (<paramref name="answers"/>), or null when setup was told not to go ahead.</summary>
    public async Task<SetupAnswers?> AskAsync(SetupAnswers answers, CancellationToken ct)
    {
        while (flow.Next(answers) is { } question)
        {
            answers = question switch
            {
                SetupQuestion.Place => Place(answers),
                SetupQuestion.OtherPc => OtherPc(answers),
                SetupQuestion.RolePassword => await RolePasswordAsync(answers, ct),
                SetupQuestion.Database => Database(answers),
                SetupQuestion.Api => Api(answers),
                SetupQuestion.Change => Change(answers),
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

    private SetupAnswers Place(SetupAnswers answers)
    {
        var app = flow.Identity.AppName;
        Terminal.Part("Where the shop's database is");
        Terminal.Note($"One PC holds it, in PostgreSQL. {app} on the shop's other PCs opens it over the shop's network, encrypted.");
        var choices = new Dictionary<string, DatabasePlace>
        {
            ["On this PC, which alone opens it"] = DatabasePlace.ThisPc,
            [$"On this PC, and {app} on the shop's other PCs opens it too"] = DatabasePlace.ThisPcForOthers,
            [$"On another PC, where {app} is set up already"] = DatabasePlace.OtherPc,
        };
        if (!flow.Identity.IsShop)
        {
            choices.Remove(choices.Single(choice => choice.Value == DatabasePlace.ThisPcForOthers).Key);
        }

        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   Where is it?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Place = choices[choice] };
    }

    private SetupAnswers OtherPc(SetupAnswers answers)
    {
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   That PC's name, or its address:")
            .Validate(text => flow.OtherPcProblem(new SetupAnswers { Server = text }) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success()));
        Terminal.Log($"   chose: {OtherPcRules.Clean(typed)}");
        return answers with { Server = typed };
    }

    private async Task<SetupAnswers> RolePasswordAsync(SetupAnswers answers, CancellationToken ct)
    {
        var (app, server) = (flow.Identity.AppName, flow.ServerAfter(answers)!);
        Terminal.Part($"{app}'s password for the database on {server}");
        Terminal.Note($"{app}'s setup on {server} shows it, as it lets the shop's other PCs in. It's kept for this Windows user.");
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The password:").Secret()).Trim();
        if (flow.Machine.PostgresToolsFolder is not { } tools)
        {
            Terminal.Note("Setup tries it once PostgreSQL's command-line tools are installed here, before anything of the app's changes.");
            return answers with { RolePassword = typed };
        }

        var result = await AnsiConsole.Status().StartAsync($"Trying it on {server}…",
            _ => postgres.CheckOtherPcAsync(tools, server, flow.Identity.App, flow.DatabaseAfter(answers), typed, ct));
        if (result.Right)
        {
            Terminal.Line($"PostgreSQL on {server} took it", "right");
            return answers with { RolePassword = typed, RolePasswordChecked = true };
        }

        // A password refused is asked again; anything else is put right by the PC's name or the database's, asked again too.
        Terminal.Problem(result.Problem ?? "PostgreSQL refused it.");
        return result.Refused ? answers : answers with { Server = null, Database = null };
    }

    private SetupAnswers Database(SetupAnswers answers)
    {
        Terminal.Part("The database");
        Terminal.Note($"The app{(flow.Identity.OffersApi ? $" and the {flow.Identity.ApiTitle}" : "")} keep{(flow.Identity.OffersApi ? "" : "s")} the shop's {flow.Identity.App.Keeps} in a PostgreSQL database of this name.");
        if (flow.ServerAfter(answers) is { } server)
        {
            Terminal.Note($"Here, the name it has on {server}.");
        }

        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   Its name:").DefaultValue(flow.DefaultDatabase)
            .Validate(text => flow.DatabaseProblem(new SetupAnswers { Database = text }) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success()));
        Terminal.Log($"   chose: {SetupPlanRules.CleanDatabaseName(typed)}");
        return answers with { Database = typed };
    }

    private SetupAnswers Api(SetupAnswers answers)
    {
        Terminal.Part($"The {flow.Identity.ApiTitle}");
        Terminal.Note($"Only on the PC that holds the database: it serves the {flow.Identity.App.Api!.Serves} to the shop's other apps,");
        Terminal.Note("on its other PCs, as a Windows service.");
        var chosen = AnsiConsole.Confirm($"   Does this PC run the {flow.Identity.ApiTitle}?", defaultValue: false);
        Terminal.Log($"   chose: {(chosen ? $"the {flow.Identity.ApiTitle}" : $"no {flow.Identity.ApiTitle}")}");
        return answers with { Api = chosen };
    }

    private SetupAnswers Change(SetupAnswers answers)
    {
        Terminal.Part($"{flow.Identity.AppName} is installed on this PC");
        Terminal.Note(flow.NowText);
        var choices = flow.ChangeOptions.ToDictionary(action => $"{flow.Describe(action).Title}: {flow.Describe(action).Detail}");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   What's to change?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Change = choices[choice] };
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

        Terminal.Note($"If anything fails, setup puts {flow.Identity.AppName} and the shop's data back as they were.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }
}
