using System.Globalization;
using System.Text;
using Spectre.Console;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// What setup says, as a Linux package manager says it (the repository's docs/adr/0003): "::" for each part, a line for each step, "==>" for
/// how it ended, in the app's accent where the terminal has colour. Every line goes to the run's log too
/// (%ProgramData%\&lt;app&gt;\Setup\Logs), with the time; a password is never written to either.
/// </summary>
public static class Terminal
{
    private static Color accent = Color.Default;
    private static StreamWriter? log;

    public static string? LogFile { get; private set; }

    /// <summary>The log of the run in <paramref name="folder"/>, and the app's accent from here on.</summary>
    public static void Open(AppDescription app, string folder) => Open(app.Accent, folder);

    /// <summary>The log of a run about no one app, and the colour it has from here on.</summary>
    public static void Open((byte Red, byte Green, byte Blue) colour, string folder)
    {
        accent = new Color(colour.Red, colour.Green, colour.Blue);
        Folders.Protect(folder);
        LogFile = Path.Combine(folder, $"setup-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.log");
        log = new StreamWriter(LogFile, append: true, new UTF8Encoding(false)) { AutoFlush = true };
    }

    public static void CloseLog() => log?.Dispose();

    public static void Log(string text) => log?.WriteLine($"{DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)} {text}");

    public static void Title(string text)
    {
        AnsiConsole.Write(new Markup($"[bold {accent.ToMarkup()}]{Markup.Escape(text)}[/]\n\n"));
        Log(text);
    }

    /// <summary>A part of the run: ":: Installing".</summary>
    public static void Part(string text)
    {
        AnsiConsole.Write(new Markup($"\n[bold {accent.ToMarkup()}]::[/] [bold]{Markup.Escape(text)}[/]\n"));
        Log($":: {text}");
    }

    /// <summary>A line under a part, with what's said of it at the end of the line, dotted to it.</summary>
    public static void Line(string text, string? said = null, bool problem = false)
    {
        var width = Math.Max(60, Math.Min(Console.IsOutputRedirected ? 100 : Console.WindowWidth - 4, 100));
        var dots = said is null ? "" : " " + new string('.', Math.Max(3, width - text.Length - said.Length - 5)) + " ";
        var colour = problem ? "red" : "green";
        AnsiConsole.Write(new Markup($"   {Markup.Escape(text)}[grey]{Markup.Escape(dots)}[/]{(said is null ? "" : $"[{colour}]{Markup.Escape(said)}[/]")}\n"));
        Log($"   {text}{dots}{said}");
    }

    public static void Note(string text)
    {
        AnsiConsole.Write(new Markup($"   [grey]{Markup.Escape(text)}[/]\n"));
        Log($"   {text}");
    }

    public static void Problem(string text)
    {
        AnsiConsole.Write(new Markup($"   [red]{Markup.Escape(text)}[/]\n"));
        Log($"   ! {text}");
    }

    /// <summary>How it ended: "==> Done."</summary>
    public static void End(string text, bool failed = false)
    {
        AnsiConsole.Write(new Markup($"\n[bold {(failed ? "red" : accent.ToMarkup())}]==>[/] [bold]{Markup.Escape(text)}[/]\n"));
        Log($"==> {text}");
    }

    /// <summary>Something shown on the screen and kept out of the log: the postgres password setup made.</summary>
    public static void Secret(string label, string secret)
    {
        AnsiConsole.Write(new Markup($"   {Markup.Escape(label)} [bold]{Markup.Escape(secret)}[/]\n"));
        Log($"   {label} (shown on the screen, kept out of this log)");
    }

    public static string Megabytes(long bytes) => string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
}
