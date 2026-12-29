namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// A column of a picker's list drawn as a table (<see cref="PickField{TItem}"/>'s Columns): its heading and what it shows
/// of an item. The first is the item's name, which the picker is typed to find.
/// </summary>
/// <param name="Title">The heading ("On Hand").</param>
/// <param name="Text">What it shows of an item; nothing for null.</param>
public sealed record PickColumn<TItem>(string Title, Func<TItem, string?> Text)
{
    /// <summary>How wide it is, as a CSS grid's track ("90px"); what the others leave, unless it's said.</summary>
    public string Width { get; init; } = "minmax(0, 1fr)";

    /// <summary>Whether it's a figure, lined up on the right with its heading.</summary>
    public bool IsNumber { get; init; }
}
