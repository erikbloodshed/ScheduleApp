using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Settings;
using ScheduleApp.Presentation.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Presentation.Tests.Settings;

/// <summary>An administrator's pages on the server: Backups and Sign-Ins, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ServerPagesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    // The server's own answers are the wire tests' (DailyBackupsTests): here, what the tab makes of them.
    [Test]
    public Task The_second_folder_is_set_as_typed_and_stopped_again() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var state = new ServerBackupsState(UseCase<IServerSettings>(services), Logger);
        await state.LoadCommand.ExecuteAsync();
        (state.CopyFolder, state.StopCopyingCommand.CanExecute()).Should().Be(("", false));

        state.CopyFolder = @"E:\Backups";
        await state.LoadCommand.ExecuteAsync();
        state.CopyFolder.Should().Be(@"E:\Backups", "what's being typed stays as the server's news comes in");
        await state.SaveCopyFolderCommand.ExecuteAsync();
        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Contain(@"copied to E:\Backups");
        state.StopCopyingCommand.CanExecute().Should().BeTrue();

        await state.StopCopyingCommand.ExecuteAsync();
        state.CopyFolder.Should().BeEmpty();
        state.SuccessMessage.Should().Contain("Existing copies are kept");
    });

    [Test]
    public Task The_sign_in_hours_are_saved_and_whats_being_typed_stays_as_the_servers_news_comes_in() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var state = new ServerSessionsState(UseCase<IServerSettings>(services), new Link(), Logger);
        await state.LoadCommand.ExecuteAsync();
        state.SaveCommand.CanExecute().Should().BeFalse();

        state.SessionHours = 9;
        await state.LoadCommand.ExecuteAsync();
        state.SessionHours.Should().Be(9);
        await state.SaveCommand.ExecuteAsync();

        (state.ErrorMessage, state.HasUnsavedChanges).Should().Be((null, false));
        (await UseCase<IServerSettings>(services).GetSecurityAsync(Cancellation)).SessionHours.Should().Be(9);
    });

    private sealed class Link : IServerLink
    {
        public string ServerName => "localhost";

        public string Address => "https://localhost:5294";

        public string? TrustedFingerprint => null;

        public event Action? SessionEnded
        {
            add { }
            remove { }
        }

        public void Trust(string fingerprint)
        {
        }
    }
}
