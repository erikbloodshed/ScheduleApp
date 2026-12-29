using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using AwesomeAssertions;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// LineGrid given its columns (LineColumn): boxes while it takes typing and text while it doesn't, sorted by a click on a
/// heading, filled to the foot, and written to Excel, all from the one list.
/// </summary>
public class LineGridColumnsTests
{
    private sealed class Line : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string? Name { get; init; }

        public decimal? Cost { get; init; }

        public DateOnly On { get; init; }

        public void Change() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
    }

    private readonly ObservableCollection<Line> _lines =
    [
        new() { Name = "flour", Cost = 10m, On = new(2026, 12, 9) },
        new() { Name = "Eggs", Cost = null, On = new(2026, 12, 21) },
        new() { Name = "Water", Cost = 9.5m, On = new(2026, 12, 10) },
        new() { Name = "Sugar", Cost = 10m, On = new(2026, 12, 11) },
    ];

    private static readonly IReadOnlyList<LineColumn<Line>> Columns =
    [
        new("Name", l => l.Name) { CssClass = "col-name", Edit = l => b => b.AddMarkupContent(0, $"<input value=\"{l.Name}\">") },
        new("Cost", l => l.Cost) { IsNumber = true, Format = "0.00", ExcelFormat = ExcelWorkbook.Money },
        new("Date", l => l.On) { Show = l => b => b.AddMarkupContent(0, $"<i>{l.On.Day}</i>") },
    ];

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context, bool readOnly = true, Action<ComponentParameterCollectionBuilder<LineGrid<Line>>>? more = null) =>
        context.Render<LineGrid<Line>>(parameters =>
        {
            parameters.Add(g => g.Items, _lines).Add(g => g.Columns, Columns).Add(g => g.ReadOnly, readOnly);
            more?.Invoke(parameters);
        });

    private static string[] Column(IRenderedComponent<LineGrid<Line>> grid, int at) =>
        [.. grid.FindAll("tbody tr:not(.fill-row)").Select(row => row.Children[at].TextContent.Trim())];

    private static Task SortByAsync(IRenderedComponent<LineGrid<Line>> grid, int heading) => grid.FindAll("th button.sort-heading")[heading].ClickAsync(new());

    [Test]
    public async Task A_column_is_a_box_while_the_table_takes_typing_and_text_while_it_does_not()
    {
        await using var context = AppServices.NewContext();

        var typed = Render(context, readOnly: false, p => p.Add(g => g.NewItem, () => new Line()));
        typed.FindAll("tbody input").Should().HaveCount(5, "each line's, and the add row's");
        typed.FindAll(".sort-heading").Should().BeEmpty("the lines' order is saved, so a table that takes typing keeps it");
        typed.FindAll("tbody tr[tabindex]").Should().BeEmpty("the cursor goes in its boxes");
        typed.FindAll("tbody tr")[0].Children[2].TextContent.Should().Be(10m.ToString("0.00", CultureInfo.CurrentCulture), "a column with no box is read");

        var read = Render(context);
        read.FindAll("tbody input").Should().BeEmpty();
        read.FindAll("tbody tr[tabindex='-1']").Should().HaveCount(4, "a row with nothing else to hold the cursor holds it itself");
        Column(read, 1).Should().Equal("flour", "Eggs", "Water", "Sugar");
        Column(read, 3).Should().Equal("9", "21", "10", "11");
        read.FindAll("th.col-name").Should().ContainSingle();
    }

    [Test]
    public async Task A_heading_clicked_sorts_up_then_down_then_puts_the_lines_back()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await SortByAsync(grid, 0);
        Column(grid, 1).Should().Equal(["Eggs", "flour", "Sugar", "Water"], "without case");
        grid.FindAll("th").Select(th => th.GetAttribute("aria-sort")).Should().Equal(null, "ascending", null, null);

        await SortByAsync(grid, 1);
        Column(grid, 1).Should().Equal(["Water", "flour", "Sugar", "Eggs"], "by the number, lines alike in their own order, the empty one last");

        await SortByAsync(grid, 1);
        Column(grid, 1).Should().Equal(["flour", "Sugar", "Water", "Eggs"], "the empty one is still last");
        grid.FindAll("th")[2].GetAttribute("aria-sort").Should().Be("descending");

        await SortByAsync(grid, 1);
        Column(grid, 1).Should().Equal("flour", "Eggs", "Water", "Sugar");

        await SortByAsync(grid, 2);
        Column(grid, 3).Should().Equal(["9", "10", "11", "21"], "days by the day");
        _lines.Select(l => l.Name).Should().Equal(["flour", "Eggs", "Water", "Sugar"], "only what's drawn is sorted");
    }

    /// <summary>The Price Simulator's two Change %: each after another figure.</summary>
    [Test]
    public async Task Two_columns_titled_alike_are_told_apart_by_their_keys()
    {
        await using var context = AppServices.NewContext();
        IReadOnlyList<string>? kept = null;
        IReadOnlyList<LineColumn<Line>> alike = [new("Name", l => l.Name), new("Change", l => l.Cost), new("Change", l => l.On) { Key = "Date Change" }];
        var grid = context.Render<LineGrid<Line>>(parameters => parameters
            .Add(g => g.Items, _lines).Add(g => g.Columns, alike).Add(g => g.ReadOnly, true).Add(g => g.LayoutChanged, layout => kept = layout));

        await SortByAsync(grid, 2);

        Column(grid, 1).Should().Equal("flour", "Water", "Sugar", "Eggs");
        grid.FindAll("th[aria-sort]").Should().ContainSingle();
        kept.Should().Equal("sort\tDate Change");
    }

    [Test]
    public async Task A_sorted_table_that_starts_to_take_typing_is_in_the_lines_own_order()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await SortByAsync(grid, 0);

        grid.Render(p => p.Add(g => g.ReadOnly, false));

        grid.FindAll("tbody input").Select(i => i.GetAttribute("value")).Should().Equal("flour", "Eggs", "Water", "Sugar");
    }

    [Test]
    public async Task A_table_that_fills_ends_in_one_closed_row_of_its_columns_cells()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, more: p => p.Add(g => g.Fills, true).Add(g => g.RowHeaders, false));

        grid.Find("table").ClassList.Should().Contain("fills");
        var last = grid.FindAll("tbody tr")[^1];
        (last.ClassName, last.HasAttribute("inert"), last.ChildElementCount).Should().Be(("fill-row", true, Columns.Count));
        Render(context).FindAll(".fill-row").Should().BeEmpty();
    }

    [Test]
    public async Task The_closed_rows_of_a_table_to_read_are_blank()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, more: p => p.Add(g => g.NewItem, () => new Line()).Add(g => g.BlankRows, 2).Add(g => g.ClosedRows, true));
        await SortByAsync(grid, 2);

        grid.FindAll("tr.add-row").Should().HaveCount(2);
        Column(grid, 3).Should().Equal(["9", "10", "11", "21", "", ""], "a draft's own day isn't one to read, and the empty rows stay at the foot");
    }

    [Test]
    public async Task The_workbook_has_the_lines_as_shown_numbers_as_numbers_and_days_as_dates()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, more: p => p.Add(g => g.NewItem, () => new Line()).Add(g => g.ClosedRows, true));
        await SortByAsync(grid, 0);

        using var engine = new ExcelEngine();
        using var file = new MemoryStream(grid.Instance.Workbook("Costs"));
        var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];

        sheet.Name.Should().Be("Costs");
        Enumerable.Range(1, 3).Select(c => sheet.Range[1, c].Text).Should().Equal("Name", "Cost", "Date");
        Enumerable.Range(2, 4).Select(r => sheet.Range[r, 1].Text).Should().Equal("Eggs", "flour", "Sugar", "Water");
// Under the lines, column 1 has the notice XlsIO leaves where no licence is registered, as in the tests.
        Enumerable.Range(6, 3).Select(r => sheet.Range[r, 3].IsBlank).Should().Equal([true, true, true], "the empty rows aren't lines");
        (sheet.Range[2, 2].IsBlank, sheet.Range[3, 2].Number, sheet.Range[3, 2].NumberFormat).Should().Be((true, 10d, ExcelWorkbook.Money));
        sheet.Range[2, 3].DateTime.Should().Be(new DateTime(2026, 12, 21));
    }

    [Test]
    public async Task The_workbook_leaves_out_the_lines_said_to_be_blank()
    {
        await using var context = AppServices.NewContext();
        _lines.Insert(1, new Line());
        var grid = Render(context, readOnly: false);

        using var engine = new ExcelEngine();
        using var file = new MemoryStream(grid.Instance.Workbook("Costs", l => l.Name is null));
        var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];

        Enumerable.Range(2, 4).Select(r => sheet.Range[r, 1].Text).Should().Equal("flour", "Eggs", "Water", "Sugar");
    }

    [Test]
    public async Task A_table_takes_its_columns_or_a_header_and_a_row()
    {
        await using var context = AppServices.NewContext();

        FluentActions.Invoking(() => Render(context, more: p => p.Add(g => g.Header, "<th>Name</th>"))).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => context.Render<LineGrid<Line>>(p => p.Add(g => g.Items, _lines))).Should().Throw<InvalidOperationException>();
    }
}
