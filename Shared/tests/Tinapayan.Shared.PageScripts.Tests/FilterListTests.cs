using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A column's filter list (LineFilter; app.js's showFilter), a popover of the browser's: under its funnel whether or not the
/// table is scrolled, inside the window, and closed by Escape, a press elsewhere or its funnel, C# told each time.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class FilterListTests(EdgeBrowser edge)
{
    // A table of 1,000 rows in a box that scrolls, its headings kept at the top, as LineGrid draws one; each heading has a
    // funnel, the first and the last at the window's sides.
    private const string Markup =
        """
        <span id="vim-mode" hidden></span>
        <div class="table-card-lines" id="pane" style="height: 400px">
            <table class="line-grid">
                <thead><tr>
                    <th class="filters">Item<button class="filter-heading" id="first-funnel">v</button></th>
                    <th>Quantity</th>
                    <th class="filters">Supplier<button class="filter-heading" id="last-funnel">v</button></th>
                </tr></thead>
                <tbody><tr style="height: 24000px"><td></td><td></td><td></td></tr></tbody>
            </table>
        </div>
        <button id="elsewhere">Elsewhere</button>
        """;

    // The list as Blazor draws it on its funnel's click, or takes away on a click while it's open and once it has closed: a
    // moment after the click, once C# has heard of it.
    private const string OpensLists =
        """
        () => {
            let list = null, watch = null, funnel = null;
            const away = () => {
                watch?.dispose();
                list?.remove();
                funnel?.classList.remove("open");
                funnel?.removeAttribute("popovertarget");
                list = watch = funnel = null;
            };
            window.dotNetAnswers.Closed = away;
            document.querySelectorAll(".filter-heading").forEach(button => button.addEventListener("click", () => setTimeout(() => {
                const wasOpen = funnel === button;
                away();
                if (wasOpen) { return; }
                funnel = button;
                button.classList.add("open");
                button.setAttribute("popovertarget", "list");
                document.getElementById("pane").insertAdjacentHTML("beforeend", `
                    <div id="list" popover="auto" class="line-filter open-list">
                        <span class="e-input-group"><input id="search" value="${window.searched ?? ""}"></span>
                        <div class="line-filter-values">
                            <input type="checkbox" id="all"><input type="checkbox" id="flour"><input type="checkbox" id="sugar">
                            <div style="height: 2000px"></div>
                        </div>
                    </div>`);
                list = document.getElementById("list");
                watch = window.watch = tinapayan.showFilter(list, window.dotNet);
            })));
        }
        """;

    private static async Task ClickFunnelAsync(ScriptPage page, string funnel)
    {
        await page.Page.ClickAsync("#" + funnel);
        await page.Page.WaitForFunctionAsync("() => document.activeElement?.id === 'search'");
    }

    private async Task<ScriptPage> OpenAsync(bool vimKeys = false)
    {
        var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.AddStylesAsync();
        await page.EvaluateAsync($"({OpensLists})()");
        if (vimKeys)
        {
            await page.EnableVimKeysAsync();
        }

        return page;
    }

    private static Task<bool> IsOpenAsync(ScriptPage page) => page.EvaluateAsync<bool>("document.querySelector('.line-filter:popover-open') !== null");

    [Test]
    [Arguments("first-funnel", 0)]
    [Arguments("first-funnel", 12000)]
    [Arguments("last-funnel", 0)]
    [Arguments("last-funnel", 12000)]
    public async Task The_list_opens_under_its_funnel_inside_the_window_with_the_cursor_in_its_search(string funnel, int scrolled)
    {
        await using var page = await OpenAsync();
        await page.EvaluateAsync("top => { document.getElementById('pane').scrollTop = top; }", scrolled);

        await ClickFunnelAsync(page, funnel);

        var list = await page.Page.Locator("#list").BoundingBoxAsync();
        var button = await page.Page.Locator("#" + funnel).BoundingBoxAsync();
        list!.Y.Should().BeApproximately(button!.Y + button.Height, 1);
        (list.X <= button.X + 1 && list.X + list.Width >= button.X + button.Width - 1).Should().BeTrue("it's under the funnel");
        list.X.Should().BeGreaterThanOrEqualTo(0);
        (list.X + list.Width).Should().BeLessThanOrEqualTo(1200);
        list.Height.Should().Be(420, "its values scroll in it");
    }

    [Test]
    public async Task What_was_searched_for_is_typed_over()
    {
        await using var page = await OpenAsync();
        await page.EvaluateAsync("window.searched = 'flour'");
        await ClickFunnelAsync(page, "first-funnel");

        await page.Keyboard.TypeAsync("egg");

        (await page.ValueOfAsync("#search")).Should().Be("egg");
    }

    [Test]
    public async Task The_list_is_no_higher_than_the_room_under_its_funnel()
    {
        await using var page = await OpenAsync();
        await page.Page.SetViewportSizeAsync(1200, 300);

        await ClickFunnelAsync(page, "first-funnel");

        var list = await page.Page.Locator("#list").BoundingBoxAsync();
        (list!.Y + list.Height).Should().BeLessThanOrEqualTo(300);
    }

    [Test]
    public async Task Down_and_Up_move_through_the_search_and_the_ticks()
    {
        await using var page = await OpenAsync();
        await ClickFunnelAsync(page, "first-funnel");

        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("ArrowDown");
        (await page.FocusedIdAsync()).Should().Be("flour");

        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("ArrowDown");
        (await page.FocusedIdAsync()).Should().Be("sugar", "it's the last");

        for (var press = 0; press < 4; press++)
        {
            await page.Keyboard.PressAsync("ArrowUp");
        }

        (await page.FocusedIdAsync()).Should().Be("search");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Escape_closes_the_list_and_puts_the_cursor_back_on_its_funnel(bool vimKeys)
    {
        await using var page = await OpenAsync(vimKeys);
        await ClickFunnelAsync(page, "first-funnel");
        await page.Keyboard.TypeAsync("flo");
        (await page.ValueOfAsync("#search")).Should().Be("flo");

        await page.Keyboard.PressAsync("Escape");

        await page.Page.WaitForFunctionAsync("() => document.getElementById('list') === null");
        (await page.CallsOfAsync("Closed")).Should().ContainSingle();
        (await page.FocusedIdAsync()).Should().Be("first-funnel");
    }

    [Test]
    public async Task With_the_Vim_keys_Ctrl_J_and_Ctrl_K_move_through_the_list()
    {
        await using var page = await OpenAsync(vimKeys: true);
        await ClickFunnelAsync(page, "first-funnel");

        await page.Keyboard.PressAsync("Control+j");
        await page.Keyboard.PressAsync("Control+j");
        (await page.FocusedIdAsync()).Should().Be("flour");

        await page.Keyboard.PressAsync("Control+k");
        (await page.FocusedIdAsync()).Should().Be("all");

        await page.Keyboard.PressAsync("Escape");
        await page.Page.WaitForFunctionAsync("() => document.getElementById('list') === null");
    }

    [Test]
    public async Task A_press_elsewhere_closes_the_list_and_its_funnel_closes_it_without_opening_it_again()
    {
        await using var page = await OpenAsync();

        await ClickFunnelAsync(page, "first-funnel");
        await page.Page.ClickAsync("#elsewhere");
        await page.Page.WaitForFunctionAsync("() => document.getElementById('list') === null");
        (await page.CallsOfAsync("Closed")).Should().ContainSingle();

        await ClickFunnelAsync(page, "first-funnel");
        await page.Page.ClickAsync("#first-funnel");
        await page.Page.WaitForTimeoutAsync(100);
        (await IsOpenAsync(page)).Should().BeFalse();

        await ClickFunnelAsync(page, "first-funnel");
        await page.Page.ClickAsync("#last-funnel");
        await page.Page.WaitForTimeoutAsync(100);
        (await IsOpenAsync(page)).Should().BeTrue("another column's list takes its place");
    }

    [Test]
    public async Task C_sharp_closes_the_list_and_is_told()
    {
        await using var page = await OpenAsync();
        await ClickFunnelAsync(page, "first-funnel");

        await page.EvaluateAsync("window.watch.close()");

        await page.Page.WaitForFunctionAsync("() => document.getElementById('list') === null");
        (await page.CallsOfAsync("Closed")).Should().ContainSingle();
    }

    [Test]
    public async Task A_list_gone_before_it_is_shown_is_nothing_to_show()
    {
        await using var page = await OpenAsync();

        await page.EvaluateAsync("(() => { const watch = tinapayan.showFilter(null, window.dotNet); watch.close(); watch.dispose(); })()");

        (await page.CallsAsync()).Should().BeEmpty();
    }
}
