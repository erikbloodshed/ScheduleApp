namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// What a column of a <see cref="LineGrid{TRow}"/> is filtered by: only the lines with a value that's ticked, or with a text
/// searched for in theirs. By the text itself, not by the values that had it: a line that comes later with it shows too, but
/// for one whose value had its tick taken off.
/// </summary>
/// <param name="Texts">The texts searched for.</param>
/// <param name="Ticked">The values ticked one by one, as the column's cells show them; "" for an empty one.</param>
/// <param name="Unticked">The values with one of the texts whose tick was taken off.</param>
public sealed record ColumnFilter(IReadOnlyList<string> Texts, IReadOnlySet<string> Ticked, IReadOnlySet<string> Unticked)
{
    /// <summary>No filter: every line shows.</summary>
    public static ColumnFilter None { get; } = new([], new HashSet<string>(), new HashSet<string>());

    public bool LeavesLinesOut => Texts.Count > 0 || Ticked.Count > 0;

    public bool Shows(string value) => Ticked.Contains(value) || (HasText(value) && !Unticked.Contains(value));

    private bool HasText(string value) => Texts.Any(text => IsFoundBy(text, value));

    /// <summary>A value's tick put on.</summary>
    public ColumnFilter With(string value) => HasText(value)
        ? this with { Unticked = Unticked.Where(v => v != value).ToHashSet() }
        : this with { Ticked = Ticked.Append(value).ToHashSet() };

    /// <summary>These values' ticks taken off.</summary>
    public ColumnFilter Without(IReadOnlyList<string> values) => this with
    {
        Ticked = Ticked.Except(values).ToHashSet(),
        Unticked = Unticked.Union(values.Where(HasText)).ToHashSet(),
    };

    /// <summary>What a search for <paramref name="text"/> finds, now or later, ticked too.</summary>
    public ColumnFilter WithText(string text) => this with
    {
        Texts = [.. Texts.Where(t => t != text), text],
        Unticked = Unticked.Where(value => !IsFoundBy(text, value)).ToHashSet(),
    };

    /// <summary>What a search for <paramref name="text"/> found, these values, ticked no more.</summary>
    public ColumnFilter WithoutText(string text, IReadOnlyList<string> found) => (this with { Texts = [.. Texts.Where(t => t != text)] }).Without(found);

    /// <summary>
    /// Whether a search for <paramref name="text"/> finds a value. An empty one has no text to find: it's found by its name in
    /// the list, by enough of it to be no other's.
    /// </summary>
    public static bool IsFoundBy(string text, string value) =>
        (value.Length > 0 || text.Contains("blank", StringComparison.OrdinalIgnoreCase)) && LabelOf(value).Contains(text, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>A value as the filter's list names it.</summary>
    public static string LabelOf(string value) => value.Length == 0 ? "(Blanks)" : value;
}
