using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Components.Layout;
using Tinapayan.Shared.Components.Settings;
using ScheduleApp.Components.Pages.Settings;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Components.Tests.Layout;

/// <summary>What an administrator's window says of ScheduleApp Server's backups (docs/adr/0020), and that nobody else's does.</summary>
public class BackupBannersTests
{
    private static readonly BackupStatus Fine = new(IsDaily: true, @"E:\Backups", "Restored in full.", null, null, null, null);

    [Test]
    public async Task With_all_well_nothing_shows()
    {
        await using var context = NewContext(Fine, out _);

        context.Render<BackupBanners>().Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public async Task Backups_that_stopped_are_said_as_the_server_tells_of_it_and_gone_once_put_right()
    {
        await using var context = NewContext(Fine, out var server);
        var banners = context.Render<BackupBanners>();

        server.Tell(Fine with { Warning = "Automatic backups aren't working." });
        await banners.WaitForAssertionAsync(() => banners.Find("#backup-banner").TextContent.Should().Contain("aren't working"));

        server.Tell(Fine);
        await banners.WaitForAssertionAsync(() => banners.FindAll("#backup-banner").Should().BeEmpty());
    }

    [Test]
    public async Task With_no_second_folder_the_reminder_opens_Settings_on_Backups_and_closes()
    {
        await using var context = NewContext(Fine with { CopyFolder = null }, out _);
        var banners = context.Render<BackupBanners>();

        await banners.FindAll("#copy-folder-banner button")[0].ClickAsync(new());
        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Backups);

        await banners.Find(".app-banner-close").ClickAsync(new());
        await banners.WaitForAssertionAsync(() => banners.FindAll("#copy-folder-banner").Should().BeEmpty());
    }

    [Test]
    public async Task A_server_run_by_hand_takes_none_daily_so_it_isnt_reminded_of_a_folder_for_them()
    {
        await using var context = NewContext(Fine with { IsDaily = false, CopyFolder = null }, out _);

        context.Render<BackupBanners>().Markup.Trim().Should().BeEmpty();
    }

    [Test]
    public async Task Only_an_administrator_is_told_and_the_server_isnt_asked_for_anyone_else()
    {
        await using var context = NewContext(Fine with { CopyFolder = null, Warning = "Automatic backups aren't working." }, out var server);
        context.SignedInAs(new SignedInUser(2, "ben", "Ben", false, []));
        var asked = server.Asked;

        context.Render<BackupBanners>().Markup.Trim().Should().BeEmpty();

        server.Asked.Should().Be(asked);
    }

    private static BunitContext NewContext(BackupStatus status, out Server server)
    {
        var context = AppServices.NewContext();
        var standIn = server = new Server { Status = status };
        context.Services.AddSingleton<IServerSettings>(standIn);
        context.Services.AddSingleton<IChangeNotices>(standIn);
        context.RenderingAsTheWebView();
        return context;
    }

    private sealed class Server : IServerSettings, IChangeNotices
    {
        public BackupStatus Status { get; set; } = Fine;

        public int Asked { get; private set; }

        public event Action<ChangeArea, long>? Changed;

        public event Action? Reconnected
        {
            add { }
            remove { }
        }

        public void Tell(BackupStatus status)
        {
            Status = status;
            Changed?.Invoke(ChangeArea.ServerSettings, 0);
        }

        public Task<BackupStatus> GetBackupStatusAsync(CancellationToken cancellationToken)
        {
            Asked++;
            return Task.FromResult(Status);
        }

        public Task<BackupStatus> SetBackupCopyFolderAsync(string? folder, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task EndSessionAsync(long sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<BackupFile>> ListBackupsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<string> BackUpNowAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
