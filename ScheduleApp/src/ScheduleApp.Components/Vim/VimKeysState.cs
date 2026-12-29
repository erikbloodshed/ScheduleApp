using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Vim;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.Settings;
using ScheduleApp.Components.Layout;
using ScheduleApp.Presentation.Settings;
using ScheduleApp.Presentation.Shared;

namespace ScheduleApp.Components.Vim;

/// <summary>
/// The app's Vim keys (VimKeysBase), its <c>:print</c> what the screen's own Print does. While Settings is open no screen is on show:
/// its tabs have nothing the commands run on, and the record under it can't be seen.
/// </summary>
public sealed class VimKeysState(IViewStateStore viewState, SettingsSections settings, IServiceProvider services, Serilog.ILogger logger)
    : VimKeysBase(() => KeyboardState.IsVimKeysSaved(viewState), VimCommands.Line)
{
    protected override object? Target => settings.Showing is null ? Screen : null;

    /// <summary>The address of <paramref name="screen"/>, or of the first it stands for: each is one the Menu lists, as a tab shows only those.</summary>
    public static string UrlOf(AppScreen screen) => screen switch
    {
        AppScreen.Schedule => "schedule",
        AppScreen.Employees => "employees",
        AppScreen.Attendance => "attendance/summary",
        AppScreen.Payroll => "payroll",
        AppScreen.PunchClocks => "punch-clocks",
        _ => throw new ArgumentOutOfRangeException(nameof(screen), screen, null),
    };

    // As the Menu opens it: in the tab showing, whose unsaved changes are asked about first.
    protected override VimCommandResult OpenScreen(string url)
    {
        services.GetRequiredService<WorkspaceState>().OpenAsync(url).Forget(logger);
        return new VimCommandResult();
    }

    protected override VimCommandResult OpenSettings()
    {
        settings.Open();
        return new VimCommandResult();
    }

    protected override VimCommandResult Print(object? screen)
    {
        if (screen is not IPrintScreen { PrintCommand: var print } || !print.CanExecute())
        {
            return new VimCommandResult("There's nothing open to print here.");
        }

        print.ExecuteAsync().Forget(logger);
        return new VimCommandResult();
    }
}
