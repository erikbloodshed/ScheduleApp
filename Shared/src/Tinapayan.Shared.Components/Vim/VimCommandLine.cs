
namespace Tinapayan.Shared.Components.Vim;

/// <summary>What a command typed after <c>:</c> asks for.</summary>
public enum VimCommandKind
{
    Save,
    New,
    Delete,
    Open,
    Revert,
    Screen,
    Settings,
    Print,

    /// <summary>Reads another app's data again, where the app does.</summary>
    Sync,
    Help,
}

/// <summary>A command read from the command line: what it asks for, the name typed after it, and the address it goes to.</summary>
public sealed record VimCommand(VimCommandKind Kind, string Text = "", string? Url = null);

/// <summary>
/// One command the command line knows: its name, how short it may be typed (as Vim's own, <c>:w</c> is
/// <c>:write</c>), and how the cheat sheet shows it.
/// </summary>
public sealed record VimCommandDefinition(string Name, int ShortestLength, VimCommandKind Kind, string? Url, bool TakesText, string Usage, string Description)
{
    /// <summary>Whether <paramref name="typed"/> names this command: its name, or the start of it at least as long as allowed.</summary>
    public bool IsNamedBy(string typed) =>
        typed.Length >= ShortestLength && typed.Length <= Name.Length && Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A command as <c>vim.js</c> reads it (<c>tinapayanVim.enable</c>, for its cheat sheet): how it's typed, and what it does.</summary>
public sealed record VimPageCommand(string Usage, string Description);

/// <summary>Reads what's typed after <c>:</c> into one of the app's commands, or says why it can't.</summary>
/// <param name="commands">The commands the app's command line knows, as the cheat sheet lists them.</param>
public sealed class VimCommandLine(IReadOnlyList<VimCommandDefinition> commands)
{
    public IReadOnlyList<VimCommandDefinition> Commands => commands;

    /// <summary><see cref="Commands"/> as the page is handed them (VimKeys, and the page scripts' tests).</summary>
    public IReadOnlyList<VimPageCommand> ForPage() => [.. Commands.Select(command => new VimPageCommand(command.Usage, command.Description))];

    /// <summary>
    /// The command <paramref name="line"/> asks for, or null with <paramref name="error"/> saying why: nothing typed, a
    /// name that's no command, or a command missing the name it needs (or given one it doesn't take).
    /// </summary>
    public VimCommand? Parse(string line, out string error)
    {
        var text = line.Trim().TrimStart(':').TrimStart();
        var split = text.IndexOfAny([' ', '\t']);
        var name = split < 0 ? text : text[..split];
        var argument = split < 0 ? string.Empty : text[(split + 1)..].Trim();
        error = string.Empty;

        if (name.Length == 0)
        {
            error = "Type a command: :w saves, :e name opens one, :help lists them all.";
            return null;
        }

        if (Commands.FirstOrDefault(command => command.IsNamedBy(name)) is not { } definition)
        {
            error = $"Not a command: {name}. :help lists them all.";
            return null;
        }

        if (definition.TakesText && argument.Length == 0)
        {
            error = $"Say which one: {definition.Usage}";
            return null;
        }

        if (!definition.TakesText && argument.Length > 0)
        {
            error = $"{definition.Usage} takes nothing after it.";
            return null;
        }

        return new VimCommand(definition.Kind, argument, definition.Url);
    }
}
