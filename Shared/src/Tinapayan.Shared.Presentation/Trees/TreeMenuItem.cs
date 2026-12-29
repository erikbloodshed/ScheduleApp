using System.Windows.Input;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Presentation.Trees;

/// <summary>
/// One item of the menu a right-click opens on a folder tree, which the list's TreeMenu draws as an item: what it reads, the command it runs and what with, the key that
/// runs it too, and a submenu in place of a command.
/// </summary>
public sealed record TreeMenuItem(string Header, ICommand? Command = null, object? Parameter = null)
{
    /// <summary>The line between groups of items.</summary>
    public static TreeMenuItem Separator { get; } = new("-");

    public bool IsSeparator => ReferenceEquals(this, Separator);

    /// <summary>The key that does the same with the row picked, shown at the item's right: "F2", "Del".</summary>
    public string? Gesture { get; init; }

    /// <summary>The icon before the header, or null for none.</summary>
    public AppIcon? Icon { get; init; }

    /// <summary>False for an item that's there to show what can't be done here: moving a row to the folder it's in.</summary>
    public bool IsEnabled { get; init; } = true;

    public IReadOnlyList<TreeMenuItem> Items { get; init; } = [];
}
