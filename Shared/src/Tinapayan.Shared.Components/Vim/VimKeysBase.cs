using System.Windows.Input;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Vim;

/// <summary>What running a command line came to: somewhere to go, the cheat sheet to show, or something to say.</summary>
public sealed record VimCommandResult(string? Message = null, string? Url = null, bool Help = false);

/// <summary>
/// The Vim keys for one page the window loads: whether they're on (the Windows user's choice, kept with the view state
/// and changed in Settings → Keyboard), and the screen on show, which the command line's <c>:w</c>, <c>:new</c>, <c>:delete</c>,
/// <c>:e name</c> and <c>:revert</c> run on: each screen says it's showing (ScreenBase) and that it's gone. A screen state shown
/// over another is on show until it goes, and then the one under it is again. Each app's own adds its commands, and what
/// <c>:settings</c> and <c>:print</c> do.
/// </summary>
/// <param name="isSavedOn">Whether the Windows user's choice, as kept, is on.</param>
/// <param name="commands">The app's commands.</param>
public abstract class VimKeysBase(Func<bool> isSavedOn, VimCommandLine commands)
{
    private readonly List<object> _shown = [];
    private bool? _isOn;

    /// <summary>Raised when the keys are turned on or off in Settings.</summary>
    public event Action? Changed;

    public bool IsOn => _isOn ??= isSavedOn();

    /// <summary>The state of the screen on show, the latest shown of those still up; null between screens.</summary>
    public object? Screen => _shown.Count > 0 ? _shown[^1] : null;

    /// <summary>The app's commands, as the page's cheat sheet lists them.</summary>
    public IReadOnlyList<VimPageCommand> CommandsForPage => commands.ForPage();

    /// <summary>The screen the commands run on: the one on show, unless something over it (Settings) hides it.</summary>
    protected virtual object? Target => Screen;

    public void Set(bool isOn)
    {
        _isOn = isOn;
        Changed?.Invoke();
    }

    public void Show(object screen)
    {
        _shown.Remove(screen);
        _shown.Add(screen);
    }

    public void Hide(object screen) => _shown.Remove(screen);

    /// <summary>
    /// Runs what's typed after <c>:</c>. Each command runs the screen's own command, as its button does, so it asks and
    /// checks and saves exactly as a click would; one that names a screen opens it (<see cref="OpenScreen"/>).
    /// </summary>
    public VimCommandResult Run(string line)
    {
        if (commands.Parse(line, out var error) is not { } command)
        {
            return new VimCommandResult(error);
        }

        var shown = Target;
        var screen = shown as IRecordScreen;
        return command.Kind switch
        {
            VimCommandKind.Screen => OpenScreen(command.Url!),
            VimCommandKind.Settings => OpenSettings(),
            VimCommandKind.Print => Print(shown),
            VimCommandKind.Sync => Sync(),
            VimCommandKind.Help => new VimCommandResult(Help: true),
            VimCommandKind.Revert => Execute((shown as IRevertScreen)?.RevertCommand, "Revert isn't on this screen.", "There's nothing to revert."),
            VimCommandKind.Save => Execute(screen?.SaveCommand, "There's nothing to save on this screen.", "There's nothing to save."),
            VimCommandKind.New => Execute(screen?.NewCommand, "There's nothing to start here.", "A new one can't be started now."),
            VimCommandKind.Delete => Execute(screen?.DeleteCommand, "There's nothing to delete on this screen.", "There's nothing to delete."),
            VimCommandKind.Open when screen is null => new VimCommandResult("There's no list to open from on this screen."),
            VimCommandKind.Open => screen.OpenByName(command.Text) ? new VimCommandResult() : new VimCommandResult($"Nothing on this screen is named “{command.Text}”."),
            _ => new VimCommandResult(),
        };
    }

    /// <summary>A screen's command: its address goes back for the browser to open, unless the app opens the screen itself.</summary>
    protected virtual VimCommandResult OpenScreen(string url) => new(Url: url);

    /// <summary><c>:settings</c>.</summary>
    protected abstract VimCommandResult OpenSettings();

    /// <summary><c>:print</c>, for the screen the commands run on: its own Print, where the app has nothing more to it.</summary>
    protected virtual VimCommandResult Print(object? screen) =>
        Execute((screen as IPrintScreen)?.PrintCommand, "There's nothing to print on this screen.", "There's nothing to print yet.");

    /// <summary><c>:sync</c>, in an app that lists it.</summary>
    protected virtual VimCommandResult Sync() => new("Sync isn't here.");

    /// <summary>Runs <paramref name="command"/> as its button does, errors and all going where they always go.</summary>
    protected static VimCommandResult Execute(ICommand? command, string missing, string unavailable)
    {
        if (command is null)
        {
            return new VimCommandResult(missing);
        }

        if (!command.CanExecute(null))
        {
            return new VimCommandResult(unavailable);
        }

        command.Execute(null);
        return new VimCommandResult();
    }
}
