using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A section's tab dragged onto another of its role's on the Recipe Structure (app.js's watchTabDrag, RecipeStructure's
/// MoveTab): only a tab of the same drag group takes the drop, which names both by their keys (data-tab-key), the click the
/// release makes picks nothing, after Escape too, and a press that hardly moves is still a click on the tab.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class TabDragTests(EdgeBrowser edge)
{
    private const string Tabs =
        """
        <style>body { margin: 20px; } #tabs { display: flex; gap: 2px; } .recipe-tab { padding: 6px 12px; user-select: none; }</style>
        <div id="tabs" role="tablist">
            <button class="recipe-tab" id="dough">Dough</button>
            <button class="recipe-tab" id="ube" data-drag-group="2" data-tab-key="41">Filling: Ube</button>
            <button class="recipe-tab" id="cheese" data-drag-group="2" data-tab-key="-3">Filling: Cheese</button>
            <button class="recipe-tab" id="packaging">Packaging</button>
        </div>
        """;

    private async Task<ScriptPage> OpenTabsAsync()
    {
        var page = await ScriptPage.OpenAsync(edge, Tabs);
        await page.EvaluateAsync(
            """
            window.clicks = [];
            document.querySelectorAll('.recipe-tab').forEach(tab => tab.addEventListener('click', () => window.clicks.push(tab.id)));
            window.tabDrag = tinapayan.watchTabDrag(document.getElementById('tabs'), window.dotNet);
            """);
        return page;
    }

    private static Task<string[]> ClicksAsync(ScriptPage page) => page.EvaluateAsync<string[]>("window.clicks");

    [Test]
    [Arguments("#cheese", "#ube", "[\"-3\",\"41\"]")]
    [Arguments("#ube", "#cheese", "[\"41\",\"-3\"]")]
    public async Task A_tab_dragged_onto_another_of_its_group_is_moved_there_and_isnt_clicked(string from, string onto, string moved)
    {
        await using var page = await OpenTabsAsync();

        await page.DragAsync(from, await page.MiddleOfAsync(onto));

        (await page.CallsOfAsync("MoveTab")).Should().Equal(moved);
        (await ClicksAsync(page)).Should().BeEmpty("the release ends a drag, not a click");
        (await page.EvaluateAsync<int>("document.querySelectorAll('.drop-before, .drop-after, .dragging-tab').length")).Should().Be(0);
    }

    [Test]
    public async Task While_a_tab_is_dragged_the_tab_under_the_pointer_shows_the_side_it_goes()
    {
        await using var page = await OpenTabsAsync();

        await page.DragAsync("#cheese", await page.MiddleOfAsync("#ube"), release: false);

        (await page.EvaluateAsync<string[]>("[...document.querySelectorAll('.recipe-tab')].map(tab => tab.className)"))
            .Should().Equal("recipe-tab", "recipe-tab drop-before", "recipe-tab dragging-tab", "recipe-tab");
        await page.Page.Mouse.UpAsync();
    }

    [Test]
    [Arguments("#cheese", "#dough")]
    [Arguments("#ube", "#packaging")]
    [Arguments("#dough", "#ube")]
    public async Task A_tab_let_go_on_one_of_another_group_or_none_moves_nothing(string from, string onto)
    {
        await using var page = await OpenTabsAsync();

        await page.DragAsync(from, await page.MiddleOfAsync(onto));

        (await page.CallsOfAsync("MoveTab")).Should().BeEmpty();
    }

    [Test]
    public async Task Escape_drops_nothing_its_release_picks_nothing_and_a_press_that_hardly_moves_is_a_click()
    {
        await using var page = await OpenTabsAsync();

        // Dragged off and back over the tab, Escape, then let go on it: the release's click comes long after Escape.
        await page.DragAsync("#cheese", await page.MiddleOfAsync("#ube"), release: false);
        var cheese = await page.MiddleOfAsync("#cheese");
        await page.Page.Mouse.MoveAsync(cheese.X, cheese.Y, new() { Steps = 4 });
        await page.Keyboard.PressAsync("Escape");
        await page.Page.WaitForTimeoutAsync(100);
        await page.Page.Mouse.UpAsync();
        (await ClicksAsync(page)).Should().BeEmpty("the release ends the drag Escape cancelled");

        await page.Page.ClickAsync("#cheese");

        (await page.CallsOfAsync("MoveTab")).Should().BeEmpty();
        (await ClicksAsync(page)).Should().Equal("cheese");
    }
}
