using System.Collections;
using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>What's known of a <see cref="LineColumn{TRow}"/> whatever its rows are: how what's made of a table (a printout) heads and sets it.</summary>
public interface ILineColumn
{
    string Title { get; }

    /// <summary>What the table knows it by, and what's kept of its order, filters and hidden columns: its title, unless another column has the same.</summary>
    string Key { get; }

    /// <summary>Whether it's a figure, kept to the right.</summary>
    bool IsNumber { get; }

    /// <summary>How a number or a date shows ("#,0.####").</summary>
    string? Format { get; }
}

/// <summary>
/// A column of a <see cref="LineGrid{TRow}"/> that's given its columns: its heading, each row's value, and how that shows. The
/// table draws its headings and cells from it, sorts and filters by its value and writes it to Excel. A cell is
/// <see cref="Edit"/>'s while the table takes typing, and otherwise the value to read.
/// </summary>
/// <param name="title">The heading, here and in the workbook.</param>
/// <param name="value">What a row has in the column: what it's sorted by, and what's shown and exported unless said otherwise.</param>
public sealed class LineColumn<TRow>(string title, Func<TRow, object?> value) : ILineColumn
    where TRow : class
{
    public string Title { get; } = title;

    public string Key { get; init; } = title;

    public Func<TRow, object?> Value { get; } = value;

    /// <summary>The heading's class, which gives the column its width.</summary>
    public string? CssClass { get; init; }

    /// <summary>What the heading's tooltip says.</summary>
    public string? Tooltip { get; init; }

    /// <summary>Whether it's a figure, kept to the right.</summary>
    public bool IsNumber { get; init; }

    /// <summary>How a number or a date shows ("#,0.####").</summary>
    public string? Format { get; init; }

    /// <summary>Whether its heading has a filter, a list of its values to tick, while the table takes no typing.</summary>
    public bool Filters { get; init; }

    /// <summary>Whether it can't be hidden, and the list of the table's columns leaves it out: what says which line is which.</summary>
    public bool AlwaysShows { get; init; }

    /// <summary>The cell to read, in place of the value as text (a link).</summary>
    public RenderFragment<TRow>? Show { get; init; }

    /// <summary>The cell's box while the table takes typing; none for a column only to read.</summary>
    public RenderFragment<TRow>? Edit { get; init; }

    /// <summary>What the workbook has, where that isn't the value: an <see cref="ExcelCell"/> with a format of its own.</summary>
    public Func<TRow, object?>? Excel { get; init; }

    /// <summary>How the workbook shows the column's numbers or dates ("#,##0.00").</summary>
    public string? ExcelFormat { get; init; }

    /// <summary>The value as a cell to read shows it.</summary>
    public string? TextOf(TRow row) => Value(row) switch
    {
        null => null,
        IFormattable figure => figure.ToString(Format, CultureInfo.CurrentCulture),
        var other => other.ToString(),
    };

    /// <summary>What the workbook has for a row: a day as a date, so Excel can sort it.</summary>
    internal object? ExcelOf(TRow row) => (Excel ?? Value)(row) switch
    {
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        var other => other,
    };
}

/// <summary>
/// Orders a column's values as a spreadsheet does: numbers and dates by what they are, text without case, and the empty ones
/// last, whichever way the column is sorted.
/// </summary>
internal sealed class LineValueComparer(bool isReversed) : IComparer<object?>
{
    public int Compare(object? x, object? y)
    {
        var (isXEmpty, isYEmpty) = (IsEmpty(x), IsEmpty(y));
        if (isXEmpty || isYEmpty)
        {
            return isXEmpty.CompareTo(isYEmpty);
        }

        var order = x is not string && x!.GetType() == y!.GetType() && x is IComparable
            ? Comparer.Default.Compare(x, y)
            : StringComparer.CurrentCultureIgnoreCase.Compare(x!.ToString(), y!.ToString());
        return isReversed ? -order : order;
    }

    private static bool IsEmpty(object? value) => value is null or "";
}
