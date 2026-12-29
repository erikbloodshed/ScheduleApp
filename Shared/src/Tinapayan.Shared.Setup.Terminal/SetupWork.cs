using System.Net.NetworkInformation;
using Spectre.Console;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// One run of an app's setup (the repository's docs/adr/0003), from its turn to how it ended, with the log's path: what a
/// setup before it left finished first; then the app's own <see cref="ChangeAsync"/>, made of what's here: the app closed,
/// the prerequisites installed, for good, and the app's changes as one transaction, put back whole if anything fails, is
/// cancelled, or the window closes.
/// </summary>
public abstract class SetupWork(SetupCommandLine options)
{
    private readonly InstallIdentity identity = options.Identity;
    private readonly WindowsPorts ports = WindowsPorts.Real;

    protected InstallIdentity Identity => identity;

    protected WindowsPorts Ports => ports;

    public async Task<int> RunAsync()
    {
        Folders.TakeOver(identity.SetupFolder);
        Folders.Protect(identity.SetupFolder);
        Terminal.Open(identity.App, identity.LogsFolder);
        Terminal.Log($"Started: {Scrubbed([.. Environment.GetCommandLineArgs().Skip(1)])}");
        using var turn = Lifeline.TakeTurn(identity, options.Recover ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(3));
        if (turn is null)
        {
            Terminal.End($"Another {identity.AppName} setup is running on this PC. Let it finish, then run this one again.", failed: true);
            return 1618;
        }

        var runner = Runner();
        if (runner.HasUnfinished || options.Recover)
        {
            var recovered = await RecoverAsync(runner);
            if (options.Recover || recovered != ExitCodes.Success)
            {
                return recovered;
            }
        }

        using var payload = OpenPayload();
        if (payload is null)
        {
            return ExitCodes.Failed;
        }

        var version = payload.Manifest.Version;
        Terminal.Title($"{identity.AppName} Setup {version}{(identity.IsShop ? "" : $", test copy \"{identity.Name}\"")}");
        if (options.Layout is { } layout)
        {
            return await LayoutAsync(payload, layout);
        }

        return await ChangeAsync(runner, payload, version);
    }

    /// <summary>The PC read, the questions asked (or IT's answers taken), and what was decided done: the exit code.</summary>
    protected abstract Task<int> ChangeAsync(TransactionRunner runner, PayloadReader payload, string version);

    /// <summary>What's installed on this PC, as far as every app's setup looks: <paramref name="service"/> is the app's service's line.</summary>
    protected void Describe(Machine machine, (string Name, string Said)? service)
    {
        Terminal.Part("Looking at this PC");
        Terminal.Line(identity.AppName, machine.InstalledVersion is { } version ? $"{version}{(machine.MsiProductCode is null ? "" : ", by its MSI")}" : "not installed");
        if (service is { } there)
        {
            Terminal.Line(there.Name, there.Said);
        }

        Terminal.Line(".NET Runtime 11", machine.DotNetRuntime ? "installed" : "missing");
        Terminal.Line("ASP.NET Core Runtime 11", machine.AspNetCoreRuntime ? "installed" : "missing");
        Terminal.Line("Microsoft Edge WebView2 Runtime", machine.WebView2 ? "installed" : "missing");
        Terminal.Line("PostgreSQL 19", machine.PostgresInstalled ? "installed" : machine.PostgresToolsFolder is null ? "missing" : "its command-line tools alone");
    }

    /// <summary>Whether PostgreSQL takes the postgres password IT gave; said, where it doesn't.</summary>
    protected static async Task<bool> PasswordRightAsync(Machine machine, string password)
    {
        var result = await new LocalPostgres().CheckAsync(machine.PostgresFolder, password, CancellationToken.None);
        if (!result.Right)
        {
            Terminal.End(result.Problem ?? "PostgreSQL refused the postgres password given.", failed: true);
        }

        return result.Right;
    }

    /// <summary>
    /// PostgreSQL installed again over the data an uninstall left keeps that data's password, whatever it was given: the
    /// one typed is checked then, before anything of the app's changes or the password is kept.
    /// </summary>
    protected async Task<bool> PasswordOfItsDataAsync(Machine machine, PostgresPassword postgres)
    {
        if (postgres.Source != PasswordSource.AskUnchecked || postgres.Password is not { } typed
            || await new LocalPostgres().CheckAsync(machine.PostgresFolder, typed, CancellationToken.None) is not { Right: false } refused)
        {
            return true;
        }

        Terminal.Problem(refused.Problem ?? "PostgreSQL refused the postgres password typed.");
        Terminal.End($"PostgreSQL 19 is installed again, on the data it had, whose postgres password isn't the one typed. Run setup again, and type that one. Nothing of {identity.AppName}'s was changed.", failed: true);
        return false;
    }

    /// <summary>The postgres password setup made, if the installer wants to see it, and where the PC's is kept.</summary>
    protected void SayPostgresPassword(PostgresPassword postgres)
    {
        if (postgres.Source == PasswordSource.Generate && postgres.Password is { } made && !options.Unattended
            && AnsiConsole.Confirm("   Show the postgres password setup made, for pgAdmin?", defaultValue: false))
        {
            Terminal.Secret("PostgreSQL's postgres password:", made);
        }

        if (postgres.Source != PasswordSource.None)
        {
            Terminal.Note($"The postgres password is kept in {KeptPassword.FileFor(identity.App)}, which only this PC's administrators can open.");
        }
    }

    protected void OfferToOpen(bool confirmed)
    {
        if (!options.Unattended && !options.OneOfSeveral && confirmed && File.Exists(identity.AppExe) && identity.IsShop
            && AnsiConsole.Confirm($"\n   Open {identity.AppName} now?", defaultValue: true))
        {
            Lifeline.OpenApp(identity.AppExe);
        }
    }

    // The command line as the log keeps it: a password given on it left out.
    private static string Scrubbed(List<string> args) =>
        string.Join(' ', args.Select((arg, i) => i > 0 && args[i - 1].EndsWith("-password", StringComparison.OrdinalIgnoreCase) ? "*****" : arg));

    private TransactionRunner Runner()
    {
        IFaults? faults = options.FailAt is { } point ? options.Crash ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point) : null;
        return new TransactionRunner(new TransactionContext(identity.RollbackFolder, faults) { Windows = ports }, identity.JournalFile);
    }

    private async Task<int> RecoverAsync(TransactionRunner runner)
    {
        Terminal.Part("A setup before this one didn't finish");
        var progress = new Reporter();
        var (result, failure, warnings) = await runner.RecoverAsync(progress);
        foreach (var warning in warnings)
        {
            Terminal.Problem(warning);
        }

        switch (result)
        {
            case RecoveryResult.NothingToDo:
                // A recovery task left by a setup stopped before its journal began has nothing to do, now or at any boot.
                Terminal.Note("There was nothing left to finish.");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            case RecoveryResult.RolledBack:
                Terminal.Line($"{identity.AppName} is as it was before it", "put back");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            case RecoveryResult.Finished:
                Terminal.Line("Its install was done; its cleanup is now", "done");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            default:
                Terminal.End($"Setup couldn't put everything back: {failure?.Message} Run setup again to finish it. What it did is in {Terminal.LogFile}.", failed: true);
                return ExitCodes.Failed;
        }
    }

    private static PayloadReader? OpenPayload()
    {
        try
        {
            return Payload.Open(Environment.ProcessPath!);
        }
        catch (DamagedSetupException damaged)
        {
            Terminal.End(damaged.Message, failed: true);
            return null;
        }
    }

    // The app holds its folder while it's open, on this PC, in any Windows user's session: closed first.
    protected bool AppClosed()
    {
        if (!File.Exists(identity.AppExe))
        {
            return true;
        }

        while (FilesInUse.WhoHolds([identity.AppExe]) is { Count: > 0 } holders)
        {
            Terminal.Problem($"Open on this PC: {string.Join(", ", holders)}. Setup can't change {identity.AppName}'s files while it's open.");
            if (options.Unattended || !AnsiConsole.Confirm("   Close it, then go on?", defaultValue: true))
            {
                return false;
            }
        }

        return true;
    }

    // Phase A: each prerequisite fetched, checked and installed, kept whatever happens after; true when one wants a restart.
    protected async Task<bool?> InstallPrerequisitesAsync(IReadOnlyList<string> packages, PayloadReader payload, PostgresPassword postgres)
    {
        if (packages.Count == 0)
        {
            return false;
        }

        Terminal.Part("Installing what this PC lacks");
        var work = Path.Combine(identity.SetupFolder, "Work");
        Folders.Protect(work);
        var restart = false;
        try
        {
            var list = await Prerequisites.ReadAsync(payload, work, CancellationToken.None);
            for (var i = 0; i < packages.Count; i++)
            {
                var id = packages[i];
                var name = SetupPackages.NameOf(id);
                var label = $"({i + 1}/{packages.Count}) {name}";
                await AnsiConsole.Status().StartAsync($"{label}: getting it…", async status =>
                {
                    var file = await Prerequisites.FetchAsync(list, id, payload, work, Beside, new Inline<DownloadProgress>(got =>
                        status.Status($"{label}: downloading {Terminal.Megabytes(got.Done)}{(got.Total is { } total ? $" of {Terminal.Megabytes(total)}" : "")}")),
                        CancellationToken.None);
                    status.Status(id is SetupPackages.PostgreSql or SetupPackages.PostgreSqlTools ? $"{label}: installing (a few minutes)…" : $"{label}: installing…");
                    restart |= await Prerequisites.InstallAsync(id, file, postgres, ports, CancellationToken.None);
                });
                Terminal.Line(label, "installed");
            }

            return restart;
        }
        catch (Exception failure) when (failure is InvalidOperationException or DamagedSetupException or IOException)
        {
            Terminal.Problem(failure.Message);
            Terminal.End($"{identity.AppName} was left as it was; what was installed before this stays. What setup did is in {Terminal.LogFile}.", failed: true);
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
                // A download left in setup's own folder does no harm; the next setup takes it away.
            }
        }
    }

    // Phase B: the app's own changes as one transaction, a recovery task and the window's closing watching over it,
    // and Ctrl+C asking it to stop at its next safe point and put everything back.
    protected async Task<TransactionOutcome> TransactionAsync(TransactionRunner runner, IReadOnlyList<ITransactionStep> steps, string heading, string version)
    {
        Terminal.Part(heading);
        var cached = CacheSetupStep.CachedExe(identity, version);
        await Lifeline.RegisterRecoveryAsync(identity, cached, options.InstanceArguments, ports);
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler stop = (_, press) =>
        {
            press.Cancel = true;
            cancel.Cancel();
            Terminal.Problem("Stopping at the next safe point, and putting everything back…");
        };
        Console.CancelKeyPress += stop;
        using var closing = Lifeline.OnWindowClosed(() =>
        {
            Terminal.Log("The window closed mid-install: the recovery starts on its own.");
            Lifeline.StartDetached(File.Exists(cached) ? cached : Environment.ProcessPath!, ["--recover", "--yes", .. options.InstanceArguments]);
        });
        try
        {
            var reporter = new Reporter();
            var outcome = await AnsiConsole.Status().StartAsync("Starting…", async status =>
            {
                reporter.Status = status;
                return await runner.RunAsync(steps, $"{identity.AppName}-Setup {version}, {cached}", reporter, cancel.Token);
            });
            if (!runner.HasUnfinished)
            {
                await Lifeline.RemoveRecoveryAsync(identity, ports);
            }

            return outcome;
        }
        finally
        {
            Console.CancelKeyPress -= stop;
        }
    }

    /// <summary>How the transaction ended, said and turned into the exit code; <paramref name="done"/> says what was done.</summary>
    protected async Task<int> EndAsync(TransactionOutcome outcome, bool restart, Func<Task> done)
    {
        foreach (var warning in outcome.Warnings)
        {
            Terminal.Problem(warning);
        }

        switch (outcome.Result)
        {
            case TransactionResult.Committed:
                await done();
                return restart ? ExitCodes.RestartNeeded : ExitCodes.Success;
            case TransactionResult.Cancelled:
                Terminal.End($"Stopped, and {identity.AppName} put back as it was. What was installed before it (such as .NET) stays.");
                return ExitCodes.Cancelled;
            case TransactionResult.RolledBack:
                Terminal.Problem(outcome.Failure is FaultNotReachedException ? outcome.Failure.Message : $"{outcome.FailedStep}: {outcome.Failure?.Message}");
                Terminal.End($"Setup didn't finish, and put {identity.AppName} and the shop's data back as they were. What it did is in {Terminal.LogFile}.", failed: true);
                return outcome.Failure is FaultNotReachedException ? ExitCodes.FaultNotReached : ExitCodes.Failed;
            default:
                Terminal.Problem($"{outcome.FailedStep}: {outcome.Failure?.Message}");
                Terminal.Problem($"Putting it back failed too: {outcome.RollbackFailure?.Message}");
                Terminal.End($"Run setup again: it finishes putting {identity.AppName} back first. What it did is in {Terminal.LogFile}.", failed: true);
                return ExitCodes.Failed;
        }
    }

    /// <summary>The prerequisites --layout put beside this setup, for a PC with no internet.</summary>
    private static string Beside => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "prerequisites");

    // --layout: setup and every prerequisite in a folder, for a PC with no internet: WebView2's whole installer, not the
    // bootstrapper, which downloads it. Setup run from there takes them from beside it.
    private static async Task<int> LayoutAsync(PayloadReader payload, string folder)
    {
        Terminal.Part($"Copying setup and its prerequisites into {folder}");
        var beside = Path.Combine(folder, "prerequisites");
        Directory.CreateDirectory(beside);
        File.Copy(Environment.ProcessPath!, Path.Combine(folder, Path.GetFileName(Environment.ProcessPath!)), overwrite: true);
        var list = await Prerequisites.ReadAsync(payload, beside, CancellationToken.None);
        foreach (var id in new[] { SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql })
        {
            var fetched = id == SetupPackages.WebView2 ? Prerequisites.WebView2Offline : id;
            await AnsiConsole.Status().StartAsync($"{SetupPackages.NameOf(id)}…", _ => Prerequisites.FetchAsync(list, fetched, payload, beside, null, null, CancellationToken.None));
            Terminal.Line(SetupPackages.NameOf(id), "copied");
        }

        Terminal.End($"Run {Path.GetFileName(Environment.ProcessPath!)} from {folder} on a PC with no internet.");
        return ExitCodes.Success;
    }

    /// <summary>The transaction's steps on the screen: a line as each is done or put back, the one running on the status line.</summary>
    private sealed class Reporter : IProgress<TransactionProgress>
    {
        public StatusContext? Status { get; set; }

        public void Report(TransactionProgress value)
        {
            var label = $"({value.Index + 1}/{value.Count}) {value.Title}";
            switch (value.Phase)
            {
                case StepPhase.Running:
                    // A program's line may hold square brackets ([::1]:5432), which Spectre would take for markup, and end setup part-way.
                    Status?.Status(Markup.Escape(value.Detail is null ? $"{label}…" : $"{label}: {value.Detail}"));
                    if (value.Detail is not null)
                    {
                        Terminal.Log($"     {value.Detail}");
                    }

                    break;
                case StepPhase.Done:
                    Terminal.Line(label, "done");
                    break;
                case StepPhase.Undoing:
                    Status?.Status(Markup.Escape($"Putting back: {value.Title}…"));
                    break;
                case StepPhase.Undone:
                    Terminal.Line($"put back: {value.Title}", "done");
                    break;
            }
        }
    }

    private sealed class Inline<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    /// <summary>This PC as setup asks it: whether a port is free.</summary>
    protected sealed class Host : ISetupHost
    {
        public bool IsPortFree(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().All(listener => listener.Port != port);
    }
}
