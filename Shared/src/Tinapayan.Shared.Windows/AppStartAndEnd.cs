using Serilog;

namespace Tinapayan.Shared.Windows;

/// <summary>How the app starts, one copy at a time, and how it ends.</summary>
public static class AppStartAndEnd
{
    /// <summary>
    /// What a copy started by another (AppWindowChrome.Restart, opening another database) is given, with the other's process
    /// id: it waits for that one to end before it claims the app, which the other still holds as it ends.
    /// </summary>
    private const string AfterRestartArgument = "--after";

    /// <summary>
    /// How long a restarted copy waits for the one before to end, which stops its backups first (up to 10 seconds) and then
    /// ends at once; past this it claims the app as any start does, and brings the other's window forward if it's still there.
    /// </summary>
    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Takes the app for this copy (SingleInstance), after the one that started it has ended, or ends it: started again, it
    /// brings the window that's open forward instead; or another sign-in has it open, which it has said.
    /// </summary>
    /// <param name="app">The app's name.</param>
    /// <param name="copyKey">This copy's on the disk.</param>
    public static void ClaimOrEnd(string app, string copyKey)
    {
        WaitForTheCopyBefore();
        if (!SingleInstance.Claim(app, copyKey))
        {
            Environment.Exit(0);
        }
    }

    /// <summary>
    /// Logs an exception on the window's own thread that nothing caught: WinUI ends the app, and MAUI logs nothing of it. Left
    /// unhandled, since what was running is in a state nothing planned for.
    /// </summary>
    public static void LogWhatEndsIt(Microsoft.UI.Xaml.Application application) =>
        application.UnhandledException += (_, e) =>
        {
            Log.Fatal(e.Exception, "An exception nothing caught on the window's thread, and the app is ending: {Message}", e.Message);
            Log.CloseAndFlush();
        };

    /// <summary>
    /// Ends the app: the hourly backups stop and the log is flushed (BackgroundWork.Stop), then the process ends there and
    /// then. Left to end by itself, it stayed for another 17 to 22 seconds after the window had gone, in native teardown
    /// once the app's own code was done (its ProcessExit never even ran), and a start in that time found it running
    /// (SingleInstance) and exited with no window to bring forward.
    /// </summary>
    public static void End(IServiceProvider services)
    {
        if (AppWindowChrome.Restarting)
        {
            // Another database was opened: a new copy, which waits for this one to end. Started while the log still takes
            // a failure.
            StartAgain();
        }

        BackgroundWork.Stop(services);
        Environment.Exit(0);
    }

    /// <summary>
    /// Starts another copy of the app, told to wait for this one to end (<see cref="AfterRestartArgument"/>), as this one
    /// ends after AppWindowChrome.Restart: the new copy claims the app (SingleInstance) once this one has gone.
    /// </summary>
    private static void StartAgain()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
            {
                ArgumentList = { AfterRestartArgument, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
            })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The choice is kept, so the next start by hand opens the database chosen.
            Log.Error(ex, "Couldn't start the app again");
        }
    }

    /// <summary>When started by a copy restarting (<see cref="AfterRestartArgument"/>), waits until that copy has ended.</summary>
    private static void WaitForTheCopyBefore()
    {
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, AfterRestartArgument);
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            return;
        }

        try
        {
            using var before = System.Diagnostics.Process.GetProcessById(id);
            before.WaitForExit(RestartWait);
        }
        catch (ArgumentException)
        {
            // It has ended already.
        }
    }
}
