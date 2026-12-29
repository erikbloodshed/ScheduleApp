using System.Collections.ObjectModel;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// LineGrid as a long table only to read (RowHeight): the rows in view are drawn, and a few around them, with room for the
/// rest, while its order, its filters and its lines as shown go by them all. The page says which are in view (app.js's
/// watchRows): here, the tests do.
/// </summary>
public class LineGridRowsInViewTests
{
    private sealed record Line(int Number, string Step);

    private readonly ObservableCollection<Line> _lines = [.. Enumerable.Range(1, 3000).Select(n => new Line(n, n % 3 == 0 ? "Open" : "Completed"))];

    private static readonly IReadOnlyList<LineColumn<Line>> Columns = [new("Order", l => l.Number), new("Step", l => l.Step) { Filters = true }];

    private readonly List<Line> _opened = [];

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context, bool readOnly = true, bool fills = true) =>
        context.Render<LineGrid<Line>>(parameters => parameters
            .Add(g => g.Items, _lines).Add(g => g.Columns, Columns).Add(g => g.ReadOnly, readOnly).Add(g => g.RowHeaders, false).Add(g => g.Fills, fills)
            .Add(g => g.RowHeight, 22f).Add(g => g.DoubleClick, _opened.Add));

    private static int[] Drawn(IRenderedComponent<LineGrid<Line>> grid) =>
        [.. grid.FindAll("tbody tr:not(.fill-row)").Select(row => int.Parse(row.Children[0].TextContent, System.Globalization.CultureInfo.InvariantCulture))];

    private static string?[] Rooms(IRenderedComponent<LineGrid<Line>> grid) =>
        [grid.FindAll(".space-above").SingleOrDefault()?.GetAttribute("style"), grid.FindAll(".space-below").SingleOrDefault()?.GetAttribute("style")];

    private static Task ShowAsync(BunitContext context, IRenderedComponent<LineGrid<Line>> grid, int first, int count)
    {
        var views = (DotNetObjectReference<LineGrid<Line>.Views>)context.JSInterop.Invocations["tinapayan.watchRows"].Single().Arguments[1]!;
        return grid.InvokeAsync(() => views.Value.InView(first, count));
    }

    [Test]
    public async Task Only_the_rows_in_view_are_drawn_with_room_for_the_rest()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        Drawn(grid).Should().Equal(Enumerable.Range(1, 60));
        Rooms(grid).Should().Equal(null, "height:64680px");
        grid.Find("table").GetAttribute("aria-rowcount").Should().Be("3001", "the heading is a row too");

        await ShowAsync(context, grid, first: 1000, count: 30);
        Drawn(grid).Should().Equal(Enumerable.Range(981, 70));
        Rooms(grid).Should().Equal("height:21560px", "height:42900px");
        grid.FindAll("tbody tr:not(.fill-row)")[0].GetAttribute("aria-rowindex").Should().Be("982");

        await ShowAsync(context, grid, first: 2970, count: 30);
        Drawn(grid).Should().Equal(Enumerable.Range(2951, 50));
        Rooms(grid).Should().Equal("height:64900px", null);
        grid.FindAll("tbody tr")[^1].ClassName.Should().Be("fill-row");
    }

    [Test]
    public async Task A_row_still_in_view_keeps_its_place_in_the_page_and_its_handlers()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        string? HandlerOf(int number) => grid.FindAll("tbody tr:not(.fill-row)")[Array.IndexOf(Drawn(grid), number)].GetAttribute("blazor:onclick");
        var before = HandlerOf(50);

        await ShowAsync(context, grid, first: 40, count: 30);

        Drawn(grid).Should().Equal(Enumerable.Range(21, 70));
        HandlerOf(50).Should().Be(before);
    }

    [Test]
    public async Task The_order_and_the_filters_go_by_every_line()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await grid.FindAll(".sort-heading")[0].ClickAsync(new());
        await grid.FindAll(".sort-heading")[0].ClickAsync(new());
        Drawn(grid)[0].Should().Be(3000);

        // Scrolled to the end of all of them, and filtered to fewer: the last of those left are drawn.
        await ShowAsync(context, grid, first: 2970, count: 30);
        await grid.Find(".filter-heading").ClickAsync(new());
        await grid.FindAll(".line-filter input[type=checkbox]")[2].ChangeAsync(new() { Value = true });

        grid.Instance.LinesShown().Should().HaveCount(1000).And.OnlyContain(l => l.Step == "Open").And.BeInDescendingOrder(l => l.Number);
        Drawn(grid)[^1].Should().Be(3);
        grid.Find("table").GetAttribute("aria-rowcount").Should().Be("1001");
    }

    [Test]
    public async Task Lines_changed_by_the_screen_are_drawn_as_they_are_now()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        await grid.FindAll(".sort-heading")[0].ClickAsync(new());

        _lines.Clear();
        _lines.Add(new(7, "Open"));
        grid.Render();

        Drawn(grid).Should().Equal(7);
        Rooms(grid).Should().Equal(null, null);
        grid.FindAll("tbody tr").Should().HaveCount(2, "the line, and the empty rows");
    }

    [Test]
    public async Task Two_lines_alike_are_two_rows()
    {
        await using var context = AppServices.NewContext();
        _lines.Clear();
        _lines.Add(new(1, "Open"));
        _lines.Add(new(1, "Open"));

        Drawn(Render(context)).Should().Equal(1, 1);
    }

    [Test]
    public async Task A_double_click_opens_the_line()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await grid.FindAll("tbody tr:not(.fill-row)")[4].DoubleClickAsync(new());

        _opened.Should().Equal(_lines[4]);
    }

    [Test]
    public async Task Only_a_table_that_fills_and_takes_no_typing_draws_the_rows_in_view()
    {
        await using var context = AppServices.NewContext();

        FluentActions.Invoking(() => Render(context, fills: false)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => Render(context, readOnly: false)).Should().Throw<InvalidOperationException>();
    }

    [Test]
    public async Task A_table_left_is_let_go_with_its_watch()
    {
        await using var context = AppServices.NewContext();

        var left = context.ShowAndLeave<LineGrid<Line>>(
            parameters => parameters.Add(g => g.Items, _lines).Add(g => g.Columns, Columns).Add(g => g.ReadOnly, true).Add(g => g.Fills, true).Add(g => g.RowHeight, 22f),
            whileShown: grid => grid.FindAll(".filter-heading")[0].Click());

        left.IsCollected().Should().BeTrue("the page's log of calls keeps the go-betweens it was handed, not the table");
    }

    /// <summary>Its next question would hand the page a go-between already let go of, which fails.</summary>
    [Test]
    public async Task A_table_left_before_the_page_answers_asks_it_nothing_more()
    {
        await using var context = AppServices.NewContext();
        var page = new SlowPage("tinapayan.watchRows");
        context.Services.AddSingleton<IJSRuntime>(page);

        context.ShowAndLeave<LineGrid<Line>>(
            parameters => parameters.Add(g => g.Items, _lines).Add(g => g.Columns, Columns).Add(g => g.ReadOnly, true).Add(g => g.Fills, true).Add(g => g.RowHeight, 22f));
        var watch = new Registration();
        page.Answer.SetResult(watch);
        await watch.LetGo.WaitAsync(TimeSpan.FromSeconds(10));
        await context.Renderer.Dispatcher.InvokeAsync(() => { });

        page.Asked.Should().Equal("tinapayan.watchRows");
    }
}
