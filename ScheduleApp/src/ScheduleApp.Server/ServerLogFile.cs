using System.Globalization;
using Serilog;
using Serilog.Core;

namespace ScheduleApp.Server;

/// <summary>
/// ScheduleApp Server's log: a file a day in its data folder's <c>logs</c>, the last 31 kept (docs/plan/server.md), beside what it
/// writes to the console. Installed, it has no console, and its account may not write to Windows' event log under its own
/// name, so this is the only place that says why it stopped. Setup reads it there, in Serilog's own layout (ServiceLog).
/// </summary>
internal static class ServerLogFile
{
    /// <summary>The folder it's in, for a server run with <paramref name="args"/>.</summary>
    public static string FolderFor(string[] args) => Path.Combine(
        ServerHost.DataFolder(new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(ServerCommands.SettingsIn(args)).Build()), "logs");

    public static Logger Open(string folder) => new LoggerConfiguration()
        .WriteTo.File(
            Path.Combine(folder, "scheduleapp-server-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 31,
            formatProvider: CultureInfo.InvariantCulture)
        .CreateLogger();

    /// <summary>What the server logs written to <paramref name="file"/> too, at the levels its settings name.</summary>
    public static void WriteTo(this ILoggingBuilder logging, Logger file) => logging.AddSerilog(file);
}
