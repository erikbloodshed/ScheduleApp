using System.Diagnostics;
using Spectre.Console;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Terminal;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Screen = Tinapayan.Shared.Setup.Terminal.Terminal;

namespace Tinapayan.Shared.Setup.All;

/// <summary>
/// One run of the setup of all the apps (the repository's docs/adr/0012): what's installed here looked at, which apps and
/// where the data is asked once, then each app's own setup run in this window, one after another. Each is whole or put back,
/// by its own setup; one that didn't end well stops the rest, unless whoever installs says to go on.
/// </summary>
internal sealed class AllAppsRun(AllAppsOptions options)
{
    /// <summary>
    /// This setup's own folder, for administrators alone: its logs, and an app's setup while it runs. Straight in ProgramData,
    /// where nobody else can put a folder of theirs in its place.
    /// </summary>
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanSetup");

    private static string RunFolder => Path.Combine(Folder, "Run");

    // Catppuccin Latte's blue, which is no one app's.
    private static readonly (byte Red, byte Green, byte Blue) Accent = (30, 102, 245);

    public async Task<int> RunAsync()
    {
        Folders.TakeOver(Folder);
        Folders.Protect(Folder);
        Screen.Open(Accent, Path.Combine(Folder, "Logs"));
        using var turn = Lifeline.TakeTurn(@"Global\TinapayanSystems-Setup", TimeSpan.FromSeconds(3));
        if (turn is null)
        {
            Screen.End("Another setup of the shop's apps is running on this PC. Let it finish, then run this one again.", failed: true);
            return 1618;
        }

        DeleteRunFolder();
        try
        {
            using var payload = Payload.Open(Environment.ProcessPath!);
            return await InstallAsync(payload);
        }
        catch (DamagedSetupException damaged)
        {
            Screen.End(damaged.Message, failed: true);
            return ExitCodes.Failed;
        }
        finally
        {
            DeleteRunFolder();
        }
    }

    private async Task<int> InstallAsync(PayloadReader payload)
    {
        Screen.Title($"Tinapayan Systems Setup {payload.Manifest.Version}{(options.TestInstance is { } test ? $", test copies \"{test}\"" : "")}");
        var flow = new AllAppsFlow([.. (await SetupsAsync(payload)).Select(setup => new AppHere(setup, InstalledVersion(setup.App)))]);
        Screen.Part("Looking at this PC");
        foreach (var app in flow.Apps)
        {
            Screen.Line(app.Name, app.Said);
        }

        var (chosen, problem) = Choose(flow);
        if (problem is not null)
        {
            Screen.End($"{problem} Nothing was changed.", failed: true);
            return ExitCodes.Failed;
        }

        if (chosen.Count == 0)
        {
            Screen.End(options.Yes ? "Every app on this PC is up to date. Nothing was changed." : "Nothing was changed.");
            return options.Yes ? ExitCodes.Success : ExitCodes.Cancelled;
        }

        var place = AllAppsFlow.AsksPlace(chosen) ? Place() : null;
        if (place is null && AllAppsFlow.AsksPlace(chosen))
        {
            Screen.End("Say where the shop's data is: --this-pc or --other-pcs. Where it's on another PC, run this setup without --yes, as it asks each app's password. Nothing was changed.", failed: true);
            return ExitCodes.Failed;
        }

        if (!options.Yes && !Confirmed(chosen))
        {
            Screen.End("Nothing was changed.");
            return ExitCodes.Cancelled;
        }

        var outcomes = await RunEachAsync(payload, chosen, place);
        Say(chosen, outcomes);
        return AllAppsFlow.ExitCode(outcomes);
    }

    private static async Task<IReadOnlyList<AppSetup>> SetupsAsync(PayloadReader payload)
    {
        var listed = payload.Manifest.Files.SingleOrDefault(file => file is { Part: AppSetup.Part, Path: AppList.FileName })
            ?? throw new DamagedSetupException("This setup carries no list of its apps: it wasn't built as Build-AllSetup makes it.");
        var path = Path.Combine(RunFolder, AppList.FileName);
        await payload.ExtractAsync(listed, path, CancellationToken.None);
        await using var json = File.OpenRead(path);
        return AppSetup.In(payload.Manifest, AppList.Read(json));
    }

    // As its own setup reads it: its Apps & features entry, or the MSI from before setup.
    private string? InstalledVersion(AppListed app)
    {
        var name = options.TestInstance is { } test ? $"{app.Name}-{test}" : app.Name;
        var entry = RegistryPlaces.Values(RegistryRoot.LocalMachine, $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{name}");
        return entry?.FirstOrDefault(value => value.Name == "DisplayVersion")?.Text
            ?? (options.TestInstance is null ? WindowsPorts.Real.Installer.Installed(app.MsiUpgradeCode)?.Version : null);
    }

    private (IReadOnlyList<AppHere> Chosen, string? Problem) Choose(AllAppsFlow flow)
    {
        if (options.Apps is { } names)
        {
            var problem = flow.Named(names, out var named);
            return (named, problem);
        }

        return (options.Yes || flow.Offered.Count == 0 ? flow.ChosenFirst : AskWhich(flow), null);
    }

    private static IReadOnlyList<AppHere> AskWhich(AllAppsFlow flow)
    {
        Screen.Part("Which apps?");
        if (flow.ChosenFirst.Count == 0)
        {
            Screen.Note("The apps on this PC are up to date. Choose one to add it, or to change or repair it.");
        }

        var prompt = new MultiSelectionPrompt<string>().NotRequired()
            .InstructionsText("   [grey](Up and Down to move, Space to choose or leave out, Enter to go on)[/]");
        foreach (var app in flow.Offered)
        {
            var item = prompt.AddChoice(app.Doing);
            if (flow.ChosenFirst.Contains(app))
            {
                item.Select();
            }
        }

        var picked = AnsiConsole.Prompt(prompt);
        IReadOnlyList<AppHere> chosen = [.. flow.Offered.Where(app => picked.Contains(app.Doing))];
        foreach (var app in chosen)
        {
            Screen.Log($"   chose: {app.Doing}");
        }

        return chosen;
    }

    private DataPlace? Place()
    {
        if (options.Place is { } given)
        {
            return new DataPlace(given);
        }

        if (options.Yes)
        {
            return null;
        }

        Screen.Part("Where the shop's data is");
        Screen.Note("One PC holds it, for all the apps. The shop's other PCs reach it over the shop's network.");
        var choices = new Dictionary<string, DatabasePlace> { ["On this PC, which alone uses it"] = DatabasePlace.ThisPc };
        if (options.TestInstance is null)
        {
            choices["On this PC, and the shop's other PCs use it too"] = DatabasePlace.ThisPcForOthers;
        }

        choices["On another PC, where the apps are set up already"] = DatabasePlace.OtherPc;
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   Where is it?").AddChoices(choices.Keys));
        Screen.Log($"   chose: {choice}");
        if (choices[choice] != DatabasePlace.OtherPc)
        {
            return new DataPlace(choices[choice]);
        }

        var pc = OtherPcRules.Clean(AnsiConsole.Prompt(new TextPrompt<string>("   That PC's name, or its address:")
            .Validate(text => OtherPcRules.Problem(OtherPcRules.Clean(text), Environment.MachineName) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success())));
        Screen.Log($"   chose: {pc}");
        return new DataPlace(DatabasePlace.OtherPc, pc);
    }

    private static bool Confirmed(IReadOnlyList<AppHere> chosen)
    {
        Screen.Part("Setup will");
        foreach (var app in chosen)
        {
            Screen.Line(app.Doing);
        }

        if (chosen.Any(app => app.State != AppState.NotInstalled))
        {
            Screen.Note("Close those installed already first, here and on the shop's other PCs.");
        }

        Screen.Note("They're done one after another. If one fails, it's put back as it was, and those done before it stay.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }

    private async Task<IReadOnlyList<AppOutcome>> RunEachAsync(PayloadReader payload, IReadOnlyList<AppHere> chosen, DataPlace? place)
    {
        var outcomes = new List<AppOutcome>();
        foreach (var app in chosen)
        {
            Screen.Part($"{outcomes.Count + 1} of {chosen.Count}: {app.Name}");
            var outcome = new AppOutcome(app, await RunAsync(payload, app, place));
            outcomes.Add(outcome);
            Screen.Log($"{app.Name}'s setup ended with {outcome.Code}.");
            if (!outcome.Done && outcomes.Count < chosen.Count
                && (options.Yes || !AnsiConsole.Confirm($"\n   {app.Name} wasn't done. Go on with the others?", defaultValue: false)))
            {
                break;
            }
        }

        return outcomes;
    }

    // An app's own setup, taken out for as long as it runs, in this window: it asks what's left, and keeps its own log.
    // Ctrl+C is its to take, which stops it at a safe point: this one waits for how it ended.
    private async Task<int> RunAsync(PayloadReader payload, AppHere app, DataPlace? place)
    {
        var exe = Path.Combine(RunFolder, app.Setup.File.Path);
        await AnsiConsole.Status().StartAsync($"Getting {app.Name}'s setup ready…", _ => payload.ExtractAsync(app.Setup.File, exe, CancellationToken.None));
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory };
        foreach (var argument in AllAppsFlow.Arguments(app, place, options))
        {
            start.ArgumentList.Add(argument);
        }

        static void LeaveToIt(object? sender, ConsoleCancelEventArgs press) => press.Cancel = true;
        Console.CancelKeyPress += LeaveToIt;
        try
        {
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        finally
        {
            Console.CancelKeyPress -= LeaveToIt;
            Delete(() => File.Delete(exe));
        }
    }

    private static void Say(IReadOnlyList<AppHere> chosen, IReadOnlyList<AppOutcome> outcomes)
    {
        Screen.Part("The apps");
        foreach (var app in chosen)
        {
            var outcome = outcomes.FirstOrDefault(outcome => outcome.App == app);
            Screen.Line(app.Name, outcome?.Said ?? "not reached", problem: outcome is not { Done: true });
        }

        var allDone = outcomes.Count == chosen.Count && outcomes.All(outcome => outcome.Done);
        Screen.End(!allDone ? "Not every app was done. Why is above, and in its own log: run this setup again for the rest."
            : outcomes.Any(outcome => outcome.Code == ExitCodes.RestartNeeded) ? "Done. Windows wants a restart to finish."
            : "Done.", failed: !allDone);
    }

    private static void DeleteRunFolder() => Delete(() =>
    {
        if (Directory.Exists(RunFolder))
        {
            Directory.Delete(RunFolder, recursive: true);
        }
    });

    // What's still in use (a setup putting an app back after its window closed) stays, for the next run to take away.
    private static void Delete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            Screen.Log($"Left for the next run to take away: {kept.Message}");
        }
    }
}
