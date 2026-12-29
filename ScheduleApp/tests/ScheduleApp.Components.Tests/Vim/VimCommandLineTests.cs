using AwesomeAssertions;
using Tinapayan.Shared.Components.Vim;
using ScheduleApp.Components.Vim;
using ScheduleApp.Presentation.Shared;

namespace ScheduleApp.Components.Tests.Vim;

/// <summary>VimCommandLine: what's typed after the colon, read into a command or a reason it can't be.</summary>
public class VimCommandLineTests
{
    [Test]
    [Arguments("w", VimCommandKind.Save)]
    [Arguments("write", VimCommandKind.Save)]
    [Arguments(":w", VimCommandKind.Save)]
    [Arguments("  w  ", VimCommandKind.Save)]
    [Arguments("new", VimCommandKind.New)]
    [Arguments("del", VimCommandKind.Delete)]
    [Arguments("delete", VimCommandKind.Delete)]
    [Arguments("set", VimCommandKind.Settings)]
    [Arguments("h", VimCommandKind.Help)]
    [Arguments("HELP", VimCommandKind.Help)]
    public void A_command_is_read_by_its_name_or_the_start_of_it(string line, VimCommandKind kind)
    {
        var command = VimCommands.Line.Parse(line, out var error);

        error.Should().BeEmpty();
        command.Should().Be(new VimCommand(kind));
    }

    [Test]
    [Arguments("sc", AppScreen.Schedule)]
    [Arguments("schedule", AppScreen.Schedule)]
    [Arguments("emp", AppScreen.Employees)]
    [Arguments("att", AppScreen.Attendance)]
    [Arguments("pay", AppScreen.Payroll)]
    [Arguments("clo", AppScreen.PunchClocks)]
    public void A_screen_is_named_by_its_command(string line, AppScreen screen)
    {
        VimCommands.Line.Parse(line, out _).Should().Be(new VimCommand(VimCommandKind.Screen, Url: VimKeysState.UrlOf(screen)));
    }

    [Test]
    public void Edit_takes_the_rest_of_the_line_as_the_name_to_open()
    {
        VimCommands.Line.Parse("e  dela cruz ", out var error).Should().Be(new VimCommand(VimCommandKind.Open, "dela cruz"));
        error.Should().BeEmpty();
    }

    [Test]
    [Arguments("", "Type a command")]
    [Arguments(":", "Type a command")]
    [Arguments("xyz", "Not a command: xyz")]
    [Arguments("r", "Not a command: r")]
    [Arguments("pr", "Not a command: pr")]
    [Arguments("re", "Not a command: re")]
    [Arguments("writer", "Not a command: writer")]
    [Arguments("e", "Say which one: :e name")]
    [Arguments("w now", ":w takes nothing after it")]
    public void What_isnt_a_command_says_why(string line, string reason)
    {
        VimCommands.Line.Parse(line, out var error).Should().BeNull();
        error.Should().StartWith(reason);
    }

    [Test]
    public void Every_way_of_shortening_a_command_names_that_command_alone()
    {
        foreach (var command in VimCommands.Line.Commands)
        {
            for (var length = command.ShortestLength; length <= command.Name.Length; length++)
            {
                var typed = command.Name[..length];
                VimCommands.Line.Commands.Where(other => other.IsNamedBy(typed)).Should().ContainSingle($":{typed} is {command.Name}'s").Which.Should().Be(command);
            }
        }
    }
}
