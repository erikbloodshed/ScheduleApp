namespace Tinapayan.Shared.Core.Interfaces;

/// <summary>What the day's automatic backup (AutomaticBackups) asks of the app's backups.</summary>
public interface IDailyBackups
{
    /// <summary>The newest backup in the backups folder taken of this database (BackupRules.Newest); null when it has none.</summary>
    Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The newest backup of this database that the app recorded taking for this Windows user (BackupRules.Newest), the one
    /// the weekly proof restores; null when it has none. A file put in the shared folder by hand is never it.
    /// </summary>
    Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The day's automatic backup, unless one was taken on <paramref name="now"/>'s day already: null then. The oldest
    /// automatic backups beyond the ones kept are deleted (BackupRules.AutomaticBackupsKept).
    /// </summary>
    Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken);

    /// <summary>
    /// Brings PostgreSQL's statistics of the app's tables up to date (ANALYZE), which its planner picks how to run each query
    /// by: after the day's automatic backup (AutomaticBackups). PostgreSQL does it itself as it counts rows changing, but a
    /// computer turned off without shutting down starts it in crash recovery, which forgets those counts, so a table that
    /// changes slowly could go unanalyzed for good. Only the tables the app's account owns: PostgreSQL would warn in its log of
    /// every other one it may not analyze. A table another statement has locked is passed over, not waited for.
    /// </summary>
    Task AnalyzeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Copies a backup out of the backups folder to <paramref name="destinationPath"/>, replacing a file there, once a
    /// backup, restore or other copy out under way has finished.
    /// </summary>
    Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken);

    /// <summary>
    /// Proves <paramref name="backup"/> can be restored: restores it into a scratch database of its own, as a restore does
    /// before the swap, counts what it holds, and drops it again. The database itself is never touched. A file that isn't a
    /// backup, one that fails to restore, or one that isn't the app's data throws, as does one the app didn't record taking
    /// for this Windows user or that has changed since (BackupRules.NotAsTakenText): restoring a file runs whatever it holds.
    /// </summary>
    Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken);
}

/// <summary>The app's log, for what the day's automatic backup did and what went wrong with it.</summary>
public interface IBackupsLog
{
    void Information(string message);

    void Warning(string message, Exception? exception = null);
}
