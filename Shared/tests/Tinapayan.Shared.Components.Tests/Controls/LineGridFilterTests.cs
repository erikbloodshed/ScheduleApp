using System.Collections.ObjectModel;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// LineGrid's filters (LineFilter, in the heading of a column that Filters): what a tick leaves of the lines, what the list
/// has to tick, and the order and filters kept between visits. The page opens and closes the list (FilterListTests, in the
/// page scripts' tests); here, the tests say it has closed.
/// </summary>
public class LineGridFilterTests
{
    private sealed record Line(string? Item, string? Category, decimal Quantity);

    private readonly ObservableCollection<Line> _lines =
    [
        new("Flour", "Dry Goods", 5m),
        new("Eggs", "Dairy", 12m),
        new("Butter", "Dairy", 3m),
        new("Sugar", "Dry Goods", 8m),
        new("Twine", null, 1m),
    ];

    private readonly IReadOnlyList<LineColumn<Line>> _columns =
    [
        new("Item", l => l.Item) { Filters = true },
        new("Category", l => l.Category) { Filters = true },
        new("Quantity", l => l.Quantity) { IsNumber = true, Format = "0.0" },
    ];

    private IReadOnlyList<string>? _kept;

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context, IReadOnlyList<string>? layout = null, bool readOnly = true) =>
        context.Render<LineGrid<Line>>(parameters => parameters
            .Add(g => g.Items, _lines).Add(g => g.Columns, _columns).Add(g => g.ReadOnly, readOnly).Add(g => g.RowHeaders, false)
            .Add(g => g.Layout, layout).Add(g => g.LayoutChanged, kept => _kept = kept));

    private static string[] Items(IRenderedComponent<LineGrid<Line>> grid) => [.. grid.FindAll("tbody tr").Select(row => row.Children[0].TextContent.Trim())];

    private static Task OpenAsync(IRenderedComponent<LineGrid<Line>> grid, string column) => grid.Find($"button[aria-label='Filter {column}']").ClickAsync(new());

    /// <summary>The list's ticks, each as it reads, with a + for one that's ticked.</summary>
    private static string[] Ticks(IRenderedComponent<LineGrid<Line>> grid) =>
        [.. grid.FindAll(".line-filter .e-checkbox-wrapper").Select(tick => (tick.QuerySelector(".e-check") is null ? "" : "+") + tick.TextContent.Trim())];

    private static Task TickAsync(IRenderedComponent<LineGrid<Line>> grid, string value) =>
        grid.FindAll(".line-filter .e-checkbox-wrapper").Single(tick => tick.TextContent.Trim() == value).QuerySelector("input")!.ChangeAsync(new() { Value = true });

    private static Task SearchAsync(IRenderedComponent<LineGrid<Line>> grid, string text) => grid.Find(".line-filter .e-input").InputAsync(new() { Value = text });

    private static Task EnterAsync(IRenderedComponent<LineGrid<Line>> grid) => grid.Find(".line-filter .e-input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

    [Test]
    public async Task Ticking_values_leaves_only_their_lines_and_All_brings_the_rest_back()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await OpenAsync(grid, "Category");
        Ticks(grid).Should().Equal(["+All", "Dairy", "Dry Goods", "(Blanks)"], "in the column's order, an empty one last");

        await TickAsync(grid, "Dairy");
        Items(grid).Should().Equal("Eggs", "Butter");
        Ticks(grid).Should().Equal("All", "+Dairy", "Dry Goods", "(Blanks)");

        await TickAsync(grid, "(Blanks)");
        Items(grid).Should().Equal("Eggs", "Butter", "Twine");

        await TickAsync(grid, "Dairy");
        await TickAsync(grid, "(Blanks)");
        Items(grid).Should().Equal(["Flour", "Eggs", "Butter", "Sugar", "Twine"], "with none ticked, every line shows");
        Ticks(grid)[0].Should().Be("+All");

        await TickAsync(grid, "Dairy");
        await TickAsync(grid, "All");
        Items(grid).Should().HaveCount(5);
        _lines.Should().HaveCount(5, "only what's drawn is filtered");
    }

    [Test]
    public async Task A_column_that_leaves_lines_out_has_its_funnel_filled()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        grid.FindAll(".filter-heading").Should().HaveCount(2, "a column says whether it filters");

        await OpenAsync(grid, "Category");
        await TickAsync(grid, "Dairy");

        grid.FindAll(".filter-heading.filtered").Should().ContainSingle().Which.QuerySelector(".bi-funnel-fill").Should().NotBeNull();
        grid.FindAll(".filter-heading .bi-funnel").Should().ContainSingle();
    }

    [Test]
    public async Task A_column_lists_the_values_the_other_columns_filters_leave_under_any_ticked_that_are_gone()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Category");
        await TickAsync(grid, "Dairy");

        await OpenAsync(grid, "Item");
        Ticks(grid).Should().Equal("+All", "Butter", "Eggs");
        await TickAsync(grid, "Eggs");
        Items(grid).Should().Equal("Eggs");

        await OpenAsync(grid, "Category");
        Ticks(grid).Should().Equal("All", "+Dairy");

        // The eggs are used up: the report, read again, has them no more, and the filter still says what it leaves.
        await grid.InvokeAsync(() => _lines.RemoveAt(1));
        grid.Render();
        Items(grid).Should().BeEmpty();
        await OpenAsync(grid, "Item");
        Ticks(grid).Should().Equal("All", "+Eggs", "Butter");
    }

    [Test]
    public async Task A_search_finds_values_and_All_found_or_Enter_ticks_them()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Item");

        await SearchAsync(grid, " U ");
        Ticks(grid).Should().Equal("All found", "Butter", "Flour", "Sugar");

        await TickAsync(grid, "All found");
        Items(grid).Should().Equal("Flour", "Butter", "Sugar");
        Ticks(grid)[0].Should().Be("+All found");

        await TickAsync(grid, "All found");
        Items(grid).Should().HaveCount(5);

        await TickAsync(grid, "Butter");
        await SearchAsync(grid, "gg");
        await EnterAsync(grid);
        Items(grid).Should().Equal(["Eggs"], "Enter shows what's found, and only that");

        await SearchAsync(grid, "nothing");
        Ticks(grid).Should().BeEmpty();
        grid.Find(".line-filter").TextContent.Should().Contain("No matches");
        await EnterAsync(grid);
        Items(grid).Should().Equal("Eggs");
    }

    /// <summary>
    /// A search for the year's orders is still that the next day: as a list of the orders there were, it would leave out each
    /// one made since, without a word.
    /// </summary>
    [Test]
    public async Task A_search_filters_by_its_text_so_a_line_that_comes_later_shows_too()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Item");
        await SearchAsync(grid, "u");
        await EnterAsync(grid);

        _lines.Add(new("Nutmeg", "Dry Goods", 2m));
        grid.Render();
        Items(grid).Should().Equal("Flour", "Butter", "Sugar", "Nutmeg");

        var again = Render(context, _kept);
        Items(again).Should().Equal("Flour", "Butter", "Sugar", "Nutmeg");
        await OpenAsync(again, "Item");
        again.Find(".line-filter .e-input").GetAttribute("value").Should().Be("u", "the list says what it's filtered by");
        Ticks(again).Should().Equal("+All found", "+Butter", "+Flour", "+Nutmeg", "+Sugar");

        await SearchAsync(again, "");
        await EnterAsync(again);
        Items(again).Should().HaveCount(6, "the search is cleared");
        _kept.Should().BeEmpty();
    }

    /// <summary>
    /// The list has only the values the other columns' filters leave. A tick taken off there says nothing of the values it
    /// hasn't: they were shown by the text, and still are.
    /// </summary>
    [Test]
    public async Task A_tick_taken_off_what_a_search_shows_leaves_out_only_that_value()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Item");
        await SearchAsync(grid, "r");
        await EnterAsync(grid);
        await OpenAsync(grid, "Category");
        await TickAsync(grid, "Dry Goods");
        Items(grid).Should().Equal("Flour", "Sugar");

        await OpenAsync(grid, "Item");
        Ticks(grid).Should().Equal("+All found", "+Flour", "+Sugar");
        await TickAsync(grid, "Sugar");
        Items(grid).Should().Equal("Flour");
        Ticks(grid).Should().Equal("All found", "+Flour", "Sugar");

        await OpenAsync(grid, "Category");
        await TickAsync(grid, "All");
        Items(grid).Should().Equal(["Flour", "Butter"], "the butter's tick was never taken off");
        _lines.Add(new("Sprinkles", "Dry Goods", 2m));
        grid.Render();
        Items(grid).Should().Equal(["Flour", "Butter", "Sprinkles"], "it's still by the text");
        Items(Render(context, _kept)).Should().Equal("Flour", "Butter", "Sprinkles");

        // Opened only to look, and closed by Enter.
        await OpenAsync(grid, "Item");
        await EnterAsync(grid);
        Items(grid).Should().Equal("Flour", "Butter", "Sprinkles");

        await TickAsync(grid, "All found");
        Items(grid).Should().Equal("Flour", "Butter", "Sugar", "Sprinkles");
    }

    /// <summary>With every tick there is in the list taken off, the text still finds the lines another column's filter leaves out.</summary>
    [Test]
    public async Task The_last_tick_in_a_list_that_another_filter_narrows_leaves_the_search_as_it_is()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, ["find\tItem\tr", "show\tCategory\tDry Goods"]);
        await OpenAsync(grid, "Item");
        await TickAsync(grid, "Sugar");
        await TickAsync(grid, "Flour");

        Items(grid).Should().BeEmpty();
        Ticks(grid).Should().Equal("All found", "Flour", "Sugar");
        Items(Render(context, _kept)).Should().BeEmpty();

        await OpenAsync(grid, "Category");
        await TickAsync(grid, "All");
        Items(grid).Should().Equal("Butter");
    }

    [Test]
    public async Task A_second_search_found_adds_to_the_first_and_leaves_as_it_came()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, ["find\tItem\tflo", "show\tCategory\tDairy"]);
        await OpenAsync(grid, "Item");
        await SearchAsync(grid, "egg");
        await TickAsync(grid, "All found");
        Items(grid).Should().Equal("Eggs");

        await OpenAsync(grid, "Category");
        await TickAsync(grid, "All");
        Items(grid).Should().Equal(["Flour", "Eggs"], "the list hadn't the flour as the eggs were added");

        await OpenAsync(grid, "Item");
        await SearchAsync(grid, "egg");
        await TickAsync(grid, "All found");
        Items(grid).Should().Equal("Flour");
    }

    [Test]
    public async Task With_the_last_tick_taken_off_a_search_every_line_shows_again()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, ["find\tItem\tflo"]);
        Items(grid).Should().Equal("Flour");

        await OpenAsync(grid, "Item");
        await TickAsync(grid, "Flour");

        Items(grid).Should().HaveCount(5);
        _kept.Should().BeEmpty();
    }

    /// <summary>An empty cell has no text for a search to find, only a name in the list: a few letters of that are some other value's.</summary>
    [Test]
    public async Task A_search_finds_the_empty_cells_by_their_name_alone()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Category");

        await SearchAsync(grid, "a");
        Ticks(grid).Should().Equal("All found", "Dairy");
        await EnterAsync(grid);
        Items(grid).Should().Equal("Eggs", "Butter");

        await SearchAsync(grid, "blank");
        Ticks(grid).Should().Equal("All found", "(Blanks)");
        await EnterAsync(grid);
        Items(grid).Should().Equal("Twine");
    }

    /// <summary>A report of a month with nothing in it: the filter kept from the last one can still be taken off.</summary>
    [Test]
    public async Task All_takes_a_filter_off_though_the_table_has_no_line()
    {
        await using var context = AppServices.NewContext();
        _lines.Clear();
        var grid = Render(context, ["find\tItem\tu"]);
        await OpenAsync(grid, "Item");
        await SearchAsync(grid, "");
        Ticks(grid).Should().Equal("All");

        await TickAsync(grid, "All");
        _kept.Should().BeEmpty();
        Ticks(grid).Should().Equal("+All");
    }

    [Test]
    public async Task All_found_goes_with_what_is_ticked_and_a_tick_taken_off_leaves_the_others()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Item");
        await TickAsync(grid, "Eggs");
        await SearchAsync(grid, "u");
        await TickAsync(grid, "All found");
        _lines.Add(new("Nutmeg", "Dry Goods", 2m));
        grid.Render();
        Items(grid).Should().Equal("Flour", "Eggs", "Butter", "Sugar", "Nutmeg");

        await OpenAsync(grid, "Item");
        await OpenAsync(grid, "Item");
        await EnterAsync(grid);
        Items(grid).Should().HaveCount(5, "Enter with nothing searched for only closes the list");
        await TickAsync(grid, "Butter");

        Items(grid).Should().Equal("Flour", "Eggs", "Sugar", "Nutmeg");
    }

    [Test]
    public async Task The_list_goes_as_the_page_closes_it_or_its_funnel_is_clicked_again()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await OpenAsync(grid, "Item");
        var funnel = grid.Find(".filter-heading.open");
        funnel.GetAttribute("popovertarget").Should().Be(grid.Find(".line-filter").Id, "the press that closes the list isn't one beside it");
        await OpenAsync(grid, "Item");
        grid.FindAll(".line-filter").Should().BeEmpty();
        grid.FindAll("[popovertarget]").Should().BeEmpty();

        await OpenAsync(grid, "Item");
        var closing = Closing(context);
        await grid.InvokeAsync(closing.Closed);
        grid.FindAll(".line-filter").Should().BeEmpty();

        // The page says the first list closed only once the click that closed it has opened the second.
        await OpenAsync(grid, "Item");
        closing = Closing(context);
        await OpenAsync(grid, "Category");
        await grid.InvokeAsync(closing.Closed);
        grid.Find(".line-filter").GetAttribute("aria-label").Should().Be("Filter Category");
    }

    private static LineFilter.Closing Closing(BunitContext context) =>
        ((DotNetObjectReference<LineFilter.Closing>)context.JSInterop.Invocations["tinapayan.showFilter"][^1].Arguments[1]!).Value;

    [Test]
    public async Task The_order_and_the_filters_are_kept_and_taken_up_again()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await OpenAsync(grid, "Category");
        await TickAsync(grid, "Dry Goods");
        await TickAsync(grid, "(Blanks)");
        await grid.FindAll(".sort-heading")[2].ClickAsync(new());
        await grid.FindAll(".sort-heading")[2].ClickAsync(new());
        Items(grid).Should().Equal("Sugar", "Flour", "Twine");

        var kept = _kept;
        Items(Render(context, kept)).Should().Equal("Sugar", "Flour", "Twine");
        Render(context, kept).FindAll("th")[2].GetAttribute("aria-sort").Should().Be("descending");

        await TickAsync(grid, "All");
        await grid.FindAll(".sort-heading")[2].ClickAsync(new());
        _kept.Should().BeEmpty();
    }

    [Test]
    public async Task What_was_kept_of_a_column_that_is_gone_or_cannot_be_read_is_passed_over()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, ["sort\tSupplier", "show\tSupplier\tMills Co", "show\tQuantity\t5.0", "{\"Columns\":[]}", "", "sort", "show\tCategory\tDairy"]);

        Items(grid).Should().Equal("Eggs", "Butter");
    }

    [Test]
    public async Task A_table_that_takes_typing_shows_every_line_and_no_funnel()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, ["show\tCategory\tDairy"], readOnly: false);

        Items(grid).Should().HaveCount(5);
        grid.FindAll(".filter-heading").Should().BeEmpty();
    }

    [Test]
    public async Task A_column_of_thousands_of_values_lists_the_first_and_searches_them_all()
    {
        await using var context = AppServices.NewContext();
        foreach (var number in Enumerable.Range(1, 2000))
        {
            _lines.Add(new($"PO-{number:0000}", "Order", number));
        }

        var grid = Render(context);
        await OpenAsync(grid, "Item");

        Ticks(grid).Should().HaveCount(501);
        grid.Find(".line-filter-note").TextContent.Should().Be($"{1505:N0} more");

        await SearchAsync(grid, "PO-1999");
        Ticks(grid).Should().Equal("All found", "PO-1999");
    }
}
