using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using ScheduleApp.ApplicationCore.Interfaces;

namespace ScheduleApp.Infrastructure.Services;

/// <summary>
/// ScheduleApp Server's backups over PostgreSQL's own tools (PostgresBackups), of ScheduleApp's section of the database, and what
/// the app's Settings asks of them (<see cref="IServerBackups"/>).
/// </summary>
/// <param name="folder">Where the backups go: the server's backups folder, or a test's own.</param>
/// <param name="toolsFolder">The folder holding pg_dump and pg_restore (Backups:ToolsFolder), or null to look for them.</param>
/// <param name="takenRecord">Where the backups the server takes are recorded (TakenBackups): the weekly proof restores only those.</param>
public sealed class DatabaseBackups(
    IDbContextFactory<ScheduleAppDbContext> dbContextFactory, string folder, string? toolsFolder = null, IViewStateStore? takenRecord = null)
    : PostgresBackups<ScheduleAppDbContext>(dbContextFactory, App, folder, toolsFolder, takenRecord: takenRecord), IServerBackups
{
    /// <summary>What the shared backups and updates need to know of ScheduleApp's database. Its locks' keys are its own.</summary>
    public static AppDatabase<ScheduleAppDbContext> App { get; } = new()
    {
        Open = connectionString => new ScheduleAppDbContext(ScheduleAppDbContext.CreateOptions(connectionString)),
        Words = new BackupWords("ScheduleApp"),
        SwapLockKey = 0x53434844,
        ProvingLockKey = 0x53434850,
        ProofCopyPrefix = "scheduleapp-proof-",
        SettingsFile = "server.json",
        Counted =
        [
            new CountedTable("employees", "employees"),
            new CountedTable("scheduled days", "schedule_entries"),
            new CountedTable("punches", "attendance_logs"),
        ],
    };

    /// <summary>The folder is the service's, closed to other Windows users by its setup (Setup-Server.ps1), so it's only made.</summary>
    public override void EnsureFolder() => Directory.CreateDirectory(Folder);

    async Task<string> IServerBackups.BackUpAsync(BackupKind kind, CancellationToken cancellationToken) =>
        (await BackUpAsync(kind, cancellationToken)).Path;

    IReadOnlyList<BackupFile> IServerBackups.List() =>
        [.. List().Select(backup => new BackupFile(Path.GetFileName(backup.Path), backup.TakenAt, backup.SizeBytes))];

    public DatabaseBackup? NewestAutomatic() => List().Where(backup => backup.Kind == BackupKind.Automatic).MaxBy(backup => backup.TakenAt);

    public void EnsureCanCopyTo(string folder)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            throw new BusinessRuleException(@"Type the folder in full, as it is on the server's PC: E:\ScheduleApp Backups.");
        }

        if (Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException("That's the folder the backups are in already. Choose one on another disk, such as a USB stick.");
        }

        if (!Directory.Exists(folder))
        {
            throw new BusinessRuleException($"ScheduleApp Server doesn't find the folder {folder} on its PC. Make it there first, and check the drive's letter.");
        }

        var trial = Path.Combine(folder, $"scheduleapp-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(trial, []);
            File.Delete(trial);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BusinessRuleException(
                $"ScheduleApp Server may not write in {folder}. A folder of one person's, such as their OneDrive or Documents, is closed to it: choose one on a USB stick, "
                + @"or let NT SERVICE\ScheduleAppServer change that folder (its Properties, Security).", ex);
        }
    }
}
