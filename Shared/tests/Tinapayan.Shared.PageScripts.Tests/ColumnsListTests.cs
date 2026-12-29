using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// The list of a table's columns (LineColumnsList): a popover of the browser's that's on the page all along, opened and closed
/// by a button that names it (ActionButton's Opens) with no word to C#, and moved through and closed from the keyboard as a
/// column's filter is (app.js).
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class ColumnsListTests(EdgeBrowser edge)
{
    // The button at the window's right side, as a report's are, and the list in the table's own box, which scrolls.
    private const string Markup =
        """
        <span id="vim-mode" hidden></span>
        <div id="buttons" style="display: flex; justify-content: flex-end; gap: 8px">
            <input id="search" type="text"><button id="columns" popovertarget="list">Columns</button><button id="print">Print</button>
        </div>
        <div class="table-card-lines" style="height: 400px">
            <table class="line-grid"><tbody><tr style="height: 24000px"><td>Flour</td></tr></tbody></table>
            <div id="list" popover="auto" class="line-filter line-columns open-list" tabindex="-1" autofocus>
                <div class="line-filter-values">
                    <input type="checkbox" id="all"><input type="checkbox" id="stage"><input type="checkbox" id="price">
                    <div style="height: 2000px"></div>
                </div>
            </div>
        </div>
        """;

    private async Task<ScriptPage> OpenAsync(bool vimKeys = false)
    {
        var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.AddStylesAsync();
        await page.EvaluateAsync(
            """
            () => {
                window.heard = [];
                document.body.addEventListener("keydown", event => { if (event.key !== "Control") window.heard.push(event.key); });
            }
            """);
        if (vimKeys)
        {
            await page.EnableVimKeysAsync();
        }

        return page;
    }

    private static Task<bool> IsOpenAsync(ScriptPage page) => page.EvaluateAsync<bool>("document.getElementById('list').matches(':popover-open')");

    private static async Task ClickColumnsAsync(ScriptPage page)
    {
        await page.Page.ClickAsync("#columns");
        (await IsOpenAsync(page)).Should().BeTrue();
        (await page.FocusedIdAsync()).Should().Be("list");
    }

    [Test]
    public async Task The_list_opens_under_its_button_from_its_right_side_inside_the_window()
    {
        await using var page = await OpenAsync();
        (await page.FocusedIdAsync()).Should().BeEmpty("closed, it takes no cursor");

        await ClickColumnsAsync(page);

        var list = await page.Page.Locator("#list").BoundingBoxAsync();
        var button = await page.Page.Locator("#columns").BoundingBoxAsync();
        list!.Y.Should().BeApproximately(button!.Y + button.Height, 1);
        (list.X + list.Width).Should().BeApproximately(button.X + button.Width, 1);
        list.Height.Should().Be(420, "its ticks scroll in it");
    }

    [Test]
    public async Task Its_button_closes_it_again_as_does_a_press_elsewhere()
    {
        await using var page = await OpenAsync();
        await ClickColumnsAsync(page);
        await page.Page.ClickAsync("#columns");
        (await IsOpenAsync(page)).Should().BeFalse();

        await ClickColumnsAsync(page);
        await page.Page.ClickAsync("#print");
        (await IsOpenAsync(page)).Should().BeFalse();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Down_and_Up_move_through_its_ticks_and_Escape_puts_the_cursor_back_on_its_button(bool vimKeys)
    {
        await using var page = await OpenAsync(vimKeys);
        await ClickColumnsAsync(page);
        var (down, up) = vimKeys ? ("Control+j", "Control+k") : ("ArrowDown", "ArrowUp");

        await page.Keyboard.PressAsync(down);
        (await page.FocusedIdAsync()).Should().Be("all");
        for (var press = 0; press < 3; press++)
        {
            await page.Keyboard.PressAsync(down);
        }

        (await page.FocusedIdAsync()).Should().Be("price", "it's the last");
        await page.Keyboard.PressAsync(up);
        (await page.FocusedIdAsync()).Should().Be("stage");

        await page.Keyboard.PressAsync("Escape");
        (await IsOpenAsync(page)).Should().BeFalse();
        (await page.FocusedIdAsync()).Should().Be("columns");
        (await page.EvaluateAsync<string[]>("window.heard")).Should().BeEmpty("the keys are the list's, not for what's around it");
    }

    /// <summary>Closed, it's on the page still: taken for open, it'd have the Vim keys give a field's Ctrl+J to a list there isn't.</summary>
    [Test]
    public async Task While_it_is_closed_a_field_has_its_own_keys()
    {
        await using var page = await OpenAsync(vimKeys: true);
        await page.Page.ClickAsync("#search");

        await page.Keyboard.PressAsync("Control+j");

        (await page.EvaluateAsync<string[]>("window.heard")).Should().Equal("j");
    }
}
