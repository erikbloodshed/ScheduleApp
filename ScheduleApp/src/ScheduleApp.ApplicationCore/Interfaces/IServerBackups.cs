using Tinapayan.Shared.Core.Interfaces;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>
/// ScheduleApp Server's backups of the database (docs/adr/0008): pg_dump's custom format, into the server's backups folder,
/// once a day (docs/adr/0020), before every update and whenever an administrator asks.
/// </summary>
public interface IServerBackups
{
    /// <summary>The folder the backups go into.</summary>
    string Folder { get; }

    /// <summary>Backs the database up now, its file named by when and what it's for; the file's full path.</summary>
    Task<string> BackUpAsync(BackupKind kind, CancellationToken cancellationToken);

    /// <summary>The backups in the folder, newest first.</summary>
    IReadOnlyList<BackupFile> List();

    /// <summary>The newest automatic backup in the folder; null when there's none.</summary>
    DatabaseBackup? NewestAutomatic();

    /// <summary>
    /// Refuses a folder the backups can't be copied to, saying why: one that isn't there, that the server may not write in, or
    /// the backups' own.
    /// </summary>
    void EnsureCanCopyTo(string folder);
}

/// <summary>A backup file: its name, when it was taken (local time) and its size in bytes.</summary>
public sealed record BackupFile(string Name, DateTime TakenAt, long Bytes);
