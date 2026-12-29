using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// Running a screen state's commands (<see cref="ScreenCommandBase"/>) from a component, awaited, so the component knows
/// when it's done.
/// </summary>
public static class Commands
{
    /// <summary>Runs <paramref name="command"/> if it can run now, as its button does. The screen state that owns it catches what it throws.</summary>
    public static Task Run(ScreenCommand command) => command.CanExecute() ? command.ExecuteAsync() : Task.CompletedTask;

    /// <summary>Runs <paramref name="command"/> with <paramref name="parameter"/> if it can run now. The screen state that owns it catches what it throws.</summary>
    public static Task Run<TParam>(ScreenCommand<TParam> command, TParam parameter) =>
        command.CanExecute(parameter) ? command.ExecuteAsync(parameter) : Task.CompletedTask;
}
