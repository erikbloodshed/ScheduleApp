namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// How a <see cref="LineGrid{TRow}"/> that takes no typing shows its lines: in the order of one of its columns, or their own,
/// and only those each column's filter leaves (<see cref="ColumnFilter"/>), in the columns that aren't hidden. The lines
/// themselves are never changed. A column goes by its key, as a screen may make its columns anew.
/// </summary>
internal sealed class LineView<TRow>
    where TRow : class
{
    private readonly Dictionary<string, ColumnFilter> _filters = [];

    /// <summary>The column whose order the lines are in; null for their own.</summary>
    public string? SortedBy { get; private set; }

    public bool IsReversed { get; private set; }

    /// <summary>A heading clicked: its column's order, then that turned about, then the lines' own.</summary>
    public void SortBy(string column) => (SortedBy, IsReversed) =
        column != SortedBy ? (column, false)
        : IsReversed ? (null, false)
        : (column, true);

    public ColumnFilter FilterOf(string column) => _filters.GetValueOrDefault(column, ColumnFilter.None);

    /// <summary>
    /// Only the lines <paramref name="filter"/> leaves of the column from now on, as it was changed in the column's list: every
    /// one again once the last tick is taken off. A tick counts though the list hasn't it, a value found by a text only in
    /// <paramref name="lines"/> that another column's filter leaves out.
    /// </summary>
    public void FilterBy(LineColumn<TRow> column, ColumnFilter filter, IReadOnlyList<TRow> lines)
    {
        var isSpent = filter.Unticked.Count > 0 && filter.Ticked.Count == 0 && !lines.Any(line => filter.Shows(TextOf(column, line)));
        FilterBy(column.Key, isSpent ? ColumnFilter.None : filter);
    }

    private void FilterBy(string column, ColumnFilter filter)
    {
        if (filter.LeavesLinesOut)
        {
            _filters[column] = filter;
        }
        else
        {
            _filters.Remove(column);
        }
    }

    /// <summary>The keys of the columns hidden. Their order and filters still hold.</summary>
    public IReadOnlySet<string> Hidden { get; private set; } = new HashSet<string>();

    public void Hide(IReadOnlySet<string> columns) => Hidden = columns;

    /// <summary>The columns that show, left to right.</summary>
    public IReadOnlyList<LineColumn<TRow>> ColumnsShown(IReadOnlyList<LineColumn<TRow>> columns) =>
        Hidden.Count == 0 ? columns : [.. columns.Where(c => c.AlwaysShows || !Hidden.Contains(c.Key))];

    /// <summary>The lines as they're shown; those alike in the column they're sorted by keep their own order.</summary>
    public IReadOnlyList<TRow> Shown(IReadOnlyList<TRow> lines, IReadOnlyList<LineColumn<TRow>> columns)
    {
        var shown = Left(lines, columns);
        if (columns.FirstOrDefault(c => c.Key == SortedBy) is { } column)
        {
            shown = shown.OrderBy(column.Value, new LineValueComparer(IsReversed));
        }

        return shown as IReadOnlyList<TRow> ?? [.. shown];
    }

    /// <summary>
    /// The values a column's filter lists, as its cells show them: those of the lines the other columns' filters leave, in the
    /// column's order, under any ticked that none of these lines has.
    /// </summary>
    public IReadOnlyList<string> ValuesOf(LineColumn<TRow> column, IReadOnlyList<TRow> lines, IReadOnlyList<LineColumn<TRow>> columns)
    {
        List<string> values =
        [
            .. Left(lines, [.. columns.Where(c => c.Key != column.Key)])
                .DistinctBy(line => TextOf(column, line))
                .OrderBy(column.Value, new LineValueComparer(isReversed: false))
                .Select(line => TextOf(column, line)),
        ];
        return [.. FilterOf(column.Key).Ticked.Except(values).Order(StringComparer.CurrentCultureIgnoreCase), .. values];
    }

    // The lines these columns' filters leave.
    private IEnumerable<TRow> Left(IReadOnlyList<TRow> lines, IReadOnlyList<LineColumn<TRow>> columns)
    {
        IEnumerable<TRow> left = lines;
        foreach (var column in columns)
        {
            if (column.Filters && _filters.TryGetValue(column.Key, out var filter))
            {
                left = left.Where(line => filter.Shows(TextOf(column, line)));
            }
        }

        return left;
    }

    private static string TextOf(LineColumn<TRow> column, TRow line) => column.TextOf(line) ?? "";

    /// <summary>The order, the filters and the columns hidden as lines of text, to keep between visits.</summary>
    public IReadOnlyList<string> Kept() =>
    [
        .. SortedBy is null ? Enumerable.Empty<string>() : [$"{(IsReversed ? "sort-down" : "sort")}\t{SortedBy}"],
        .. _filters.SelectMany(filter => filter.Value.Ticked.Select(value => $"show\t{filter.Key}\t{value}")),
        .. _filters.SelectMany(filter => filter.Value.Texts.Select(text => $"find\t{filter.Key}\t{text}")),
        .. _filters.SelectMany(filter => filter.Value.Unticked.Select(value => $"leave\t{filter.Key}\t{value}")),
        .. Hidden.Select(column => $"hide\t{column}"),
    ];

    /// <summary>
    /// Takes up what <see cref="Kept"/> gave. A line that can't be read is passed over, as is one of a column that's gone, that
    /// no longer filters, or that can't be hidden now.
    /// </summary>
    public void Restore(IReadOnlyList<string> kept, IReadOnlyList<LineColumn<TRow>> columns)
    {
        var lines = kept.Select(line => line.Split('\t', 3)).ToList();
        foreach (var line in lines.Where(line => line is ["sort" or "sort-down", var key] && columns.Any(c => c.Key == key)))
        {
            (SortedBy, IsReversed) = (line[1], line[0] == "sort-down");
        }

        foreach (var column in columns.Where(c => c.Filters))
        {
            var filter = lines.Where(line => line is [_, var key, _] && key == column.Key).ToLookup(line => line[0], line => line[2]);
            FilterBy(column.Key, new([.. filter["find"]], filter["show"].ToHashSet(), filter["leave"].ToHashSet()));
        }

        Hide(lines.Where(line => line is ["hide", var key] && columns.Any(c => c.Key == key && !c.AlwaysShows)).Select(line => line[1]).ToHashSet());
    }
}
