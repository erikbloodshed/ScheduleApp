using System.Globalization;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Core.Services;

/// <summary>
/// The day's automatic backup: taken when the app starts and checked again every hour while it runs (whoever hosts it keeps
/// the time), so one left open over midnight still takes the next day's; and copied to a second
/// folder when one is set (a USB stick, a synced cloud folder), which keeps the newest automatic ones as the backups folder
/// does. The second folder is kept for the Windows user on this computer (IViewStateStore), and so is what last went wrong,
/// so backups can't stop for weeks with a failure only in the log, or a copy's problem forgotten at the next start. Settings
/// shows both problems, and an
/// automatic backup failing with the newest one getting old also says so once (<see cref="OverdueWarningAsync"/>).
/// Once a week the newest backup is proved, restored into a scratch database and dropped again (<see cref="ProveIfDueAsync"/>):
/// Settings says when it last went through, and a backup that won't restore is said over every screen
/// (<see cref="ProofWarning"/>) until one does. After the day's backup, PostgreSQL's statistics of the app's tables are
/// brought up to date (<see cref="AnalyzeAsync"/>), as a computer that loses power makes PostgreSQL forget when they're due.
/// </summary>
/// <param name="backups">The app's backups.</param>
/// <param name="viewState">Where the second folder and what last went wrong are kept.</param>
/// <param name="log">The app's log.</param>
/// <param name="words">How the app words a date, and where in it the backups are.</param>
public sealed class AutomaticBackups(IDailyBackups backups, IViewStateStore viewState, IBackupsLog log, AutomaticBackupWords words)
{
    /// <summary>The view state key the second folder is kept under.</summary>
    public const string CopyFolderKey = "backup-copy-folder";

    /// <summary>The view state key what went wrong with the last automatic backup is kept under, when something did.</summary>
    public const string BackupProblemKey = "backup-problem";

    /// <summary>The view state key what went wrong with the last copy to the second folder is kept under, when something did.</summary>
    public const string CopyProblemKey = "backup-copy-problem";

    /// <summary>The view state key when the newest backup was last proved is kept under (round-trip format).</summary>
    public const string ProvedAtKey = "backup-proved-at";

    /// <summary>The view state key what the last proof found is kept under, as Settings says it.</summary>
    public const string ProofKey = "backup-proof";

    /// <summary>The view state key when a proof was last tried, whether it went through or not, is kept under.</summary>
    public const string ProofTriedAtKey = "backup-proof-tried-at";

    /// <summary>The view state key what went wrong with the last proof is kept under, when something did.</summary>
    public const string ProofProblemKey = "backup-proof-problem";

    /// <summary>How often a running app checks whether the day's backup is due.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    /// <summary>
    /// Set once <see cref="OverdueWarningAsync"/> has said so: one message is enough, and the hourly checks would repeat it. A
    /// backup that goes through clears it, so backups stopping again months later, in a server never restarted, are said again.
    /// </summary>
    private bool _hasWarned;

    /// <summary>Where each automatic backup is copied as well; null for nowhere. A new folder, or none, has no problem yet.</summary>
    public string? CopyFolder
    {
        get => Read(CopyFolderKey);
        set
        {
            Write(CopyFolderKey, value);
            LastCopyProblem = null;
            CopyFolderChanged?.Invoke();
        }
    }

    /// <summary>Raised on whichever thread set <see cref="CopyFolder"/>: the window's reminder to set one goes or comes back.</summary>
    public event Action? CopyFolderChanged;

    /// <summary>What the last proof found, as Settings says it; null before the first went through.</summary>
    public string? LastProof
    {
        get => Read(ProofKey);
        private set => Write(ProofKey, value);
    }

    /// <summary>Why the last proof failed: the newest backup wouldn't restore. Null when it went through, or none was tried.</summary>
    public string? LastProofProblem
    {
        get => Read(ProofProblemKey);
        private set => Write(ProofProblemKey, value);
    }

    /// <summary>What to say over every screen while the newest backup won't restore; null while the last proof went through.</summary>
    public string? ProofWarning => LastProofProblem is { } problem
        ? problem + " A backup that won't restore can't bring the data back. Ask whoever set up the app to look into it: the app tries again tomorrow."
        : null;

    private DateTime? ProvedAt
    {
        get => ReadTime(ProvedAtKey);
        set => Write(ProvedAtKey, value?.ToString("o", CultureInfo.InvariantCulture));
    }

    private DateTime? ProofTriedAt
    {
        get => ReadTime(ProofTriedAtKey);
        set => Write(ProofTriedAtKey, value?.ToString("o", CultureInfo.InvariantCulture));
    }

    /// <summary>Why the last automatic backup wasn't taken; null when it was, or today's is there already.</summary>
    public string? LastBackupProblem
    {
        get => Read(BackupProblemKey);
        private set => Write(BackupProblemKey, value);
    }

    /// <summary>Why the last copy to <see cref="CopyFolder"/> didn't go through; null when it did, or none was tried.</summary>
    public string? LastCopyProblem
    {
        get => Read(CopyProblemKey);
        private set => Write(CopyProblemKey, value);
    }

    /// <summary>
    /// Takes the day's backup if it's due, copies it to the second folder, and then brings the database's statistics up to
    /// date (<see cref="AnalyzeAsync"/>). The backup taken, or null when none was due or it couldn't be taken, which
    /// <see cref="LastBackupProblem"/> says and the log has in full.
    /// </summary>
    public async Task<DatabaseBackup?> RunAsync(DateTime now, CancellationToken cancellationToken)
    {
        DatabaseBackup? backup;
        try
        {
            backup = await backups.BackUpDailyIfDueAsync(now, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastBackupProblem = $"The automatic backup of {words.Moment(now)} wasn't taken. {Failure.Of(ex).Text}";
            log.Warning("Couldn't take the day's automatic backup", ex);
            return null;
        }

        LastBackupProblem = null;
        _hasWarned = false;
        if (backup is not null)
        {
            log.Information($"Took the day's automatic backup: {backup.Path}");
            await CopyAsync(backup, cancellationToken);
            await AnalyzeAsync(cancellationToken);
        }

        return backup;
    }

    /// <summary>
    /// PostgreSQL's statistics of the app's tables brought up to date, once a day, after its backup and the copy, which matter
    /// more (IDailyBackups.AnalyzeAsync). Nothing the user needs to hear of: one that fails is only logged, and the next
    /// day's tries again.
    /// </summary>
    private async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await backups.AnalyzeAsync(cancellationToken);
            log.Information("Brought the database's statistics up to date");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.Warning("Couldn't bring the database's statistics up to date", ex);
        }
    }

    /// <summary>
    /// Proves the newest backup the app took for this Windows user (IDailyBackups.NewestTakenAsync: never a file put in the
    /// shared folder by hand, since restoring one runs whatever it holds), when a week has gone since the last that went
    /// through (BackupRules.IsProofDue): restored
    /// into a scratch database and dropped again, the database untouched. What it found, or why it failed, is kept for
    /// Settings and the window's banner (<see cref="ProofWarning"/>), and logged. The proof, or null when none was due,
    /// there was no backup to prove, or it failed.
    /// </summary>
    public async Task<BackupProof?> ProveIfDueAsync(DateTime now, CancellationToken cancellationToken)
    {
        if (!BackupRules.IsProofDue(ProvedAt, ProofTriedAt, now) || await backups.NewestTakenAsync(cancellationToken) is not { } newest)
        {
            return null;
        }

        ProofTriedAt = now;
        try
        {
            var proof = await backups.ProveAsync(newest, cancellationToken);
            ProvedAt = now;
            LastProof = $"{words.Day(now)}: backup of {words.DayAndTime(newest.TakenAt)} restored in full, with "
                + $"{proof.HoldsText}.";
            LastProofProblem = null;
            log.Information($"Proved the backup {newest.Path}: restored with {proof.Updates} updates, {proof.HoldsText}");
            return proof;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastProofProblem = $"The backup of {words.DayAndTime(newest.TakenAt)} couldn't be restored when it was checked on {words.ShortDay(now)}. {Failure.Of(ex).Text}";
            log.Warning($"Couldn't prove the backup {newest.Path}", ex);
            return null;
        }
    }

    /// <summary>
    /// What to tell the user when the last automatic backup failed and the newest one there is has got old
    /// (BackupRules.IsOverdue), once until a backup goes through; null otherwise, as on most days. A single failure doesn't interrupt anyone, since
    /// the next check may well put it right.
    /// </summary>
    public async Task<string?> OverdueWarningAsync(DateTime now, CancellationToken cancellationToken)
    {
        if (_hasWarned || LastBackupProblem is not { } problem)
        {
            return null;
        }

        DatabaseBackup? newest = null;
        string? since = null;
        try
        {
            newest = await backups.NewestAsync(cancellationToken);
        }
        catch (BusinessRuleException)
        {
            // Another Windows user's folder: how old its newest backup is can't be told, and this user has none.
            since = "The app can't look in its backups folder.";
        }

        if (!BackupRules.IsOverdue(newest, now))
        {
            return null;
        }

        _hasWarned = true;
        since ??= newest is null ? "There's no backup of the app's data yet." : $"The newest backup of the app's data is from {words.Day(newest.TakenAt)}.";
        return since + " Automatic backups aren't working, so what's saved now isn't backed up."
            + Environment.NewLine + Environment.NewLine
            + problem
            + Environment.NewLine + Environment.NewLine
            + $"Ask whoever set up the app to look into it. {words.Place} lists the backups, and its Back Up Now tries again.";
    }

    /// <summary>
    /// Copies <paramref name="backup"/> to the second folder, under its own name, then deletes the oldest automatic ones there
    /// beyond the number kept (BackupRules.AutomaticToDelete). A folder that isn't there (a USB stick taken out) is passed over.
    /// </summary>
    public async Task CopyAsync(DatabaseBackup backup, CancellationToken cancellationToken)
    {
        if (CopyFolder is not { } folder)
        {
            return;
        }

        if (!Directory.Exists(folder))
        {
            LastCopyProblem = $"The folder {folder} wasn't there, so the backup of {words.Moment(backup.TakenAt)} wasn't copied to it.";
            log.Warning($"Couldn't copy the automatic backup to {folder}: it isn't there");
            return;
        }

        try
        {
            await backups.CopyToAsync(backup, Path.Combine(folder, Path.GetFileName(backup.Path)), cancellationToken);
            foreach (var old in BackupRules.AutomaticToDelete(BackupsIn(folder), backup.DatabaseName ?? string.Empty, backup.TakenAt))
            {
                File.Delete(old.Path);
            }

            LastCopyProblem = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastCopyProblem = $"The backup of {words.Moment(backup.TakenAt)} couldn't be copied to {folder}: {ex.Message}";
            log.Warning($"Couldn't copy the automatic backup to {folder}", ex);
        }
    }

    /// <summary>The app's backups in <paramref name="folder"/>, by their names; anything else there is left alone.</summary>
    private static IEnumerable<DatabaseBackup> BackupsIn(string folder) =>
        Directory.EnumerateFiles(folder, "*" + BackupRules.Extension)
            .Select(path => BackupRules.TryParse(Path.GetFileName(path), out var databaseName, out var kind, out var takenAt)
                ? new DatabaseBackup(path, databaseName, kind, takenAt, 0)
                : null)
            .OfType<DatabaseBackup>();

    private string? Read(string key) => viewState.ReadList(key) is [{ Length: > 0 } value] ? value : null;

    /// <summary>A time kept in round-trip format; null when none is, or what's there doesn't read as one.</summary>
    private DateTime? ReadTime(string key) =>
        DateTime.TryParse(Read(key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time) ? time : null;

    /// <summary>Written only when it changes: most hours, nothing has.</summary>
    private void Write(string key, string? value)
    {
        if (Read(key) != value)
        {
            viewState.WriteList(key, value is { Length: > 0 } text ? [text] : []);
        }
    }
}
