using System.Globalization;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Why an app's service didn't start, from its own log: the files in its data folder's <c>logs</c>, as Serilog writes them
/// (a time, a level, a message, then the failure's lines). It's read as the start fails, since a first install put back
/// takes the data folder away, and the log with it.
/// </summary>
public static class ServiceLog
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff zzz";
    private const int TimeLength = 30;

    /// <summary>What .NET begins the line of each failure behind another with.</summary>
    private const string BehindIt = " ---> ";

    public static string FolderIn(string dataFolder) => Path.Combine(dataFolder, "logs");

    /// <summary><paramref name="what"/> happened, with what the service said of it since setup started it, or where else to look.</summary>
    public static string Explain(string what, string dataFolder, TransactionContext context) =>
        Why(FolderIn(dataFolder), context.ServiceStartedAt) is { } why
            ? $"{what} Its log says: {why}"
            : $"{what} Its log, in {FolderIn(dataFolder)}, doesn't say why; Windows' may (Event Viewer > Windows Logs > Application).";

    /// <summary>
    /// The last error logged since <paramref name="since"/>, or else the last warning (a service still waiting for
    /// PostgreSQL logs no error): its message, its failure and what was behind that. Null where there's neither, or no log to
    /// read. The entries' own times say which are since then: Windows lists an old one for a file still open in the service.
    /// </summary>
    public static string? Why(string folder, DateTimeOffset since)
    {
        try
        {
            var entries = Directory.Exists(folder)
                ? Directory.GetFiles(folder, "*.log").SelectMany(Entries).Where(entry => entry.At >= since).OrderBy(entry => entry.At).ToList()
                : [];
            return (entries.LastOrDefault(entry => entry.Level is "ERR" or "FTL") ?? entries.LastOrDefault(entry => entry.Level == "WRN"))?.Text;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<Entry> Entries(string file)
    {
        // Open in the service still, where it's running.
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var entries = new List<Entry>();
        while (reader.ReadLine() is { } line)
        {
            if (Begins(line) is { } entry)
            {
                entries.Add(entry);
            }
            else if (entries.Count > 0 && line.StartsWith(BehindIt, StringComparison.Ordinal))
            {
                entries[^1].Causes.Add(line[BehindIt.Length..].Trim());
            }
            else if (entries.Count > 0 && line.Trim() is { Length: > 0 } failure)
            {
                entries[^1].Failure ??= failure;
            }
        }

        return entries;
    }

    // "2026-12-23 14:37:34.123 +08:00 [ERR] Hosting failed to start"
    private static Entry? Begins(string line) =>
        line.Length > TimeLength + 6 && line[TimeLength + 1] == '[' && line[TimeLength + 5] == ']'
        && DateTimeOffset.TryParseExact(line.AsSpan(0, TimeLength), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            ? new Entry(at, line.Substring(TimeLength + 2, 3), line[(TimeLength + 6)..].Trim())
            : null;

    private sealed record Entry(DateTimeOffset At, string Level, string Message)
    {
        /// <summary>Its failure's first line: the lines after it are its stack.</summary>
        public string? Failure { get; set; }

        /// <summary>The failures behind it, down to the first: EF Core's own words for a lost connection don't name PostgreSQL.</summary>
        public List<string> Causes { get; } = [];

        public string Text => Causes.Aggregate(Failure is null ? Message : $"{Message}: {Failure}",
            (said, cause) => $"{said}{(said.EndsWith('.') ? "" : ".")} Caused by: {cause}");
    }
}
