using System.Text;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// An app's --update-database: the installed database brought up to this version with no window, as setup
/// does before it starts the app's service and keeps the install. It does what the app does as it opens (IDatabaseUpdater):
/// a restore cut short is put back, a database that isn't there is made, and one that's behind is backed up (Before
/// update) and updated. It says what it did on standard output, a line at a time, for setup to show. A database a newer
/// version updated, one too old for this version, or one that isn't the app's, is refused on standard error, nothing
/// changed (<see cref="Refused"/>); anything else that stops it is said there too (<see cref="Failed"/>). Where the
/// backups folder is kept for another Windows user, it leaves the update to the app (<see cref="LeftToTheApp"/>).
/// </summary>
public static class DatabaseUpdateCommand
{
    /// <summary>The switch on the app's command line.</summary>
    public const string Switch = "--update-database";

    /// <summary>The database is up to date.</summary>
    public const int Done = 0;

    /// <summary>
    /// The database isn't this version's to update: a newer one updated it, it's older than this version can bring up to
    /// date, or it isn't the app's. Nothing changed.
    /// </summary>
    public const int Refused = 1;

    /// <summary>Something else stopped it: PostgreSQL, the backup, an update.</summary>
    public const int Failed = 2;

    /// <summary>
    /// The database is behind, but the backups folder is kept for another Windows user (BackupFolder), whose folder a
    /// backup taken as this one would take from them: nothing changed, and the app brings the database up to date as it
    /// next opens for that user, after a backup of its own.
    /// </summary>
    public const int LeftToTheApp = 3;

    /// <summary>Whether <paramref name="args"/> (the process's command line) ask for it.</summary>
    public static bool IsAsked(IEnumerable<string> args) => args.Contains(Switch, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="update"/> (an app's <see cref="RunAsync"/>) run where setup started a window's app, which has no
    /// console of its own: what it says written as UTF-8 to the output and the error setup gave it, and its exit code.
    /// Anything that stops it is said there too, and is a failure. It comes back whatever happens, a write to a pipe setup has closed
    /// included: an app with no window left running would hold its folder, and setup waiting on it.
    /// </summary>
    public static async Task<int> RunForSetupAsync(Func<TextWriter, TextWriter, CancellationToken, Task<int>> update)
    {
        var code = Failed;
        try
        {
            await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            await using var error = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                code = await update(output, error, CancellationToken.None);
            }
            catch (Exception unexpected)
            {
                await error.WriteLineAsync($"The update stopped: {unexpected.Message}");
            }
        }
        catch (IOException)
        {
            // Setup stopped reading: what's left to say has nowhere to go, and the exit code still says how it ended.
        }

        return code;
    }

    /// <param name="updater">The app's updater, on the installed database.</param>
    /// <param name="refusals">What the app says of a database it refuses (<see cref="RefusalsOf"/>): any other rule that stops the update is a failure.</param>
    /// <param name="database">The database, as it's named to whoever runs setup.</param>
    /// <param name="backupsFolder">
    /// Where the Before update backup goes, when it's one Windows user's: the shop's backups folder, or a test's. Null for a
    /// server's, which is kept for its service's account, not for whoever runs setup.
    /// </param>
    public static async Task<int> RunAsync(
        IDatabaseUpdater updater,
        IReadOnlyCollection<string> refusals,
        string database,
        string? backupsFolder,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        try
        {
            var update = await updater.UpdateAsync(count =>
            {
                // Told before the backup is taken, so nothing has changed yet.
                if (backupsFolder is not null && OperatingSystem.IsWindows() && BackupFolder.IsAnotherUsers(backupsFolder))
                {
                    throw new LeftToTheAppException();
                }

                output.WriteLine($"{Updates(count)} to apply to {database}");
            }, cancellationToken);
            foreach (var line in Said(update, database))
            {
                await output.WriteLineAsync(line.AsMemory(), cancellationToken);
            }

            return Done;
        }
        catch (Exception stopped) when (stopped is not OperationCanceledException)
        {
            var code = ExitCodeFor(stopped, refusals);
            if (code == LeftToTheApp)
            {
                await output.WriteLineAsync(
                    $"{database} is behind, but the backups folder ({backupsFolder}) is kept for another Windows user: the app brings it up to date as it opens for them, after a backup of its own".AsMemory(),
                    CancellationToken.None);
            }
            else
            {
                await error.WriteLineAsync(
                    (code == Refused ? stopped.Message : $"{database} couldn't be brought up to this version: {FirstLine(stopped.Message)}").AsMemory(),
                    CancellationToken.None);
            }

            return code;
        }
    }

    /// <summary>
    /// How an update that stopped ends: one of the app's own refusals (BackupRules) as <see cref="Refused"/>, the backups
    /// folder another user's as <see cref="LeftToTheApp"/>, and anything else, any other rule included (pg_dump not found),
    /// as <see cref="Failed"/>.
    /// </summary>
    public static int ExitCodeFor(Exception stopped, IReadOnlyCollection<string> refusals) => stopped switch
    {
        LeftToTheAppException => LeftToTheApp,
        BusinessRuleException refused when refusals.Contains(refused.Message) => Refused,
        _ => Failed,
    };

    /// <summary>What an update did, a line at a time, in the order it did it.</summary>
    private static IEnumerable<string> Said(DatabaseUpdate update, string database)
    {
        if (update.RecoveredRestore)
        {
            yield return $"Put back the restore of {database} that was cut short";
        }

        if (update.Moved is { } moved)
        {
            yield return $"Backed {moved.From} up first, to {moved.Backup.Path}";
            yield return $"Moved its data into {database}: {moved.Rows:N0} rows, each table's counted before and after";
            yield return $"{moved.From} is kept as it was, read-only";
            yield break;
        }

        if (update.Created)
        {
            yield return $"Made {database}, with all {Updates(update.Applied)}";
            yield break;
        }

        if (update.Backup is { } backup)
        {
            yield return $"Backed {database} up first, to {backup.Path}";
        }

        yield return update.Applied == 0
            ? $"{database} is up to date: nothing to apply"
            : $"{database} is up to date: {Updates(update.Applied)} applied";
    }

    /// <summary>The app's own refusals, each with nothing changed.</summary>
    public static IReadOnlyCollection<string> RefusalsOf(BackupWords words, OldestUpdatable? oldest) =>
        oldest is null
            ? [words.DatabaseFromLaterVersionText, words.DatabaseNotThisAppsText]
            : [words.DatabaseFromLaterVersionText, words.DatabaseNotThisAppsText, oldest.DatabaseText];

    private static string FirstLine(string message)
    {
        var end = message.IndexOfAny(['\r', '\n']);
        return (end < 0 ? message : message[..end]).Trim();
    }

    private static string Updates(int count) => count == 1 ? "1 update" : $"{count} updates";

    /// <summary>The update stopped before its backup, the backups folder being another Windows user's.</summary>
    public sealed class LeftToTheAppException() : Exception("The backups folder is kept for another Windows user.");
}
