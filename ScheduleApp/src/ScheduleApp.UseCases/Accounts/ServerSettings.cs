using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>
/// Settings' Sign-Ins and Backups, an administrator's alone (docs/plan/server.md): who is signed in where, ending a sign-in, the session
/// hours and auto-lock, and the backups.
/// </summary>
public interface IServerSettings
{
    Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken);

    Task EndSessionAsync(long sessionId, CancellationToken cancellationToken);

    Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken);

    Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken);

    Task<IReadOnlyList<BackupFile>> ListBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Backs the database up now; the backup's file name.</summary>
    Task<string> BackUpNowAsync(CancellationToken cancellationToken);

    /// <summary>How the backups stand: the day's and its copy, the weekly proof, and what's wrong with any of them.</summary>
    Task<BackupStatus> GetBackupStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Sets the folder on the server's PC each automatic backup is copied to as well, and copies the newest there now; none
    /// stops the copying. Refused when the server can't write in it.
    /// </summary>
    Task<BackupStatus> SetBackupCopyFolderAsync(string? folder, CancellationToken cancellationToken);
}

/// <summary>How the server's backups stand (docs/adr/0020). What's wrong is in words for the administrator, null when nothing is.</summary>
/// <param name="IsDaily">Whether this server takes one a day by itself: false for one run by hand.</param>
/// <param name="CopyFolder">The second folder, on the server's PC; null for none.</param>
/// <param name="Proof">What the last weekly proof found; null before the first.</param>
/// <param name="BackupProblem">Why the last automatic backup wasn't taken.</param>
/// <param name="CopyProblem">Why the last copy didn't go through.</param>
/// <param name="ProofProblem">Why the last proof failed.</param>
/// <param name="Warning">What to say across an administrator's window, wherever they are.</param>
public sealed record BackupStatus(
    bool IsDaily, string? CopyFolder, string? Proof, string? BackupProblem, string? CopyProblem, string? ProofProblem, string? Warning);

/// <summary>The folder to copy each automatic backup to as well; null for none.</summary>
public sealed record BackupCopyFolder(string? Folder);

/// <inheritdoc cref="IServerSettings"/>
internal sealed class ServerSettings(
    ISessionRepository sessions,
    ISecuritySettingsRepository security,
    IServerBackups backups,
    BackupRounds rounds,
    ICurrentUser current,
    TimeProvider clock,
    IChangeFeed changes) : IServerSettings
{
    public const int MaxSessionHours = 168;

    public async Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return [.. (await sessions.ListRunningAsync(clock.GetLocalNow().DateTime, cancellationToken))
            .Select(s => new SessionInfo(s.Id, s.User!.UserName, s.User.FullName, s.PcName, s.StartedAt, s.LastSeenAt, s.Id == current.SessionId))];
    }

    public async Task EndSessionAsync(long sessionId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        await sessions.EndAsync(sessionId, clock.GetLocalNow().DateTime, cancellationToken);
        changes.Published(ChangeArea.ServerSettings, sessionId);
    }

    public async Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken)
    {
        var settings = await security.GetAsync(cancellationToken);
        return new SecuritySettingsDetail(settings.SessionHours, settings.AutoLockMinutes);
    }

    public async Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        if (settings.SessionHours is < 1 or > MaxSessionHours)
        {
            throw new BusinessRuleException($"A sign-in lasts from 1 to {MaxSessionHours} hours.");
        }

        PasswordRules.EnsureValidAutoLock(settings.AutoLockMinutes);
        await security.SaveAsync(
            new SecuritySettings { SessionHours = settings.SessionHours, AutoLockMinutes = settings.AutoLockMinutes },
            cancellationToken);
        changes.Published(ChangeArea.ServerSettings, SecuritySettings.SingletonId);
    }

    public Task<IReadOnlyList<BackupFile>> ListBackupsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return Task.FromResult(backups.List());
    }

    public async Task<string> BackUpNowAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var file = Path.GetFileName(await backups.BackUpAsync(BackupKind.Manual, cancellationToken));
        changes.Published(ChangeArea.ServerSettings, 0);
        return file;
    }

    public Task<BackupStatus> GetBackupStatusAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return Task.FromResult(rounds.Status);
    }

    public async Task<BackupStatus> SetBackupCopyFolderAsync(string? folder, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var typed = string.IsNullOrWhiteSpace(folder) ? null : folder.Trim();
        if (typed is not null)
        {
            backups.EnsureCanCopyTo(typed);
        }

        await rounds.SetCopyFolderAsync(typed, typed is null ? null : backups.NewestAutomatic(), cancellationToken);
        return rounds.Status;
    }
}
