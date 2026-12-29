using System.Diagnostics;
using System.Runtime.InteropServices;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// What keeps an install from being left half-done (the repository's docs/adr/0003): one setup at a time; a task that rolls an unfinished
/// install back as Windows starts (a power cut), there while the transaction runs; the window closed mid-install starting
/// that recovery at once; and the copy an uninstall runs from, so setup's own copy can go.
/// </summary>
public static partial class Lifeline
{
    private static string Schtasks => Path.Combine(Environment.SystemDirectory, "schtasks.exe");

    /// <summary>This setup's turn, or null when another setup on the PC holds it past <paramref name="wait"/>.</summary>
    public static Mutex? TakeTurn(InstallIdentity identity, TimeSpan wait) => TakeTurn(identity.MutexName, wait);

    /// <summary>The turn held under <paramref name="name"/>, or null when another run holds it past <paramref name="wait"/>.</summary>
    public static Mutex? TakeTurn(string name, TimeSpan wait)
    {
        var mutex = new Mutex(false, name);
        try
        {
            if (mutex.WaitOne(wait))
            {
                return mutex;
            }
        }
        catch (AbandonedMutexException)
        {
            // A setup that ended without letting go (a power cut): this one has it now.
            return mutex;
        }

        mutex.Dispose();
        return null;
    }

    public static async Task RegisterRecoveryAsync(InstallIdentity identity, string setupExe, IReadOnlyList<string> instance, WindowsPorts ports)
    {
        var command = $"\"{setupExe}\" --recover --yes{string.Concat(instance.Select(arg => " " + arg))}";
        var result = await ports.Programs.RunAsync(Schtasks,
            ["/Create", "/TN", identity.RecoveryTask, "/SC", "ONSTART", "/RU", "SYSTEM", "/RL", "HIGHEST", "/F", "/TR", command], null, null, CancellationToken.None);
        Terminal.Log(result.ExitCode == 0 ? $"Registered the recovery task: {command}" : $"Couldn't register the recovery task ({result.ExitCode}): {result.Said}");
    }

    public static async Task RemoveRecoveryAsync(InstallIdentity identity, WindowsPorts ports)
    {
        var result = await ports.Programs.RunAsync(Schtasks, ["/Delete", "/TN", identity.RecoveryTask, "/F"], null, null, CancellationToken.None);
        Terminal.Log(result.ExitCode == 0 ? "Removed the recovery task." : $"No recovery task to remove ({result.ExitCode}).");
    }

    /// <summary>The window closed (or Windows signing out or shutting down) while setup runs: <paramref name="closing"/> runs at once.</summary>
    public static IDisposable OnWindowClosed(Action closing)
    {
        var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => closing());
        var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, _ => closing());
        return new Both(hangUp, terminate);
    }

    /// <summary>A copy of setup started on its own, with no window, to finish what this one can't.</summary>
    public static void StartDetached(string setupExe, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(setupExe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process.Start(start)?.Dispose();
    }

    /// <summary>The app opened as the Windows user, not as setup's administrator: by Windows' shell, which runs it as the user.</summary>
    public static void OpenApp(string appExe) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
    {
        ArgumentList = { appExe },
        UseShellExecute = false,
    })?.Dispose();

    /// <summary>The window is setup's own (opened by double-clicking it), so it closes with setup: setup waits for Enter first.</summary>
    public static bool OwnsWindow()
    {
        Span<uint> processes = stackalloc uint[4];
        return GetConsoleProcessList(ref MemoryMarshal.GetReference(processes), (uint)processes.Length) == 1;
    }

    /// <summary>
    /// Runs this setup again from a copy, waiting for it, so the uninstall can take away the copy of setup in its own
    /// folder, which Apps &amp; features ran (Windows takes away what's still running as it next starts). The copy is in a
    /// folder of setup's that only administrators can change, never the user's temp folder, where a program of theirs
    /// could swap it before it runs as an administrator. The copy takes itself away after.
    /// </summary>
    public static int RunFromCopy(InstallIdentity identity, IReadOnlyList<string> arguments)
    {
        var folder = Path.Combine(identity.SetupFolder, "Run");
        Folders.Protect(folder);
        var copy = Path.Combine(folder, $"{identity.AppName}-Setup-{Guid.NewGuid():N}.exe");
        File.Copy(Environment.ProcessPath!, copy);
        // In System32, as the programs it runs as an administrator are looked for in its working folder first.
        var start = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory };
        foreach (var argument in arguments.Append("--from-copy"))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>
    /// The uninstall's copy taken away a moment after this setup ends. cmd is given its command line as written: it knows
    /// no \" escapes, which ArgumentList writes for the quotes around the path, and then deleted nothing (a path can't
    /// hold a quote, so none needs escaping). It runs as an administrator, and looks for a command in its working folder
    /// before the PATH: ping is named in full, and cmd starts in System32, never the folder setup was started from. The
    /// command is in quotes of its own, as cmd takes off the first and the last of a command that starts with one.
    /// </summary>
    public static void RemoveSelfAfterExit() =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            Arguments = $"/c \"\"{Path.Combine(Environment.SystemDirectory, "PING.EXE")}\" 127.0.0.1 -n 4 > nul & del /f /q \"{Environment.ProcessPath}\"\"",
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        })?.Dispose();

    [LibraryImport("kernel32.dll")]
    private static partial uint GetConsoleProcessList(ref uint processList, uint count);

    private sealed class Both(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose()
        {
            first.Dispose();
            second.Dispose();
        }
    }
}
