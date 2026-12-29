using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Components.Settings;
using ScheduleApp.Components.Pages.Settings;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.Components.Vim;

namespace ScheduleApp.Components.Tests.Vim;

/// <summary>VimKeysState: the command line's commands, run on the screen on show, as its buttons would.</summary>
public class VimKeysStateTests
{
    [Test]
    [Arguments("ho", "home")]
    [Arguments("schedule", "schedule")]
    [Arguments("emp", "employees")]
    [Arguments("att", "attendance/summary")]
    [Arguments("pay", "payroll")]
    [Arguments("clo", "punch-clocks")]
    public async Task A_screens_command_opens_it(string line, string address)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();

        keys.Run(line).Should().Be(new VimCommandResult(), "the page has nothing left to do");

        navigation.ToBaseRelativePath(navigation.Uri).Should().Be(address);
    }

    [Test]
    public async Task Settings_opens_its_dialog_over_the_screen_on_its_first_page()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run("set").Should().Be(new VimCommandResult());

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Attendance);
    }

    [Test]
    public async Task Help_asks_for_the_cheat_sheet()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run(":help").Should().Be(new VimCommandResult(Help: true));
    }

    [Test]
    public async Task What_cant_be_read_is_said()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        keys.Run("bogus").Message.Should().Be("Not a command: bogus. :help lists them all.");
    }

    [Test]
    [Arguments("w", "There's nothing to save on this screen.")]
    [Arguments("new", "There's nothing to start here.")]
    [Arguments("delete", "There's nothing to delete on this screen.")]
    [Arguments("e cruz", "There's no list to open from on this screen.")]
    [Arguments("revert", "Revert isn't on this screen.")]
    [Arguments("print", "There's nothing open to print here.")]
    public async Task A_record_command_needs_a_screen_of_records(string line, string message)
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();

        // A screen with no records to save or open is on show, and the commands say so.
        keys.Show(new object());

        keys.Run(line).Message.Should().Be(message);
    }

    [Test]
    public async Task The_screen_on_show_is_the_latest_shown_until_it_goes()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var first = new object();
        var over = new object();

        keys.Show(first);
        keys.Show(over);
        keys.Screen.Should().BeSameAs(over);

        keys.Hide(over);
        keys.Screen.Should().BeSameAs(first);
    }
}
