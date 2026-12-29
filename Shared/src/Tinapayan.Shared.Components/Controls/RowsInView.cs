namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// Which of a long list's rows are drawn: those in view, as the page last said (app.js's watchRows), and some beyond each edge
/// for it to scroll into. For a FolderTree or a <see cref="LineGrid{TRow}"/> given its RowHeight.
/// </summary>
internal sealed class RowsInView
{
    // Drawn beyond each edge of the view; more are drawn once fewer than Left are.
    private const int Around = 20;
    private const int Left = 12;

    // The first row in view, by its place, and how many are. Until the page has said, enough of the first ones to fill most lists.
    private int _first;
    private int _count = 40;

    private (int From, int To, int Of) _drawn;

    /// <summary>
    /// The rows to draw now of a list of <paramref name="rows"/>: from this place, up to that one. The list may have grown
    /// shorter since the page last said: its last rows are drawn then.
    /// </summary>
    /// <param name="rows">How many rows the list has.</param>
    /// <param name="also">The place of a row to draw wherever the list is scrolled to, and all between; null for none.</param>
    public (int From, int To) Draw(int rows, int? also = null)
    {
        var first = Math.Clamp(_first, 0, Math.Max(0, rows - _count));
        var from = Math.Max(0, first - Around);
        var to = Math.Min(rows, first + _count + Around);
        if (also is { } place)
        {
            (from, to) = (Math.Min(from, place), Math.Max(to, place + 1));
        }

        _drawn = (from, to, rows);
        return (from, to);
    }

    /// <summary>The page says which rows are in view: true once they're near the last ones drawn, and more have to be.</summary>
    public bool Show(int first, int count)
    {
        (_first, _count) = (first, count);
        return (_drawn.From > 0 && first < _drawn.From + Left)
            || (_drawn.To < _drawn.Of && first + count > _drawn.To - Left);
    }

    /// <summary>Whether the row at <paramref name="place"/> is in view, as the page last said.</summary>
    public bool Has(int place) => place >= _first && place < _first + _count;
}
