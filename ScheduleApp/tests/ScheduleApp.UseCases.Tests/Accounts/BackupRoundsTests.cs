using AwesomeAssertions;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.UseCases.Tests.Accounts;

/// <summary>
/// The server's hourly look at its backups (docs/adr/0020): what's kept for an administrator until it's put right, and when
/// the apps are told. What the backup itself does is AutomaticBackups', in the repository's Shared/.
/// </summary>
public sealed class BackupRoundsTests : IDisposable
{
    private readonly string _record = Path.Combine(Path.GetTempPath(), $"scheduleapp-rounds-{Guid.NewGuid():N}.json");
    private readonly TestClock _clock = new(new DateTime(2026, 12, 14, 8, 0, 0));
    private readonly RecordedChanges _changes = new();
    private readonly StandIn _backups = new();

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    public void Dispose() => File.Delete(_record);

    [Test]
    public async Task A_day_s_backup_is_told_to_the_apps_and_the_hours_after_it_say_nothing()
    {
        var rounds = Create();

        await rounds.RunAsync(Cancellation);
        _backups.IsDue = false;
        _clock.Advance(TimeSpan.FromHours(1));
        await rounds.RunAsync(Cancellation);

        _changes.Published.Should().Equal((ChangeArea.ServerSettings, 0));
        rounds.Status.Should().BeEquivalentTo(new { IsDaily = true, BackupProblem = (string?)null, Warning = (string?)null });
        rounds.Status.Proof.Should().Contain("12 items");
    }

    [Test]
    public async Task Backups_stopped_for_days_are_said_every_hour_until_one_goes_through()
    {
        var rounds = Create();
        _backups.Newest = Taken(_clock.Now.AddDays(-10));
        _backups.Refusal = new InvalidOperationException("the disk is full");

        await rounds.RunAsync(Cancellation);
        _clock.Advance(TimeSpan.FromHours(1));
        await rounds.RunAsync(Cancellation);

        rounds.Warning.Should().Contain("isn't backed up").And.Contain("Settings → Backups lists the backups");
        _backups.Refusal = null;
        _clock.Advance(TimeSpan.FromHours(1));
        await rounds.RunAsync(Cancellation);
        rounds.Warning.Should().BeNull();
    }

    [Test]
    public async Task A_failure_with_a_recent_backup_shows_in_Settings_alone()
    {
        var rounds = Create();
        _backups.Newest = Taken(_clock.Now.AddDays(-1));
        _backups.Refusal = new InvalidOperationException("the disk is full");

        await rounds.RunAsync(Cancellation);

        rounds.Status.BackupProblem.Should().Contain("wasn't taken");
        rounds.Warning.Should().BeNull("the next hour may well put it right");
    }

    [Test]
    public async Task A_backup_that_wont_restore_is_said_until_one_does()
    {
        var rounds = Create();
        _backups.ProofRefusal = new InvalidOperationException("damaged");

        await rounds.RunAsync(Cancellation);

        rounds.Warning.Should().Contain("couldn't be restored");
        _backups.ProofRefusal = null;
        _clock.Advance(TimeSpan.FromDays(1));
        await rounds.RunAsync(Cancellation);
        rounds.Warning.Should().BeNull();
    }

    [Test]
    public async Task A_folder_the_server_cant_look_in_is_still_told_to_the_apps()
    {
        var rounds = Create();
        _backups.Refusal = _backups.NewestRefusal = new BusinessRuleException("The backups folder belongs to another Windows user.");

        var round = () => rounds.RunAsync(Cancellation);
        await round.Should().ThrowAsync<BusinessRuleException>("the proof looks in the folder too, and the server logs it");

        rounds.Warning.Should().Contain("can't look in its backups folder");
        _changes.Published.Should().Equal((ChangeArea.ServerSettings, 0));
    }

    [Test]
    public async Task A_copy_slower_than_the_app_waits_goes_on_and_its_end_is_told()
    {
        var rounds = new BackupRounds(
            new AutomaticBackups(_backups, new JsonViewStateStore(_record), _backups, new AutomaticBackupWords("Settings → Backups")), new BackupSchedule(IsDaily: true), _changes, new NoPatience());
        _backups.Copying = new TaskCompletionSource();

        await rounds.SetCopyFolderAsync(Path.GetTempPath(), Taken(_clock.Now), Cancellation);
        var told = _changes.Published.Count;
        _backups.Copying.SetException(new IOException("the stick was pulled out"));

        rounds.Status.CopyFolder.Should().Be(Path.GetTempPath());
        await Settled(() => _changes.Published.Count > told);
        rounds.Status.CopyProblem.Should().Contain("pulled out");
    }

    private static async Task Settled(Func<bool> reached)
    {
        while (!reached())
        {
            await Task.Delay(10, Cancellation);
        }
    }

    // Every wait on it is over at once.
    private sealed class NoPatience : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.Zero, period);
    }

    private static DatabaseBackup Taken(DateTime at) =>
        new(BackupRules.FileNameFor("stores", BackupKind.Automatic, at), "stores", BackupKind.Automatic, at, 5);

    private BackupRounds Create() => new(
        new AutomaticBackups(_backups, new JsonViewStateStore(_record), _backups, new AutomaticBackupWords("Settings → Backups")), new BackupSchedule(IsDaily: true), _changes, _clock);

    private sealed class StandIn : IDailyBackups, IBackupsLog
    {
        public bool IsDue { get; set; } = true;

        public Exception? Refusal { get; set; }

        public Exception? NewestRefusal { get; set; }

        public Exception? ProofRefusal { get; set; }

        public TaskCompletionSource? Copying { get; set; }

        public DatabaseBackup? Newest { get; set; }

        public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) =>
            NewestRefusal is { } refusal ? Task.FromException<DatabaseBackup?>(refusal) : Task.FromResult(Newest);

        public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => NewestAsync(cancellationToken);

        public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken)
        {
            if (Refusal is { } refusal)
            {
                return Task.FromException<DatabaseBackup?>(refusal);
            }

            return Task.FromResult(IsDue ? Newest = Taken(now) : null);
        }

        public Task AnalyzeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => Copying?.Task ?? Task.CompletedTask;

        public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) =>
            ProofRefusal is { } refusal ? Task.FromException<BackupProof>(refusal) : Task.FromResult(new BackupProof(backup, 12, [new HeldCount("items", 12)]));

        public void Information(string message)
        {
        }

        public void Warning(string message, Exception? exception = null)
        {
        }
    }
}
