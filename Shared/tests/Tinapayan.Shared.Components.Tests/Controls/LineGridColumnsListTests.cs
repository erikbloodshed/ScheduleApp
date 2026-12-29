using System.Collections.ObjectModel;
using AwesomeAssertions;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// The list of a LineGrid's columns (LineColumnsList), each ticked to show or not, which a button on the page opens
/// (ActionButton's Opens): the browser does, so here it's on the page all along (ColumnsListTests, in the page scripts' tests).
/// </summary>
public class LineGridColumnsListTests
{
    private sealed record Line(string Item, string Category, decimal Cost);

    private readonly ObservableCollection<Line> _lines = [new("Flour", "Dry Goods", 5m), new("Eggs", "Dairy", 12m), new("Butter", "Dairy", 3m)];

    private readonly IReadOnlyList<LineColumn<Line>> _columns =
    [
        new("Item", l => l.Item) { AlwaysShows = true },
        new("Category", l => l.Category) { Filters = true },
        new("Cost", l => l.Cost) { IsNumber = true, Format = "0.0" },
    ];

    private IReadOnlyList<string> _kept = [];

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context, IReadOnlyList<string>? layout = null, string? list = "columns") =>
        context.Render<LineGrid<Line>>(parameters => parameters
            .Add(g => g.Items, _lines).Add(g => g.Columns, _columns).Add(g => g.ReadOnly, true).Add(g => g.RowHeaders, false).Add(g => g.Fills, true)
            .Add(g => g.ColumnsList, list).Add(g => g.Layout, layout).Add(g => g.LayoutChanged, kept => _kept = kept));

    private static string[] Headings(IRenderedComponent<LineGrid<Line>> grid) => [.. grid.FindAll("thead th").Select(heading => heading.QuerySelector(".sort-heading")!.TextContent)];

    private static string[] Rows(IRenderedComponent<LineGrid<Line>> grid) =>
        [.. grid.FindAll("tbody tr:not(.fill-row)").Select(row => string.Join(" ", row.Children.Select(cell => cell.TextContent.Trim())))];

    /// <summary>The list's ticks, each as it reads, with a + for one that's ticked.</summary>
    private static string[] Ticks(IRenderedComponent<LineGrid<Line>> grid) =>
        [.. grid.FindAll("#columns .e-checkbox-wrapper").Select(tick => (tick.QuerySelector(".e-check") is null ? "" : "+") + tick.TextContent.Trim())];

    private static Task TickAsync(IRenderedComponent<LineGrid<Line>> grid, string column) =>
        grid.FindAll("#columns .e-checkbox-wrapper").Single(tick => tick.TextContent.Trim() == column).QuerySelector("input")!.ChangeAsync(new() { Value = true });

    [Test]
    public async Task A_column_unticked_is_hidden_and_ticked_again_is_back_in_its_place()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        Ticks(grid).Should().Equal(["+All", "+Category", "+Cost"], "the item says which line is which, so it always shows");

        await TickAsync(grid, "Category");
        Headings(grid).Should().Equal("Item", "Cost");
        Rows(grid)[0].Should().Be("Flour 5.0");
        grid.Find("tr.fill-row").Children.Should().HaveCount(2);
        Ticks(grid).Should().Equal("All", "Category", "+Cost");

        await TickAsync(grid, "Category");
        Headings(grid).Should().Equal("Item", "Category", "Cost");
        Ticks(grid).Should().Equal("+All", "+Category", "+Cost");
    }

    [Test]
    public async Task All_shows_every_column_or_hides_them_to_tick_the_few_wanted()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await TickAsync(grid, "All");
        Headings(grid).Should().Equal("Item");
        await TickAsync(grid, "Cost");
        Headings(grid).Should().Equal("Item", "Cost");

        await TickAsync(grid, "All");
        Headings(grid).Should().Equal("Item", "Category", "Cost");
    }

    [Test]
    public async Task A_hidden_columns_filter_and_order_still_hold()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, ["sort\tCost", "show\tCategory\tDairy"]);
        Rows(grid).Should().Equal("Butter Dairy 3.0", "Eggs Dairy 12.0");

        await TickAsync(grid, "All");

        Rows(grid).Should().Equal("Butter", "Eggs");
    }

    [Test]
    public async Task The_columns_hidden_are_kept_between_visits()
    {
        await using var context = AppServices.NewContext();
        await TickAsync(Render(context), "Cost");
        _kept.Should().Equal("hide\tCost");

        Headings(Render(context, _kept)).Should().Equal("Item", "Category");
        Headings(Render(context, ["hide\tItem", "hide\tGone", "hide", "hide\tCost"])).Should().Equal(["Item", "Category"], "one that can't be hidden shows, whatever was kept");
        Headings(Render(context, _kept, list: null)).Should().Equal(["Item", "Category", "Cost"], "with no list there'd be no way to bring it back");
    }

    [Test]
    public async Task The_workbook_has_only_the_columns_showing()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, ["hide\tCategory"]);

        grid.Instance.Sheet("Costs").Headers.Should().Equal("Item", "Cost");
        using var engine = new ExcelEngine();
        using var file = new MemoryStream(grid.Instance.Workbook("Costs"));
        var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
        (sheet.Range[1, 2].Text, sheet.Range[2, 2].Number).Should().Be(("Cost", 5d));
    }
}
