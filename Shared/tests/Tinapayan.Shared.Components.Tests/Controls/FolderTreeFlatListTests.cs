using System.Globalization;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// FolderTree as a table's rows (RowHeight): only those in view are drawn, while the keys, the picks and the range a
/// Shift-click takes are of the whole list. The page says which are in view (app.js's watchRows): here, the tests do.
/// </summary>
public class FolderTreeFlatListTests
{
    private sealed class Row(int number)
    {
        public int Number { get; } = number;
    }

    private readonly List<Row> _rows = [.. Enumerable.Range(1, 3000).Select(n => new Row(n))];
    private readonly List<object> _selected = [];

    private IRenderedComponent<FolderTree<Row>> Render(BunitContext context, Row? named = null) =>
        context.Render<FolderTree<Row>>(parameters => parameters
            .Add(tree => tree.Roots, _rows)
            .Add(tree => tree.RowHeight, 22f)
            .Add(tree => tree.ChildrenOf, _ => null)
            .Add(tree => tree.IsExpanded, _ => false)
            .Add(tree => tree.SetExpanded, (_, _) => { })
            .Add(tree => tree.Selected, _selected)
            .Add(tree => tree.IsEditing, row => ReferenceEquals(row, named))
            .Add(tree => tree.KeyOf, row => $"row-{row.Number}")
            .Add(tree => tree.RowTemplate, row => $"<span class=\"title\">{row.Number}</span>"));

    [Test]
    public async Task A_long_list_draws_only_some_of_its_rows_and_is_as_high_as_all_of_them()
    {
        await using var context = AppServices.NewContext();

        var tree = Render(context);

        var drawn = tree.FindAll(".tree-row");
        drawn.Count.Should().BeInRange(40, 80);
        drawn[0].GetAttribute("aria-posinset").Should().Be("1");
        drawn[0].GetAttribute("aria-setsize").Should().Be("3000");
        tree.Find(".folder-tree").GetAttribute("style").Should().Be("min-height:66000px");
    }

    [Test]
    public async Task The_keys_reach_a_row_that_isnt_drawn_and_scroll_to_it_by_its_place()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);

        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "End" });
        _selected.Should().Equal(_rows[^1]);
        context.JSInterop.Invocations["tinapayan.scrollRowIntoView"][^1].Arguments.Skip(1).Should().Equal(2999, 22f);

        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        _selected.Should().Equal(_rows[^2]);
        context.JSInterop.Invocations["tinapayan.scrollRowIntoView"][^1].Arguments.Skip(1).Should().Equal(2998, 22f);
    }

    [Test]
    public async Task A_Shift_click_takes_the_rows_between_drawn_or_not()
    {
        await using var context = AppServices.NewContext();
        _selected.Add(_rows[^1]);
        var tree = Render(context);

        await tree.FindAll(".tree-row")[0].ClickAsync(new MouseEventArgs { ShiftKey = true });

        _selected.Should().HaveCount(3000).And.StartWith(_rows[^1]);
    }

    [Test]
    public async Task The_rows_drawn_are_those_in_view_and_some_around_them_under_a_space_for_the_rest()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);

        await ShowAsync(tree, first: 1000, count: 30);

        Drawn(tree).Should().Equal(Enumerable.Range(981, 70));
        tree.Find(".folder-tree").FirstElementChild!.GetAttribute("style").Should().Be("height:21560px", "980 rows are above");

        await ShowAsync(tree, first: 2971, count: 30);
        Drawn(tree).Should().Equal(Enumerable.Range(2951, 50));
    }

    [Test]
    public async Task A_row_that_stays_drawn_keeps_its_element_as_the_list_scrolls()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);
        await ShowAsync(tree, first: 100, count: 30);
        var renders = tree.FindAll(".tree-row").ToDictionary(row => row.Id!, row => row.GetAttribute("blazor:onclick"));

        await ShowAsync(tree, first: 107, count: 30);
        Drawn(tree).Should().StartWith(81, "7 rows down, the ones in view are drawn already");
        await ShowAsync(tree, first: 110, count: 30);
        Drawn(tree).Should().StartWith(91);

        var kept = tree.FindAll(".tree-row").Where(row => renders.ContainsKey(row.Id!)).ToList();
        kept.Should().HaveCount(60).And.OnlyContain(row => row.GetAttribute("blazor:onclick") == renders[row.Id!]);
    }

    [Test]
    public async Task A_row_being_named_stays_drawn_however_far_the_list_scrolls()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context, named: _rows[4]);

        await ShowAsync(tree, first: 200, count: 30);

        Drawn(tree).Should().Equal(Enumerable.Range(5, 246));
    }

    [Test]
    public async Task A_list_grown_shorter_than_where_it_was_scrolled_to_shows_its_last_rows()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);
        await ShowAsync(tree, first: 2900, count: 30);

        _rows.RemoveRange(50, 2950);
        tree.Render();

        Drawn(tree).Should().Equal(Enumerable.Range(1, 50));
    }

    [Test]
    public async Task The_row_picked_stays_in_view_as_a_search_is_cleared_but_a_sort_leaves_the_list_where_it_is()
    {
        await using var context = AppServices.NewContext();
        List<Row> all = [.. _rows];
        _rows.RemoveAll(row => row.Number % 100 != 0);
        _selected.Add(_rows[20]);
        var tree = Render(context);
        IReadOnlyList<JSRuntimeInvocation> Scrolls() => context.JSInterop.Invocations["tinapayan.scrollRowIntoView"];
        Scrolls().Should().ContainSingle("it's scrolled to as the list shows");

        _rows.Reverse();
        tree.Render();
        Scrolls().Should().ContainSingle();

        _rows.Clear();
        _rows.AddRange(all);
        tree.Render();
        Scrolls().Should().HaveCount(2);
        Scrolls()[^1].Arguments.Skip(1).Should().Equal(2099, 22f);

        // Scrolled just past it, the list stays where it is.
        await ShowAsync(tree, first: 2100, count: 30);
        _rows.RemoveAt(2999);
        tree.Render();
        Scrolls().Should().HaveCount(2);
    }

    [Test]
    public async Task Rows_put_in_another_order_or_filtered_are_drawn_so()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);

        _rows.Reverse();
        tree.Render();
        tree.Find(".tree-row .title").TextContent.Should().Be("3000");

        _rows.RemoveRange(2, 2998);
        tree.Render();
        tree.FindAll(".tree-row .title").Select(t => t.TextContent).Should().Equal("3000", "2999");
    }

    private static Task ShowAsync(IRenderedComponent<FolderTree<Row>> tree, int first, int count) =>
        new FolderTree<Row>.PageCalls(tree.Instance).InView(first, count);

    private static IEnumerable<int> Drawn(IRenderedComponent<FolderTree<Row>> tree) =>
        tree.FindAll(".tree-row .title").Select(title => int.Parse(title.TextContent, CultureInfo.InvariantCulture));
}
