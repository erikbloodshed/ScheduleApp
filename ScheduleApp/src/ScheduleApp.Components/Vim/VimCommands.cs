using Tinapayan.Shared.Components.Vim;
using ScheduleApp.Presentation.Shared;

namespace ScheduleApp.Components.Vim;

/// <summary>What the app's command line knows: its screens by name, and what they can do.</summary>
public static class VimCommands
{
    public static VimCommandLine Line { get; } = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("new", 3, VimCommandKind.New, null, false, ":new", "Start a new one"),
        new("delete", 3, VimCommandKind.Delete, null, false, ":delete", "Delete the one open, asking first"),
        new("edit", 1, VimCommandKind.Open, null, true, ":e name", "Open the one whose name matches, from the screen's list"),
        new("revert", 3, VimCommandKind.Revert, null, false, ":revert", "Throw away the changes since the last Save"),
        new("print", 3, VimCommandKind.Print, null, false, ":print", "Print the payslip shown"),
        new("home", 2, VimCommandKind.Screen, "home", false, ":home", "Home"),
        new("schedule", 2, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Schedule), false, ":schedule", "Schedule"),
        new("employees", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Employees), false, ":employees", "Employees"),
        new("attendance", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Attendance), false, ":attendance", "Attendance Summary"),
        new("payroll", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.Payroll), false, ":payroll", "Payroll"),
        new("clocks", 3, VimCommandKind.Screen, VimKeysState.UrlOf(AppScreen.PunchClocks), false, ":clocks", "Punch Clocks"),
        new("settings", 3, VimCommandKind.Settings, null, false, ":settings", "Settings"),
        new("help", 1, VimCommandKind.Help, null, false, ":help", "These keys"),
    ]);
}
