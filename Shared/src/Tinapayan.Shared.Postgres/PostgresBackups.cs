using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// The backups of the app's section of its database (DatabaseSections), as PostgreSQL's own: pg_dump writes the section to a
/// file in <see cref="Folder"/> in its custom format, and pg_restore reads one back. A restore goes into a scratch database
/// first, where it's checked and brought up to date; that's brought across as a second section beside the app's, and the two
/// change names in one transaction. So a backup that's refused, or a restore that fails or is cut short at any point, leaves
/// the data as it was, and whatever else the database holds, the shop's other apps' sections and their connections, is
/// never touched. Every statement runs on its own unpooled connection to the database it's about, or to the server's
/// maintenance database (postgres), never the app's pooled ones.
/// </summary>
/// <param name="app">The app's DbContext, words and names.</param>
/// <param name="folder">Where the backups go: the shop's backups folder, or a test's own.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="toolTimeout">How long pg_dump or pg_restore may run before it's stopped; half an hour unless a test says otherwise.</param>
/// <param name="takenRecord">
/// Where the backups the app takes are recorded for this Windows user (TakenBackups): the app's view state. With one, the
/// weekly proof only restores a backup recorded there, as it was written. Null in a host that keeps none (the tests of
/// other things), where every backup in the folder counts as taken.
/// </param>
public class PostgresBackups<TContext>(
    IDbContextFactory<TContext> dbContextFactory,
    AppDatabase<TContext> app,
    string folder,
    string? toolsFolder = null,
    TimeSpan? toolTimeout = null,
    IViewStateStore? takenRecord = null)
    : IDatabaseBackups, IDisposable
    where TContext : DbContext
{
    private readonly TakenBackups? _taken = takenRecord is null ? null : new TakenBackups(takenRecord, folder);

    /// <summary>The maintenance database every PostgreSQL server has, which the statements that create, rename and drop a database run in.</summary>
    protected const string MaintenanceDatabase = "postgres";

    /// <summary>
    /// What a restore renames the app's section to as the restored one takes its name, before it drops it in the same
    /// transaction; and what one by a version from before there were sections renamed the whole database to
    /// (<see cref="RecoverInterruptedRestoreAsync"/>).
    /// </summary>
    public const string ReplacedSuffix = "_replaced";

    /// <summary>What a restore's scratch database is named after the database and its section, and the restored section beside the app's after it.</summary>
    protected const string RestoringSuffix = "_restoring";

    /// <summary>How long a restore waits for what others are doing in the app's section to end, once they've been told to.</summary>
    private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long a restore's swap waits for a save or a backup under way in the app's section before it ends the app's other connections.</summary>
    private static readonly TimeSpan SwapPatience = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Ten minutes for a statement on the maintenance database. On Windows, PostgreSQL checkpoints before it drops a
    /// database, syncing every file it has written since the last one: after a busy spell that has taken 30 seconds on the
    /// development PC, Npgsql's default timeout.
    /// </summary>
    private const int MaintenanceCommandTimeoutSeconds = 600;

    /// <summary>
    /// How old a partial file must be before it's taken for one left behind (a computer turned off mid-way) and deleted.
    /// Far longer than a tool may run, so it's never one a backup in another copy of the app is still writing.
    /// </summary>
    private static readonly TimeSpan PartialAbandonedAfter = TimeSpan.FromDays(1);

    private readonly PostgresTools _tools = new($"{app.Words.App} backups", toolsFolder, toolTimeout, app.SettingsFile);

    /// <summary>
    /// The day's automatic backup starts in the background at startup, while Settings may already be taking one or
    /// restoring, so backups and restores take turns. So do copies out (<see cref="CopyToAsync"/>): the day's backup is
    /// copied to the second folder from the background while Settings may be copying one there, and two copies to one
    /// file at once fought over its partial file, the loser saying the copy hadn't gone through though the other's had. A
    /// copy in needs no turn: its name says it was copied in (BackupKind.CopiedIn), so nothing else writes that file.
    /// </summary>
    private readonly SemaphoreSlim _turn = new(1, 1);

    /// <summary>How long pg_dump or pg_restore may run before it's stopped, for a test to lengthen once a run it meant to time out has.</summary>
    protected TimeSpan ToolTimeout
    {
        get => _tools.Timeout;
        set => _tools.Timeout = value;
    }

    public string Folder => folder;

    /// <summary>The database the app uses, as its connection string names it.</summary>
    public async Task<string> DatabaseNameAsync(CancellationToken cancellationToken) => (await TargetAsync(cancellationToken)).Database;

    public IReadOnlyList<DatabaseBackup> List()
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. new DirectoryInfo(folder).EnumerateFiles("*" + BackupRules.Extension).Select(Describe).OrderByDescending(b => b.TakenAt)]
                : [];
        }
        catch (UnauthorizedAccessException ex) when (OperatingSystem.IsWindows())
        {
            // Closed to this Windows user, as another's is.
            throw new BusinessRuleException(BackupFolder.AnotherUsersText(folder), ex);
        }
    }

    public async Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) =>
        BackupRules.Newest(List(), (await TargetAsync(cancellationToken)).BackupsName, DateTime.Now);

    public async Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken)
    {
        var database = (await TargetAsync(cancellationToken)).BackupsName;
        var taken = _taken is null ? List() : [.. List().Where(backup => _taken.Has(Path.GetFileName(backup.Path)))];
        return BackupRules.Newest(taken, database, DateTime.Now);
    }

    public async Task<DatabaseBackup> BackUpAsync(BackupKind kind, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        return await InTurnAsync(() => BackUpInTurnAsync(target, kind, DateTime.Now, cancellationToken), cancellationToken);
    }

    /// <summary>Runs <paramref name="work"/> once the backup, restore or copy out under way has finished, and holds up the next.</summary>
    protected async Task<T> InTurnAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        await _turn.WaitAsync(cancellationToken);
        try
        {
            return await work();
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            EnsureFolder();
            return BackupRules.IsDailyBackupDue(List(), target.BackupsName, now)
                ? await BackUpInTurnAsync(target, BackupKind.Automatic, now, cancellationToken)
                : null;
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// In its turn, so a restore swapping the database in never has to put it out part-way. On a connection to the database
    /// itself with the maintenance statements' time, since on a computer just back from a power cut none of it is in memory
    /// yet. The tables are named, not left to ANALYZE to find: on its own it also tries the server's shared catalogs, and
    /// warns in the server's log of each one the app's account may not analyze.
    /// </summary>
    public async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(target, cancellationToken);
            string? tables;
            await using (var command = new NpgsqlCommand(OwnTablesSql, connection))
            {
                command.Parameters.AddWithValue("section", target.Section);
                tables = await command.ExecuteScalarAsync(cancellationToken) as string;
            }

            if (tables is not null)
            {
                await ExecuteAsync(connection, $"ANALYZE (SKIP_LOCKED) {tables}", cancellationToken);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>The tables of the app's section that its account owns, as one list for ANALYZE, each name quoted as an identifier.</summary>
    private const string OwnTablesSql = """
        SELECT string_agg(format('%I.%I', schemaname, tablename), ', ' ORDER BY tablename)
        FROM pg_tables
        WHERE schemaname = @section AND tableowner = current_user
        """;

    public async Task<DatabaseBackup> CopyInAsync(string sourcePath, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        EnsureFolder();
        var path = FreePath(target.BackupsName, BackupKind.CopiedIn, DateTime.Now);
        await CopyAsync(sourcePath, path, cancellationToken);
        return Describe(new FileInfo(path));
    }

    public async Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken)
    {
        // Onto itself: opening it to write would empty it before it was read.
        if (string.Equals(Path.GetFullPath(destinationPath), Path.GetFullPath(backup.Path), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            await CopyAsync(backup.Path, destinationPath, cancellationToken);
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<BackupHeader> InspectAsync(DatabaseBackup backup, CancellationToken cancellationToken) =>
        await ReadHeaderAsync(await TargetAsync(cancellationToken), backup.Path, cancellationToken);

    public async Task<RestoredBackup> RestoreAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        await _turn.WaitAsync(cancellationToken);
        try
        {
            // A file that isn't a backup is refused before the safety backup is even taken.
            await ReadHeaderAsync(target, backup.Path, cancellationToken);
            var safety = await BackUpInTurnAsync(target, BackupKind.BeforeRestore, DateTime.Now, cancellationToken);
            var scratch = target.ScratchDatabase(RestoringSuffix);
            await using var turn = await TakeRestoringAsync(target, cancellationToken);
            await DropEarlierScratchAsync(target, cancellationToken);
            var isRestored = false;
            try
            {
                var updatesApplied = await RestoreIntoAsync(target, scratch, backup, cancellationToken);
                await BringAcrossAsync(scratch, target, cancellationToken);
                await SwapInAsync(target, cancellationToken);
                isRestored = true;
                return new RestoredBackup(safety, updatesApplied);
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
                await ClearUpAsync(isRestored, async () =>
                {
                    await DropRestoringSectionAsync(target, CancellationToken.None);
                    await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
                });
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    public async Task<MovedData?> MoveInAsync(string from, Action? moving, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        return await InTurnAsync(async () =>
        {
            var source = target.WithDatabase(from);
            await RecoverInTurnAsync(source, cancellationToken);
            if (await HeldAtAsync(source, cancellationToken) is not { } held)
            {
                return null;
            }

            moving?.Invoke();
            await using var turn = await TakeRestoringAsync(target, cancellationToken);
            var isMoved = false;
            var scratch = target.ScratchDatabase(RestoringSuffix);
            // One moved from before, into a section that has been emptied since: it stays read-only whatever happens here. One
            // that's read-only without saying so was closed to saves by a move cut short, and is opened again if this fails.
            var wasMoved = await WasMovedAsync(held, cancellationToken);
            try
            {
                await CloseToSavesAsync(held, cancellationToken);
                var backup = await BackUpInTurnAsync(source, BackupKind.BeforeUpdate, DateTime.Now, cancellationToken);
                var rows = await RowsAsync(held, cancellationToken);
                await CreateDatabaseAsync(target, scratch.Database, cancellationToken);
                await RestoreFileAsync(scratch, backup.Path, cancellationToken);
                await DatabaseSections.TakeInAsync(scratch.Connection.ConnectionString, cancellationToken);
                ThrowUnlessSame(rows, await RowsAsync(scratch, cancellationToken));

                var updates = await BringUpToDateAsync(scratch, cancellationToken);
                rows = await RowsAsync(scratch, cancellationToken);
                await BringAcrossAsync(scratch, target, cancellationToken);
                ThrowUnlessSame(rows, await RowsAsync(target.WithSection(target.Section + RestoringSuffix), cancellationToken));
                await using (var connection = await OpenAsync(target, cancellationToken))
                {
                    await ExecuteAsync(connection, $"CREATE SCHEMA IF NOT EXISTS {Quote(target.Section)}", cancellationToken);
                }

                await SwapInAsync(target, cancellationToken);
                isMoved = true;
                await SayMovedAsync(source, target.Database);
                return new MovedData(from, backup, updates, rows.Sum(table => table.Value));
            }
            finally
            {
                if (!isMoved && !wasMoved)
                {
                    await ReadOnlyAsync(source, isReadOnly: false, CancellationToken.None);
                }

                NpgsqlConnection.ClearAllPools();
                await ClearUpAsync(isMoved, async () =>
                {
                    await DropRestoringSectionAsync(target, CancellationToken.None);
                    await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
                });
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Where the app's data is in <paramref name="source"/>: its section, or where its tables were before it had one. Null when
    /// there's no such database, or it holds none of the app's updates. One a later version updated, or too old for this one,
    /// is refused, as it would be opened.
    /// </summary>
    private async Task<Target?> HeldAtAsync(Target source, CancellationToken cancellationToken)
    {
        await using (var maintenance = await OpenMaintenanceAsync(source, cancellationToken))
        {
            await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", maintenance);
            command.Parameters.AddWithValue("name", source.Database);
            if (await command.ExecuteScalarAsync(cancellationToken) is not true)
            {
                return null;
            }
        }

        foreach (var held in (Target[])[source, source.WithSection(DatabaseSections.Earlier)])
        {
            await using var dbContext = app.Open(held.Connection.ConnectionString);
            List<string> applied = [.. await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)];
            List<string> known = [.. dbContext.Database.GetMigrations()];
            if (applied.Intersect(known, StringComparer.Ordinal).Any())
            {
                BackupRules.DatabaseUpdatesNeeded(applied, known, app.Words, app.Oldest);
                return held;
            }
        }

        return null;
    }

    /// <summary>
    /// The database the data's moved from, read-only from here on, the app's other sessions in it ended: anything saved there
    /// after the backup would be left behind. A copy of the app opened on it from then on reads it and is refused a save.
    /// </summary>
    private static async Task CloseToSavesAsync(Target source, CancellationToken cancellationToken)
    {
        await ReadOnlyAsync(source, isReadOnly: true, cancellationToken);
        await using var connection = await OpenAsync(source, cancellationToken);
        await ExecuteAsync(
            connection,
            """
            SELECT pg_terminate_backend(pid)
            FROM pg_stat_activity
            WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid() AND backend_type = 'client backend'
            """,
            cancellationToken);
    }

    private static async Task<bool> WasMovedAsync(Target source, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(source, cancellationToken);
        await using var command = new NpgsqlCommand(
            $"SELECT shobj_description(oid, 'pg_database') LIKE '{BackupRules.MovedComment}%' FROM pg_database WHERE datname = current_database()", connection);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    /// <summary>Says in the database's comment where its data went. The data is there by now, so one that can't be given its comment isn't a move that failed.</summary>
    private static async Task SayMovedAsync(Target source, string into)
    {
        try
        {
            await using var connection = await OpenMaintenanceAsync(source, CancellationToken.None);
            await ExecuteAsync(
                connection,
                $"COMMENT ON DATABASE {Quote(source.Database)} IS '{BackupRules.MovedComment}{into.Replace("'", "''", StringComparison.Ordinal)}'",
                CancellationToken.None);
        }
        catch (NpgsqlException)
        {
            // It's read-only all the same; only a move into an emptied section that then fails would open it again.
        }
    }

    private static async Task ReadOnlyAsync(Target source, bool isReadOnly, CancellationToken cancellationToken)
    {
        await using var connection = await OpenMaintenanceAsync(source, cancellationToken);
        await ExecuteAsync(
            connection,
            $"ALTER DATABASE {Quote(source.Database)} {(isReadOnly ? "SET default_transaction_read_only = on" : "RESET default_transaction_read_only")}",
            cancellationToken);
    }

    /// <summary>How many rows each table of <paramref name="held"/>'s section has.</summary>
    private static async Task<SortedDictionary<string, long>> RowsAsync(Target held, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(held, cancellationToken);
        List<string> tables = [];
        await using (var command = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname = @section", connection))
        {
            command.Parameters.AddWithValue("section", held.Section);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                tables.Add(reader.GetString(0));
            }
        }

        var rows = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM {Quote(held.Section)}.{Quote(table)}", connection);
            rows[table] = (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        }

        return rows;
    }

    private static void ThrowUnlessSame(SortedDictionary<string, long> before, SortedDictionary<string, long> after)
    {
        if (before.Keys.Union(after.Keys, StringComparer.Ordinal).FirstOrDefault(name => before.GetValueOrDefault(name, -1) != after.GetValueOrDefault(name, -1)) is { } table)
        {
            throw new BusinessRuleException(
                $"The data didn't arrive whole, so nothing was moved: the table {table} has {Text(before, table)} where it was and {Text(after, table)} where it's going.");
        }

        static string Text(SortedDictionary<string, long> rows, string table) => rows.TryGetValue(table, out var count) ? $"{count:N0} rows" : "no such table";
    }

    /// <summary>Makes the database <paramref name="scratch"/>, restores <paramref name="backup"/> into it and brings it up to date: how many updates it lacked.</summary>
    protected async Task<int> RestoreIntoAsync(Target target, Target scratch, DatabaseBackup backup, CancellationToken cancellationToken)
    {
        await CreateDatabaseAsync(target, scratch.Database, cancellationToken);
        await RestoreFileAsync(scratch, backup.Path, cancellationToken);
        await DatabaseSections.TakeInAsync(scratch.Connection.ConnectionString, cancellationToken);
        return await BringUpToDateAsync(scratch, cancellationToken);
    }

    /// <summary>
    /// Brings <paramref name="scratch"/>'s section into <paramref name="target"/>'s database, beside the app's own
    /// (<see cref="RestoringSuffix"/>): renamed there, written to a file of the Windows user's own and read back, all or
    /// nothing. Nothing reads it under that name, so it can take as long as it takes.
    /// </summary>
    private async Task BringAcrossAsync(Target scratch, Target target, CancellationToken cancellationToken)
    {
        var arriving = target.Section + RestoringSuffix;
        await using (var connection = await OpenAsync(scratch, cancellationToken))
        {
            await ExecuteAsync(connection, $"ALTER SCHEMA {Quote(scratch.Section)} RENAME TO {Quote(arriving)}", cancellationToken);
        }

        DeleteAbandonedProofCopies();
        var file = PrivateFile();
        try
        {
            await _tools.RunAsync(
                "pg_dump", scratch.Connection, ["--format=custom", "--schema", arriving, "--file", file, "--dbname", scratch.Database], cancellationToken);
            await DropRestoringSectionAsync(target, cancellationToken);
            await RestoreFileAsync(target, file, cancellationToken);
        }
        finally
        {
            DeleteIfPossible(file);
        }
    }

    /// <summary>
    /// Takes away what a restore worked in. Once the data <paramref name="isRestored"/>, a copy that can't go yet (someone
    /// looking at it in another program) is left to the next restore, which starts by dropping it: saying this one failed
    /// would leave the app open on what it replaced.
    /// </summary>
    protected static async Task ClearUpAsync(bool isRestored, Func<Task> clearUp)
    {
        try
        {
            await clearUp();
        }
        catch (Exception ex) when (isRestored && ex is NpgsqlException or BusinessRuleException)
        {
            // Left to the next restore.
        }
    }

    /// <summary>
    /// Drops the scratch copies a version from before there were sections left when it was cut short, each a whole copy of
    /// the data, whose names nothing else uses now: called while the app's own database is there and open. One that can't
    /// go yet is left for another time.
    /// </summary>
    private static async Task DropEarlierScratchAsync(Target target, CancellationToken cancellationToken)
    {
        string[] names = [.. ((string[])[RestoringSuffix, ProvingSuffix, ReplacedSuffix]).Select(suffix => target.Database + suffix)];
        List<string> left = [];
        await using (var connection = await OpenMaintenanceAsync(target, cancellationToken))
        {
            await using var command = new NpgsqlCommand(
                "SELECT datname FROM pg_database WHERE datname = ANY(@names) AND pg_get_userbyid(datdba) = current_user", connection);
            command.Parameters.AddWithValue("names", names);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                left.Add(reader.GetString(0));
            }
        }

        foreach (var name in left)
        {
            await ClearUpAsync(isRestored: true, () => DropDatabaseAsync(target, name, cancellationToken));
        }
    }

    /// <summary>What a restore brought across and didn't swap in, when there is any: one that failed, or was cut short before.</summary>
    protected static async Task DropRestoringSectionAsync(Target target, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(target, cancellationToken);
        await ExecuteAsync(connection, $"DROP SCHEMA IF EXISTS {Quote(target.Section + RestoringSuffix)} CASCADE", cancellationToken);
    }

    public void Delete(DatabaseBackup backup) => File.Delete(backup.Path);

    /// <summary>
    /// Restores <paramref name="backup"/> into a scratch database (<see cref="ProvingSuffix"/>), all or nothing as a restore
    /// does, counts what it holds and drops it. It needs no turn: it reads a finished file and never touches the database.
    /// Two copies of the app on one server take turns by an advisory lock held on the maintenance connection meanwhile, as
    /// they'd otherwise drop each other's scratch database part-way. One cut short (the app ended) leaves the scratch
    /// database to the next proof, which drops it first. With a record of the backups taken (TakenBackups), only a file
    /// the app took for this Windows user is restored, and from a private copy checked against it
    /// (<see cref="PrivateCopyAsTakenAsync"/>).
    /// </summary>
    public async Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        var copy = _taken is null ? null : await PrivateCopyAsTakenAsync(backup, cancellationToken);
        try
        {
            var path = copy ?? backup.Path;
            await ReadHeaderAsync(target, path, cancellationToken);
            var scratch = target.ScratchDatabase(ProvingSuffix);
            await using var turn = await TakeNameAsync(target, app.ProvingLockKey, scratch.Database, cancellationToken);
            await DropEarlierScratchAsync(target, cancellationToken);
            try
            {
                await CreateDatabaseAsync(target, scratch.Database, cancellationToken);
                await RestoreFileAsync(scratch, path, cancellationToken);
                await DatabaseSections.TakeInAsync(scratch.Connection.ConnectionString, cancellationToken);
                return await CountAsync(scratch, backup, cancellationToken);
            }
            finally
            {
                // The lock goes with the maintenance connection, as it closes.
                await DropDatabaseAsync(target, scratch.Database, CancellationToken.None);
            }
        }
        finally
        {
            if (copy is not null)
            {
                DeleteIfPossible(copy);
            }
        }
    }

    /// <summary>
    /// A copy of <paramref name="backup"/> in the Windows user's own temporary folder, which no other user can write to,
    /// once it's found to hold what the app wrote when it took it (TakenBackups); a BusinessRuleException when it doesn't, or
    /// the app has no record of taking it. The proof restores the copy, so the file in the shared folder can't be swapped
    /// between the check and the restore.
    /// </summary>
    private async Task<string> PrivateCopyAsTakenAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        DeleteAbandonedProofCopies();
        var copy = PrivateFile();
        try
        {
            await using (var source = new FileStream(backup.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var destination = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
            }

            return _taken!.IsAsTaken(Path.GetFileName(backup.Path), copy) ? copy : throw new BusinessRuleException(BackupRules.NotAsTakenText);
        }
        catch
        {
            DeleteIfPossible(copy);
            throw;
        }
    }

    /// <summary>A new file in the Windows user's own temporary folder, for a copy of the data that's gone when it's done with.</summary>
    private string PrivateFile() => Path.Combine(Path.GetTempPath(), $"{app.ProofCopyPrefix}{Guid.NewGuid():N}{BackupRules.Extension}");

    /// <summary>The copies a proof or a restore cut short (the app ended, a power cut) left in the temporary folder: each holds all the data.</summary>
    private void DeleteAbandonedProofCopies()
    {
        foreach (var file in new DirectoryInfo(Path.GetTempPath()).EnumerateFiles(app.ProofCopyPrefix + "*" + BackupRules.Extension))
        {
            if (DateTime.UtcNow - file.CreationTimeUtc > PartialAbandonedAfter)
            {
                DeleteIfPossible(file.FullName);
            }
        }
    }

    /// <summary>What a proof's scratch database is named after the database and its section: "bakeshop_orders_proving".</summary>
    public const string ProvingSuffix = "_proving";

    /// <summary>
    /// The restored copy's record of the app's updates, and how many rows it has in each table the app counts
    /// (<see cref="AppDatabase{TContext}.Counted"/>). A copy with no such record isn't the app's data, whatever else it holds.
    /// Which of a renamed table's two names it has is asked as a yes or no; a copy with neither fails the count as any other
    /// missing table.
    /// </summary>
    private async Task<BackupProof> CountAsync(Target scratch, DatabaseBackup backup, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(scratch, cancellationToken);
        try
        {
            var updates = await RowsAsync("\"__EFMigrationsHistory\"");
            if (updates == 0)
            {
                throw new BusinessRuleException(app.Words.ProvedNotThisAppsText);
            }

            var holds = new List<HeldCount>();
            foreach (var counted in app.Counted)
            {
                var table = counted.EarlierName is { } earlier && !await IsThereAsync(counted.Table) ? earlier : counted.Table;
                holds.Add(new HeldCount(counted.What, await RowsAsync(table)));
            }

            return new BackupProof(backup, (int)updates, holds);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            throw new BusinessRuleException(app.Words.ProvedNotThisAppsText, ex);
        }

        async Task<long> RowsAsync(string table)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
            return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
        }

        async Task<bool> IsThereAsync(string table)
        {
            await using var command = new NpgsqlCommand($"SELECT to_regclass('{table}') IS NOT NULL", connection);
            return await command.ExecuteScalarAsync(cancellationToken) is true;
        }
    }

    /// <summary>
    /// Puts back what a restore by a version from before there were sections left when it was cut short. That one closed the
    /// whole database to connections, renamed it aside (<see cref="ReplacedSuffix"/>) and renamed the restored copy in its
    /// place: cut short (the app ended, a power cut) before the first rename, the database is left closed and nothing can
    /// open it; between the two, nothing has the database's name. This opens the closed database again, or renames the one
    /// set aside back and opens it, as it was before the restore began. Nothing is done when the database is there and
    /// open, or gone with none set aside. While a copy of such a version on another PC holds the swap's lock
    /// (<see cref="AppDatabase{TContext}.SwapLockKey"/>), it closed the database on purpose, so this waits for it to finish:
    /// told there was nothing to put back, the app would find no database between the two renames and make an empty one in
    /// its place. A restore by this version needs none of it: its swap is one transaction (<see cref="SwapInAsync"/>).
    /// </summary>
    public async Task<bool> RecoverInterruptedRestoreAsync(CancellationToken cancellationToken)
    {
        var target = await TargetAsync(cancellationToken);
        return await InTurnAsync(() => RecoverInTurnAsync(target, cancellationToken), cancellationToken);
    }

    private async Task<bool> RecoverInTurnAsync(Target target, CancellationToken cancellationToken)
    {
        var replaced = target.Database + ReplacedSuffix;

        // Held until the connection closes, as this returns: a swap another copy starts meanwhile waits for it.
        await using var connection = await TakeNameAsync(target, app.SwapLockKey, target.Database, cancellationToken);
        await using var command = new NpgsqlCommand("SELECT datname, datallowconn FROM pg_database WHERE datname = ANY(@names)", connection);
        command.Parameters.AddWithValue("names", new[] { target.Database, replaced });
        var present = new Dictionary<string, bool>(StringComparer.Ordinal);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                present[reader.GetString(0)] = reader.GetBoolean(1);
            }
        }

        if (present.TryGetValue(target.Database, out var allowsConnections))
        {
            if (allowsConnections)
            {
                return false;
            }

            await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", cancellationToken);
            return true;
        }

        if (!present.ContainsKey(replaced))
        {
            return false;
        }

        await ExecuteAsync(connection, $"ALTER DATABASE {Quote(replaced)} RENAME TO {Quote(target.Database)}", cancellationToken);
        await ExecuteAsync(connection, $"ALTER DATABASE {Quote(target.Database)} WITH ALLOW_CONNECTIONS true", cancellationToken);
        return true;
    }

    public void Dispose()
    {
        _turn.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Where a new backup goes: a name no file in the folder has yet, whole or still being written
    /// (BackupRules.FreeFileNameFor), so it overwrites none.
    /// </summary>
    private string FreePath(string databaseName, BackupKind kind, DateTime takenAt) =>
        Path.Combine(folder, BackupRules.FreeFileNameFor(databaseName, kind, takenAt, name =>
            File.Exists(Path.Combine(folder, name)) || File.Exists(Path.Combine(folder, name + BackupRules.PartialSuffix))));

    /// <summary>
    /// Creates the folder if it's missing, and keeps it for the Windows user running the app (BackupFolder). A server's, which
    /// its setup keeps for the service's account, is only made.
    /// </summary>
    public virtual void EnsureFolder()
    {
        if (OperatingSystem.IsWindows())
        {
            BackupFolder.Ensure(folder);
        }
        else
        {
            Directory.CreateDirectory(folder);
        }
    }

    /// <summary>A file in the folder, by its name when the app named it, else as copied in, dated by when it was written.</summary>
    private static DatabaseBackup Describe(FileInfo file) =>
        BackupRules.TryParse(file.Name, out var databaseName, out var kind, out var takenAt)
            ? new(file.FullName, databaseName, kind, takenAt, file.Length)
            : new(file.FullName, null, BackupKind.CopiedIn, file.LastWriteTime, file.Length);

    /// <summary>
    /// pg_dump writes to a partial file, which only takes the backup's name once pg_dump has finished without an error.
    /// So whatever stops it part-way (a power cut, the process killed) leaves nothing that reads as a backup. pg_dump makes
    /// its file before it even connects, and under the backup's own name a stray one would count as the day's backup, so
    /// none would be taken that day.
    /// </summary>
    protected async Task<DatabaseBackup> BackUpInTurnAsync(Target target, BackupKind kind, DateTime takenAt, CancellationToken cancellationToken)
    {
        EnsureFolder();
        var path = FreePath(target.BackupsName, kind, takenAt);
        var partial = path + BackupRules.PartialSuffix;
        try
        {
            await _tools.RunAsync(
                "pg_dump",
                target.Connection,
                ["--format=custom", .. await SectionOnlyAsync(target, cancellationToken), "--file", partial, "--dbname", target.Database],
                cancellationToken);
            File.Move(partial, path);
        }
        catch
        {
            DeleteIfPossible(partial);
            throw;
        }

        RecordTaken(path);
        DeleteAbandonedPartials();
        if (kind == BackupKind.Automatic)
        {
            DeleteOldAutomaticBackups(target.BackupsName);
        }

        return Describe(new FileInfo(path));
    }

    /// <summary>
    /// What tells pg_dump to write the app's section alone. A database the app hasn't a section in yet, backed up before
    /// the update that gives it one, is written whole: it's the app's own, from before there were sections. When the
    /// database can't be asked (no password, say), pg_dump is left to find that out and say why.
    /// </summary>
    private static async Task<string[]> SectionOnlyAsync(Target target, CancellationToken cancellationToken)
    {
        string[] only = ["--schema", target.Section];
        try
        {
            await using var connection = await OpenAsync(target, cancellationToken);
            return await DatabaseSections.HoldsUpdatesAsync(connection, target.Section, cancellationToken) ? only : [];
        }
        catch (Exception ex) when (ex is NpgsqlException or IOException)
        {
            return only;
        }
    }

    /// <summary>
    /// Records the backup just written as one the app took (TakenBackups). One that can't be read back now (a virus scanner
    /// has it open) isn't recorded, so the weekly proof passes over it: the backup itself was taken all the same.
    /// </summary>
    private void RecordTaken(string path)
    {
        try
        {
            _taken?.Record(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next backup is recorded, and proved in its place.
        }
    }

    /// <summary>
    /// The automatic backups beyond the ones kept. One that can't be deleted now (open in another program) is left for the
    /// next day's backup to try again: the backup just taken is what matters.
    /// </summary>
    private void DeleteOldAutomaticBackups(string databaseName)
    {
        foreach (var old in BackupRules.AutomaticToDelete(List(), databaseName, DateTime.Now))
        {
            DeleteIfPossible(old.Path);
        }
    }

    /// <summary>Partial files a run that never finished left behind: nothing will ever make them whole.</summary>
    private void DeleteAbandonedPartials()
    {
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*" + BackupRules.PartialSuffix))
        {
            if (DateTime.UtcNow - file.LastWriteTimeUtc > PartialAbandonedAfter)
            {
                DeleteIfPossible(file.FullName);
            }
        }
    }

    /// <summary>Deletes a file that's in the way but isn't what matters: one that can't be deleted now is tried again later, and hides no other failure.</summary>
    private static void DeleteIfPossible(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Open in another program, or a tool that's stopped but hasn't let go of it yet.
        }
    }

    /// <summary>
    /// What the file says of itself, as pg_restore lists it. A file pg_restore can't read is refused as no backup, and one
    /// from a newer PostgreSQL than this computer's as that.
    /// </summary>
    protected async Task<BackupHeader> ReadHeaderAsync(Target target, string path, CancellationToken cancellationToken)
    {
        string listing;
        try
        {
            listing = await _tools.RunAsync("pg_restore", target.Connection, ["--list", path], cancellationToken);
        }
        catch (PostgresToolException ex) when (ex.Error.Contains("unsupported version", StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(BackupRules.NewerPostgresText, ex);
        }
        catch (PostgresToolException ex)
        {
            throw new BusinessRuleException(BackupRules.NotADatabaseBackupText, ex);
        }

        return BackupRules.TryReadArchiveListing(listing, out var header)
            ? header
            : throw new BusinessRuleException(BackupRules.NotADatabaseBackupText);
    }

    /// <summary>
    /// Restores <paramref name="path"/> into the empty scratch database, all or nothing. The objects are made the restoring
    /// account's own, whoever owned them where the backup was taken, as on another computer.
    /// </summary>
    private async Task RestoreFileAsync(Target scratch, string path, CancellationToken cancellationToken) =>
        await _tools.RunAsync(
            "pg_restore",
            scratch.Connection,
            ["--no-owner", "--no-privileges", "--exit-on-error", "--single-transaction", "--dbname", scratch.Database, path],
            cancellationToken);

    /// <summary>
    /// Brings the restored backup up to this version of the app: the updates it lacks are
    /// applied, so the app works with it straight away. One from a later version, of another app's database, or from before
    /// the oldest version this one can update is refused (BackupRules.UpdatesNeeded) before it takes the database's place.
    /// </summary>
    private async Task<int> BringUpToDateAsync(Target scratch, CancellationToken cancellationToken)
    {
        await using var dbContext = app.Open(scratch.Connection.ConnectionString);
        var applied = (await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        var updates = BackupRules.UpdatesNeeded(applied, [.. dbContext.Database.GetMigrations()], app.Words, app.Oldest).Count;

        // A change to the data added to the app after the backup's database had its migration: only a migrate makes it.
        if (app.OverdueChanges is { } overdue)
        {
            updates += await overdue(dbContext, applied, true, cancellationToken);
        }

        if (updates > 0)
        {
            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        return updates;
    }

    /// <summary>
    /// Puts the section a restore brought across (<see cref="RestoringSuffix"/>) in the app's section's place and drops the
    /// one it replaced, in one transaction: whoever reads or saves meanwhile has the one or the other whole, and an end to
    /// the app, the computer or the connection part-way leaves the data as it was. Dropping a table waits for whoever is
    /// using it, so a save or a backup under way has a moment to finish (<see cref="SwapPatience"/>); then the app's other
    /// connections that are at work are ended, its account's alone, which no other app uses. Each try waits longer than
    /// PostgreSQL's deadlock_timeout (1 s), which is when a wait for the server's own autovacuum has it stand aside.
    /// </summary>
    protected static async Task SwapInAsync(Target target, CancellationToken cancellationToken)
    {
        NpgsqlConnection.ClearAllPools();
        var started = DateTime.UtcNow;
        await using var connection = await OpenAsync(target, cancellationToken);
        while (true)
        {
            try
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                await ExecuteAsync(
                    connection,
                    $"""
                    SET LOCAL lock_timeout = '3s';
                    ALTER SCHEMA {Quote(target.Section)} RENAME TO {Quote(target.Section + ReplacedSuffix)};
                    ALTER SCHEMA {Quote(target.Section + RestoringSuffix)} RENAME TO {Quote(target.Section)};
                    DROP SCHEMA {Quote(target.Section + ReplacedSuffix)} CASCADE;
                    """,
                    cancellationToken);
                await transaction.CommitAsync(CancellationToken.None);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.LockNotAvailable or PostgresErrorCodes.DeadlockDetected)
            {
                var waited = DateTime.UtcNow - started;
                if (waited > DisconnectTimeout)
                {
                    throw new BusinessRuleException("Another program kept using the database, so it couldn't be restored. Close it, then try again.", ex);
                }

                if (waited > SwapPatience)
                {
                    await ExecuteAsync(
                        connection,
                        """
                        SELECT pg_terminate_backend(pid)
                        FROM pg_stat_activity
                        WHERE datname = current_database() AND usename = current_user AND pid <> pg_backend_pid()
                            AND backend_type = 'client backend' AND state <> 'idle'
                        """,
                        cancellationToken);
                }
            }
        }
    }

    /// <summary>Holds up another copy of the app that would restore this section, or start it over, meanwhile (<see cref="TakeNameAsync"/>).</summary>
    protected Task<NpgsqlConnection> TakeRestoringAsync(Target target, CancellationToken cancellationToken) =>
        TakeNameAsync(target, app.SwapLockKey, target.ScratchDatabase(RestoringSuffix).Database, cancellationToken);

    /// <summary>
    /// A connection holding the advisory lock <paramref name="key"/> on <paramref name="name"/>, once whoever has it lets go:
    /// two copies of the app on one server, which would use the same scratch database, take turns by it. The server lets it
    /// go as the connection closes, however that comes about.
    /// </summary>
    private static async Task<NpgsqlConnection> TakeNameAsync(Target target, int key, string name, CancellationToken cancellationToken)
    {
        var connection = await OpenMaintenanceAsync(target, cancellationToken);
        try
        {
            await using var command = new NpgsqlCommand("SELECT pg_advisory_lock(@key, hashtext(@name))", connection);
            command.Parameters.AddWithValue("key", key);
            command.Parameters.AddWithValue("name", name);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Ends every other connection to <paramref name="database"/>, a scratch one or one being dropped, and waits until they've
    /// gone: a database can't be renamed or dropped while anyone is in it. Only client connections count: the server's own
    /// workers, such as autovacuum, aren't the app's to end, and the statement stops them itself. A connection another
    /// account holds can't be ended from here, and is waited for.
    /// </summary>
    protected static async Task DisconnectEveryoneAsync(NpgsqlConnection connection, string database, CancellationToken cancellationToken)
    {
        var giveUpAt = DateTime.UtcNow + DisconnectTimeout;
        while (true)
        {
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user)
                FROM pg_stat_activity
                WHERE datname = @database AND pid <> pg_backend_pid() AND backend_type = 'client backend'
                """,
                connection);
            command.Parameters.AddWithValue("database", database);
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                await reader.ReadAsync(cancellationToken);
                if (reader.GetInt64(0) == 0)
                {
                    return;
                }
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new BusinessRuleException("Another program kept using the database, so it couldn't be restored. Close it, then try again.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    protected static async Task CreateDatabaseAsync(Target target, string database, CancellationToken cancellationToken)
    {
        await DropDatabaseAsync(target, database, cancellationToken);
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await ExecuteAsync(connection, $"CREATE DATABASE {Quote(database)} TEMPLATE template0 ENCODING 'UTF8'", cancellationToken);
    }

    /// <summary>
    /// Drops <paramref name="database"/> once everyone is out of it. Not WITH (FORCE): that ends the server's own workers
    /// in it too, and an account that isn't a superuser may not end an autovacuum worker, which a database just filled by a
    /// restore often has. A plain DROP DATABASE stops those itself.
    /// </summary>
    protected static async Task DropDatabaseAsync(Target target, string database, CancellationToken cancellationToken)
    {
        await using var connection = await OpenMaintenanceAsync(target, cancellationToken);
        await DisconnectEveryoneAsync(connection, database, cancellationToken);
        await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {Quote(database)}", cancellationToken);
    }

    /// <summary>
    /// Copies to a partial file beside <paramref name="to"/>, written out to the disk and only then given its name, replacing
    /// a file there. A USB stick pulled out part-way leaves nothing that reads as a backup, and the file it would have
    /// replaced as it was.
    /// </summary>
    private static async Task CopyAsync(string from, string to, CancellationToken cancellationToken)
    {
        var partial = to + BackupRules.PartialSuffix;
        try
        {
            await using (var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var destination = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken);
                destination.Flush(flushToDisk: true);
            }

            File.Move(partial, to, overwrite: true);
        }
        catch
        {
            DeleteIfPossible(partial);
            throw;
        }
    }

    /// <summary>The database the app uses, and how to reach its server, from the app's own connection string.</summary>
    protected async Task<Target> TargetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var connection = new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        return new Target(connection);
    }

    protected static Task<NpgsqlConnection> OpenMaintenanceAsync(Target target, CancellationToken cancellationToken) =>
        OpenAsync(target.WithDatabase(MaintenanceDatabase), cancellationToken);

    /// <summary>A connection to <paramref name="target"/>'s own database, with the maintenance statements' time.</summary>
    protected static async Task<NpgsqlConnection> OpenAsync(Target target, CancellationToken cancellationToken)
    {
        var settings = new NpgsqlConnectionStringBuilder(target.Connection.ConnectionString) { CommandTimeout = MaintenanceCommandTimeoutSeconds };
        var connection = new NpgsqlConnection(settings.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    protected static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A database's name as an identifier: a name can't be a parameter where a statement names a database.</summary>
    protected static string Quote(string identifier) => DatabaseSections.Quote(identifier);

    /// <summary>A database, the app's section of it and how to reach its server, unpooled: a pooled connection would keep it in use after a statement.</summary>
    protected sealed class Target
    {
        public Target(NpgsqlConnectionStringBuilder connection)
        {
            Connection = new NpgsqlConnectionStringBuilder(connection.ConnectionString) { Pooling = false };
        }

        public NpgsqlConnectionStringBuilder Connection { get; }

        public string Database => Connection.Database!;

        /// <summary>
        /// What the backups of it are named after: the database, with the app's section where it's the one the shop's apps
        /// share, so two apps' backups copied to one folder never take each other's name ("tinapayan_rms_20261212_…").
        /// </summary>
        public string BackupsName => Database == DatabaseSections.Shared ? $"{Database}_{Section}" : Database;

        /// <summary>The app's section of it, which every connection of the app's names (DatabaseSections.In).</summary>
        public string Section => DatabaseSections.Of(Connection.ConnectionString)
            ?? throw new InvalidOperationException("The app's connection string names no section (DatabaseSections.In).");

        /// <summary>
        /// A scratch database for this one's section: "bakeshop_orders_restoring". The section is in its name, as the apps
        /// that share a database may each be restoring, or proving a backup, at once. A long database's name is cut to leave
        /// room: PostgreSQL would cut the whole instead, and the copy then be missed by its name.
        /// </summary>
        public Target ScratchDatabase(string suffix)
        {
            var end = $"_{Section}{suffix}";
            var start = Database;
            while (Encoding.UTF8.GetByteCount(start) + Encoding.UTF8.GetByteCount(end) > LongestName)
            {
                start = start[..^1];
            }

            return WithDatabase(start + end);
        }

        // PostgreSQL's NAMEDATALEN less one.
        private const int LongestName = 63;

        public Target WithSection(string section) => new(new NpgsqlConnectionStringBuilder(Connection.ConnectionString) { SearchPath = section });

        public Target WithDatabase(string database) => new(new NpgsqlConnectionStringBuilder(Connection.ConnectionString) { Database = database });
    }
}
