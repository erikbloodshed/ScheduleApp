using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>Whether this server takes the day's backup by itself: the installed service does, one run by hand doesn't (docs/adr/0020).</summary>
public sealed record BackupSchedule(bool IsDaily);

/// <summary>
/// The server's hourly look at its backups (docs/adr/0020): the day's backup if it's due, with its copy to the second
/// folder, and once a week the newest one restored into a scratch database to prove it would be (AutomaticBackups, which
/// the shop's other apps run in their windows). What an administrator should hear of, wherever they are in the app, is
/// kept here until it's put right, and the apps are told when it changes.
/// </summary>
public sealed class BackupRounds(AutomaticBackups automatic, BackupSchedule schedule, IChangeFeed changes, TimeProvider clock)
{
    /// <summary>How long setting the second folder waits for the first copy before it answers.</summary>
    public static readonly TimeSpan CopyPatience = TimeSpan.FromSeconds(10);

    private string? _overdue;

    /// <summary>What to say across an administrator's window: backups have stopped, or the newest won't restore. Null while all is well.</summary>
    public string? Warning =>
        (_overdue, automatic.ProofWarning) switch
        {
            ({ } overdue, { } proof) => overdue + Environment.NewLine + Environment.NewLine + proof,
            var (overdue, proof) => overdue ?? proof,
        };

    /// <summary>How the backups stand, for Settings → Backups and the window's banner.</summary>
    public BackupStatus Status => new(
        schedule.IsDaily, automatic.CopyFolder, automatic.LastProof, automatic.LastBackupProblem, automatic.LastCopyProblem, automatic.LastProofProblem, Warning);

    /// <summary>
    /// One look. The apps are told of what it changed even when part of it throws, as a backups folder the server can't look in
    /// does: that's when an administrator most needs to hear of it.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var before = Status;
        var now = clock.GetLocalNow().DateTime;
        DatabaseBackup? taken = null;
        try
        {
            taken = await automatic.RunAsync(now, cancellationToken);
            if (automatic.LastBackupProblem is null)
            {
                _overdue = null;
            }
            else if (await automatic.OverdueWarningAsync(now, cancellationToken) is { } overdue)
            {
                _overdue = overdue;
            }

            await automatic.ProveIfDueAsync(now, cancellationToken);
        }
        finally
        {
            if (taken is not null || Status != before)
            {
                changes.Published(ChangeArea.ServerSettings, 0);
            }
        }
    }

    /// <summary>
    /// Sets the second folder, or none, and copies <paramref name="newest"/> there. The copy is the server's own, not the
    /// request's: a slow stick, or a backup under way that it waits for, may take longer than the app waits for an answer, so
    /// after <see cref="CopyPatience"/> it goes on by itself, and the apps are told how it ended.
    /// </summary>
    public async Task SetCopyFolderAsync(string? folder, DatabaseBackup? newest, CancellationToken cancellationToken)
    {
        automatic.CopyFolder = folder;
        changes.Published(ChangeArea.ServerSettings, 0);
        if (folder is null || newest is null)
        {
            return;
        }

        var copying = CopyAsync(newest);
        if (await Task.WhenAny(copying, Task.Delay(CopyPatience, clock, cancellationToken)) == copying)
        {
            await copying;
        }
    }

    private async Task CopyAsync(DatabaseBackup newest)
    {
        await automatic.CopyAsync(newest, CancellationToken.None);
        changes.Published(ChangeArea.ServerSettings, 0);
    }
}
