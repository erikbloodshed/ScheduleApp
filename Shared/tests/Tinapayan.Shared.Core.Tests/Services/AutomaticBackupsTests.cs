using AwesomeAssertions;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Testing.Screens;

namespace Tinapayan.Shared.Core.Tests.Services;

/// <summary>
/// The day's automatic backup copied to a second folder, which keeps the newest automatic ones as the backups folder does,
/// and what's said when one can't be taken or copied. The backups themselves are files a stand-in writes: taking a real one
/// is DatabaseBackupsTests' part.
/// </summary>
public sealed class AutomaticBackupsTests : IDisposable
{
    private const string Database = "bakeshop";

    private static readonly DateTime Today = new(2026, 10, 29, 9, 0, 0);

    private readonly string _root = Directory.CreateTempSubdirectory("automatic-backups-").FullName;

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Test]
    public async Task The_days_backup_is_copied_to_the_second_folder_and_only_the_newest_automatic_ones_are_kept_there()
    {
        var copies = Directory.CreateDirectory(Path.Combine(_root, "usb")).FullName;
        var today = new DateTime(2026, 10, 29, 9, 0, 0);
        for (var day = 1; day <= BackupRules.AutomaticBackupsKept; day++)
        {
            File.WriteAllText(Path.Combine(copies, BackupRules.FileNameFor(Database, BackupKind.Automatic, today.AddDays(-day))), "old");
        }

        var manual = BackupRules.FileNameFor(Database, BackupKind.Manual, today.AddDays(-40));
        File.WriteAllText(Path.Combine(copies, manual), "kept");
        File.WriteAllText(Path.Combine(copies, "notes.txt"), "not a backup");
        var automatic = Create(copies);

        var backup = await automatic.RunAsync(today, TestContext.Current!.Execution.CancellationToken);

        File.Exists(Path.Combine(copies, Path.GetFileName(backup!.Path))).Should().BeTrue();
        Directory.GetFiles(copies, "*" + BackupRules.Extension).Should().HaveCount(BackupRules.AutomaticBackupsKept + 1, "the oldest automatic one went, the manual one stays");
        File.Exists(Path.Combine(copies, BackupRules.FileNameFor(Database, BackupKind.Automatic, today.AddDays(-BackupRules.AutomaticBackupsKept)))).Should().BeFalse();
        File.Exists(Path.Combine(copies, manual)).Should().BeTrue();
        File.Exists(Path.Combine(copies, "notes.txt")).Should().BeTrue();
        automatic.LastCopyProblem.Should().BeNull();
    }

    [Test]
    public async Task A_second_folder_that_isnt_there_is_passed_over_and_said()
    {
        var automatic = Create(Path.Combine(_root, "unplugged"));

        var backup = await automatic.RunAsync(new DateTime(2026, 10, 29, 9, 0, 0), TestContext.Current!.Execution.CancellationToken);

        backup.Should().NotBeNull("the backup itself is still taken");
        automatic.LastCopyProblem.Should().Contain("wasn't there");
    }

    [Test]
    public void The_second_folder_is_kept_for_the_user_and_cleared_with_nothing()
    {
        var viewState = new InMemoryViewStateStore();
        var automatic = On(new FileBackups(_root), viewState);

        automatic.CopyFolder = @"E:\Backups";
        On(new FileBackups(_root), viewState).CopyFolder.Should().Be(@"E:\Backups");
        automatic.CopyFolder = null;
        automatic.CopyFolder.Should().BeNull();
    }

    [Test]
    public async Task A_copys_problem_is_still_said_after_a_restart_until_the_folder_changes()
    {
        var viewState = new InMemoryViewStateStore();
        var automatic = On(new FileBackups(BackupsFolder()), viewState, Path.Combine(_root, "unplugged"));
        await automatic.RunAsync(Today, Cancellation);

        var restarted = On(new FileBackups(BackupsFolder()), viewState);
        restarted.LastCopyProblem.Should().Contain("wasn't there");

        restarted.CopyFolder = null;
        restarted.LastCopyProblem.Should().BeNull("Stop Copying leaves no folder to have a problem with");
    }

    [Test]
    public async Task A_backup_that_cant_be_taken_says_why_and_stays_said_after_a_restart()
    {
        var viewState = new InMemoryViewStateStore();
        var backups = new FileBackups(BackupsFolder()) { Refusal = new PostgresFailure("no password supplied") };
        var automatic = On(backups, viewState);

        var taken = await automatic.RunAsync(Today, Cancellation);

        taken.Should().BeNull();
        automatic.LastBackupProblem.Should().Contain("wasn't taken").And.Contain("no password supplied");
        On(backups, viewState).LastBackupProblem
            .Should().Be(automatic.LastBackupProblem, "a restart mustn't make it look as if backups are fine");
    }

    [Test]
    public async Task The_next_backup_that_goes_through_clears_the_problem()
    {
        var backups = new FileBackups(BackupsFolder()) { Refusal = new PostgresFailure("no password supplied") };
        var automatic = On(backups, new InMemoryViewStateStore());
        await automatic.RunAsync(Today, Cancellation);
        automatic.LastBackupProblem.Should().NotBeNull();

        backups.Refusal = null;
        await automatic.RunAsync(Today.AddHours(1), Cancellation);

        automatic.LastBackupProblem.Should().BeNull();
    }

    [Test]
    [Arguments(1)]
    [Arguments(2.9)]
    public async Task A_failure_with_a_recent_backup_there_interrupts_no_one(double daysOld)
    {
        var automatic = CreateFailing(newestTakenAt: Today.AddDays(-daysOld));
        await automatic.RunAsync(Today, Cancellation);

        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().BeNull("the next check may well put it right, and the Backups tab says so meanwhile");
    }

    [Test]
    public async Task A_failure_with_the_newest_backup_grown_old_says_so_and_why()
    {
        var automatic = CreateFailing(newestTakenAt: new DateTime(2026, 10, 20, 8, 0, 0));
        await automatic.RunAsync(Today, Cancellation);

        var warning = await automatic.OverdueWarningAsync(Today, Cancellation);

        warning.Should().Contain("October 20, 2026").And.Contain("isn't backed up").And.Contain("no password supplied");
    }

    [Test]
    public async Task A_failure_with_no_backup_at_all_says_so()
    {
        var automatic = CreateFailing(newestTakenAt: null);
        await automatic.RunAsync(Today, Cancellation);

        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().Contain("no backup").And.Contain("no password supplied");
    }

    [Test]
    public async Task The_warning_comes_once_a_run_however_many_hourly_checks_fail()
    {
        var automatic = CreateFailing(newestTakenAt: null);
        await automatic.RunAsync(Today, Cancellation);
        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().NotBeNull();

        await automatic.RunAsync(Today.AddHours(1), Cancellation);

        (await automatic.OverdueWarningAsync(Today.AddHours(1), Cancellation)).Should().BeNull();
    }

    [Test]
    public async Task Backups_stopping_again_after_one_went_through_are_said_again()
    {
        var backups = new FileBackups(BackupsFolder()) { Refusal = new PostgresFailure("no space left on device") };
        var automatic = On(backups, new InMemoryViewStateStore());
        await automatic.RunAsync(Today, Cancellation);
        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().NotBeNull();

        backups.Refusal = null;
        await automatic.RunAsync(Today.AddDays(1), Cancellation);
        backups.Refusal = new PostgresFailure("no space left on device");
        await automatic.RunAsync(Today.AddDays(60), Cancellation);

        (await automatic.OverdueWarningAsync(Today.AddDays(60), Cancellation)).Should().NotBeNull("a server runs for months, and this is another time they stopped");
    }

    [Test]
    public async Task An_old_backup_is_no_reason_to_warn_when_todays_went_through()
    {
        var backups = new FileBackups(BackupsFolder()) { Newest = Backup(Today.AddDays(-30)) };
        var automatic = On(backups, new InMemoryViewStateStore());
        await automatic.RunAsync(Today, Cancellation);

        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().BeNull();
    }

    [Test]
    public async Task The_newest_backup_is_proved_once_a_week_and_what_it_held_is_kept()
    {
        var newest = Backup(Today.AddHours(-1));
        var backups = new FileBackups(BackupsFolder()) { Newest = newest };
        var automatic = On(backups, new InMemoryViewStateStore());
        automatic.LastProof.Should().BeNull();

        (await automatic.ProveIfDueAsync(Today, Cancellation)).Should().NotBeNull();
        (await automatic.ProveIfDueAsync(Today.AddDays(6), Cancellation)).Should().BeNull("a week hasn't gone");
        (await automatic.ProveIfDueAsync(Today.AddDays(7), Cancellation)).Should().NotBeNull();

        backups.Proved.Should().Equal(newest, newest);
        automatic.LastProof.Should().Contain("November 5, 2026").And.Contain("117 loaves").And.Contain("30 doughs").And.Contain("1,088 orders");
        automatic.ProofWarning.Should().BeNull();
    }

    [Test]
    public async Task A_file_put_in_the_folder_by_hand_is_never_the_one_proved()
    {
        var taken = Backup(Today.AddHours(-1));
        var backups = new FileBackups(BackupsFolder()) { Newest = Backup(Today.AddMinutes(-5)), NewestTaken = taken };
        var automatic = On(backups, new InMemoryViewStateStore());

        (await automatic.ProveIfDueAsync(Today, Cancellation)).Should().NotBeNull();

        backups.Proved.Should().Equal(taken);
    }

    [Test]
    public async Task With_no_backup_the_app_took_nothing_is_proved()
    {
        var backups = new FileBackups(BackupsFolder()) { Newest = Backup(Today.AddMinutes(-5)), NewestTaken = null };
        var automatic = On(backups, new InMemoryViewStateStore());

        (await automatic.ProveIfDueAsync(Today, Cancellation)).Should().BeNull();

        backups.Proved.Should().BeEmpty();
        automatic.ProofWarning.Should().BeNull("there's nothing wrong to say: the next backup the app takes is proved");
    }

    [Test]
    public async Task A_backup_that_wont_restore_is_said_over_every_screen_and_tried_again_the_next_day()
    {
        var backups = new FileBackups(BackupsFolder()) { Newest = Backup(Today), ProofRefusal = new PostgresFailure("pg_restore: error: could not read input file") };
        var viewState = new InMemoryViewStateStore();
        var automatic = On(backups, viewState);

        (await automatic.ProveIfDueAsync(Today, Cancellation)).Should().BeNull();

        automatic.ProofWarning.Should().Contain("couldn't be restored").And.Contain("could not read input file").And.Contain("tries again tomorrow");
        On(backups, viewState).ProofWarning
            .Should().Be(automatic.ProofWarning, "a restart mustn't make it look as if the backups would restore");

        await automatic.ProveIfDueAsync(Today.AddHours(1), Cancellation);
        backups.Proved.Should().HaveCount(1, "the hourly checks don't try again the same day");

        backups.ProofRefusal = null;
        (await automatic.ProveIfDueAsync(Today.AddDays(1), Cancellation)).Should().NotBeNull();
        automatic.ProofWarning.Should().BeNull();
        automatic.LastProof.Should().NotBeNull();
    }

    [Test]
    public async Task With_no_backup_there_is_nothing_to_prove()
    {
        var backups = new FileBackups(BackupsFolder());
        var automatic = On(backups, new InMemoryViewStateStore());

        (await automatic.ProveIfDueAsync(Today, Cancellation)).Should().BeNull();

        backups.Proved.Should().BeEmpty();
        automatic.ProofWarning.Should().BeNull();
    }

    // The backups folder is another Windows user's: without this the failure was only in the log.
    [Test]
    public async Task A_folder_the_app_cant_look_in_is_said_too()
    {
        var closed = new BusinessRuleException("The backups folder belongs to another Windows user.");
        var backups = new FileBackups(BackupsFolder()) { Refusal = closed, NewestRefusal = closed };
        var automatic = On(backups, new InMemoryViewStateStore());
        await automatic.RunAsync(Today, Cancellation);

        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should().Contain("can't look in its backups folder").And.Contain("another Windows user");
    }

    [Test]
    public async Task The_days_backup_brings_the_statistics_up_to_date_and_a_check_that_takes_none_doesnt()
    {
        var backups = new FileBackups(BackupsFolder());
        var automatic = On(backups, new InMemoryViewStateStore());

        await automatic.RunAsync(Today, Cancellation);
        backups.Analyzed.Should().Be(1);

        backups.IsDue = false;
        await automatic.RunAsync(Today.AddHours(1), Cancellation);
        backups.Analyzed.Should().Be(1, "the hourly checks find the day's backup taken, and nothing follows them");

        backups.IsDue = true;
        backups.Refusal = new PostgresFailure("no password supplied");
        await automatic.RunAsync(Today.AddDays(1), Cancellation);
        backups.Analyzed.Should().Be(1, "with no backup taken, nothing follows it");
    }

    [Test]
    public async Task Statistics_that_cant_be_brought_up_to_date_leave_the_days_backup_as_taken_and_copied()
    {
        var copies = Directory.CreateDirectory(Path.Combine(_root, "usb")).FullName;
        var backups = new FileBackups(BackupsFolder()) { AnalyzeRefusal = new PostgresFailure("canceling statement due to statement timeout") };
        var automatic = On(backups, new InMemoryViewStateStore(), copies);

        var backup = await automatic.RunAsync(Today, Cancellation);

        backup.Should().NotBeNull();
        backups.Analyzed.Should().Be(1);
        File.Exists(Path.Combine(copies, Path.GetFileName(backup!.Path))).Should().BeTrue("the copy comes before the statistics");
        automatic.LastBackupProblem.Should().BeNull("the backup is what matters, and it was taken");
        automatic.LastCopyProblem.Should().BeNull();
    }

    [Test]
    public void Setting_or_clearing_the_second_folder_says_so()
    {
        var automatic = On(new FileBackups(_root), new InMemoryViewStateStore());
        var changes = 0;
        automatic.CopyFolderChanged += () => changes++;

        automatic.CopyFolder = @"E:\Backups";
        automatic.CopyFolder = null;

        changes.Should().Be(2);
    }

    // What an app that words its dates its own way says: TinapayanSMS, in the style the shop picked.
    [Test]
    public async Task An_apps_own_dates_and_the_place_its_backups_are_go_into_what_is_said()
    {
        var backups = new FileBackups(BackupsFolder()) { Refusal = new PostgresFailure("no password supplied"), Newest = Backup(new DateTime(2026, 10, 20, 8, 0, 0)) };
        var words = new AutomaticBackupWords("The Server tab") { Moment = _ => "29/10", Day = _ => "20/10/2026" };
        var automatic = new AutomaticBackups(backups, new InMemoryViewStateStore(), _log, words);
        await automatic.RunAsync(Today, Cancellation);

        (await automatic.OverdueWarningAsync(Today, Cancellation)).Should()
            .Contain("from 20/10/2026").And.Contain("backup of 29/10 wasn't taken").And.Contain("The Server tab lists the backups");
    }

    [Test]
    public async Task What_it_did_and_what_failed_go_to_the_log()
    {
        var backups = new FileBackups(BackupsFolder());
        var automatic = On(backups, new InMemoryViewStateStore());
        var taken = await automatic.RunAsync(Today, Cancellation);
        _log.Lines.Should().Contain($"Took the day's automatic backup: {taken!.Path}");

        backups.Refusal = new PostgresFailure("no password supplied");
        await automatic.RunAsync(Today.AddDays(1), Cancellation);
        _log.Lines[^1].Should().Contain("Couldn't take the day's automatic backup").And.Contain("no password supplied");
    }

    private readonly LogLines _log = new();

    private AutomaticBackups On(FileBackups backups, InMemoryViewStateStore viewState, string? copyFolder = null)
    {
        var automatic = new AutomaticBackups(backups, viewState, _log, new AutomaticBackupWords("The Backups tab in Settings"));
        if (copyFolder is not null)
        {
            automatic.CopyFolder = copyFolder;
        }

        return automatic;
    }

    private string BackupsFolder() => Directory.CreateDirectory(Path.Combine(_root, "backups")).FullName;

    private AutomaticBackups Create(string copyFolder) =>
        On(new FileBackups(BackupsFolder()), new InMemoryViewStateStore(), copyFolder);

    private AutomaticBackups CreateFailing(DateTime? newestTakenAt) =>
        On(
            new FileBackups(BackupsFolder())
            {
                Refusal = new PostgresFailure("no password supplied"),
                Newest = newestTakenAt is { } takenAt ? Backup(takenAt) : null,
            },
            new InMemoryViewStateStore());

    private static DatabaseBackup Backup(DateTime takenAt) =>
        new(BackupRules.FileNameFor(Database, BackupKind.Automatic, takenAt), Database, BackupKind.Automatic, takenAt, 5);

    private sealed class PostgresFailure(string message) : Exception(message);

    private sealed class LogLines : IBackupsLog
    {
        public List<string> Lines { get; } = [];

        public void Information(string message) => Lines.Add(message);

        public void Warning(string message, Exception? exception = null) => Lines.Add($"{message}: {exception?.Message}");
    }

    /// <summary>Backups as files in a folder: the day's is taken while it's due, and copying one copies its file.</summary>
    private sealed class FileBackups(string folder) : IDailyBackups
    {
        /// <summary>What taking the day's backup fails with; null when it goes through.</summary>
        public Exception? Refusal { get; set; }

        /// <summary>Whether a check takes the day's backup; false as once it's taken, when a check takes none.</summary>
        public bool IsDue { get; set; } = true;

        /// <summary>How many times the statistics were brought up to date, whether it went through or not.</summary>
        public int Analyzed { get; private set; }

        /// <summary>What bringing the statistics up to date fails with; null when it goes through.</summary>
        public Exception? AnalyzeRefusal { get; set; }

        public DatabaseBackup? Newest { get; set; }

        /// <summary>What looking for the newest backup fails with, as in another Windows user's folder; null when it doesn't.</summary>
        public Exception? NewestRefusal { get; set; }

        public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) =>
            NewestRefusal is { } refusal ? Task.FromException<DatabaseBackup?>(refusal) : Task.FromResult(Newest);

        /// <summary>The newest backup the app recorded taking; <see cref="Newest"/> until set, as when it took them all.</summary>
        public DatabaseBackup? NewestTaken
        {
            get => _newestTakenSet ? field : Newest;
            set
            {
                field = value;
                _newestTakenSet = true;
            }
        }

        private bool _newestTakenSet;

        public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => Task.FromResult(NewestTaken);

        public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken)
        {
            if (!IsDue)
            {
                return Task.FromResult<DatabaseBackup?>(null);
            }

            if (Refusal is { } refusal)
            {
                return Task.FromException<DatabaseBackup?>(refusal);
            }

            var path = Path.Combine(folder, BackupRules.FileNameFor(Database, BackupKind.Automatic, now));
            File.WriteAllText(path, "today");
            return Task.FromResult<DatabaseBackup?>(new DatabaseBackup(path, Database, BackupKind.Automatic, now, 5));
        }

        public Task AnalyzeAsync(CancellationToken cancellationToken)
        {
            Analyzed++;
            return AnalyzeRefusal is { } refusal ? Task.FromException(refusal) : Task.CompletedTask;
        }

        public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken)
        {
            File.Copy(backup.Path, destinationPath, overwrite: true);
            return Task.CompletedTask;
        }

        /// <summary>What proving a backup fails with; null when it goes through.</summary>
        public Exception? ProofRefusal { get; set; }

        /// <summary>The backups proved, in turn.</summary>
        public List<DatabaseBackup> Proved { get; } = [];

        public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken)
        {
            Proved.Add(backup);
            return ProofRefusal is { } refusal
                ? Task.FromException<BackupProof>(refusal)
                : Task.FromResult(new BackupProof(backup, 42, [new("loaves", 117), new("doughs", 30), new("orders", 1088)]));
        }
    }
}
