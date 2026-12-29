using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A flat list that draws only the rows in view (FolderTree's RowHeight, and LineGrid's): the page tells it which they are
/// (app.js's watchRows), and scrolls to a row by its place, as it may not be drawn (scrollRowIntoView): no further than it
/// needs, and clear of the heading kept at the list's top.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class ScrollRowTests(EdgeBrowser edge)
{
    // Ten rows of 20px in view under a 20px heading, of a list of 1,000; none of them drawn.
    private const string Markup =
        """
        <div style="height: 50px"></div>
        <div id="sheet" style="height: 220px; overflow: auto; border: 3px solid; scroll-padding-top: 20px">
          <div style="height: 20px; position: sticky; top: 0"></div>
          <div id="tree" style="min-height: 20000px"><div></div><div></div></div>
        </div>
        """;

    [Test]
    [Arguments(0, 5, 0)] // in view already
    [Arguments(0, 9, 0)] // the last in view
    [Arguments(0, 10, 20)] // one below it
    [Arguments(0, 999, 19800)] // the last of all
    [Arguments(2000, 100, 2000)] // the first in view under the heading
    [Arguments(2000, 99, 1980)] // one above it, behind the heading
    [Arguments(2000, 0, 0)] // the first of all
    public async Task The_list_scrolls_just_far_enough(int from, int index, int to)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.EvaluateAsync("top => { document.getElementById('sheet').scrollTop = top; }", from);

        await page.EvaluateAsync("index => tinapayan.scrollRowIntoView(document.getElementById('tree'), index, 20)", index);

        (await page.EvaluateAsync<double>("document.getElementById('sheet').scrollTop")).Should().BeApproximately(to, 0.5);
    }

    [Test]
    public async Task A_tree_that_scrolls_itself_does_too()
    {
        await using var page = await ScriptPage.OpenAsync(
            edge, """<div id="tree" style="height: 200px; overflow: auto"><div style="height: 20000px"></div></div>""");

        await page.EvaluateAsync("tinapayan.scrollRowIntoView(document.getElementById('tree'), 100, 20)");
        (await page.EvaluateAsync<double>("document.getElementById('tree').scrollTop")).Should().BeApproximately(1820, 0.5);

        await page.EvaluateAsync("tinapayan.scrollRowIntoView(document.getElementById('tree'), 50, 20)");
        (await page.EvaluateAsync<double>("document.getElementById('tree').scrollTop")).Should().BeApproximately(1000, 0.5);
    }

    [Test]
    public async Task The_list_is_told_which_rows_are_in_view_below_its_heading()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.EvaluateAsync("window.watch = tinapayan.watchRows(document.getElementById('tree'), window.dotNet, 20)");
        (await page.CallsOfAsync("InView")).Should().Equal("[0,10]");

        await ScrollAsync(page, 100);
        await ScrollAsync(page, 2000);
        await page.EvaluateAsync("tinapayan.scrollRowIntoView(document.getElementById('tree'), 999, 20)");
        (await page.CallsOfAsync("InView")).Should().Equal("[0,10]", "[5,10]", "[100,10]", "[990,10]");

        await page.EvaluateAsync("document.getElementById('sheet').style.height = '420px'");
        await FramesAsync(page);
        (await page.CallsOfAsync("InView")).Should().HaveCount(5).And.HaveElementAt(4, "[980,20]");

        await page.EvaluateAsync("window.watch.dispose()");
        await ScrollAsync(page, 0);
        (await page.CallsOfAsync("InView")).Should().HaveCount(5);
    }

    [Test]
    public async Task A_tables_rows_are_counted_from_its_body_whatever_is_drawn_of_them()
    {
        await using var page = await ScriptPage.OpenAsync(
            edge,
            """
            <div id="sheet" style="height: 222px; overflow: auto; scroll-padding-top: 22px">
              <table style="border-spacing: 0">
                <thead><tr style="height: 22px"><th style="position: sticky; top: 0; padding: 0">Item</th></tr></thead>
                <tbody id="rows"><tr style="height: 2200px"><td></td></tr><tr style="height: 19800px"><td></td></tr></tbody>
              </table>
            </div>
            """);

        await page.EvaluateAsync("tinapayan.watchRows(document.getElementById('rows'), window.dotNet, 22)");
        await ScrollAsync(page, 2200);
        await ScrollAsync(page, 1_000_000);

        (await page.CallsOfAsync("InView")).Should().Equal("[0,10]", "[100,10]", "[990,10]");
    }

    [Test]
    public async Task A_tree_gone_before_its_rows_are_watched_is_nothing_to_watch()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);

        await page.EvaluateAsync("tinapayan.watchRows(null, window.dotNet, 20).dispose()");

        (await page.CallsAsync()).Should().BeEmpty();
    }

    private static async Task ScrollAsync(ScriptPage page, int top)
    {
        await page.EvaluateAsync("top => { document.getElementById('sheet').scrollTop = top; }", top);
        await FramesAsync(page);
    }

    // A scroll, or a new size, is told of on the page's next frame.
    private static Task FramesAsync(ScriptPage page) =>
        page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done())))");
}
