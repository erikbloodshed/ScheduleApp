using System.Collections.ObjectModel;
using AngleSharp.Dom;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// Several of a LineGrid's lines picked (SelectedItems), in a table only to read: by a click alone, with Ctrl and with Shift,
/// as the lines are shown. The Vim keys' way there is the page scripts' tests'.
/// </summary>
public class LineGridPicksTests
{
    private sealed class Line(string item, string category)
    {
        public string Item => item;

        public string Category => category;
    }

    private readonly ObservableCollection<Line> _lines =
    [
        new("Flour", "Dry Goods"),
        new("Eggs", "Dairy"),
        new("Butter", "Dairy"),
        new("Sugar", "Dry Goods"),
        new("Cream", "Dairy"),
    ];

    private readonly IReadOnlyList<LineColumn<Line>> _columns = [new("Item", l => l.Item), new("Category", l => l.Category) { Filters = true }];

    private readonly List<string> _opened = [];

    // What the page has: the table is drawn again with what it said last.
    private IReadOnlyList<Line> _picked = [];

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context) => context.Render<LineGrid<Line>>(parameters => parameters
        .Add(g => g.Items, _lines).Add(g => g.Columns, _columns).Add(g => g.ReadOnly, true).Add(g => g.RowHeaders, false)
        .Add(g => g.SelectedItems, _picked).Add(g => g.SelectedItemsChanged, picked => _picked = picked).Add(g => g.DoubleClick, line => _opened.Add(line.Item)));

    private void DrawAgain(IRenderedComponent<LineGrid<Line>> grid) => grid.Render(parameters => parameters.Add(g => g.SelectedItems, _picked));

    // The page picks these itself.
    private void Pick(IRenderedComponent<LineGrid<Line>> grid, params IReadOnlyList<Line> lines)
    {
        _picked = lines;
        DrawAgain(grid);
    }

    private static IElement RowOf(IRenderedComponent<LineGrid<Line>> grid, string item) => grid.FindAll("tbody tr").Single(row => row.Children[0].TextContent == item);

    private static string[] Picked(IRenderedComponent<LineGrid<Line>> grid) => [.. grid.FindAll("tbody tr.selected").Select(row => row.Children[0].TextContent)];

    private async Task ClickAsync(IRenderedComponent<LineGrid<Line>> grid, string item, bool ctrl = false, bool shift = false, long times = 1)
    {
        await RowOf(grid, item).ClickAsync(new MouseEventArgs { Detail = times, CtrlKey = ctrl, ShiftKey = shift });
        DrawAgain(grid);
    }

    // As the browser tells it: a click, another, and the double-click they make.
    private async Task DoubleClickAsync(IRenderedComponent<LineGrid<Line>> grid, string item, bool ctrl = false)
    {
        await ClickAsync(grid, item, ctrl);
        await ClickAsync(grid, item, ctrl, times: 2);
        await RowOf(grid, item).DoubleClickAsync(new MouseEventArgs { Detail = 2, CtrlKey = ctrl });
        DrawAgain(grid);
    }

    [Test]
    public async Task A_click_picks_a_line_alone_and_another_on_it_leaves_none()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await ClickAsync(grid, "Eggs");
        Picked(grid).Should().Equal("Eggs");
        await ClickAsync(grid, "Sugar");
        Picked(grid).Should().Equal("Sugar");

        await ClickAsync(grid, "Sugar");
        Picked(grid).Should().BeEmpty();
    }

    [Test]
    public async Task With_Ctrl_a_click_picks_a_line_beside_the_others_or_leaves_it()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await ClickAsync(grid, "Sugar");
        await ClickAsync(grid, "Eggs", ctrl: true);
        await ClickAsync(grid, "Butter", ctrl: true);
        Picked(grid).Should().Equal("Eggs", "Butter", "Sugar");

        await ClickAsync(grid, "Eggs", ctrl: true);
        Picked(grid).Should().Equal("Butter", "Sugar");

        await ClickAsync(grid, "Butter");
        Picked(grid).Should().Equal(["Butter"], "without Ctrl it's the only one");
    }

    [Test]
    public async Task With_Shift_a_click_picks_the_lines_from_the_last_one_clicked_as_they_are_shown()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await grid.Find(".sort-heading").ClickAsync(new());

        await ClickAsync(grid, "Cream");
        await ClickAsync(grid, "Flour", shift: true);
        Picked(grid).Should().Equal("Cream", "Eggs", "Flour");

        await ClickAsync(grid, "Butter", shift: true);
        Picked(grid).Should().Equal(["Butter", "Cream"], "it's from the cream still, up this time");

        await ClickAsync(grid, "Sugar", ctrl: true);
        await ClickAsync(grid, "Eggs", shift: true);
        Picked(grid).Should().Equal(["Eggs", "Flour", "Sugar"], "with Ctrl, the last one clicked is another");
    }

    [Test]
    public async Task With_Shift_and_none_clicked_before_a_click_picks_the_line_alone()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await ClickAsync(grid, "Sugar", shift: true);

        Picked(grid).Should().Equal("Sugar");
    }

    /// <summary>The Price Simulator's: a price typed fills the table with new rows, and the screen picks the same products again.</summary>
    [Test]
    public async Task Filled_again_the_table_picks_with_Shift_from_the_first_line_still_picked()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await ClickAsync(grid, "Eggs");

        List<Line> fresh = [.. _lines.Select(line => new Line(line.Item, line.Category))];
        _lines.Clear();
        fresh.ForEach(_lines.Add);
        Pick(grid, fresh[1]);
        Picked(grid).Should().Equal("Eggs");

        await ClickAsync(grid, "Sugar", shift: true);

        Picked(grid).Should().Equal("Eggs", "Butter", "Sugar");
    }

    [Test]
    public async Task A_double_click_opens_a_line_and_leaves_it_picked()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await DoubleClickAsync(grid, "Eggs");
        Picked(grid).Should().Equal("Eggs");
        await DoubleClickAsync(grid, "Eggs");
        Picked(grid).Should().Equal(["Eggs"], "its first click alone would unpick it");

        await ClickAsync(grid, "Sugar", ctrl: true);
        await DoubleClickAsync(grid, "Eggs", ctrl: true);
        Picked(grid).Should().Equal("Eggs", "Sugar");
        _opened.Should().Equal("Eggs", "Eggs", "Eggs");
    }

    [Test]
    public async Task A_filter_unpicks_the_lines_it_leaves_out_and_the_order_none()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await ClickAsync(grid, "Flour");
        await ClickAsync(grid, "Butter", ctrl: true);

        await grid.Find(".sort-heading").ClickAsync(new());
        Picked(grid).Should().Equal("Butter", "Flour");

        await grid.Find("button[aria-label='Filter Category']").ClickAsync(new());
        await grid.FindAll(".line-filter .e-checkbox-wrapper").Single(tick => tick.TextContent.Trim() == "Dairy").QuerySelector("input")!.ChangeAsync(new() { Value = true });
        DrawAgain(grid);
        _picked.Select(line => line.Item).Should().Equal(["Butter"], "what's done to the lines picked isn't done to one that doesn't show");

        await grid.FindAll(".line-filter .e-checkbox-wrapper")[0].QuerySelector("input")!.ChangeAsync(new() { Value = true });
        DrawAgain(grid);
        Picked(grid).Should().Equal("Butter");
    }

    /// <summary>The cursor comes back to its row with the window, too: picked by that, it'd leave the others not.</summary>
    [Test]
    public async Task The_cursor_alone_picks_no_line_where_several_can_be()
    {
        await using var context = AppServices.NewContext();

        RowOf(Render(context), "Eggs").HasAttribute("blazor:onfocusin").Should().BeFalse();

        var one = context.Render<LineGrid<Line>>(parameters => parameters.Add(g => g.Items, _lines).Add(g => g.Columns, _columns).Add(g => g.ReadOnly, true).Add(g => g.RowHeaders, false));
        RowOf(one, "Eggs").HasAttribute("blazor:onfocusin").Should().BeTrue();
        one.Find("table").ClassList.Should().NotContain("picks-several");
    }

    [Test]
    public async Task A_line_the_keys_come_to_is_picked_and_stays_so()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        grid.Find("table").ClassList.Should().Contain("picks-several", "it's how they know to click it (vim.js)");

        await ClickAsync(grid, "Eggs", times: 0);
        await ClickAsync(grid, "Eggs", times: 0);

        Picked(grid).Should().Equal("Eggs");
    }

    [Test]
    public async Task Several_are_picked_only_in_a_table_to_read()
    {
        await using var context = AppServices.NewContext();

        var render = () => context.Render<LineGrid<Line>>(parameters => parameters.Add(g => g.Items, _lines).Add(g => g.Columns, _columns).Add(g => g.SelectedItems, []));

        render.Should().Throw<InvalidOperationException>().WithMessage("*SelectedItems*");
    }
}
