using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Settings;
using ScheduleApp.Components.Pages.Settings;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Components.Tests.Pages.Settings;

/// <summary>The app's own pages (SettingsPages) in the Settings dialog, whose ways are the shared tests' (Shared/tests).</summary>
public class SettingsDialogTests
{
    [Test]
    public async Task An_administrator_is_shown_every_page_by_group()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();

        (await ListedAsync(context)).Should().Equal(
            "Shop", "Attendance", "Payroll",
            "Lists", "Departments",
            "Personal", "My Account", "Keyboard",
            "Connections", "Punch Clock", "Server Certificate",
            "System", "Users", "Sign-Ins", "Backups", "About");
    }

    [Test]
    public async Task Anyone_else_is_shown_none_of_the_servers_own()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        context.SignedInAs(new SignedInUser(2, "ana", "Ana (test)", false, []));

        (await ListedAsync(context)).Should().Equal(
            "Lists", "Departments",
            "Personal", "My Account", "Keyboard",
            "System", "About");
    }

    // Opened on a page that asks the server for nothing.
    private static async Task<IEnumerable<string>> ListedAsync(BunitContext context)
    {
        var sections = context.Services.GetRequiredService<SettingsSections>();
        var dialog = context.Render<SettingsDialog>();
        await dialog.InvokeAsync(() => sections.OpenAsync(SettingsPages.Keyboard));
        await dialog.WaitForAssertionAsync(() => dialog.Find(".settings-tab.active").TextContent.Should().Be("Keyboard"));
        return dialog.FindAll(".settings-group, .settings-tab").Select(line => line.TextContent);
    }
}
