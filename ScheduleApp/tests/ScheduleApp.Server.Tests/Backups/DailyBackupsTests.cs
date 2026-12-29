using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Tests.Backups;

/// <summary>
/// The server's backups by the clock (docs/adr/0020), for real: a server that takes a daily one has it soon after it starts,
/// proved by restoring it, and an administrator's second folder gets a copy.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public sealed class DailyBackupsTests(DatabaseFixture fixture) : WireTestBase(fixture), IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("scheduleapp-daily-").FullName;

    private string BackupsFolder => Path.Combine(_root, "Backups");

    protected override IReadOnlyDictionary<string, string?> ServerSettings => new Dictionary<string, string?>
    {
        ["Server:DataFolder"] = Path.Combine(_root, "Server"),
        ["Backups:Folder"] = BackupsFolder,
        ["Backups:Daily"] = "true",
    };

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task The_day_s_backup_is_taken_as_the_server_starts_proved_and_copied_to_a_second_folder()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        using var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        var settings = On<IServerSettings>(office);

        var status = await ProvedAsync(settings);

        status.Should().BeEquivalentTo(new { IsDaily = true, CopyFolder = (string?)null, BackupProblem = (string?)null, ProofProblem = (string?)null, Warning = (string?)null });
        var taken = (await settings.ListBackupsAsync(Cancellation)).Should().ContainSingle().Subject;
        taken.Name.Should().EndWith("_auto.backup");

        var second = Directory.CreateDirectory(Path.Combine(_root, "usb")).FullName;
        var copied = await settings.SetBackupCopyFolderAsync($" {second} ", Cancellation);

        (copied.CopyFolder, copied.CopyProblem).Should().Be((second, null));
        Directory.GetFiles(second).Select(Path.GetFileName).Should().Equal([taken.Name], "the newest is copied at once, and the trial file is gone");
        (await settings.SetBackupCopyFolderAsync(null, Cancellation)).CopyFolder.Should().BeNull();
        Directory.GetFiles(second).Should().ContainSingle("what was copied stays");
    }

    [Test]
    public async Task Only_an_administrator_sees_how_the_backups_stand_or_sets_the_second_folder()
    {
        await SeedUserAsync("ben");
        using var line = NewPc();
        await On<ISignIn>(line).SignInAsync(new SignInRequest("ben", TestPassword, "LINE"), Cancellation);
        var settings = On<IServerSettings>(line);

        var reading = () => settings.GetBackupStatusAsync(Cancellation);
        var setting = () => settings.SetBackupCopyFolderAsync(_root, Cancellation);

        await reading.Should().ThrowAsync<Exception>().Where(refused => refused is BusinessRuleException || refused.Message.Contains("administrator", StringComparison.Ordinal));
        await setting.Should().ThrowAsync<Exception>().Where(refused => refused is BusinessRuleException || refused.Message.Contains("administrator", StringComparison.Ordinal));
    }

    // The first round runs in the background once the server listens: the backup, then the week's proof.
    private static async Task<BackupStatus> ProvedAsync(IServerSettings settings)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        patience.CancelAfter(TimeSpan.FromMinutes(2));
        while (true)
        {
            var status = await settings.GetBackupStatusAsync(patience.Token);
            if (status.Proof is not null || status.ProofProblem is not null || status.BackupProblem is not null)
            {
                return status;
            }

            await Task.Delay(250, patience.Token);
        }
    }
}
