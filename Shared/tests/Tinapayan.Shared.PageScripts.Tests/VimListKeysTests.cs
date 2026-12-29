using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// The Vim keys in a list (vim.js): a table typed straight into (LineGrid's <c>.line-grid</c>), where j, k, h and l move
/// between its cells, passing its closed rows by, o types in the row typing goes to next and dd removes a line; one only to
/// read, where they move between its links, or from row to row where it has none, picking the row where several can be, and gg
/// and G go to the first and last of all its rows, drawn or not; a grid of rows to pick from (PickGrid, an <c>.e-grid</c>), where j and k pick the next row; and the
/// lists of records (FolderTree's <c>.folder-tree</c>), where each key presses the arrow or the key it stands for, for the
/// tree to answer.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class VimListKeysTests(EdgeBrowser edge)
{
    // The add row is the one typing goes to next (next-input); the empty rows under it are closed (inert) till it's a line.
    private const string LineGrid =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <input id="before" type="text">
            <table class="line-grid typed-into"><tbody>
                <tr><td><input id="r0c0" value="Flour"></td><td><input id="r0c1" value="500"></td></tr>
                <tr><td><input id="r1c0" value="Sugar"></td><td><input id="r1c1" value="100"></td></tr>
                <tr><td><input id="r2c0" value="Butter"></td><td><input id="r2c1" value="50"></td></tr>
                <tr class="add-row next-input"><td><input id="new0"></td><td><input id="new1"></td></tr>
                <tr class="add-row" inert><td><input id="closed0"></td><td><input id="closed1"></td></tr>
                <tr class="add-row" inert><td><input id="last0"></td><td><input id="last1"></td></tr>
            </tbody></table>
            <button class="remove-line" id="remove">Remove</button>
            <input id="after" type="text">
        </div>
        """;

    // A line given its quantity before its item: the add rows wait on it, closed, and typing goes to its first cell next.
    private const string Waiting =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <table class="line-grid typed-into"><tbody>
                <tr><td><input id="r0c0" value="Flour"></td><td><input id="r0c1" value="500"></td></tr>
                <tr class="next-input"><td><input id="r1c0"></td><td><input id="r1c1" value="100"></td></tr>
                <tr class="add-row" inert><td><input id="new0"></td><td><input id="new1"></td></tr>
                <tr class="add-row" inert><td><input id="last0"></td><td><input id="last1"></td></tr>
            </tbody></table>
        </div>
        """;

    // A table only to read of 500 rows, each with a link, that draws those in view and 20 around them a moment after it's told
    // which they are, keeping room for the rest (LineGrid's RowHeight).
    private const string DrawnInView =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page"><div id="pane" style="height: 264px; overflow: auto; scroll-padding-top: 24px">
            <table class="line-grid rows-in-view" aria-rowcount="501" style="border-spacing: 0">
                <thead><tr style="height: 24px"><th style="position: sticky; top: 0; padding: 0">Order</th></tr></thead><tbody></tbody>
            </table>
        </div><button id="after">Print</button></div>
        """;

    private const string DrawsItsRows =
        """
        () => {
            const body = document.querySelector("tbody");
            let total = 500;
            const add = (html, before) => { body.insertBefore(Object.assign(document.createElement("template"), { innerHTML: html }).content, before); };
            const room = (css, rows) => rows > 0 ? `<tr class="${css}" inert style="height: ${rows * 24}px"><td style="padding: 0"></td></tr>` : "";
            const draw = (first, count) => {
                const from = Math.max(first - 20, 0), to = Math.min(first + count + 20, total);
                body.querySelectorAll(".space-above, .space-below").forEach(row => row.remove());
                [...body.rows].filter(row => row.dataset.at < from || row.dataset.at >= to).forEach(row => row.remove());
                for (let at = from; at < to; at++) {
                    if (!body.querySelector(`[data-at="${at}"]`)) {
                        add(`<tr data-at="${at}" aria-rowindex="${at + 2}" style="height: 24px"><td style="padding: 0"><a href="#" id="row-${at + 1}">PO-${at + 1}</a></td></tr>`,
                            [...body.rows].find(row => row.dataset.at > at) ?? null);
                    }
                }
                add(room("space-above", from), body.firstElementChild);
                add(room("space-below", total - to), null);
            };
            draw(0, 10);

            // The report is read again, with this many rows, and drawn at once.
            window.readAgain = rows => {
                total = rows;
                body.closest("table").setAttribute("aria-rowcount", rows + 1);
                window.drawsAfter = 20;
                draw(0, 10);
            };
            tinapayan.watchRows(body, { invokeMethodAsync: (name, first, count) => Promise.resolve(void setTimeout(() => draw(first, count), window.drawsAfter ?? 20)) }, 24);
            document.getElementById("row-1").focus();
        }
        """;

    /// <summary>
    /// A long report draws only the rows in view, and j, k, gg and G go by all of them: G scrolls to the end and waits for the
    /// last row to be drawn, and the keys typed meanwhile wait with it.
    /// </summary>
    [Test]
    [Arguments("G", 0, "row-500")]
    [Arguments("j", 120, "row-121")]
    [Arguments("Gk", 0, "row-499")]
    [Arguments("Gkk", 0, "row-498")]
    [Arguments("Ggg", 0, "row-1")]
    [Arguments("GggjGk", 0, "row-499")]
    public async Task In_a_table_that_draws_the_rows_in_view_the_keys_go_by_the_whole_list(string keys, int times, string landsOn)
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync("after => { window.drawsAfter = after; }", times == 0 ? 200 : 20);
        await page.EvaluateAsync($"({DrawsItsRows})()");

        await page.Keyboard.TypeAsync(times == 0 ? keys : string.Concat(Enumerable.Repeat(keys, times)), new() { Delay = 15 });

        const string IsOnItInView =
            """
            id => {
                const row = document.activeElement?.closest("tr")?.getBoundingClientRect(), view = document.getElementById("pane").getBoundingClientRect();
                return document.activeElement.id === id && row.top >= view.top + 23 && row.bottom <= view.bottom + 1;
            }
            """;
        await page.Page.WaitForFunctionAsync(IsOnItInView, landsOn);
        (await page.EvaluateAsync<int>("document.querySelectorAll('tbody tr').length")).Should().BeLessThan(80);
        await page.Page.WaitForTimeoutAsync(300);
        (await page.EvaluateAsync<bool>(IsOnItInView, landsOn)).Should().BeTrue("nothing moves it after the last key, and it's clear of the heading");
    }

    /// <summary>
    /// The row with the cursor is drawn no more once it's scrolled far from, and the page has the cursor then: the keys go on
    /// from that row, not from the page's first control.
    /// </summary>
    [Test]
    [Arguments("j", "row-4")]
    [Arguments("k", "row-2")]
    [Arguments("jjk", "row-4")]
    [Arguments("gg", "row-1")]
    [Arguments("G", "row-500")]
    [Arguments("$", "row-3")]
    [Arguments("J", "after")]
    [Arguments("K", "before")]
    public async Task Scrolled_away_from_the_row_with_the_cursor_the_keys_go_on_from_it(string keys, string landsOn)
    {
        await using var page = await OpenAsync("<button id=\"before\">Back</button>" + DrawnInView);
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.EvaluateAsync("document.getElementById('row-3').focus()");
        await page.EvaluateAsync("document.getElementById('pane').scrollTop = 4800");
        await page.Page.WaitForFunctionAsync("() => document.getElementById('row-3') === null && document.getElementById('row-201') !== null");
        (await page.EvaluateAsync<bool>("document.activeElement === document.body")).Should().BeTrue();

        await page.Keyboard.TypeAsync(keys, new() { Delay = 15 });

        await page.Page.WaitForFunctionAsync("id => document.activeElement?.id === id", landsOn);
    }

    /// <summary>On its way to a row it hasn't drawn yet, a report can be read again: the row is one of those it has then.</summary>
    [Test]
    [Arguments("G", "row-300")]
    [Arguments("Gk", "row-299")]
    [Arguments("Ggg", "row-1")]
    public async Task A_report_read_again_shorter_on_the_way_to_its_end_has_the_cursor_at_its_new_one(string keys, string landsOn)
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync("() => { window.drawsAfter = 100000; }");
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.Keyboard.TypeAsync(keys);

        await page.EvaluateAsync("window.readAgain(300)");

        await page.Page.WaitForFunctionAsync("id => document.activeElement?.id === id", landsOn);
    }

    [Test]
    public async Task A_report_read_again_with_no_rows_leaves_the_keys_typed_for_it()
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync("() => { window.drawsAfter = 100000; }");
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.Keyboard.TypeAsync("Gj");

        await page.EvaluateAsync("window.readAgain(0)");
        await page.Page.WaitForTimeoutAsync(200);

        (await page.EvaluateAsync<bool>("document.activeElement === document.body")).Should().BeTrue("they weren't for the page's controls");
    }

    [Test]
    public async Task A_row_that_is_never_drawn_leaves_the_cursor_on_the_nearest_that_is()
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync("() => { window.drawsAfter = 100000; }");
        await page.EvaluateAsync($"({DrawsItsRows})()");

        await page.Keyboard.TypeAsync("Gk");

        await page.Page.WaitForFunctionAsync("document.activeElement?.id === 'row-29'");
    }

    [Test]
    public async Task A_table_drawn_again_with_other_rows_has_the_keys_go_on_from_the_same_place()
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.EvaluateAsync("document.getElementById('row-3').focus()");
        await page.EvaluateAsync("document.getElementById('row-3').closest('tr').replaceWith(Object.assign(document.createElement('tbody'), { innerHTML: '<tr aria-rowindex=\"4\" style=\"height: 24px\"><td><a href=\"#\" id=\"other-3\">PO-3</a></td></tr>' }).firstElementChild)");

        await page.Keyboard.TypeAsync("j");

        (await page.FocusedIdAsync()).Should().Be("row-4");
    }

    [Test]
    public async Task A_table_out_of_sight_keeps_no_keys()
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.EvaluateAsync("document.getElementById('row-3').focus()");
        await page.EvaluateAsync("document.getElementById('pane').scrollTop = 4800");
        await page.Page.WaitForFunctionAsync("() => document.getElementById('row-3') === null");
        await page.EvaluateAsync("document.getElementById('pane').style.display = 'none'");

        await page.Keyboard.TypeAsync("j");

        (await page.FocusedIdAsync()).Should().Be("after", "it's the page's first control now");
    }

    [Test]
    public async Task A_dialog_over_a_table_scrolled_away_from_its_row_has_the_keys()
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.EvaluateAsync("document.getElementById('row-3').focus()");
        await page.EvaluateAsync("document.getElementById('pane').scrollTop = 4800");
        await page.Page.WaitForFunctionAsync("() => document.getElementById('row-3') === null");
        await page.EvaluateAsync("document.body.insertAdjacentHTML('beforeend', '<div class=\"e-dialog e-popup-open\"><button id=\"yes\">Yes</button><button id=\"no\">No</button></div>')");

        await page.Keyboard.TypeAsync("j");

        (await page.FocusedIdAsync()).Should().Be("yes");
    }

    /// <summary>The cursor wanted elsewhere while the last row is still to be drawn isn't taken back once it is.</summary>
    [Test]
    [Arguments("G", "elsewhere")]
    [Arguments("G:", "")]
    public async Task The_cursor_gone_elsewhere_before_the_last_row_is_drawn_stays_there(string keys, string stays)
    {
        await using var page = await OpenAsync(DrawnInView + "<input id=\"elsewhere\">");
        await page.EvaluateAsync("window.drawsAfter = 300");
        await page.EvaluateAsync($"({DrawsItsRows})()");

        await page.Keyboard.TypeAsync(keys);
        if (stays.Length > 0)
        {
            await page.EvaluateAsync("id => document.getElementById(id).focus()", stays);
        }

        await page.Page.WaitForFunctionAsync("() => document.getElementById('row-500') !== null");
        await page.Page.WaitForTimeoutAsync(100);
        (await page.FocusedIdAsync()).Should().Be(stays);
        (await page.EvaluateAsync<bool>("document.activeElement === document.querySelector('.vim-bar input')")).Should().Be(stays.Length == 0, "the command line is typed in");
    }

    // A table only to read, its headings to sort and filter by, most of its rows with nothing in them to have the cursor.
    private const string OnlyToRead =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <button id="print">Print</button>
            <table class="line-grid"><thead><tr>
                <th><button class="sort-heading" id="when">When</button><button class="filter-heading" id="when-filter">v</button></th>
                <th><button class="sort-heading" id="what">What</button></th>
            </tr></thead><tbody>
                <tr id="row-1" tabindex="-1"><td>Dec 1</td><td>Received</td></tr>
                <tr id="row-2" tabindex="-1"><td>Dec 2</td><td>Transferred</td></tr>
                <tr id="row-3" tabindex="-1"><td>Dec 3</td><td><a href="#" id="form-3">Returned</a></td></tr>
                <tr id="row-4" tabindex="-1"><td>Dec 4</td><td>Adjusted</td></tr>
                <tr class="fill-row" inert><td></td><td></td></tr>
            </tbody></table>
            <button class="remove-line" id="remove">Remove</button>
        </div>
        """;

    /// <summary>
    /// The Stock Card has no links, so its rows have the cursor themselves. Down from a heading is to the first of them, and
    /// the headings' own buttons are a row of cells.
    /// </summary>
    [Test]
    [Arguments("j", "row-1")]
    [Arguments("jj", "row-2")]
    [Arguments("jjj", "form-3")]
    [Arguments("jjjj", "row-4")]
    [Arguments("jjk", "row-1")]
    [Arguments("jl", "row-1")]
    [Arguments("G", "row-4")]
    [Arguments("Gk", "form-3")]
    [Arguments("Ggg", "row-1")]
    [Arguments("l", "when-filter")]
    [Arguments("$", "what")]
    [Arguments("J", "remove")]
    [Arguments("jJ", "remove")]
    [Arguments("jK", "print")]
    [Arguments("jdd", "row-1")]
    public async Task In_a_table_with_nothing_to_type_or_open_the_keys_go_from_row_to_row(string keys, string landsOn)
    {
        await using var page = await OpenAsync(OnlyToRead);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); document.getElementById('when').focus(); }");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await page.EvaluateAsync<int>("window.removed")).Should().Be(0);
    }

    // A table whose rows are picked, several at a time (LineGrid's SelectedItems): each click is kept, and whether a hand made it.
    private const string PicksSeveral =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <button id="print">Print</button>
            <table class="line-grid picks-several"><thead><tr><th><button class="sort-heading" id="material">Raw Material</button></th></tr></thead><tbody>
                <tr id="row-1" tabindex="-1"><td>Butter</td></tr>
                <tr id="row-2" tabindex="-1"><td>Eggs</td></tr>
                <tr id="row-3" tabindex="-1"><td>Flour</td></tr>
                <tr id="row-4" tabindex="-1"><td>Sugar</td></tr>
                <tr class="fill-row" inert><td></td></tr>
            </tbody></table>
        </div>
        """;

    private const string KeepsTheClicks =
        """
        () => {
            window.clicked = [];
            document.querySelector("tbody").addEventListener("click", event => window.clicked.push(`${event.target.id || event.target.dataset.at}${event.detail === 0 ? "" : " by hand"}`));
        }
        """;

    /// <summary>
    /// Where several rows can be picked the cursor alone picks none (it comes back with the window, too), so the keys click the
    /// row they come to, and not the one they're on.
    /// </summary>
    [Test]
    [Arguments("j", "row-1", "row-1")]
    [Arguments("jj", "row-2", "row-1 row-2")]
    [Arguments("jk", "row-1", "row-1")]
    [Arguments("j0", "row-1", "row-1")]
    [Arguments("G", "row-4", "row-4")]
    [Arguments("Gj", "row-4", "row-4")]
    [Arguments("Ggg", "row-1", "row-4 row-1")]
    [Arguments("jK", "print", "row-1")]
    public async Task Where_several_rows_can_be_picked_the_keys_pick_the_one_they_come_to(string keys, string landsOn, string clicked)
    {
        await using var page = await OpenAsync(PicksSeveral);
        await page.EvaluateAsync(KeepsTheClicks);
        await page.Page.FocusAsync("#material");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await page.EvaluateAsync<string>("window.clicked.join(' ')")).Should().Be(clicked);
    }

    [Test]
    public async Task In_a_long_table_whose_rows_are_picked_G_picks_the_last_once_it_is_drawn()
    {
        await using var page = await OpenAsync(DrawnInView.Replace("rows-in-view", "rows-in-view picks-several", StringComparison.Ordinal));
        await page.EvaluateAsync($"({DrawsItsRows})()");
        await page.EvaluateAsync(KeepsTheClicks);

        await page.Keyboard.TypeAsync("Gk");

        await page.Page.WaitForFunctionAsync("() => document.activeElement.id === 'row-499'");
        (await page.EvaluateAsync<string>("window.clicked.join(' ')")).Should().Be("499 498");
    }

    [Test]
    public async Task A_label_on_a_row_that_can_be_picked_picks_it()
    {
        await using var page = await OpenAsync(PicksSeveral);
        await page.EvaluateAsync(KeepsTheClicks);
        await page.EvaluateAsync("""window.dotNetAnswers.HintLabelsFor = count => [..."asdfgh"].slice(0, count)""");
        await page.Page.FocusAsync("#print");

        await page.Keyboard.PressAsync("f");
        await page.Page.WaitForSelectorAsync(".vim-hint");
        (await page.EvaluateAsync<int>("document.querySelectorAll('.vim-hint').length")).Should().Be(6, "the two buttons and the four rows");
        await page.Keyboard.PressAsync("g");

        (await page.FocusedIdAsync()).Should().Be("row-3");
        (await page.EvaluateAsync<string>("window.clicked.join(' ')")).Should().Be("row-3");
    }

    /// <summary>Undo takes the cursor away for a moment and puts it back (holdCursor), on a row or a heading as in a field.</summary>
    [Test]
    [Arguments("when")]
    [Arguments("row-2")]
    public async Task The_cursor_taken_from_a_table_only_to_read_goes_back(string from)
    {
        await using var page = await OpenAsync(OnlyToRead);

        await page.EvaluateAsync("id => { document.getElementById(id).focus(); const back = tinapayanVim.holdCursor(); document.activeElement.blur(); back(); }", from);

        (await page.FocusedIdAsync()).Should().Be(from);
    }

    /// <summary>
    /// A row only to read has no field, so the keys go by its links (an item, an order's number); dd removes nothing there,
    /// though another table on the screen has a Remove.
    /// </summary>
    [Test]
    [Arguments("j", "order-3")]
    [Arguments("k", "order-1")]
    [Arguments("l", "item-2")]
    [Arguments("gg", "order-1")]
    [Arguments("G", "order-4")]
    [Arguments("J", "remove")]
    [Arguments("dd", "order-2")]
    public async Task In_a_table_only_to_read_the_keys_move_along_its_links(string keys, string landsOn)
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <div class="app-page">
                <table class="line-grid"><thead><tr><th><button class="sort-heading">Order</button></th></tr></thead><tbody>
                    <tr><td><a href="#" id="order-1">PO-1</a></td><td><a href="#" id="item-1">Flour</a></td></tr>
                    <tr><td><a href="#" id="order-2">PO-2</a></td><td><a href="#" id="item-2">Sugar</a></td></tr>
                    <tr><td><a href="#" id="order-3">PO-3</a></td><td><a href="#" id="item-3">Eggs</a></td></tr>
                    <tr><td><a href="#" id="order-4">PO-4</a></td><td></td></tr>
                    <tr class="fill-row" inert><td></td><td></td></tr>
                </tbody></table>
                <button class="remove-line" id="remove">Remove</button>
            </div>
            """);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); document.getElementById('order-2').focus(); }");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await page.EvaluateAsync<int>("window.removed")).Should().Be(0);
    }

    [Test]
    [Arguments("j", "r2c1")]
    [Arguments("k", "r0c1")]
    [Arguments("h", "r1c0")]
    [Arguments("gg", "r0c1")]
    [Arguments("G", "new1")]
    [Arguments("0", "r1c0")]
    [Arguments("J", "remove")]
    [Arguments("K", "before")]
    public async Task In_a_table_the_keys_move_between_its_cells_keeping_the_column(string keys, string landsOn)
    {
        await using var page = await OpenAsync(LineGrid);
        await StopTypingInAsync(page, "#r1c1");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    [Test]
    public async Task o_types_a_new_line_in_the_empty_row_at_the_bottom()
    {
        await using var page = await OpenAsync(LineGrid);
        await StopTypingInAsync(page, "#r0c1");

        await page.Keyboard.TypeAsync("o");
        await page.Keyboard.TypeAsync("Eggs");

        (await page.ValueOfAsync("#new0")).Should().Be("Eggs");
        (await ModeAsync(page)).Should().Be("INSERT");
    }

    /// <summary>
    /// While a line waits for what opens the add row under it (a purchase order's, its item), o types in that line's first
    /// cell, where a click on a closed row puts the cursor too: typing goes there next.
    /// </summary>
    [Test]
    public async Task o_types_in_the_first_cell_of_the_line_the_add_rows_wait_on()
    {
        await using var page = await OpenAsync(Waiting);
        await StopTypingInAsync(page, "#r0c1");

        await page.Keyboard.TypeAsync("o");
        await page.Keyboard.TypeAsync("Eggs");

        (await page.ValueOfAsync("#r1c0")).Should().Be("Eggs");
        (await ModeAsync(page)).Should().Be("INSERT");
    }

    /// <summary>
    /// The empty rows under the add row are closed (LineGrid's, inert), and the cursor can't go into one: G goes to the
    /// add row or the line it waits on, not the last empty row, and k from the button under the table comes back to the
    /// add row. Sent into a closed row, the cursor stayed where it was.
    /// </summary>
    [Test]
    [Arguments(false, "#r0c1", "G", "new1")]
    [Arguments(true, "#r0c0", "G", "r1c0")]
    [Arguments(false, "#remove", "k", "new1")]
    public async Task The_keys_pass_the_closed_rows_by(bool waiting, string from, string keys, string landsOn)
    {
        await using var page = await OpenAsync(waiting ? Waiting : LineGrid);
        await page.Page.ClickAsync(from);
        await page.Keyboard.PressAsync("Escape");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    [Test]
    public async Task dd_removes_the_line_with_the_cursor_by_the_tables_Remove()
    {
        await using var page = await OpenAsync(LineGrid);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); }");
        await StopTypingInAsync(page, "#r1c0");

        await page.Keyboard.TypeAsync("dd");

        (await page.EvaluateAsync<int>("window.removed")).Should().Be(1);
    }

    [Test]
    public async Task dd_in_the_empty_row_removes_nothing()
    {
        await using var page = await OpenAsync(LineGrid);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); }");
        await StopTypingInAsync(page, "#new0");

        await page.Keyboard.TypeAsync("dd");

        (await page.EvaluateAsync<int>("window.removed")).Should().Be(0);
    }

    [Test]
    [Arguments("j", 2)]
    [Arguments("k", 0)]
    [Arguments("G", 3)]
    [Arguments("gg", 0)]
    public async Task In_a_grid_to_pick_from_the_keys_pick_another_row(string keys, int picked)
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <div class="e-grid"><div class="e-gridcontent"><table><tbody>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Pandesal</td></tr>
                <tr class="e-row" aria-selected="true"><td class="e-rowcell" tabindex="0" id="picked">Monay</td></tr>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Ensaymada</td></tr>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Ube Roll</td></tr>
            </tbody></table></div></div>
            """);
        // As the grid picks a row when a cell is clicked.
        await page.EvaluateAsync(
            """
            () => document.querySelectorAll(".e-rowcell").forEach(cell => cell.addEventListener("click", () => {
                document.querySelectorAll(".e-row").forEach(row => row.removeAttribute("aria-selected"));
                cell.parentElement.setAttribute("aria-selected", "true");
            }))
            """);
        await page.Page.FocusAsync("#picked");

        await page.Keyboard.TypeAsync(keys);

        (await page.EvaluateAsync<int>("[...document.querySelectorAll('.e-row')].findIndex(row => row.getAttribute('aria-selected') === 'true')")).Should().Be(picked);
    }

    [Test]
    public async Task In_a_list_of_records_each_key_presses_the_key_it_stands_for()
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <div class="folder-tree" id="tree" tabindex="0"><div class="tree-row">Breads</div></div>
            """);
        await page.EvaluateAsync("() => { window.pressed = []; document.getElementById('tree').addEventListener('keydown', event => { if (!event.isTrusted) window.pressed.push(event.key); }); }");
        await page.Page.FocusAsync("#tree");

        await page.Keyboard.TypeAsync("jklggGodd");
        await page.Keyboard.PressAsync("r");

        (await page.EvaluateAsync<string[]>("window.pressed")).Should().Equal("ArrowDown", "ArrowUp", "ArrowRight", "Home", "End", "Enter", "Delete", "F2");
    }

    private async Task<ScriptPage> OpenAsync(string markup)
    {
        var page = await ScriptPage.OpenAsync(edge, markup);
        await page.EnableVimKeysAsync();
        return page;
    }

    private static async Task StopTypingInAsync(ScriptPage page, string selector)
    {
        await page.Page.ClickAsync(selector);
        await page.Keyboard.PressAsync("Escape");
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    private static Task<string> ModeAsync(ScriptPage page) => page.EvaluateAsync<string>("document.getElementById('vim-mode').textContent");
}
